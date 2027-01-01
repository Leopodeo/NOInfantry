using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;

// Local agentic probe. Only the initial deficits are scripted. No fixture
// calls RequestRearm, modifies the rearmer, or restores any ammunition.
[BepInPlugin("leo.vcs.resupply","BattleSpace private resupply probe","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    Harmony hooks;
    ConfigEntry<int> mode;
    ConfigEntry<bool> supply;
    readonly Stack<IEnumerator> tasks=new Stack<IEnumerator>();
    readonly GlobalPosition start=new GlobalPosition(27914,139,-19320);
    GroundVehicle truck,mlrs;
    Squad fpv,wing,scout;
    Player pilot,owner;
    Aircraft plane;
    Rearmer rig;
    WeaponStation rockets;
    bool ready,running,done,server,depleted,queued,rearmed,paid,returned;
    bool quadServiced,wingServiced,railServiced;
    int errors,faults,full,events;
    string stage="Parking",error="";
    float settled,stock;
    bool Operator=>mode.Value!=2;
    bool AllServiced=>events>0&&quadServiced&&wingServiced&&railServiced;
    bool Complete=>done&&errors==0&&faults==0&&depleted&&rearmed&&returned&&(!server||queued&&paid&&AllServiced);

    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"ready",ready},{"stage",stage},{"done",done},{"complete",Complete},{"errors",errors},{"faults",faults},
        {"error",error},{"queued",queued},{"events",events},{"depleted",depleted},{"stock",stock},
        {"remaining",rig?rig.Capacity:0},{"full",full},{"rockets",rockets?.GetAmmoTotal()??-1},
        {"fpv",fpv?fpv.Fpv?.Left??-1:-1},{"wing",wing?wing.Fpv?.Left??-1:-1},
        {"quadServiced",quadServiced},{"wingServiced",wingServiced},{"railServiced",railServiced},
        {"scout",scout&&scout.DroneTeam?(scout.DroneTeam.Gone(0)?0:1):-1}
    };
    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        mode=Config.Bind("Probe","Mode",0,"1 single player, 2 paired host, 3 paired remote commander.");
        supply=Config.Bind("Probe","Supply",false,"Spawn the supply truck only after both peers observed the deficits.");
        // Match the existing private service fixture's compact mission report.
        hooks=new Harmony("leo.vcs.resupply");
        var report=AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints");
        if(report!=null)hooks.Patch(report,postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
        Application.logMessageReceived+=Log;
    }
    void OnDestroy()
    {
        Application.logMessageReceived-=Log;
        hooks?.UnpatchSelf();
        if(rig&&server)rig.OnRearmProcessed-=Processed;
    }
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        if(type=="UtilityHelo1"&&__result.TryGetValue("sets",out var value)&&value is List<Dictionary<string,object>> rows)
            foreach(var row in rows)row.Remove("mounts");
    }
    void Log(string text,string trace,LogType kind)
    {
        if(!running||kind==LogType.Warning||kind==LogType.Log)return;
        if(faults++==0&&error.Length==0)error=stage+" "+text.Substring(0,Math.Min(120,text.Length));
    }
    void Processed(RearmerEventArgs result)
    {
        if(result.RearmedUnit==mlrs)events++;
        if(fpv&&result.RearmedUnit==fpv.Vehicle)quadServiced=true;
        if(wing&&result.RearmedUnit==wing.Vehicle)wingServiced=true;
        if(scout&&result.RearmedUnit==scout.Vehicle)railServiced=true;
    }
    static void Check(bool good,string message){if(!good)throw new InvalidOperationException(message);}
    IEnumerator Until(Func<bool> condition,string note,float limit=25)
    {
        float end=Time.unscaledTime+limit;
        while(!condition())
        {
            Check(Time.unscaledTime<end,"Timeout "+note+" notice="+Vcs.Notice);
            yield return null;
        }
    }
    GroundVehicle Spawn(string key,Vector3 offset)
    {
        int i=Array.FindIndex(Catalog.Specs,s=>s.Key==key);
        var d=i>=0?Catalog.Definitions[i]:Encyclopedia.i.vehicles.Single(x=>x&&x.jsonKey==key);
        Check(SquadCommandUI.TryMapGround(start+offset,out var pt),"No ground for "+key);
        var vehicle=Spawner.i.SpawnVehicle(d.unitPrefab,pt,Quaternion.Euler(0,90,0),Vector3.zero,pilot.HQ,"Probe_"+key,1f,true,null);
        Check(vehicle&&vehicle.IsServer,key+" spawn");
        if(vehicle.TryGetComponent<Squad>(out var s)){s.Initialize();s.HoldFire=true;}
        return vehicle;
    }
    bool FindFleet()
    {
        if(!server)
        {
            if(!mlrs)mlrs=UnityEngine.Object.FindObjectsOfType<GroundVehicle>().FirstOrDefault(v=>
                v&&v.NetworkHQ==pilot.HQ&&v.definition&&v.definition.jsonKey=="Truck2-MLRS"&&(v.GlobalPosition()-start).sqrMagnitude<900);
            foreach(var s in Squad.Live)
            {
                if(!s||!s.Initialized||s.Vehicle.NetworkHQ!=pilot.HQ||(s.Vehicle.GlobalPosition()-start).sqrMagnitude>900)continue;
                if(s.Spec.Key==FpvSquad.Key)fpv=s;
                if(s.Spec.Key==FpvSquad.WingKey)wing=s;
                if(s.DroneTeam)scout=s;
            }
        }
        return mlrs&&fpv&&wing&&scout&&mlrs.NetId!=0&&mlrs.weaponStations!=null&&mlrs.weaponStations.Count>0&&
            VcsVehicle.Eligible(mlrs)&&mlrs.speed<=1&&mlrs.radarAlt<=1&&fpv.Initialized&&scout.Initialized&&
            wing.Initialized&&wing.Vehicle.NetId!=0&&fpv.Vehicle.NetId!=0&&wing.Vehicle.NetId!=fpv.Vehicle.NetId&&
            fpv.Fpv!=null&&wing.Fpv!=null&&fpv.Fpv.Stock&&wing.Fpv.Stock&&scout.DroneTeam&&
            fpv.Mode==SquadMode.Ground&&wing.Mode==SquadMode.Ground&&scout.Mode==SquadMode.Ground;
    }
    // Both the squad's synchronized stock and the native inventory must agree.
    // An inactive/embarked unit reports a full rack to the native service code.
    static bool Rack(Squad s,int count)=>s&&s.Mode==SquadMode.Ground&&s.AliveCount>0&&
        s.Fpv.Left==count&&s.Fpv.Stock.GetAmmoTotal()==count;
    IEnumerator Run()
    {
        stage="Spawn";
        if(server)
        {
            mlrs=Spawn("Truck2-MLRS",Vector3.zero);
            // The drone teams sit around three sides of the truck, each 12 m
            // from service and at least 17 m from either other drone team.
            fpv=Spawn(FpvSquad.Key,new Vector3(12,0,9)).GetComponent<Squad>();
            wing=Spawn(FpvSquad.WingKey,new Vector3(0,0,22)).GetComponent<Squad>();
            scout=Spawn("DRONE_TEAM",new Vector3(-12,0,9)).GetComponent<Squad>();
        }
        yield return Until(FindFleet,"MLRS / FPV / Lancet / recon setup");
        Check(!fpv.Fpv.Wing&&fpv.Fpv.Maximum==4&&fpv.Fpv.Stock.GetFullAmmo()==4,"Invalid quad rack");
        Check(wing.Fpv.Wing&&wing.Fpv.Maximum==2&&wing.Fpv.Stock.GetFullAmmo()==2,"Invalid Lancet rack");
        rockets=mlrs.weaponStations.FirstOrDefault(x=>x!=null&&!x.Cargo&&x.WeaponInfo&&!x.WeaponInfo.nuclear&&
            x.FullAmmo>0&&x.Weapons.Any(w=>w is MissileLauncher));
        Check(rockets!=null,"Missing MLRS weapon station");
        owner=mlrs.Networkowner;
        full=rockets.FullAmmo;
        stage="Player control";
        if(Operator)VcsVehicle.Take(mlrs,VehicleSeat.Commander);
        yield return Until(()=>Operator?VcsVehicle.Local==mlrs&&VcsVehicle.Seat==VehicleSeat.Commander:VcsVehicle.HasCrew(mlrs),"commander lease");
        stage="Expenditure";
        if(server)
        {
            Check(!pilot.HQ.RearmMissionController.TryGetRearmer(mlrs,out _),"Fixture inside another service radius");
            Check(rockets.GetAmmoTotal()==full&&Rack(fpv,4)&&Rack(wing,2)&&!scout.DroneTeam.Gone(0),"Unexpected initial inventory");
            // Mirror the game's mission outcome mechanism to simulate an empty rack.
            rockets.SetAmmoLevel(0f);
            mlrs.RpcSetStationAmmoLevel(checked((byte)mlrs.weaponStations.IndexOf(rockets)),0f);
            AccessTools.Method(typeof(FpvSquad),"SetReserve").Invoke(fpv.Fpv,new object[]{2});
            AccessTools.Method(typeof(FpvSquad),"SetReserve").Invoke(wing.Fpv,new object[]{0});
            F.Set(scout.DroneTeam,"fired",(byte)1);
            AccessTools.Method(typeof(GroundDroneLauncher),"Sync").Invoke(scout.DroneTeam,null);
        }
        yield return Until(()=>rockets.GetAmmoTotal()==0&&Rack(fpv,2)&&Rack(wing,0)&&scout.DroneTeam.Gone(0),"rocket and drone deficits");
        if(server)
        {
            yield return Until(()=>mlrs.HasRequestedRearm&&pilot.HQ.RearmMissionController.UnitsNeedingRearm.Contains(mlrs),"automatic MLRS request");
            queued=true;
        }
        depleted=true;
        stage="Await supply";
        if(server)
        {
            yield return Until(()=>supply.Value,"peer acknowledgement",75);
            truck=Spawn("Truck2-M",new Vector3(0,0,10));
            rig=truck.GetComponentInChildren<Rearmer>(true);
            Check(rig&&rig.Range>14,"Stock rearmer missing");
            rig.OnRearmProcessed+=Processed;
            stock=rig.Capacity;
        }
        stage="Native refill";
        yield return Until(()=>rockets.GetAmmoTotal()==full&&Rack(fpv,4)&&Rack(wing,2)&&!scout.DroneTeam.Gone(0),"restored rockets, FPV, Lancet and rail inventories",100);
        rearmed=true;
        if(server)
        {
            yield return Until(()=>AllServiced&&stock>rig.Capacity,"truck transactions for all four units");
            paid=true;
        }
        Check(mlrs&&owner==mlrs.Networkowner,"MLRS ownership changed");
        stage="Return";
        if(Operator)VcsVehicle.Release();
        yield return Until(()=>!VcsVehicle.Active&&!VcsVehicle.Pending&&(!server||!VcsVehicle.HasCrew(mlrs))&&pilot.Aircraft==plane,"crew handback");
        returned=true;
    }
    void Finish()
    {
        running=false;done=true;
        Logger.LogInfo($"RESUPPLY complete={Complete} mode={mode.Value} stage={stage} queued={queued} ammo={rockets?.GetAmmoTotal()}/{full} "+
            $"FPV={fpv?.Fpv?.Left} Lancet={wing?.Fpv?.Left} scoutGone={scout?.DroneTeam?.Gone(0)} stock={stock}->{(rig?rig.Capacity:0)} "+
            $"MLRS events={events} served quad={quadServiced} wing={wingServiced} rail={railServiced} errors={errors} faults={faults} {error}");
    }
    void LateUpdate()
    {
        if(mode==null||done||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try
        {
            if(!ready)
            {
                if(!GameManager.GetLocalPlayer<Player>(out var player)||player?.HQ==null||!player.Aircraft||
                   !player.Aircraft.IsLanded()||!player.Aircraft.rb||player.Aircraft.rb.linearVelocity.sqrMagnitude>4||
                   !Encyclopedia.i||!Spawner.i||!player.HQ.RearmMissionController){settled=0;return;}
                if(settled==0)settled=Time.unscaledTime;
                if(Time.unscaledTime-settled<2)return;
                pilot=player;plane=player.Aircraft;server=NetworkManagerNuclearOption.i.Server.Active;ready=true;
            }
            if(!running)
            {
                if(mode.Value==0)return;
                Check(mode.Value>=1&&mode.Value<=3&&server==(mode.Value!=3),"Wrong fixture role");
                running=true;tasks.Push(Run());
            }
            while(tasks.Count!=0)
            {
                var step=tasks.Peek();
                if(!step.MoveNext()){tasks.Pop();continue;}
                if(step.Current is IEnumerator inner){tasks.Push(inner);continue;}
                return;
            }
            Finish();
        }
        catch(Exception ex)
        {
            errors++;
            error=stage+" "+ex.GetBaseException().Message;
            Logger.LogError(error+"\n"+ex);
            if(mlrs&&VcsVehicle.Local==mlrs)VcsVehicle.Release();
            Finish();
        }
    }
}
