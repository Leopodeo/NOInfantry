using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using Mirage;
using NOInfantry.Squads;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using TMPro;
using UnityEngine;
using D=NOInfantry.Squads.VcsDeployment;
using Item=NOInfantry.Squads.VcsDeployment.Item;

// Private two-player check. The scenario supplies menu choices and the landing
// point. Production owns purchase, assignment, boarding, route and all traffic.
[BepInPlugin("leo.vcs.personallift","Personal Ground Forces airlift check","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    const string Guid="leo.vcs.personallift",Title="Airborne deployment";
    static readonly GlobalPosition site=new GlobalPosition(27877,139.35f,-18860);
    static VcsPeerTest running;
    Harmony hooks;
    ConfigEntry<int> step;
    Player local,buyer;
    INetworkPlayer recipient;
    Aircraft original,lift;
    SavedAirbase friendly;
    Squad team;
    byte[] captured;
    uint order,squadId;
    int errors,paid,commits,updates,mapFrames;
    float parked,opened,watchMap;
    bool host,ready,submitted,owned,control,loaded,planned,desk,replayed,verified;
    string phase="Waiting for Sandrift",reason="",details="";

    static T Read<T>(string name)=>(T)AccessTools.Field(typeof(D),name).GetValue(null);
    static T Field<T>(object source,string name)=>(T)AccessTools.Field(source.GetType(),name).GetValue(source);
    static void Call(string method,params object[] args)=>
        AccessTools.Method(typeof(D),method,args.Select(x=>x.GetType()).ToArray()).Invoke(null,args);
    static float Distance(GlobalPosition a,GlobalPosition b)=>Vector3.ProjectOnPlane(a-b,Vector3.up).magnitude;
    static void Check(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
    static TMP_Text Marker=>(TMP_Text)AccessTools.Field(typeof(VcsMapHooks),"marker").GetValue(null);

    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        running=this;
        step=Config.Bind("Probe","Step",0,"1 orders the client's personal Ibis insertion.");
        hooks=new Harmony(Guid);
        hooks.Patch(AccessTools.Method(typeof(SquadNet),"SendAuthenticated"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Sent)));
        hooks.Patch(AccessTools.Method(typeof(D),"Receive"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Received)));
        hooks.Patch(AccessTools.Method(typeof(VcsTransport),"DeliveryPin"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(ExtraPin)));
    }
    void OnDestroy(){hooks?.UnpatchSelf();running=null;}
    void Fail(Exception ex)
    {
        if(errors!=0)return;
        errors++;reason=phase+" / "+ex.GetBaseException().Message;
        Logger.LogError(reason+" "+ex);
    }
    // Read-only observers. A failure in a check must never interfere with a send.
    static void Sent(INetworkPlayer __0,byte __1,byte[] __2)
    {
        var q=running;
        if(!q||!q.ready||!q.host||q.errors!=0||__1!=D.Report)return;
        try
        {
            var owner=SquadNet.ResolvePlayer(__0);
            Check(owner&&owner!=q.local&&owner.NetId!=0&&owner.HQ==q.local.HQ,"Wrong ticket recipient");
            if(q.recipient==null){q.buyer=owner;q.recipient=__0;}
            Check(q.buyer==owner&&q.recipient==__0,"Ticket switched connections");
            q.ObserveReport(__2);
        }
        catch(Exception ex){q.Fail(ex);}
    }
    static void Received(byte __0,byte[] __1)
    {
        var q=running;
        if(!q||!q.ready||q.host||q.errors!=0||__0!=D.Report)return;
        try{q.ObserveReport(__1);}catch(Exception ex){q.Fail(ex);}
    }
    static void ExtraPin(GlobalPosition __0,string __1)
    {
        var q=running;
        if(!q||!q.ready||q.errors!=0||!DynamicMap.mapMaximized)return;
        if((q.host||VcsJourney.Tracking)&&Distance(__0,site)<5f)
            q.Fail(new InvalidOperationException("Unexpected additional map pin "+__1));
    }
    void ObserveReport(byte[] b)
    {
        Check(b!=null&&b.Length>=12,"Incomplete deployment report");
        uint id=BitConverter.ToUInt32(b,0);
        Check(id!=0&&(order==0||order==id),"Unexpected order");
        if(b[5]!=0)
        {
            Check(++commits==1&&b[5]==1&&b[6]==1&&b[7]==0,"Expected a single JOIN ALPHA purchase");
            order=id;squadId=BitConverter.ToUInt32(b,8);
            Check(squadId!=0&&b[4]<12,"Missing deployed unit or charge");
            if(!host)Check(submitted&&12-b[4]==paid&&Read<uint>("pending")==0,"Buyer did not accept the purchase");
            phase="Joining and boarding";
            return;
        }
        Check(commits==1&&b.Length>=24&&b[4]==6,"Expected a personal airborne ticket after the purchase");
        Check(buyer&&BitConverter.ToUInt32(b,b.Length-14)==buyer.NetId,"Ticket belongs to another player");
        Check(b[b.Length-10]==0&&b[b.Length-9]==1,"Expected Land / Secure LZ");
        var target=new GlobalPosition(BitConverter.ToSingle(b,b.Length-8),0,BitConverter.ToSingle(b,b.Length-4));
        Check(Distance(target,site)<5f,"Different landing zone in ticket");
        if(verified&&b[6]!=0)return;
        Check(b[6]==0,"Personal order ended before the route was verified");
        updates++;
        if(host)
        {
            if(captured==null&&b[7]!=0)captured=(byte[])b.Clone();
            return;
        }
        CheckDesk(b[7]!=0);
    }
    void CheckDesk(bool movable)
    {
        var row=MissionStrip.Find("reinforce");
        Check(D.ReinforcementCount==1&&MissionStrip.Live(row)&&row.ticket==order&&
            row.title==Title&&row.kind==Title&&row.deskOnly&&!row.urgent,"Missing, duplicate or public reinforcement strip");
        var card=AccessTools.Property(typeof(D),"CurrentTicket").GetValue(null);
        Check(card!=null&&Field<uint>(card,"Customer")==local.NetId&&Field<uint>(card,"Id")==order&&
            Field<bool>(card,"Joined")&&Field<bool>(card,"Airborne")&&!Field<bool>(card,"Support")&&
            Field<bool>(card,"Movable")==movable,"Incorrect mission ownership or reroute permission");
        Check(Distance(Field<GlobalPosition>(Field<object>(card,"Plan"),"Site"),site)<5f,"Desk destination mismatch");
        details=row.title+" / "+row.status+" / "+row.detail;
        desk|=movable;
    }
    void CheckHost()
    {
        Check(D.ReinforcementCount==0&&MissionStrip.Find("reinforce")==null,"Host acquired the buyer's mission");
        Check(!VcsLink.Local&&!VcsLink.Pending&&!VcsVehicle.Active&&!VcsJourney.Tracking&&
            local.Aircraft==original,"Host took control or received the passenger route");
        var pin=Marker;
        Check(!pin||!pin.gameObject.activeSelf,"Host acquired the passenger marker");
    }
    void Replay()
    {
        // Exercise the real receiver with the actual client-bound bytes. The
        // second, terminal variant tests the toast path without ending the trip.
        // Neither call traverses the network or inserts a real order.
        CheckHost();
        string before=Vcs.Notice;
        Check(D.Receive(D.Report,captured),"Local ticket receiver did not consume the report");
        CheckHost();
        var end=(byte[])captured.Clone();end[6]=1;end[7]=0;
        Check(D.Receive(D.Report,end),"Local terminal receiver did not consume the report");
        CheckHost();
        Check(before==Vcs.Notice,"Foreign ticket produced a host notification");
        replayed=true;
        Logger.LogInfo("PersonalLift host rejected both local replays for buyer "+buyer.NetId);
    }
    void Purchase()
    {
        Check(!host&&DynamicMap.mapMaximized&&!D.Open&&Read<uint>("pending")==0,"Expected the normal map launcher");
        buyer=local;
        D.Show(local);
        Check(D.Open&&!Read<bool>("compact")&&Read<bool>("join"),"Ground Forces did not default to JOIN ALPHA");
        var bases=Read<List<SavedAirbase>>("bases");
        for(int i=0;i<bases.Count&&Read<SavedAirbase>("site")!=friendly;i++)Call("CycleBase",1);
        Check(Read<SavedAirbase>("site")==friendly,"Sandrift unavailable");
        Call("SetTab",1);
        int row=Read<List<Item>>("types").FindIndex(x=>!x.Armor&&Catalog.Specs[x.Index].Key=="RIFLE_SQUAD");
        Check(row>=0,"No rifle squad under Line");
        Call("Select",row);
        var lifts=VcsTransport.DeploymentLifts(local,friendly,Catalog.Specs[0]);
        Check(lifts.Any(a=>a&&Transport.IsIbis(a)),"No Ibis available at Sandrift");
        for(int i=0;i<10+lifts.Count;i++)
        {
            Call("Transport",1);
            if(Read<AircraftDefinition>("airChoice") is AircraftDefinition a&&a&&Transport.IsIbis(a))break;
        }
        Call("Add");
        var cart=Read<List<Item>>("cart");
        Check(cart.Count==1&&cart[0].Air&&cart[0].Valid()&&cart[0].Seat==0&&
            Transport.IsIbis(cart[0].Type),"Expected the Ibis and leader seat");
        paid=cart[0].Cost(local.PlayerRank);
        Call("PickOrders");
        Check(Read<bool>("placing"),"LZ picker unavailable");
        Check(SquadCommandUI.TryMapGround(site,out var ground),"Sandrift LZ is not on land");
        // Supply the final picker choice directly, without spoofing a system
        // mouse event in an unfocused peer. Send still validates the directive.
        object plan=Read<object>("scratch");
        var post=AccessTools.Field(plan.GetType(),"Post");
        post.SetValue(plan,Enum.ToObject(post.FieldType,1));
        AccessTools.Field(plan.GetType(),"Site").SetValue(plan,ground);
        AccessTools.Field(plan.GetType(),"Set").SetValue(plan,true);
        AccessTools.Field(typeof(D),"directive").SetValue(null,plan);
        Call("EndPlacement");
        Check(!Read<bool>("compact")&&Read<bool>("join"),"Personal request became an AI-only dispatch");
        Call("Send");
        order=Read<uint>("pending");
        Check(order!=0,"Ground Forces refused the request "+Read<string>("status"));
        submitted=true;phase="Waiting for the host";
    }
    void LateUpdate()
    {
        if(!running||errors!=0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try{Observe();}catch(Exception ex){Fail(ex);}
    }
    void Observe()
    {
        if(!ready)
        {
            if(!Catalog.Ready||!DynamicMap.i||!GameManager.GetLocalPlayer<Player>(out local)||!local||
                !local.HQ||local.NetId==0||!local.Aircraft||!local.Aircraft.IsLanded()||
                !VcsLink.CanEnter(local)||local.AircraftSpawnPending)return;
            if(parked==0)parked=Time.unscaledTime;
            if(Time.unscaledTime<parked+2f)return;
            host=NetworkManagerNuclearOption.i.Server.Active;original=local.Aircraft;
            friendly=MissionManager.CurrentMission.airbases.FirstOrDefault(b=>b!=null&&b.Airbase&&!b.Disabled&&
                b.Airbase.CurrentHQ==local.HQ&&b.UniqueName=="Sandrift Airbase");
            ready=friendly!=null;
            if(ready)phase="Ready";
            return;
        }
        if(host)CheckHost();
        if(verified)return;
        if(!host&&step.Value==1&&!submitted)
        {
            if(opened==0)
            {
                phase="Ground Forces";
                if(!DynamicMap.mapMaximized)DynamicMap.i.Maximize();
                opened=Time.unscaledTime;
                return;
            }
            if(Time.unscaledTime>=opened+.6f&&DynamicMap.mapMaximized)Purchase();
            return;
        }
        if(commits!=1||!buyer)return;
        if(!team&&new PersistentID{Id=squadId}.TryGetUnit(out var unit)&&unit)team=unit.GetComponent<Squad>();
        if(!team||!team.Initialized)return;
        owned=team.Spec.Key=="RIFLE_SQUAD"&&team.CommandOwner==buyer.SteamID&&
            team.Vehicle.HQ.Value==buyer.HQ&&SquadOwnership.CanCommand(team,buyer);
        control=owned&&VcsLink.Assignment(team)!=0&&VcsLink.Active(team,0)&&
            (host?VcsLink.Controlled(recipient)==team&&VcsLink.Controller(team)==buyer:
                VcsLink.Local==team&&VcsLink.Index==0&&!VcsLink.Pending);
        if(!control||team.Mode!=SquadMode.Carried||!new PersistentID{Id=team.CarrierId}.TryGetUnit(out var vessel))return;
        lift=vessel as Aircraft;
        Check(lift&&Transport.IsIbis(lift.definition)&&lift!=original&&lift.NetworkHQ==buyer.HQ,
            "The controlled squad did not board its purchased Ibis");
        loaded=true;phase="Waiting for personal route";
        if(host)
        {
            planned=VcsAirMission.Plan(lift,out var point,out var description)&&Distance(point,site)<20f;
            details=description??"";
            if(!planned||captured==null)return;
            if(!replayed)Replay();
        }
        else
        {
            planned=VcsJourney.Tracking&&!VcsJourney.Transit&&VcsJourney.Passenger==team&&
                VcsJourney.Carrier==lift&&Distance(VcsJourney.Point,site)<20f&&VcsView.Seated;
            if(!planned||!desk)return;
            CheckDesk(true);
        }
        phase="Checking map";
        if(watchMap==0)
        {
            if(!DynamicMap.mapMaximized)DynamicMap.i.Maximize();
            watchMap=Time.unscaledTime;
            return;
        }
        if(!DynamicMap.mapMaximized||Time.unscaledTime<watchMap+.55f)return;
        if(!host)
        {
            var pin=Marker;
            if(!pin||!pin.gameObject.activeInHierarchy)return;
            var image=F.Get<GameObject>(DynamicMap.i,"mapImage");
            float factor=F.Get<float>(DynamicMap.i,"mapDisplayFactor");
            var point=VcsJourney.Point;
            Check(!pin.raycastTarget&&pin.text.Contains("YOUR LZ")&&pin.transform.parent==image.transform&&
                Vector3.Distance(pin.transform.localPosition,new Vector3(point.x*factor,point.z*factor,0))<.1f,
                "Incorrect passenger marker or map projection");
        }
        if(++mapFrames<5||updates<2)return;
        verified=true;phase="Verified";
        Logger.LogInfo("PersonalLift "+(host?"host":"client")+" order="+order+" buyer="+buyer.NetId+
            " team="+squadId+" reports="+updates+" result="+details);
    }
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"ready",ready},{"host",host},{"ordered",submitted},{"commits",commits},{"owned",owned},
        {"control",control},{"loaded",loaded},{"planned",planned},{"desk",desk},{"replayed",replayed},
        {"verified",verified},{"reports",updates},{"mapFrames",mapFrames},{"errors",errors},
        {"phase",phase},{"reason",reason},{"detail",details},{"notice",Vcs.Notice??""}
    };
}
