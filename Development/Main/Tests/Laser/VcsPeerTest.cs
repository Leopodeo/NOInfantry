using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;

// Local -agentic scenario. Existing weapon stations, emitter, turret, AI,
// physics and the native automatic-fire replication mask all remain intact.
[BepInPlugin("leo.vcs.laser","Private MSV beam probe","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    static readonly Type V=typeof(VcsVehicle);
    static T Field<T>(string name)=>(T)AccessTools.Field(V,name).GetValue(null);
    static object Get(object o,string name)=>o==null?null:AccessTools.Field(o.GetType(),name).GetValue(o);
    static object Lease=>Field<object>("mine");
    static VehicleIntent Intent=>(VehicleIntent)Get(Lease,"Input");
    static object Selected=>Get(Lease,"Selected");
    static object Operated=>Get(Lease,"Operated");
    static bool Interior=>Field<bool>("inside");
    static bool Empty=>Field<IDictionary>("reserved").Count==0&&Field<IDictionary>("armed").Count==0;
    static VcsPeerTest self;
    static bool held;
    static KeyCode pressed;
    static bool Button(int button)=>button==0&&held;
    static bool Key(KeyCode key)=>key==pressed;
    static float Axis(string axis)
    {
        if(!self||!self.ready||!VcsVehicle.Active||Interior)return 0;
        // A clear patch of sky well above the parked tank and airfield.
        if(axis=="Mouse X")return -Intent.Azimuth/Vcs.LookScale;
        if(axis=="Mouse Y")return (-14f-Intent.Pitch)/Vcs.LookScale*(Vcs.LookInverted?1f:-1f);
        return 0;
    }
    static void Tap(KeyCode key)
    {
        pressed=key;
        try{Require(VcsVehicle.Commands(false),"Command denied "+key);}
        finally{pressed=KeyCode.None;}
    }
    Harmony probes;
    ConfigEntry<int> step;
    GroundVehicle bus,tank;
    Player original;
    Aircraft plane;
    Laser emitter,defence;
    Renderer beam;
    Turret turret;
    WeaponStation station;
    bool beforeEnabled,beforeSafety;
    bool ready,parked,unchanged=true,auto,manual,lit,stopped,resumed,gunner,emergency,excluded,released;
    int prev,calls,frames,first,errors,faults,started;
    float began,settled;
    string reason="";
    bool Own=>bus&&VcsVehicle.Active&&VcsVehicle.Local==bus;
    bool Mask=>bus&&station!=null&&bus.NetworkremoteWeaponStates.Get(station.Number);
    bool Command=>emitter&&(bool)Get(emitter,"fireCommanded");
    bool Visible=>beam&&beam.enabled&&beam.gameObject.activeInHierarchy;
    bool Silent=>!held&&!Mask&&!Command&&!Visible;
    bool Protected=>defence&&!Field<IDictionary>("armed").Contains(defence);
    bool Reserved=>Own&&Operated!=null&&Get(Operated,"Weapon")==emitter&&
        Field<IDictionary>("armed")[emitter]==Lease&&Field<IDictionary>("reserved")[turret]==Lease;
    string Display=>Own&&Selected!=null?(string)AccessTools.Method(V,"LaserState").Invoke(null,new[]{Lease}):"";
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"ready",ready},{"step",prev},{"parked",parked},{"seat",VcsVehicle.Seat.ToString()},
        {"status",VcsVehicle.ReticleState.ToString()},{"auto",auto},{"manual",manual},{"lit",lit},{"stopped",stopped},
        {"resumed",resumed},{"gunner",gunner},{"emergency",emergency},{"excluded",excluded},{"released",released},
        {"unchanged",unchanged},{"calls",calls},{"frames",frames},{"mask",Mask},{"emitting",Visible},
        {"errors",errors},{"faults",faults},{"reason",reason}
    };
    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        self=this;
        step=Config.Bind("Probe","Step",0,"Local MSV beam sequence");
        probes=new Harmony("leo.vcs.laser");
        foreach(var method in new[]{"Commands","ReadControls","PerspectiveInput"})
            probes.Patch(AccessTools.Method(V,method),transpiler:new HarmonyMethod(typeof(VcsPeerTest),nameof(IsolatedInput)));
        probes.Patch(AccessTools.Method(typeof(Laser),"Fire"),postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountFire)));
        probes.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
        Application.logMessageReceived+=WatchLogs;
    }
    void OnDestroy()
    {
        Application.logMessageReceived-=WatchLogs;
        held=false;self=null;
        if(profiler)profiler.SetActive(true);
        probes?.UnpatchSelf();
    }
    void WatchLogs(string text,string stack,LogType kind)
    {
        if(ready&&prev!=0&&(kind==LogType.Exception||kind==LogType.Error||kind==LogType.Assert))faults++;
    }
    static void CountFire(Laser __instance)
    {
        if(self&&self.emitter==__instance&&self.Own)self.calls++;
    }
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        if(type=="UtilityHelo1"&&__result.TryGetValue("sets",out var value)&&value is List<Dictionary<string,object>> rows)
            foreach(var row in rows)row.Remove("mounts");
    }
    GameObject profiler;
    void CleanCapture()
    {
        var ui=UnityEngine.Object.FindObjectOfType<DebugUI>();
        if(!ui)return;
        var graph=AccessTools.Field(typeof(DebugUI),"graphy")?.GetValue(ui) as GameObject;
        if(!graph||!graph.activeSelf)return;
        profiler=graph;profiler.SetActive(false);
    }
    static IEnumerable<CodeInstruction> IsolatedInput(IEnumerable<CodeInstruction> instructions)
    {
        var focus=AccessTools.PropertyGetter(typeof(Application),"isFocused");
        var button=AccessTools.Method(typeof(Input),"GetMouseButton");
        var axis=AccessTools.Method(typeof(Input),"GetAxisRaw");
        var key=AccessTools.Method(V,"Down");
        foreach(var op in instructions)
        {
            if(op.Calls(focus)){op.opcode=OpCodes.Ldc_I4_1;op.operand=null;}
            else if(op.Calls(button))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Button));
            else if(op.Calls(key))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Key));
            else if(op.Calls(axis))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Axis));
            yield return op;
        }
    }
    static void Require(bool good,string message){if(!good)throw new InvalidOperationException(message);}
    void Begin(int n)
    {
        began=Time.unscaledTime;prev=n;
        switch(n)
        {
            case 1:
                VcsVehicle.Take(bus,VehicleSeat.Commander);
                Require(Own&&Selected!=null,"Missing MSV commander "+Vcs.Notice);
                Require(Get(Selected,"Weapon")==emitter,"Expected MSV primary laser");
                turret=(Turret)Get(Selected,"Turret");station=(WeaponStation)Get(Selected,"Rack");
                Require(station.OwnerUnit==bus&&station.Weapons.Count==1,"Unexpected rack owner or stores");
                break;
            case 2:
                Require(auto,"AI was not in control on entry");
                beforeEnabled=turret.enabled;beforeSafety=emitter.Safety;
                Tap(KeyCode.G);Tap(KeyCode.V);VcsVehicle.ChooseView(1);break;
            case 3:case 7:
                Require(Reserved&&VcsVehicle.ReticleState==VehicleSignal.Ready&&!Interior&&
                    Vector3.Dot(emitter.transform.forward,Vector3.up)>.12f,"Not aligned with clear sky");
                first=calls;started=frames;lit=false;held=true;break;
            case 4:
                Require(lit,"No native beam before release");
                held=lit=false;break;
            case 5:
                Require(stopped,"Trigger was not reset");
                Tap(KeyCode.G);break;
            case 6:
                Require(resumed,"Missing AI handback");
                VcsVehicle.Take(bus,VehicleSeat.Gunner);
                Require(Own&&VcsVehicle.Seat==VehicleSeat.Gunner,"Gunner lease denied");
                Tap(KeyCode.V);VcsVehicle.ChooseView(1);break;
            case 8:
                Require(lit&&Mask&&Command&&held,"No live beam at seat exit");
                VcsVehicle.Release();held=false;
                Require(!Mask&&!Command,"Emitter latch or replicated mask survived release");
                break;
            case 9:
                Require(emergency,"No live handback");
                VcsVehicle.Take(tank,VehicleSeat.Driver);
                Require(VcsVehicle.Local==tank&&VcsVehicle.Seat==VehicleSeat.Driver,"Spearhead driver denied");
                break;
            case 10:
                Require(excluded,"Protected beam was listed as a player store");
                VcsVehicle.Release();break;
        }
        Log("begin");
    }
    void Log(string tag)
    {
        Logger.LogInfo($"LASER {tag} step={prev} role={VcsVehicle.Seat} state={VcsVehicle.ReticleState} mode={Display} "+
            $"held={held} command={Command} mask={Mask} beam={Visible} reserved={Reserved} calls={calls} frames={frames} "+
            $"auto={auto} resume={resumed} safe={Silent} protected={Protected} unchanged={unchanged}");
    }
    void LateUpdate()
    {
        if(!self||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded||errors!=0)return;
        try{Observe();}
        catch(Exception e)
        {
            held=false;errors++;reason=e.GetBaseException().Message;
            Logger.LogError($"LASER step={prev} {e}");
            if(Own||VcsVehicle.Local==tank&&tank)VcsVehicle.Release();
        }
    }
    int logged;
    void Observe()
    {
        parked=GameManager.GetLocalPlayer<Player>(out var player)&&player?.HQ!=null&&
            player.Aircraft&&!player.Aircraft.disabled&&!player.Aircraft.HasEjected()&&
            player.Aircraft.IsLanded()&&player.Aircraft.rb&&player.Aircraft.rb.linearVelocity.sqrMagnitude<=4;
        if(!ready)
        {
            if(!parked||!NetworkManagerNuclearOption.i.Server.Active)return;
            GroundVehicle Find(string key)=>FindObjectsOfType<GroundVehicle>().FirstOrDefault(v=>
                v&&v.definition&&v.definition.jsonKey==key&&v.HQ.Value==player.HQ);
            if(!bus)bus=Find("Truck2-LADS");
            if(!tank)tank=Find("MBT1");
            if(!bus||!tank||!VcsVehicle.Eligible(bus)||!VcsVehicle.Eligible(tank))return;
            if(settled==0)settled=Time.unscaledTime;
            if(Time.unscaledTime-settled<2)return;
            emitter=bus.GetComponentInChildren<Laser>(true);
            defence=tank.GetComponentInChildren<Laser>(true);
            Require(emitter&&defence&&defence!=emitter,"Missing independent native laser components");
            beam=(Renderer)Get(emitter,"beamRenderer");
            Require(beam,"Native beam renderer missing");
            plane=player.Aircraft;original=bus.Networkowner;ready=true;CleanCapture();
            Logger.LogInfo($"LASER ready {emitter.info.name} fireInterval={emitter.info.fireInterval} tank={defence.info.name}");
        }
        if(prev!=step.Value)Begin(step.Value);
        if(prev==0)return;
        unchanged&=bus&&bus.Networkowner==original&&parked&&player.Aircraft==plane;
        Require(unchanged&&Protected,"Lost pilot ownership or reserved a protection laser");
        float age=Time.unscaledTime-began;
        if(held&&age>8)throw new InvalidOperationException("Safety timeout");
        if(age>5&&logged!=prev){Log("waiting");logged=prev;}
        if(held&&Command&&Visible&&Mask&&Reserved&&Display=="BEAM ON"&&
            beam.transform.localScale.z>1&&emitter.GetTarget()==null&&VcsVehicle.ShotCount==0)
            frames++;
        bool after=age>.33f;
        bool readyToFire=after&&Reserved&&!Interior&&!Intent.AutoGun&&VcsVehicle.ReticleState==VehicleSignal.Ready;
        switch(prev)
        {
            case 1:auto=after&&Own&&Intent.AutoGun&&Operated==null&&Empty&&Silent&&Display=="AI DEFENCE";break;
            case 2:manual=readyToFire;break;
            case 3:case 7:
                lit=frames-started>=4&&calls-first>=4&&Mask&&Visible&&Command;
                if(lit&&logged!=prev){Log("sustained");logged=prev;}
                break;
            case 4:
                stopped=after&&Silent&&Reserved&&!(bool)Get(Lease,"Pulling");
                break;
            case 5:
                resumed=after&&Intent.AutoGun&&Empty&&Silent&&Operated==null&&
                    turret.enabled==beforeEnabled&&emitter.Safety==beforeSafety&&emitter.GetTarget()==turret.GetTarget();
                break;
            case 6:gunner=readyToFire&&VcsVehicle.Seat==VehicleSeat.Gunner;break;
            case 8:
                emergency=after&&Silent&&Empty&&!VcsVehicle.Active&&!VcsVehicle.Pending&&
                    turret.enabled==beforeEnabled&&emitter.Safety==beforeSafety&&emitter.GetTarget()==turret.GetTarget();
                break;
            case 9:
                var mounts=((Array)Get(Lease,"Mounts")).Cast<object>().ToArray();
                excluded=after&&mounts.Any(m=>Get(m,"Weapon") is Gun)&&mounts.All(m=>!(Get(m,"Weapon") is Laser));
                break;
            case 10:
                released=after&&Silent&&Empty&&!VcsVehicle.Active&&!VcsVehicle.Pending&&
                    !VcsVehicle.Driving(tank)&&!VcsVehicle.Driving(bus)&&parked&&unchanged;
                if(released&&logged!=prev){Log("complete");logged=prev;}
                break;
        }
    }
}
