using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;

// Two actual NO Agentic peers. As in the Crew probe, supply headless client
// intent at ReadControls. The real host grant, packets, gunner authority,
// native fire mask and remote beam replay are never synthesized here.
[BepInPlugin("leo.vcs.beamnet","Private MSV peer probe","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    static readonly Type V=typeof(VcsVehicle);
    static T Field<T>(string name)=>(T)AccessTools.Field(V,name).GetValue(null);
    static object Get(object o,string name)=>o==null?null:AccessTools.Field(o.GetType(),name).GetValue(o);
    static VcsPeerTest self;
    static FieldInfo sample;
    Harmony probes;
    ConfigEntry<int> step;
    GroundVehicle bus;
    Player original;
    Aircraft plane;
    Laser emitter;
    Renderer beam;
    WeaponStation station;

    bool ready,host,parked,unchanged=true,claimed,grace,expired,reclaimed,finished,automatic;
    int prev,errors,faults,calls,frames,burst,consecutive,logged;
    float began,settled,stoppedAt;
    string reason="";
    bool Own=>bus&&VcsVehicle.Active&&VcsVehicle.Local==bus;
    bool Mask=>bus&&station!=null&&bus.NetworkremoteWeaponStates.Get(station.Number);
    bool Command=>emitter&&(bool)Get(emitter,"fireCommanded");
    bool Visible=>beam&&beam.enabled&&beam.gameObject.activeInHierarchy;
    bool Clear=>Field<IDictionary>("armed").Count==0&&Field<IDictionary>("reserved").Count==0;
    bool Dark=>ready&&!Mask&&!Command&&!Visible&&Time.unscaledTime-stoppedAt>.28f;
    object Remote=>host&&bus?Field<IList>("active").Cast<object>().FirstOrDefault(o=>
        Get(o,"Peer")!=null&&(Unit)Get(o,"Unit")==bus):null;
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"ready",ready},{"step",prev},{"parked",parked},{"seat",VcsVehicle.Seat.ToString()},
        {"status",VcsVehicle.ReticleState.ToString()},{"auto",automatic},{"claimed",claimed},{"mask",Mask},
        {"command",Command},{"beam",Visible},{"burst",burst},{"dark",Dark},{"frames",frames},{"calls",calls},
        {"grace",grace},{"expired",expired},{"reclaimed",reclaimed},{"finished",finished},
        {"unchanged",unchanged},{"errors",errors},{"faults",faults},{"reason",reason}
    };
    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        self=this;
        step=Config.Bind("Probe","Step",0,"Private peer sequence");
        probes=new Harmony("leo.vcs.beamnet");
        var read=AccessTools.Method(V,"ReadControls");
        sample=AccessTools.Field(read.GetParameters()[0].ParameterType,"Input");
        probes.Patch(read,postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Sample)));
        probes.Patch(AccessTools.Method(V,"Transmit"),prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Allow)));
        probes.Patch(AccessTools.Method(typeof(Laser),"Fire"),postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Fired)));
        probes.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
        Application.logMessageReceived+=WatchLogs;
    }
    void OnDestroy()
    {
        Application.logMessageReceived-=WatchLogs;
        self=null;probes?.UnpatchSelf();
    }
    void WatchLogs(string text,string stack,LogType kind)
    {
        if(ready&&(kind==LogType.Exception||kind==LogType.Error||kind==LogType.Assert))faults++;
    }
    static void Sample(object __0)
    {
        var q=self;
        if(!q||!q.ready||q.host||!q.Own||q.errors!=0)return;
        var intent=(VehicleIntent)sample.GetValue(__0);
        intent.Azimuth=0;intent.Pitch=-14;
        intent.Fire=(q.prev==3||q.prev==7||q.prev==8)&&Time.unscaledTime-q.began<15;
        sample.SetValue(__0,intent);
    }
    // Withhold only this client's control samples. The native connection,
    // station mask, reliable revocation and all other packets remain live.
    static bool Allow()=>!self||!self.ready||self.host||self.prev!=8;
    static void Fired(Laser __instance)
    {
        if(self&&self.ready&&self.emitter==__instance)self.calls++;
    }
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        if(type=="UtilityHelo1"&&__result.TryGetValue("sets",out var value)&&value is List<Dictionary<string,object>> rows)
            foreach(var row in rows)row.Remove("mounts");
    }
    static void Require(bool good,string message){if(!good)throw new InvalidOperationException(message);}
    void Begin(int n)
    {
        prev=n;began=Time.unscaledTime;
        if(host)
        {
            if(n==9){Require(expired&&Dark,"Operator not cleared");VcsVehicle.Take(bus,VehicleSeat.Gunner);}
            if(n==10){Require(reclaimed,"Replacement missing");VcsVehicle.Release();}
        }
        else
        {
            if(n==1)VcsVehicle.Take(bus,VehicleSeat.Commander);
            if(n==2||n==5)
            {
                Require(Own&&VcsVehicle.Seat==VehicleSeat.Commander,"Missing remote commander");
                AccessTools.Method(V,"ToggleWeapons").Invoke(null,null);
            }
            if(n==6)VcsVehicle.Take(bus,VehicleSeat.Gunner);
            if(n==3||n==7)Require(Own&&VcsVehicle.ReticleState==VehicleSignal.Ready,"No beam solution");
            if(n==8)Require(Own&&burst>=2&&Mask&&Command,"Stream interrupted too early");
        }
        Log("begin");
    }
    void Log(string tag)
    {
        Logger.LogInfo($"BEAMNET {tag} server={host} step={prev} role={VcsVehicle.Seat} state={VcsVehicle.ReticleState} "+
            $"mask={Mask} command={Command} visible={Visible} calls={calls} frames={frames} burst={burst} "+
            $"held={claimed} auto={automatic} grace={grace} expired={expired} owner={unchanged}");
    }
    void LateUpdate()
    {
        if(!self||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded||errors!=0)return;
        try{Observe();}
        catch(Exception e)
        {
            errors++;reason=e.GetBaseException().Message;
            Logger.LogError($"BEAMNET step={prev} {e}");
            if(Own)VcsVehicle.Release();
        }
    }
    void Observe()
    {
        parked=GameManager.GetLocalPlayer<Player>(out var player)&&player?.HQ!=null&&
            player.Aircraft&&!player.Aircraft.disabled&&!player.Aircraft.HasEjected()&&
            player.Aircraft.IsLanded()&&player.Aircraft.rb&&player.Aircraft.rb.linearVelocity.sqrMagnitude<=4;
        if(!ready)
        {
            if(!parked)return;
            if(!bus)bus=FindObjectsOfType<GroundVehicle>().FirstOrDefault(v=>
                v&&v.definition&&v.definition.jsonKey=="Truck2-LADS"&&v.HQ.Value==player.HQ);
            if(!bus||bus.NetId==0||!VcsVehicle.Eligible(bus))return;
            if(settled==0)settled=Time.unscaledTime;
            if(Time.unscaledTime-settled<2)return;
            emitter=bus.GetComponentInChildren<Laser>(true);
            Require(emitter,"No native body laser");
            beam=(Renderer)Get(emitter,"beamRenderer");
            station=bus.weaponStations.Single(s=>s.Weapons.Contains(emitter));
            Require(beam&&station!=null&&station.OwnerUnit==bus&&station.Weapons.Count==1,"Missing station");
            plane=player.Aircraft;original=bus.Networkowner;host=bus.IsServer;ready=true;
            Log("ready");
        }
        if(prev!=step.Value)Begin(step.Value);
        unchanged&=bus&&bus.Networkowner==original&&parked&&player.Aircraft==plane;
        Require(unchanged,"Pilot or native owner changed");
        var now=Time.unscaledTime;
        if(Mask||Command||Visible)stoppedAt=now;
        if(Mask&&Command&&Visible&&calls!=0&&emitter.GetTarget()==null)
        {
            frames++;
            if(++consecutive==4){burst++;Log("sustained");}
        }
        else if(now-stoppedAt>.18f)consecutive=0;
        var l=host?Remote:Field<object>("mine");
        if(l!=null)
        {
            var input=(VehicleIntent)sample.GetValue(l);
            var heldStation=Get(l,"Operated");
            automatic=(VehicleSeat)Get(l,"Role")==VehicleSeat.Commander&&input.AutoGun&&heldStation==null&&Clear&&Dark;
            claimed=heldStation!=null&&(Weapon)Get(heldStation,"Weapon")==emitter&&
                Field<IDictionary>("armed")[emitter]==l&&
                (VehicleSignal)Get(l,"Signal")==VehicleSignal.Ready;
            if(host&&burst>=2&&now-(float)Get(l,"Last")>VehicleRules.Grace&&
                !input.Fire&&!(bool)Get(l,"Pulling")&&!Command&&!Mask&&heldStation!=null)
            {
                if(!grace)Log("host cut stale input");
                grace=true;
            }
        }
        else
        {
            automatic=claimed=false;
            if(burst>=2&&Dark&&Clear&&!VcsVehicle.Pending&&!Own&&(!host||grace)&&!expired)
            {expired=true;Log("expired");}
        }
        if(host&&prev==9&&Own&&VcsVehicle.Seat==VehicleSeat.Gunner&&
            Field<IDictionary>("armed").Contains(emitter)&&Dark)reclaimed=true;
        if(host&&prev==10&&reclaimed&&!Own&&Clear&&Dark&&!finished){finished=true;Log("released");}
        if(prev!=0&&now-began>6&&logged!=prev){logged=prev;Log("waiting");}
    }
}
