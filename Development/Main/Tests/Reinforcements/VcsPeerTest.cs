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

// The headless client supplies the same fields as the compact picker. Both
// actions pass through the production writers, receipts, and MP route checks.
[BepInPlugin("leo.vcs.reinforce","Deployment and redirection probe","1.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed partial class VcsPeerTest:BaseUnityPlugin
{
    static VcsPeerTest running;
    Harmony hooks;
    ConfigEntry<int> step;
    Player local,buyer;
    // Dedicated combat aircraft case. The host samples balances immediately
    // around the normal BuySupport path. No funds or stocks are injected.
    Aircraft dispatch;
    AircraftDefinition requested;
    bool support,supportOwner,storesMatched,charged,startup,priority,tracked;
    string[] requestedStores;
    string fit="",pilot="";
    float invoiced,preflight,debited,nextPlane;
    struct Balances{internal float Customer,Host;}
    Aircraft original;
    SavedAirbase friendly;
    Squad team;
    Unit carrier;
    bool ready,host,air,approved,confirmed,owned,aboard,initial,retarget,denied,receipt,authorized=true;
    int seen,errors,cost,paid,commits;
    uint mission,id;
    float stable,moved;
    GlobalPosition start;
    string status="",detail="",reason="";
    static readonly GlobalPosition site=new GlobalPosition(27877,139.35f,-18860);
    static readonly GlobalPosition other=new GlobalPosition(27877,139.35f,-19100);
    static T Read<T>(string field)=>(T)AccessTools.Field(typeof(VcsDeployment),field).GetValue(null);
    static void Set(string name,object value)=>AccessTools.Field(typeof(VcsDeployment),name).SetValue(null,value);
    static float Distance(GlobalPosition a,GlobalPosition b)=>Vector3.ProjectOnPlane(a-b,Vector3.up).magnitude;
    bool Free=>ready&&local&&local.Aircraft==original&&!VcsView.Active&&!VcsLink.Local&&
        !VcsLink.Pending&&!VcsVehicle.Active&&!VcsVehicle.Pending&&(!team||VcsLink.Assignment(team)==0);

    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        running=this;
        step=Config.Bind("Probe","Step",0,"Scenario action.");
        hooks=new Harmony("leo.vcs.reinforce");
        hooks.Patch(AccessTools.Method(typeof(VcsDeployment),"Apply"),
            prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(HostBefore)),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(HostReceipt)));
        hooks.Patch(AccessTools.Method(typeof(VcsDeployment),"Receive"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(ClientReport)));
        hooks.Patch(AccessTools.Method(typeof(SquadNet),"SendAuthenticated"),
            prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(HostReport)));
        hooks.Patch(AccessTools.Method(typeof(MapOrderReceipt),"Deliver"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(LocalReceipt)));
    }
    void OnDestroy(){hooks?.UnpatchSelf();running=null;}
    static void HostBefore(Player __0,out Balances __state)
    {
        __state=default;
        if(!running||!running.ready||!running.host||!__0||!running.local)return;
        __state.Customer=__0.Allocation;__state.Host=running.local.Allocation;
    }
    static void HostReceipt(Player __0,INetworkPlayer __1,byte[] __2,MapOrderReceipt.Result __result,Balances __state)
    {
        var q=running;
        if(!q||!q.ready||!q.host)return;
        q.status=__result.Text??"";
        if(q.stanceMode)
        {
            if(__1!=null&&__0!=q.local&&__result.Accepted==2&&SquadNet.ResolvePlayer(__1)==__0)
            {q.approved=true;q.buyer=__0;q.commits++;}
            return;
        }
        if(q.presetMode)
        {
            if(q.status.StartsWith("Formation or unit catalogue changed")&&__result.Accepted==0)
            {q.badFormation=__1!=null&&__0!=q.local&&SquadNet.ResolvePlayer(__1)==__0&&__state.Customer==__0.Allocation;return;}
            if(__1!=null&&__0!=q.local&&__result.Accepted==2&&SquadNet.ResolvePlayer(__1)==__0)
            {q.approved=true;q.buyer=__0;q.commits++;}
            return;
        }
        if(__2[7]==2)
        {
            if(__1==null)q.denied=__result.Accepted==0&&__0==q.local&&q.status=="This delivery is no longer available";
            else q.receipt=__result.Accepted==1&&__0==q.buyer&&SquadNet.ResolvePlayer(__1)==q.buyer;
            return;
        }
        if(__1==null||__result.Accepted!=1||__0==q.local||SquadNet.ResolvePlayer(__1)!=__0)return;
        q.buyer=__0;
        if(__2[7]==3)
        {
            try{q.Sale(__2,__1,__state);}
            catch(Exception e){q.errors++;q.reason=e.GetBaseException().Message;q.Logger.LogError(e);}
            return;
        }
        q.approved=__2[7]==0&&__result.Id==q.mission&&__result.Requested==1;
        q.commits++;
    }
    static void LocalReceipt(MapOrderReceipt.Result __0)
    {
        var q=running;
        if(!q||!q.ready||q.host)return;
        q.status=__0.Text??"";
        if(q.stanceMode)
        {
            if(q.seen==22&&__0.Requested==3&&__0.Accepted==3&&q.status.StartsWith("Weapons free"))q.freed=true;
            if(q.challenge!=0&&__0.Id==q.challenge&&__0.Requested==1&&__0.Accepted==0&&
               q.publicTeam&&q.publicTeam.HoldFire)
            {
                if(q.seen==19)q.releaseRefused=true;
                if(q.seen==20)q.repeatRefused=true;
            }
            if(q.status=="Formation deployed"&&__0.Accepted==2){q.approved=true;q.commits++;}
            return;
        }
        if(q.presetMode)
        {
            if(q.status.StartsWith("Formation or unit catalogue changed")&&__0.Accepted==0)q.badFormation=true;
            if(q.status=="Formation deployed"&&__0.Accepted==2){q.approved=true;q.commits++;}
            if(__0.Accepted==2&&__0.Requested==2&&q.status.StartsWith("Hold fire"))q.held=true;
            if(__0.Accepted==2&&__0.Requested==2&&q.status.StartsWith("Weapons free"))q.freed=true;
            return;
        }
        if(q.support&&__0.Id==q.mission&&__0.Accepted==1){q.approved=true;q.commits++;q.receipt=true;}
        if(q.status=="Formation deployed"&&__0.Accepted==1){q.approved=true;q.commits++;}
        if(q.status=="LZ updated"&&__0.Accepted==1)q.receipt=true;
    }
    static void HostReport(byte __1,byte[] __2)
    {
        var q=running;
        if(q&&q.ready&&q.host&&__1==VcsDeployment.Report)q.Consume(__2);
    }
    static void ClientReport(byte __0,byte[] __1)
    {
        var q=running;
        if(q&&q.ready&&!q.host&&__0==VcsDeployment.Report)q.Consume(__1);
    }
    void Consume(byte[] b)
    {
        if(b==null||b.Length<12)return;
        if(stanceMode&&b.Length>=16&&b[5]==2&&b[6]==0)
        {
            paid=12-b[4];firstId=BitConverter.ToUInt32(b,8);secondId=BitConverter.ToUInt32(b,12);
            return;
        }
        if(presetMode&&b.Length==18&&b[5]==2&&b[6]==0)
        {
            mission=BitConverter.ToUInt32(b,0);paid=12-b[4];firstId=BitConverter.ToUInt32(b,8);
            secondId=BitConverter.ToUInt32(b,12);customReport=b[16]==2&&b[17]==2;
            return;
        }
        if(b.Length==12&&b[5]==1&&b[6]==0)
        {
            id=BitConverter.ToUInt32(b,8);
            mission=BitConverter.ToUInt32(b,0);
            paid=12-b[4];return;
        }
        if(host||b[5]!=0||b.Length<21||BitConverter.ToUInt32(b,0)!=mission)return;
        var card=AccessTools.Property(typeof(VcsDeployment),"CurrentTicket").GetValue(null);
        if(card==null)return;
        detail=(string)AccessTools.Field(card.GetType(),"Summary").GetValue(card);
        if(support&&Field<bool>(card,"Support")&&Field<uint>(card,"Id")==mission&&
            !Field<bool>(card,"Movable")&&Field<string>(card,"Detail").Contains("km/h")&&
            VcsDeployment.ReinforcementCount==1&&detail==VcsDeployment.ReinforcementSummary)tracked=true;
        if(!(bool)AccessTools.Field(card.GetType(),"Movable").GetValue(card))return;
        var order=AccessTools.Field(card.GetType(),"Plan").GetValue(card);
        var point=(GlobalPosition)AccessTools.Field(order.GetType(),"Site").GetValue(order);
        if(Distance(point,site)<5)initial=true;
        if(Distance(point,other)<5)retarget=true;
    }
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"ready",ready},{"host",host},{"step",seen},{"approved",approved},{"commits",commits},{"receipt",receipt},
        {"free",Free},{"owned",owned},{"loaded",aboard},{"denied",denied},{"authorized",authorized},
        {"initial",initial},{"retarget",retarget},{"status",status},{"detail",detail},{"motion",moved},
        {"charged",support?charged:paid>0&&(host||paid==cost)},{"air",air},{"delivery",confirmed},{"errors",errors},{"reason",reason},
        {"orders",support&&team&&VcsLink.Local==team&&VcsLink.Index==VcsRules.Leader(team)},
        {"supportOwner",supportOwner},{"priority",priority},{"tracked",tracked},{"stores",storesMatched},{"startup",startup},
        {"fit",fit},{"pilot",pilot},{"quote",invoiced},{"debited",debited},
        {"stanceMode",stanceMode},{"rosterReady",rosterReady},{"holdMask",mask},{"operator",operatorStep},
        {"droneGuard",droneGuard},{"holdLost",holdLost},{"unexpectedLaunch",failedLaunch},
        {"releaseRefused",releaseRefused},{"repeatRefused",repeatRefused},
        {"presetMode",presetMode},{"drafts",drafts},{"fitReload",fitReload},{"noCharge",noCharge},{"badFormation",badFormation},
        {"customReport",customReport},{"linked",linked},{"held",held},{"freed",freed},{"formation",formationLabel}
    };
    void LateUpdate()
    {
        if(!running||errors!=0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try{Observe();}
        catch(Exception ex){errors++;reason=ex.GetBaseException().Message;Logger.LogError(ex);}
    }
    static object Plan(GlobalPosition point)
    {
        var plan=Read<object>("directive");
        var type=plan.GetType();
        AccessTools.Field(type,"Set").SetValue(plan,true);
        AccessTools.Field(type,"Site").SetValue(plan,point);
        var onArrival=AccessTools.Field(type,"Post");
        onArrival.SetValue(plan,Enum.ToObject(onArrival.FieldType,1)); // Secure LZ
        return plan;
    }
    void Purchase()
    {
        if(host||Read<uint>("pending")!=0)throw new Exception("Client must have the purchase channel free");
        buyer=local;
        var cart=Read<List<Item>>("cart");
        cart.Clear();
        var rider=new Item{Team=0,Carrier=2};
        if(air)
        {
            var def=VcsTransport.DeploymentLifts(local,friendly,Catalog.Specs[0]).FirstOrDefault(d=>Transport.IsIbis(d));
            if(!def)throw new Exception("No available Ibis hangar at "+friendly.DisplayName);
            rider.Type=def;rider.Seats=VcsTransport.LiftSeats(def);rider.Carrier=14;rider.Fare=3;
        }
        if(!rider.Valid())throw new Exception("Invalid deployment profile");
        cart.Add(rider);cost=rider.Cost(local.PlayerRank);
        Set("site",friendly);Set("compact",true);Set("join",false);Set("directive",Plan(site));
        AccessTools.Method(typeof(VcsDeployment),"Send").Invoke(null,null);
        if(Read<uint>("pending")==0)throw new Exception("Deployment refused locally: "+Read<string>("status"));
    }
    static string[] Stores(AircraftDefinition def,ushort[] rows)
    {
        var sets=def.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets;
        return rows.Select((v,i)=>v==0?"":sets[i].weaponOptions[v-1].jsonKey).ToArray();
    }
    void OrderSupport()
    {
        if(host||!team||VcsLink.Local!=team||Read<uint>("pending")!=0)
            throw new Exception("Buyer must still control the rifle squad");
        buyer=local;
        Set("site",friendly);Set("compact",true);Set("join",false);
        AccessTools.Method(typeof(VcsDeployment),"CompactTab").Invoke(null,new object[]{local,6});
        var list=Read<List<AircraftDefinition>>("aircraftList");
        var reset=AccessTools.Method(typeof(VcsDeployment),"SetLoad");
        var change=AccessTools.Method(typeof(VcsDeployment),"ChangeStore");
        foreach(var def in list.OrderBy(d=>d.jsonKey=="AttackHelo1"?0:d.jsonKey=="COIN"?1:2))
        {
            Set("planeRow",list.IndexOf(def));Set("package",0);reset.Invoke(null,new object[]{local,0});
            bool Valid()=>Read<bool>("acceptable")&&Read<float>("estimate")<=local.Allocation&&
                Read<ushort[]>("arms").Any(n=>n>0);
            if(!Valid())
            {
                // Use the ordinary Clean preset then one selectable station.
                reset.Invoke(null,new object[]{local,1});
                foreach(int i in Read<List<int>>("stations"))
                {
                    change.Invoke(null,new object[]{local,i,1});
                    if(Valid())break;
                    change.Invoke(null,new object[]{local,i,-1});
                }
            }
            if(!Valid())continue;
            requested=def;
            requestedStores=Stores(def,Read<ushort[]>("arms"));
            invoiced=Read<float>("estimate");preflight=local.Allocation;
            fit=def.jsonKey+" / "+string.Join(",",requestedStores.Where(t=>t.Length>0));
            AccessTools.Method(typeof(VcsDeployment),"PurchaseFlight").Invoke(null,new object[]{local});
            mission=Read<uint>("pending");
            if(mission==0)throw new Exception("No request issued for "+fit);
            return;
        }
        throw new Exception("No compatible, affordable combat fit: "+string.Join(", ",list.Select(d=>d.jsonKey))+
            " / balance "+local.Allocation);
    }
    void Sale(byte[] b,INetworkPlayer peer,Balances prior)
    {
        support=true;commits++;mission=BitConverter.ToUInt32(b,0);
        string key=System.Text.Encoding.UTF8.GetString(b,9,b[8]);
        requested=Encyclopedia.i.aircraft.First(d=>d&&d.jsonKey==key);
        int startOfRows=10+b[8];
        var rows=new ushort[b[startOfRows-1]];
        for(int i=0;i<rows.Length;i++)rows[i]=BitConverter.ToUInt16(b,startOfRows+2*i);
        requestedStores=Stores(requested,rows);
        fit=key+" / "+string.Join(",",requestedStores.Where(t=>t.Length>0));
        invoiced=BitConverter.ToSingle(b,b.Length-8);debited=prior.Customer-buyer.Allocation;
        charged=invoiced>=requested.value&&Mathf.Abs(invoiced-debited)<.01f&&Mathf.Abs(local.Allocation-prior.Host)<.01f;
        var missions=Read<System.Collections.IList>("supportFlights");
        if(missions.Count!=1)throw new Exception("Expected exactly one registered flight");
        var record=missions[0];
        T Field<T>(string name)=>(T)AccessTools.Field(record.GetType(),name).GetValue(record);
        dispatch=Field<Aircraft>("Aircraft");
        team=VcsLink.Controlled(peer);
        supportOwner=dispatch&&dispatch.IsServer&&dispatch.definition==requested&&dispatch.HQ.Value==buyer.HQ&&
            !dispatch.Player&&Field<Player>("Customer")==buyer&&Field<INetworkPlayer>("Peer")==peer&&
            buyer!=local&&team&&VcsLink.Controls(buyer,team);
        if(dispatch)start=dispatch.GlobalPosition();
        approved=true;
    }
    void WatchSupport()
    {
        if(seen==5||!approved||Time.unscaledTime<nextPlane)return;
        nextPlane=Time.unscaledTime+.15f;
        if(!host)
        {
            debited=preflight-local.Allocation;
            charged|=Mathf.Abs(debited-invoiced)<.01f;
            if(!dispatch)
            {
                var planes=FindObjectsOfType<Aircraft>().Where(a=>a&&a.definition==requested&&!a.Player&&!a.disabled&&a.NetworkHQ==local.HQ).ToArray();
                if(planes.Length>1)throw new Exception("Duplicate combat aircraft");
                if(planes.Length==0)return;
                dispatch=planes[0];start=dispatch.GlobalPosition();
            }
            supportOwner=local.Aircraft==original&&VcsLink.Local==team&&!dispatch.Player&&dispatch.NetworkHQ==local.HQ;
        }
        if(!dispatch||dispatch.disabled)return;
        if(host)priority=VcsDeployment.SupportPriority(team,dispatch);
        authorized&=!dispatch.Player&&dispatch!=original&&local.Aircraft==original;
        var load=dispatch.loadout;
        if(load!=null&&load.mounts!=null&&!storesMatched)
        {
            var actual=load.mounts.Select(m=>m.WeaponMount?m.WeaponMount.jsonKey:"").ToArray();
            storesMatched=actual.SequenceEqual(requestedStores)&&actual.Any(t=>t.Length>0);
            detail="on board: "+string.Join(",",actual.Where(t=>t.Length>0));
        }
        moved=Mathf.Max(moved,Distance(start,dispatch.GlobalPosition()));
        if(host)
        {
            var ai=dispatch.pilots?.FirstOrDefault(p=>p&&p.aircraft==dispatch);
            pilot=ai?.currentState?.GetType().Name??"waiting";
            startup|=ai&&ai.currentState!=null&&!(ai.currentState is PilotParkedState)&&
                (dispatch.NetworkIgnition||dispatch.speed>1);
        }
        else startup|=dispatch.NetworkIgnition||dispatch.speed>1||moved>2f;
    }
    void Observe()
    {
        if(!ready)
        {
            if(!Catalog.Ready||!GameManager.GetLocalPlayer<Player>(out local)||!local||!local.HQ||
               !local.Aircraft||!local.Aircraft.IsLanded()||!VcsLink.CanEnter(local)||local.AircraftSpawnPending)return;
            if(stable==0)stable=Time.unscaledTime;
            if(Time.unscaledTime<stable+2f)return;
            host=NetworkManagerNuclearOption.i.Server.Active;
            original=local.Aircraft;
            friendly=MissionManager.CurrentMission.airbases.FirstOrDefault(b=>b!=null&&b.Airbase&&!b.Disabled&&
                b.Airbase.CurrentHQ==local.HQ&&b.UniqueName=="Sandrift Airbase");
            ready=friendly!=null;
            return;
        }
        if(seen!=step.Value)
        {
            seen=step.Value;
            if(seen==1||seen==2){air=seen==2;Purchase();}
            if(seen>=7&&seen<=11)PresetAction(seen);
            if(seen>=12&&seen<=24)StanceAction();
            if(seen==5)
            {
                support=true;
                team=Squad.Live.FirstOrDefault(x=>x&&x.Initialized&&x.Vehicle&&SquadOwnership.CanCommand(x,local)&&
                    x.Spec.Key=="RIFLE_SQUAD"&&x.Mode==SquadMode.Ground&&VcsRules.Leader(x)>=0);
                if(!team||host)throw new Exception("Client needs the existing rifle squad");
                VcsLink.Take(team,VcsRules.Leader(team));
            }
            if(seen==6)OrderSupport();
            if(seen==3||seen==4)
            {
                if(mission==0||!initial||seen==3!=host)throw new Exception("Invalid peer, phase or delivery ID");
                AccessTools.Method(typeof(VcsDeployment),"RedirectLz").Invoke(null,new object[]{mission,Plan(other)});
            }
        }
        if(stanceMode){ObserveStance();return;}
        if(presetMode){ObservePreset();return;}
        if(support){WatchSupport();return;}
        if(!approved||!buyer||id==0)return;
        if(!team&&new PersistentID{Id=id}.TryGetUnit(out var unit)&&unit)team=unit.GetComponent<Squad>();
        if(!team||!team.Initialized)return;
        authorized&=Free;
        if(!owned)owned=team.CommandOwner==buyer.SteamID&&SquadOwnership.CanCommand(team,buyer)&&
            team.Spec.Key=="RIFLE_SQUAD"&&team.AliveCount==6&&team.Vehicle.HQ.Value==buyer.HQ;
        if(!carrier&&team.Mode==SquadMode.Carried&&new PersistentID{Id=team.CarrierId}.TryGetUnit(out var u)&&u)
        {
            carrier=u;air=u is Aircraft;start=carrier.GlobalPosition();
            aboard=carrier.HQ.Value==buyer.HQ&&(air?Transport.IsIbis(((Aircraft)carrier).definition):
                carrier is GroundVehicle g&&(!host||VcsVehicle.OwnsPurchase(g,buyer)));
        }
        if(!carrier)return;
        moved=Mathf.Max(moved,Distance(start,carrier.GlobalPosition()));
        if(aboard&&retarget&&team.Mode==SquadMode.Ground&&Distance(team.Vehicle.GlobalPosition(),other)<90f)confirmed=true;
        if(!host)return;
        bool route=air?VcsAirMission.Plan((Aircraft)carrier,out var target,out detail):
            VcsGroundTransport.PassengerPlan(team,out target,out detail);
        if(!route)return;
        if(Distance(target,site)<20f)initial=true;
        if(Distance(target,other)<20f)
        {
            if(!receipt)authorized=false;
            retarget=true;
        }
    }
}
