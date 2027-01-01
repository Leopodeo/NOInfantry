using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using NuclearOption.Networking;
using UnityEngine;

// Gameplay is entirely stock NOInfantry. Supply one normal shared vehicle
// report and issue the production squad commands on the authoritative peer.
// Never call Dispatch, Consider, LaunchFpv, SetReserve, End or a network receiver.
[BepInPlugin("leo.test.stockdrones","Stock AI dispatch checks","1.0.0")]
[BepInDependency("leo.no.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
public sealed class StockDronesCheck:BaseUnityPlugin
{
    const string Mission="NOInfantry QA / Autonomous dual drone dispatch";
    const BindingFlags Flags=BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance|BindingFlags.Static;
    Assembly core;
    MethodInfo order,mapGround;
    Type frame;
    ConfigEntry<int> step;
    Player me;
    GroundVehicle objective;
    TrackingInfo report;
    bool ready,host,heldBefore,heldAfter;
    int seen;
    float retry,reportAt,sampleAt,holdUntil;
    string error="";
    readonly Rack fpv=new Rack("FPV",4),wing=new Rack("LANCET",2);

    void Awake()
    {
        if(Environment.GetCommandLineArgs().Contains("-agentic"))
            step=Config.Bind("Probe","Step",0,"Scenario orders. Host only.");
    }
    static void Check(bool success,string reason){if(!success)throw new InvalidOperationException(reason);}
    Type Stock(string name)=>core.GetType("NOInfantry.Squads."+name,true);
    static T Field<T>(object source,string key)=>(T)source.GetType().GetField(key,Flags).GetValue(source);
    static T Prop<T>(object source,string key)=>(T)source.GetType().GetProperty(key,Flags).GetValue(source,null);
    sealed class Rack
    {
        public readonly string Name,AircraftKey,TeamKey;
        public readonly int Size;
        public Component Team;
        public GroundVehicle Unit;
        public object State;
        public Weapon Stock;
        public uint Id;
        public bool Travelled,Retired,Released;
        GlobalPosition origin;
        public Rack(string name,int size)
        {
            Name=name=="LANCET"?"Kestrel":name;Size=size;
            TeamKey="LEO_INF_"+name+"_TEAM";AircraftKey="LEO_"+name+"_AIRFRAME";
        }
        public bool Hold=>Team&&Field<bool>(Team,"HoldFire");
        public bool Flight=>State!=null&&Prop<bool>(State,"InFlight");
        public int Count=>State==null?-1:Field<int>(State,"Left");
        public float Next=>Field<float>(State,"retry");
        public bool Inventory=>Stock&&Stock.GetFullAmmo()==Size&&Stock.GetAmmoTotal()==Count&&Stock.ammo==Count;
        public bool Clean=>Retired&&!Flight&&Hold&&Inventory&&Count==Size-1;
        public bool Flying=>Travelled&&Flight&&!Hold&&Inventory&&Count==Size-1;
        public bool Grounded=>Hold&&Inventory&&!Flight&&Id==0&&Count==Size;
        public bool Locate(GroundVehicle[] all,Type squad,Player p)
        {
            Unit=all.SingleOrDefault(g=>g&&g.NetworkHQ==p.HQ&&g.definition&&g.definition.jsonKey==TeamKey);
            if(!Unit)return false;
            Team=Unit.GetComponent(squad);
            if(!Team||!Field<bool>(Team,"Initialized")||!Unit.persistentID.IsValid)return false;
            State=Field<object>(Team,"Fpv");
            if(State==null)return false;
            Stock=Field<Weapon>(State,"Stock");
            if(!Stock||Prop<int>(Team,"AliveCount")<3)return false;
            Check(Prop<int>(State,"Maximum")==Size&&Prop<bool>(State,"Wing")==(Size==2)&&
                  Field<Array>(Team,"Members").Length==3&&Prop<int>(Team,"AliveCount")==3,
                Name+" team configuration");
            Check(Count==Size&&Inventory,"Wrong initial reserve on "+Name);
            return true;
        }

        public void Observe(StockDronesCheck test)
        {
            Check(Unit&&!Unit.disabled&&Team&&Stock,Name+" team disappeared");
            Check(Count>=Size-1&&Count<=Size,Name+" fired twice");
            if(test.host&&!Released)Check(Grounded,Name+" launched or lost inventory on Hold Fire");
            Aircraft found=null;
            foreach(var a in UnitRegistry.allAircraft)
            {
                if(!a||a.disabled||a.NetworkHQ!=Unit.NetworkHQ||!a.definition||a.definition.jsonKey!=AircraftKey)continue;
                Check(!found||found==a,Name+" duplicated in aircraft registry");
                found=a;
            }
            if(found)
            {
                if(test.host)Check(Released&&!Retired,Name+" unauthorized new aircraft");
                if(!found.persistentID.IsValid)return;
                uint current=found.persistentID.Id;
                if(Id!=0)Check(Id==current&&!Retired,Name+" duplicate launch "+current);
                if(!found.rb||!found.rb.isKinematic||!found.cockpit||found.Player||!Flight)return;
                var body=found.GetComponent(test.frame);
                if(!body||!Prop<bool>(body,"FpvOperational"))return;
                if(!found.persistentID.TryGetUnit(out var resolved)||resolved!=found)return;
                if(Id==0)
                {
                    if(test.host)
                    {
                        Check(Field<Component>(State,"airframe")==body,Name+" wrong squad owning aircraft");
                        Check(Field<Unit>(State,"target")==test.objective,Name+" dispatched to another report");
                    }
                    Id=current;origin=found.GlobalPosition();
                    test.Logger.LogInfo(Name+" live native aircraft #"+Id+" host="+test.host+" stock="+Count);
                }
                if((found.GlobalPosition()-origin).sqrMagnitude>100f)Travelled=true;
            }
            else if(Travelled&&!Flight&&!Retired&&(!new PersistentID{Id=this.Id}.TryGetUnit(out var previous)||!previous))
            {
                Retired=true;
                test.Logger.LogInfo(Name+" retired #"+Id+" host="+test.host+" stock="+Count);
            }
            if(Retired)Check(!Flight&&Count==Size-1&&Inventory,Name+" reserve or flight changed after retirement");
        }
    }

    void Command(Rack rack,byte action)
    {
        Check(host,"A client tried to issue a host test order");
        string result=(string)order.Invoke(null,new object[]{me,rack.Unit.persistentID.Id,action,0u});
        Check(action==0||rack.Hold==(action==15),"Order failed: "+result);
        Logger.LogInfo("Host command "+result);
        if(action==16)rack.Released=true;
    }
    void Find()
    {
        if(Time.unscaledTime<retry)return;
        retry=Time.unscaledTime+.25f;
        if(!GameManager.GetLocalPlayer<Player>(out me)||!me||!me.HQ)return;
        Check(!Chainloader.PluginInfos.ContainsKey("leo.vcs.infantry"),"Requires stock NOInfantry on both peers");
        core=Chainloader.PluginInfos["leo.no.infantry"].Instance.GetType().Assembly;
        var all=FindObjectsByType<GroundVehicle>(FindObjectsSortMode.None);
        Type squad=Stock("Squad");
        if(!fpv.Locate(all,squad,me)||!wing.Locate(all,squad,me))return;
        host=fpv.Unit.IsServer;
        Check(wing.Unit.IsServer==host,"Inconsistent authority");
        frame=Stock("ReconDroneAirframe");
        if(host)
        {
            order=Stock("SquadCommands").GetMethod("Execute",Flags);
            mapGround=Stock("SquadCommandUI").GetMethod("TryMapGround",Flags);
            Command(fpv,0);Command(wing,0);Command(fpv,15);Command(wing,15);
        }
        ready=true;
        Logger.LogInfo("Stock drone teams ready host="+host);
    }
    void AddObjective()
    {
        var faction=fpv.Unit.NetworkHQ;
        var enemy=MissionManager.CurrentMission.airbases.Where(b=>b!=null&&b.Airbase)
            .Select(b=>b.Airbase.CurrentHQ).First(h=>h&&h!=faction);
        var truck=Encyclopedia.i.vehicles.First(x=>x.jsonKey=="Truck2-M");
        // Native Sandrift vehicle positions from the passing FpvAiPeers and
        // WingAiPeers host traces. Prefer the farther site beyond the guards.
        // Re-sample the live terrain before spawning. A direct rifle line
        // from both teams is not needed to act on a shared tracking report.
        foreach(var point in new[]{new GlobalPosition(29113f,120.3f,-19940.4f),
                                   new GlobalPosition(28513.9f,132.5f,-19518.8f)})
        {
            var args=new object[]{point,null};
            if(!(bool)mapGround.Invoke(null,args))
            {
                Logger.LogWarning("No terrain at known Sandrift site "+point.x+", "+point.z);
                continue;
            }
            var ground=(GlobalPosition)args[1];ground.y+=.16f;
            float distanceFpv=Vector3.Distance(fpv.Unit.transform.position,ground.ToLocalPosition());
            float distanceWing=Vector3.Distance(wing.Unit.transform.position,ground.ToLocalPosition());
            if(Mathf.Abs(ground.y-point.y)>4f||Mathf.Min(distanceFpv,distanceWing)<500||
                Mathf.Max(distanceFpv,distanceWing)>7000)continue;
            var facing=Quaternion.LookRotation(Vector3.ProjectOnPlane(
                wing.Unit.transform.position-ground.ToLocalPosition(),Vector3.up));
            objective=Spawner.i.SpawnVehicle(truck.unitPrefab,ground,facing,Vector3.zero,enemy,
                "Stock drone fixture",1,true,null);
            Check(objective&&objective.rb,"Stationary objective missing");
            objective.rb.constraints=RigidbodyConstraints.FreezeAll;
            report=new TrackingInfo(objective);
            Logger.LogInfo($"Shared vehicle #{objective.persistentID.Id} at {ground.x:F1}, {ground.y:F1}, {ground.z:F1} FPV {distanceFpv:F0} m Kestrel {distanceWing:F0} m");
            return;
        }
        throw new InvalidOperationException("Could not project either recorded Sandrift vehicle site onto the live terrain");
    }

    void Orders()
    {
        int n=step.Value;
        if(n!=seen)
        {
            Check(n==seen+1,"Unexpected command step "+n);
            seen=n;
            switch(n)
            {
                case 1:
                    Check(fpv.Grounded&&wing.Grounded,"Launch before report");
                    AddObjective();
                    holdUntil=Mathf.Max(Time.time+4,Mathf.Max(fpv.Next,wing.Next)+3f);
                    break;
                case 2:Check(heldBefore,"Missing initial Hold Fire interval");Command(fpv,16);break;
                case 3:Check(fpv.Flying,"No autonomous FPV movement");Command(fpv,15);break;
                case 4:Check(fpv.Clean&&wing.Grounded,"Stale FPV or early Kestrel dispatch");Command(wing,16);break;
                case 5:Check(wing.Flying,"No autonomous Kestrel movement");Command(wing,15);break;
            }
        }
        if(seen<1)return;
        Check(objective&&!objective.disabled,"Lost the shared objective");
        if(Time.time>=reportAt)
        {
            report.UpdateInfo(objective.GlobalPosition());
            report.lastSpottedTime=Time.timeSinceLevelLoad;
            fpv.Unit.NetworkHQ.trackingDatabase[objective.persistentID]=report;
            reportAt=Time.time+.2f;
        }
        if(seen==1&&Time.time>=holdUntil)
            heldBefore=fpv.Grounded&&wing.Grounded;
        if(seen==5&&fpv.Clean&&wing.Clean&&Time.time>Mathf.Max(fpv.Next,wing.Next)+3f)
            heldAfter=true;
    }

    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"ready",ready},{"host",host},{"error",error},{"held",fpv.Grounded&&wing.Grounded},
        {"heldBefore",heldBefore},{"heldAfter",heldAfter},{"step",seen},
        {"fpvFlight",fpv.Flying},{"wingFlight",wing.Flying},{"fpvId",(int)fpv.Id},{"wingId",(int)wing.Id},
        {"fpvClean",fpv.Clean},{"wingClean",wing.Clean},{"fpv",fpv.Count},{"wing",wing.Count},
        {"clean",fpv.Clean&&wing.Clean&&fpv.Id!=wing.Id}};
    void LateUpdate()
    {
        if(step==null||error.Length!=0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded||
            MissionManager.CurrentMission?.missionSettings.description!=Mission)return;
        try
        {
            if(!ready){Find();return;}
            if(host)Orders();
            fpv.Observe(this);wing.Observe(this);
            if(Time.unscaledTime>=sampleAt)
            {
                sampleAt=Time.unscaledTime+2;
                Logger.LogInfo($"Host={host} step={seen} FPV #{fpv.Id} hold={fpv.Hold} active={fpv.Flight} left={fpv.Count} " +
                    $"Kestrel #{wing.Id} hold={wing.Hold} active={wing.Flight} left={wing.Count}");
            }
        }
        catch(Exception ex){error=ex.GetBaseException().Message;Logger.LogError(ex);}
    }
}
