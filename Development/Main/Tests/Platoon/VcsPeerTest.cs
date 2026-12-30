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
using UnityEngine;
using Item=NOInfantry.Squads.VcsDeployment.Item;

[BepInPlugin("leo.vcs.platoonprobe","VCS independent platoon observer","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    static VcsPeerTest self;
    Harmony hooks;
    ConfigEntry<int> step;
    int seen,errors,leases,assigned,issued,held,slots,points;
    bool host,ready,platoon,stopped,granted,available,changed,secure,regained;
    string status="",reason="";
    Player local,buyer;
    float stable,report,travel,leadMotion,wingTravel;
    int changedMarks,following,confirmed,reported;
    float linkedSince;
    bool running;
    readonly GlobalPosition[] firstOrders=new GlobalPosition[4],drivingFrom=new GlobalPosition[4];
    SavedAirbase friendly;
    readonly uint[] ids=new uint[4];
    readonly GroundVehicle[] vehicles=new GroundVehicle[4];
    readonly GlobalPosition[] original=new GlobalPosition[4];
    bool initial;
    uint token;
    static Type D=>typeof(VcsDeployment);
    static T Read<T>(string field)=>(T)AccessTools.Field(D,field).GetValue(null);
    static void Set(string field,object value)=>AccessTools.Field(D,field).SetValue(null,value);
    static T Get<T>(string field)=>(T)AccessTools.Field(typeof(VcsVehicle),field).GetValue(null);
    static bool Stationary(Player p)=>p&&p.HQ&&p.Aircraft&&!p.Aircraft.disabled&&p.Aircraft.rb&&
        p.Aircraft.IsLanded()&&p.Aircraft.rb.linearVelocity.sqrMagnitude<=4f;
    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        self=this;step=Config.Bind("Probe","Step",0,"Test action");
        hooks=new Harmony("leo.vcs.platoonprobe");
        if(Config.Bind("Probe","Keyboard",false,"Forward virtual keys to the unfocused tablet").Value)
        {
            var adapter=new HarmonyMethod(typeof(VcsPeerTest),nameof(FrameworkFocus));
            hooks.Patch(AccessTools.Method(typeof(VcsCommand),"Ready"),transpiler:adapter);
            hooks.Patch(AccessTools.Method(typeof(VcsVehicle),"Commands"),transpiler:adapter);
            hooks.Patch(AccessTools.Method(typeof(VcsVehicle),"ReadControls"),transpiler:adapter);
            hooks.Patch(AccessTools.PropertyGetter(typeof(VcsView),"Blocked"),transpiler:adapter);
        }
        hooks.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
        hooks.Patch(AccessTools.Method(D,"Apply"),postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Receipt)));
        hooks.Patch(AccessTools.Method(typeof(SquadNet),"SendAuthenticated"),prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Sync)));
        hooks.Patch(AccessTools.Method(D,"ApplyPlatoon"),postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Decision)));
    }
    void OnDestroy(){hooks?.UnpatchSelf();self=null;}

    // SeatChanges only. Accept framework key events in the two VCS readers
    // without focusing the game window or changing any real device input.
    static IEnumerable<CodeInstruction> FrameworkFocus(IEnumerable<CodeInstruction> instructions)
    {
        var focused=AccessTools.PropertyGetter(typeof(Application),"isFocused");
        foreach(var op in instructions)
        {
            if(op.Calls(focused)){op.opcode=System.Reflection.Emit.OpCodes.Ldc_I4_1;op.operand=null;}
            yield return op;
        }
    }
    void StartSeatTest()
    {
        Require(host&&available&&assigned==3&&!running,"Missing leader or escorts before seat test");
        var adapter=new HarmonyMethod(typeof(VcsPeerTest),nameof(FrameworkFocus));
        hooks.Patch(AccessTools.Method(typeof(VcsVehicle),"Commands"),transpiler:adapter);
        hooks.Patch(AccessTools.Method(typeof(VcsVehicle),"ReadControls"),transpiler:adapter);
        for(int i=0;i<4;i++)
        {
            drivingFrom[i]=vehicles[i].transform.position.ToGlobalPosition();
            firstOrders[i]=vehicles[i].UnitCommand.GetCommandCached().position;
        }
        // Unlike Rollout this scenario never gives the lead an AI route.
        running=true;
    }
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        if(type=="UtilityHelo1"&&__result.TryGetValue("sets",out var value)&&value is List<Dictionary<string,object>> rows)
            foreach(var row in rows)row.Remove("mounts");
    }
    static void Receipt(Player __0,INetworkPlayer __1,MapOrderReceipt.Result __result)
    {
        if(!self||!self.ready)return;
        self.buyer=__0;
        self.granted=__result.Accepted==4&&(__1==null?__0==self.local:__0!=self.local&&SquadNet.ResolvePlayer(__1)==__0);
        self.status=__result.Text;
    }
    static void Sync(byte __1,byte[] __2)
    {
        if(!self||!self.ready||!self.host||__1!=VcsDeployment.Report||__2==null||__2.Length!=24||__2[5]!=4)return;
        for(int i=0;i<4;i++)self.ids[i]=BitConverter.ToUInt32(__2,8+4*i);
        self.points=__2[4];
    }
    static void Decision(Player __0,INetworkPlayer __1,byte[] __2,MapOrderReceipt.Result __result)
    {
        if(!self||!self.ready)return;
        self.status=__result.Text;
        self.Logger.LogInfo("PLATOON "+__result.Text+" "+__result.Accepted+" / "+__result.Requested+" remote="+(__1!=null));
        if(__result.Accepted==3&&__2[17]==1)
        {
            self.token=BitConverter.ToUInt32(__2,5);
            self.leases++;
            self.platoon=__0==self.buyer;
        }
    }
    static void Require(bool ok,string msg){if(!ok)throw new Exception(msg);}
    void Buy()
    {
        var list=Read<List<Item>>("cart");list.Clear();
        for(byte i=0;i<4;i++)list.Add(new Item{Team=255,Seat=(byte)(i%2)});
        Set("join",true);Set("site",friendly);AccessTools.Method(D,"Send").Invoke(null,null);
    }
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"ready",ready},{"host",host},{"step",seen},{"granted",granted},{"available",available},{"left",regained},
        {"commandOpen",VcsCommand.Open},{"marking",VcsCommand.Marking},{"focused",Application.isFocused},{"parked",Stationary(local)},
        {"visual",VcsInterface.Index},{"category",(int)AccessTools.Field(typeof(VcsCommand),"section").GetValue(null)},
        {"sheet",AccessTools.Field(typeof(VcsCommand),"sheet").GetValue(null).ToString()},{"shape",VcsDeployment.ShapeIndex},
        {"linked",VcsDeployment.Linked},{"active",VcsVehicle.Active},{"platoon",platoon},{"layout",VcsDeployment.ShapeName},
        {"spacing",VcsDeployment.Spacing},{"gapChanged",changed},{"halted",stopped},{"lead",vehicles[0]&&vehicles[0]==VcsVehicle.Local},
        {"secure",secure},{"assignments",assigned},{"orders",issued},{"serial",leases},{"holds",held},{"slots",slots},
        {"paid",initial&&points==0},{"travel",travel},{"leadMotion",leadMotion},{"routed",initial&&vehicles[0]&&vehicles[0].UnitCommand&&vehicles[0].UnitCommand.GetCommandCached().player==buyer&&!vehicles[0].GetHoldOrderedByPlayer()&&vehicles[0].UnitCommand.GetCommandCached().position==vehicles[0].GetDestination()},
        {"confirmed",confirmed},{"reported",reported},{"sustained",linkedSince>0&&Time.time-linkedSince>=3.2f},
        {"newOrders",changedMarks},{"wingTravel",wingTravel},{"following",following},{"status",status??""},{"errors",errors},{"reason",reason},
        {"seat",VcsVehicle.Seat.ToString()},{"manual",initial&&VcsVehicle.Driving(vehicles[0])},
        {"panel",VcsVehicle.ConsoleOpen&&Get<float>("transition")>.98f&&Get<bool>("systemsPage")},
        {"notice",Vcs.Notice??""}
    };
    void LateUpdate()
    {
        if(!self||errors>0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try{Frame();}catch(Exception ex){errors++;reason=ex.GetBaseException().Message;Logger.LogError(ex);}
    }
    static float Distance(Vector3 v,GlobalPosition origin)=>Vector3.ProjectOnPlane(v-origin.ToLocalPosition(),Vector3.up).magnitude;
    void Frame()
    {
        if(!ready)
        {
            if(!Catalog.Ready||!GameManager.GetLocalPlayer<Player>(out local)||!Stationary(local)||local.AircraftSpawnPending){stable=0;return;}
            host=NetworkManagerNuclearOption.i.Server.Active;
            if(stable==0){stable=Time.time;return;}
            if(Time.time-stable<2)return;
            friendly=MissionManager.CurrentMission.airbases.Where(b=>b!=null&&!b.Disabled&&b.Airbase&&!b.Airbase.disabled&&
                b.Airbase.CurrentHQ==local.HQ&&!b.Airbase.AttachedAirbase&&b.CaptureRange>=60f)
                .OrderBy(b=>(b.Center.ToLocalPosition()-local.Aircraft.transform.position).sqrMagnitude).FirstOrDefault();
            if(friendly==null)return;
            ready=true;
        }
        if(seen!=step.Value)
        {
            seen=step.Value;
            switch(seen)
            {
                case 1:Buy();break;
                case 2:VcsDeployment.EscortRequest(true);break;
                case 3:VcsDeployment.Respace(1,false);break;
                case 4:VcsDeployment.Respace(1,true);break;
                case 5:VcsDeployment.EscortRequest(false);break;
                case 6:VcsDeployment.EscortRequest(true);break;
                case 7:VcsVehicle.Release();break;
                case 8:AccessTools.Method(typeof(VcsVehicle),"OpenSectionPage").Invoke(null,null);break;
                case 14:StartSeatTest();break;
                case 15: // Observe a real mouse route. The test only snapshots the starting state.
                case 13:
                    Require(host&&available&&assigned==3&&!running,"Four-vehicle control lost before driving");
                    for(int i=0;i<4;i++)
                    {
                        drivingFrom[i]=vehicles[i].transform.position.ToGlobalPosition();
                        firstOrders[i]=vehicles[i].UnitCommand.GetCommandCached().position;
                    }
                    if(seen==15){running=true;break;}
                    var hull=vehicles[0].transform;
                    var direction=Vector3.ProjectOnPlane(hull.forward,Vector3.up).normalized;
                    var place=hull.position+direction*230f;
                    AccessTools.Method(typeof(VcsVehicle),"Order",new[]{typeof(Vector3)}).Invoke(null,new object[]{place});
                    Logger.LogInfo("PLATOON lead driver: "+Vcs.Notice);
                    running=true;
                    break;
                case 9:
                    Require(host&&token!=0&&assigned==3,"Not following before authority check");
                    secure=!VcsVehicle.LeadPermit(local,null,vehicles[0],local!=buyer?token:token+1);
                    for(int i=1;i<4&&local!=buyer;i++)secure&=!VcsVehicle.CanDirectGroup(vehicles[i],local,null);
                    break;
                case 10:AccessTools.Method(typeof(VcsVehicle),"SwitchSystems").Invoke(null,new object[]{11});break;
                case 11:AccessTools.Method(typeof(VcsVehicle),"SwitchSystems").Invoke(null,new object[]{6});break;
                case 12:AccessTools.Method(typeof(VcsVehicle),"SwitchSystems").Invoke(null,new object[]{8});break;
            }
        }
        if(!initial&&VcsDeployment.TeamCount==4)
        {
            var group=Read<List<uint>>("group");
            for(int i=0;i<4;i++)ids[i]=group[i];
            points=Read<int>("points");
        }
        if(!initial&&ids[0]!=0)
        {
            for(int i=0;i<4;i++)
            {
                if(!new PersistentID{Id=ids[i]}.TryGetUnit(out var unit)||!(unit is GroundVehicle v)||!v||!v.rb)return;
                vehicles[i]=v;original[i]=v.transform.position.ToGlobalPosition();
            }
            initial=true;
        }
        if(!initial)return;
        var lead=vehicles[0];
        available=VcsVehicle.Active&&VcsVehicle.Local==lead&&VcsVehicle.Seat==VehicleSeat.Commander;
        if(!available&&seen==7&&Stationary(local)&&!VcsVehicle.Active&&!VcsVehicle.Pending&&!VcsView.Active)regained=true;
        reported=0;
        if(VcsDeployment.Linked)
            for(int i=1;i<4;i++)
            {
                string state=VcsDeployment.WingLabel(vehicles[i]);
                if(state=="MOVE"||state=="SET")reported++;
            }
        if(!host)return;
        assigned=held=slots=issued=confirmed=0;
        for(int i=1;i<4;i++)
        {
            var v=vehicles[i];
            Require(v&&!v.disabled&&v.HQ.Value==buyer.HQ,"Vehicle lost");
            bool attached=VcsDeployment.Escorting(v);
            if(attached)assigned++;
            if(v.GetHoldOrderedByPlayer())held++;
            var command=v.UnitCommand.GetCommandCached();
            if(command.player!=buyer)continue;
            issued++;
            if(attached&&!command.isUnitGroupCommand&&!v.GetHoldOrderedByPlayer()&&command.position==v.GetDestination())confirmed++;
            travel=Mathf.Max(travel,Vector3.Distance(original[i].ToLocalPosition(),v.transform.position));
            var footprint=Vector3.ProjectOnPlane(command.position.ToLocalPosition()-lead.transform.position,Vector3.up);
            var expected=Vector3.ProjectOnPlane(-lead.transform.forward,Vector3.up).normalized*(42*i);
            if(Vector3.Distance(footprint,expected)<14)slots++;
        }
        // Wait beyond the slowest initial retry. Merely seeing an order
        // in UnitCommand does not prove that the linked AI driver accepted it.
        if(confirmed!=3)linkedSince=0;
        else if(linkedSince==0)linkedSince=Time.time;
        if(running)
        {
            leadMotion=Mathf.Max(leadMotion,Distance(lead.transform.position,drivingFrom[0]));
            int newMarks=0;
            float minTravel=float.MaxValue;
            for(int i=1;i<4;i++)
            {
                var cmd=vehicles[i].UnitCommand.GetCommandCached();
                if(cmd.player==buyer&&Distance(cmd.position.ToLocalPosition(),firstOrders[i])>19f)newMarks++;
                minTravel=Mathf.Min(minTravel,Distance(vehicles[i].transform.position,drivingFrom[i]));
            }
            wingTravel=Mathf.Max(wingTravel,minTravel);
            changedMarks=Math.Max(changedMarks,newMarks);
            if(assigned==3&&slots>=2&&leadMotion>=30)following++;
        }
        if(leases>=3&&slots==3&&confirmed==3)changed=true;
        if(leases>=3&&held==3&&assigned==0)stopped=true;
        if(report<Time.time)
        {
            report=Time.time+2.25f;
            Logger.LogInfo($"PLATOON server deployed={granted} linked={assigned} native={issued} confirmed={confirmed} held={held} column={slots} travel={travel:0.0} lead={leadMotion:0.0} slowest={wingTravel:0.0} remarked={changedMarks} following={following} leases={leases} info={status}");
        }
    }
}
