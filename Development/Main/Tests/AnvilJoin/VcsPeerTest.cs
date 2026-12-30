using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using Mirage;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;

// Private NO Agentic probe. No changes to the game or expansion assembly.
// Substitute device input only. Native steering, suspension, trigger, ammo,
// ownership, camera, hand-off and networking all continue through the game.
[BepInPlugin("leo.vcs.vehicle","VCS ground crew test","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    static VcsPeerTest self;
    static FieldInfo sample;
    static FieldInfo stamp,role,unit,parkedBrake;
    static MethodInfo panel;
    static MethodInfo face;
    ConfigEntry<int> step;
    Harmony probes;
    GroundVehicle bus;
    Player original;
    GlobalPosition initial;
    int prev,errors,shots,before=-1,spent,frames;
    bool cabVisible,glass,neutral=true,viewClear;
    bool settle;
    static T Field<T>(string name)=>(T)AccessTools.Field(typeof(VcsVehicle),name).GetValue(null);
    bool ready,host,denied,unchanged=true,parked,drive,screen,restored;
    bool staleBrake,assigned,cleaned,halted,autoAgain,throttleBeforeLoss;
    INetworkPlayer assignee;
    string reason="";
    float began,settled,progress,velocity,cameraRange;
    bool Own=>bus&&VcsVehicle.Active&&VcsVehicle.Local==bus;
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"routeSent",routeSent},{"autoRoute",autoRoute},{"routeBrake",routeBrake},{"rail",rail},{"gun",gun},{"guarded",guarded},{"cab",cabVisible},{"glass",glass},{"neutral",neutral},{"clear",viewClear},{"sample",settle},
        {"ready",ready},{"host",host},{"own",Own},{"seat",VcsVehicle.Seat.ToString()},
        {"status",VcsVehicle.ReticleState.ToString()},{"step",prev},{"shots",shots},{"consumed",spent},
        {"driver",drive},{"speed",velocity},{"travel",progress},{"denied",denied},
        {"camera",frames>4},{"range",cameraRange},{"screen",screen},{"restored",restored},
        {"unchanged",unchanged},{"parked",parked},{"reason",reason},{"errors",errors},{"notice",Vcs.Notice??""},
        {"staleBrake",staleBrake},{"assigned",assigned},{"cleaned",cleaned},{"halted",halted},{"autoAgain",autoAgain}
    };
    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        self=this;
        step=Config.Bind("Probe","Step",0,"Input sequence for the local vehicle test.");
        probes=new Harmony("leo.vcs.vehicle");
        var read=AccessTools.Method(typeof(VcsVehicle),"ReadControls");
        var station=read.GetParameters()[0].ParameterType;
        sample=AccessTools.Field(station,"Input");stamp=AccessTools.Field(station,"Last");
        role=AccessTools.Field(station,"Role");unit=AccessTools.Field(station,"Unit");
        parkedBrake=AccessTools.Field(station,"ParkBrake");
        panel=AccessTools.Method(typeof(VcsVehicle),"ToggleConsole");
        face=AccessTools.Method(typeof(VcsVehicle),"Face");
        probes.Patch(read,postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Sample)));
        probes.Patch(AccessTools.Method(typeof(VcsVehicle),"Transmit"),
            prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(AllowInput)));
        probes.Patch(AccessTools.Method(typeof(VcsVehicle),"Simulate"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CheckBraking)));
        probes.Patch(AccessTools.Method(typeof(VcsVehicle),"Commands"),
            transpiler:new HarmonyMethod(typeof(VcsPeerTest),nameof(AllowBackgroundPanel)));
        probes.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
    }
    // Only this non-published fixture temporarily folds away the native
    // profiling graphs. No F3 input or player preferences are changed.
    GameObject profiler;
    void CleanCapture()
    {
        if(profiler)return;
        var ui=UnityEngine.Object.FindObjectOfType<DebugUI>();
        if(!ui)return;
        var graph=AccessTools.Field(typeof(DebugUI),"graphy")?.GetValue(ui) as GameObject;
        if(!graph||!graph.activeSelf)return;
        profiler=graph;profiler.SetActive(false);
    }
    void OnDestroy(){if(profiler)profiler.SetActive(true);probes?.UnpatchSelf();self=null;}
    // Drop ONLY the test client's vehicle samples, leaving scene replication,
    // reliable replies and both live NO Agentic connections untouched.
    static bool AllowInput()=>!self||!self.ready||self.host||self.prev!=10;
    static void CheckBraking(object __0)
    {
        var q=self;
        if(!q||!q.ready||!q.host||(Unit)unit.GetValue(__0)!=q.bus||
            (VehicleSeat)role.GetValue(__0)!=VehicleSeat.Driver||q.Own)return;
        float age=Time.unscaledTime-(float)stamp.GetValue(__0);
        var input=(VehicleIntent)sample.GetValue(__0);
        if(age<=VehicleRules.Grace){q.throttleBeforeLoss=input.Throttle>.5f;return;}
        if(age<VehicleRules.Timeout)
            q.staleBrake|=q.throttleBeforeLoss&&input.Brake&&!input.Fire&&input.Throttle==0&&input.Turn==0;
    }
    // The rendered, non-activating fixture runs without foreground OS focus.
    // Only keep the console from auto-closing for that single reason.
    static IEnumerable<CodeInstruction> AllowBackgroundPanel(IEnumerable<CodeInstruction> instructions)
    {
        var focus=AccessTools.PropertyGetter(typeof(Application),"isFocused");
        foreach(var op in instructions)
        {
            if(op.Calls(focus)){op.opcode=OpCodes.Ldc_I4_1;op.operand=null;}
            yield return op;
        }
    }
    // Existing loopback adapter. Limit the optional hardpoint description,
    // leaving the saved loadout and stock spawner unchanged.
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        if(type=="UtilityHelo1"&&__result.TryGetValue("sets",out var value)&&value is List<Dictionary<string,object>> rows)
            foreach(var row in rows)row.Remove("mounts");
    }
    static void Sample(object __0)
    {
        var q=self;
        if(!q||!q.ready||!q.Own||q.prev>=18)return;
        var input=(VehicleIntent)sample.GetValue(__0);
        float age=Time.unscaledTime-q.began;
        if(q.prev==13&&age>.65f&&parkedBrake!=null)
            q.halted=(bool)parkedBrake.GetValue(__0)&&input.Brake&&!input.AutoDrive;
        if(q.prev==14&&age>.35f&&parkedBrake!=null)
            q.autoAgain=!(bool)parkedBrake.GetValue(__0)&&input.AutoDrive;
        if(VcsVehicle.Seat==VehicleSeat.Driver)
        {
            input.AutoDrive=false;input.Turn=0;
            input.Throttle=q.prev==3&&age<3.8f?1f:0f;
            input.Brake=input.Throttle==0;
        }
        else if(VcsVehicle.Seat==VehicleSeat.Gunner)
        {
            input.Azimuth=0;input.Pitch=-3;input.Aim=true;
            input.Fire=q.prev==6&&q.shots==0&&age<5;
        }
        sample.SetValue(__0,input);
    }
    void LateUpdate()
    {
        if(!self||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded||errors!=0)return;
        try{Observe();}catch(Exception e){errors++;reason=e.GetBaseException().Message;Logger.LogError(e);}
    }
    bool rail,gun,guarded,routeSent,autoRoute,routeBrake;
    void CheckRail()
    {
        // Use native seat physics with a vanished cockpit and no networked pilot.
        var root=new GameObject("QA seat");
        var actor=new GameObject("QA pilot");
        actor.SetActive(false);
        try{
            var seat=root.AddComponent<EjectionSeat>();
            var collider=root.AddComponent<BoxCollider>();
            var pilotCollider=actor.AddComponent<BoxCollider>();pilotCollider.enabled=false;
            var pilot=actor.AddComponent<PilotDismounted>();
            void Put(object receiver,string key,object value)=>AccessTools.Field(receiver.GetType(),key).SetValue(receiver,value);
            Put(pilot,"pilotCollider",pilotCollider);
            Put(seat,"seatCollider",collider);
            Put(seat,"pilotDismounted",pilot);
            Put(seat,"firing",true);
            Put(seat,"duration",0f);
            AccessTools.Method(typeof(EjectionSeat),"FirePhysics").Invoke(seat,null);
            bool ReachedEnd()=>(float)AccessTools.Field(typeof(EjectionSeat),"railPosition").GetValue(seat)>=1.5f;
            bool physics=ReachedEnd()&&collider.enabled&&pilotCollider.enabled;
            Put(seat,"railPosition",.3f);
            AccessTools.Method(typeof(EjectionSeat),"LateUpdate").Invoke(seat,null);
            rail=physics&&ReachedEnd();
            Logger.LogInfo("Missing cockpit: physics="+physics+" visual="+ReachedEnd());
        }finally{Destroy(root);Destroy(actor);}
    }
    void Observe()
    {
        parked=GameManager.GetLocalPlayer<Player>(out var player)&&player?.HQ!=null&&
            player.Aircraft&&!player.Aircraft.disabled&&!player.Aircraft.HasEjected()&&
            player.Aircraft.IsLanded()&&player.Aircraft.rb&&player.Aircraft.rb.linearVelocity.sqrMagnitude<=4;
        if(!ready)
        {
            if(!parked){reason="waiting for parked slot";return;}
            if(!bus)bus=FindObjectsOfType<GroundVehicle>().FirstOrDefault(v=>v&&v.definition?.jsonKey=="SPAAG2"&&v.HQ.Value==player.HQ);
            if(!bus||!bus.rb||bus.NetId==0||bus.persistentID.Id==0){reason="waiting for friendly tank";return;}
            if(!VcsVehicle.Eligible(bus)){reason="tank is ineligible";return;}
            if(settled==0)settled=Time.unscaledTime;
            if(Time.unscaledTime-settled<2)return;
            host=bus.IsServer;original=bus.Networkowner;initial=bus.transform.position.ToGlobalPosition();
            CheckRail();ready=true;reason="";
        }
        if(prev!=step.Value)
        {
            prev=step.Value;began=Time.unscaledTime;
            if(prev>=20)
            {
                if(prev==20)VcsVehicle.Take(bus,VehicleSeat.Driver);
            CleanCapture();
                if(prev==29)VcsVehicle.Take(bus,VehicleSeat.Commander);
                if(prev==31)VcsVehicle.Take(bus,VehicleSeat.Gunner);
                if(prev>=21&&prev<=26||prev==30||prev==32)
                {
                    var pose=prev switch
                    {
                        21=>new Vector2(0,27),22=>new Vector2(0,67),23=>new Vector2(-110,5),
                        24=>new Vector2(148,7),25=>new Vector2(16,-54),30=>new Vector2(-14,28),
                        32=>new Vector2(12,26),_=>new Vector2(0,5)
                    };
                    AccessTools.Field(typeof(VcsVehicle),"head").SetValue(null,pose);
                }
            }
            if(prev==1)VcsVehicle.Take(bus,VehicleSeat.Driver);
            if(prev==18||prev==19)
            {
                routeSent=autoRoute=routeBrake=false;
                panel.Invoke(null,new object[]{true});
                if(prev==18&&((VehicleIntent)sample.GetValue(Field<object>("mine"))).AutoDrive)
                    AccessTools.Method(typeof(VcsVehicle),"ToggleDrive").Invoke(null,null);
            }
            if(prev==15&&host)VcsVehicle.AssignOwner(bus,player);
            if(prev==16)VcsVehicle.Take(bus);
            if(prev==17)VcsVehicle.Take(bus,VehicleSeat.Commander);
            if(prev==2&&Own)panel.Invoke(null,new object[]{true});
            if(prev==3&&Own)panel.Invoke(null,new object[]{false});
            if(prev==5)VcsVehicle.Take(bus,VehicleSeat.Gunner);
            if(prev==7)VcsVehicle.Release();
            if(prev==8)VcsVehicle.Take(bus,VehicleSeat.Commander);
            if(prev==9)VcsVehicle.Cycle(1);
            if(prev==11&&host)
            {
                if(!VcsVehicle.Driving(bus)||Own)throw new Exception("Expected a remote driver");
                SquadNet.ForConnected((peer,remote)=>{
                    if(!remote||remote==player||remote.HQ!=player.HQ||assignee!=null)return;
                    VcsVehicle.AssignOwner(bus,remote);assignee=peer;
                });
                assigned=assignee!=null&&!VcsVehicle.Eligible(bus);
            }
            if(prev==12&&host)
            {
                // Exercise the add-on's disconnect handler using the real
                // operator, without falsifying or closing Mirage connections.
                if(!assigned||!VcsVehicle.Driving(bus)||assignee==null)throw new Exception("Missing assigned driver");
                AccessTools.Method(typeof(VcsVehicle),"ForgetCrew").Invoke(null,new object[]{assignee});
                cleaned=!VcsVehicle.Driving(bus)&&VcsVehicle.Eligible(bus)&&bus.Networkowner==original;
            }
            if(prev==13&&Own)AccessTools.Method(typeof(VcsVehicle),"Halt").Invoke(null,null);
            if(prev==14&&Own)AccessTools.Method(typeof(VcsVehicle),"ToggleDrive").Invoke(null,null);
        }
        guarded=!Own&&!VcsVehicle.Pending&&(Vcs.Notice??"").Contains("Reserved vehicle");
        var station=AccessTools.Field(typeof(VcsVehicle),"mine").GetValue(null);
        if(Own&&(prev==18||prev==19)&&Time.unscaledTime-began>1)
        {
            var control=(VehicleIntent)sample.GetValue(station);
            if(!routeSent)
            {
                routeBrake=control.Brake&&!control.AutoDrive&&VcsVehicle.ConsoleOpen;
                routeSent=true;
                var point=bus.transform.position+bus.transform.forward*130f;
                AccessTools.Method(typeof(VcsVehicle),"Order").Invoke(null,new object[]{point});
            }
            else autoRoute=control.AutoDrive&&!control.Brake&&(Vcs.Notice??"").Contains("Moving to mark");
        }
        gun=Own&&station!=null&&(bool)AccessTools.Field(station.GetType(),"Weapons").GetValue(station);
        if(!bus||bus.disabled)throw new Exception("Test hull lost");
        unchanged&=bus.Networkowner==original;
        drive=VcsVehicle.Driving(bus);
        if(prev==1&&!VcsVehicle.Pending&&!Own&&drive)denied=true;
        var delta=bus.transform.position.ToGlobalPosition()-initial;
        progress=Mathf.Max(progress,new Vector2(delta.x,delta.z).magnitude);
        velocity=bus.rb.linearVelocity.magnitude;
        screen=false;
        if(prev>=20||prev==7)
        {
            settle=Time.unscaledTime-began>.52f;
            cabVisible=Field<bool>("seatVisible")&&GameObject.Find("VCS / vehicle controls");
            var repeater=Field<RectTransform>("instruments");
            glass=repeater&&repeater.gameObject.activeInHierarchy&&
                repeater.GetComponent<Canvas>().renderMode==RenderMode.WorldSpace&&
                repeater.GetComponentsInChildren<TMPro.TMP_Text>().Count(x=>!string.IsNullOrEmpty(x.text))>=7;
            viewClear=!GameObject.Find("VCS / vehicle controls")&&!GameObject.Find("Crew repeater");
            if(prev>=21&&prev<=26&&Own)
            {
                var current=AccessTools.Field(typeof(VcsVehicle),"mine").GetValue(null);
                var held=(VehicleIntent)sample.GetValue(current);
                neutral&=!held.Fire&&Mathf.Abs(held.Azimuth)<.1f;
            }
        }
        if(Own&&VcsVehicle.Seat==VehicleSeat.Gunner)
        {
            shots=Math.Max(shots,VcsVehicle.ShotCount);
            if(before<0&&VcsVehicle.CurrentAmmo>0)before=VcsVehicle.CurrentAmmo;
            if(before>0)spent=Math.Max(spent,before-VcsVehicle.CurrentAmmo);
        }
        if(Own&&!GameManager.IsHeadless&&VcsView.Camera)
        {
            cameraRange=Vector3.Distance(VcsView.Camera.transform.position,bus.transform.position);
            frames=cameraRange<11?frames+1:0;
            if(VcsVehicle.ConsoleOpen)
            {
                var r=(Rect)face.Invoke(null,null);
                screen=r.width>Screen.width*.39f&&r.height>Screen.height*.30f&&
                    r.xMin>=-5&&r.xMax<=Screen.width+5&&r.yMin>=-5&&r.yMax<=Screen.height+5;
            }
        }
        else frames=0;
        restored=(prev==7||prev==10)&&!VcsVehicle.Active&&!VcsVehicle.Pending&&!VcsVehicle.ConsoleOpen&&parked&&
            (!host||!drive)&&Time.unscaledTime-began>.4f&&
            (GameManager.IsHeadless||!VcsView.Camera||Vector3.Distance(VcsView.Camera.transform.position,bus.transform.position)>12f);
    }
}
