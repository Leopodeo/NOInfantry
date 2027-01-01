using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;

// Loaded by the isolated, non-headless agentic profile only. The fixture injects
// device reads in BattleSpace methods, never input state in the global game.
[BepInPlugin("leo.vcs.actions","BattleSpace input routing probe","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    static KeyCode pulse,holding,lifted;
    static bool ctrl,aim,middle,shift,alt,padSwitch;
    static float dx,dy;
    static bool Down(KeyCode k)=>pulse!=KeyCode.None&&k==pulse;
    static bool Held(KeyCode k)=>Down(k)||k!=KeyCode.None&&k==holding||ctrl&&k==KeyCode.LeftControl||
        shift&&k==KeyCode.LeftShift||alt&&k==KeyCode.LeftAlt;
    static bool Released(KeyCode k)=>k!=KeyCode.None&&k==lifted;
    static bool SwitchPad()=>padSwitch;
    static bool Mouse(int i)=>i==1&&aim||i==2&&middle;
    static float Axis(string key)=>key=="Mouse X"?dx:key=="Mouse Y"?dy:0;
    static bool NoMouseDown(int index)=>false;
    static int Input(KeyCode key=KeyCode.None,bool control=false,bool ads=false,bool wheel=false,float x=0,float y=0,
        bool reverse=false,bool modifier=false,bool pad=false,KeyCode held=KeyCode.None,KeyCode up=KeyCode.None)
    {
        pulse=key;ctrl=control;aim=ads;middle=wheel;dx=x;dy=y;
        shift=reverse;alt=modifier;padSwitch=pad;holding=held;lifted=up;
        return 0;
    }
    static IEnumerable<CodeInstruction> Simulate(IEnumerable<CodeInstruction> codes)
    {
        var t=typeof(UnityEngine.Input);
        var key=AccessTools.Method(t,"GetKey",new[]{typeof(KeyCode)});
        var down=AccessTools.Method(t,"GetKeyDown",new[]{typeof(KeyCode)});
        var up=AccessTools.Method(t,"GetKeyUp",new[]{typeof(KeyCode)});
        var chord=AccessTools.PropertyGetter(typeof(VcsPad),"SwitchChord");
        var mouse=AccessTools.Method(t,"GetMouseButton",new[]{typeof(int)});
        var click=AccessTools.Method(t,"GetMouseButtonDown",new[]{typeof(int)});
        var axis=AccessTools.Method(t,"GetAxisRaw",new[]{typeof(string)});
        var focus=AccessTools.PropertyGetter(typeof(Application),"isFocused");
        foreach(var op in codes)
        {
            if(op.Calls(focus)){op.opcode=OpCodes.Ldc_I4_1;op.operand=null;}
            else if(op.Calls(key))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Held));
            else if(op.Calls(down))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Down));
            else if(op.Calls(up))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Released));
            else if(op.Calls(chord))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(SwitchPad));
            else if(op.Calls(mouse))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Mouse));
            else if(op.Calls(click))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(NoMouseDown));
            else if(op.Calls(axis))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Axis));
            yield return op;
        }
    }
    Harmony hooks;
    Squad team;
    IEnumerator<int> script;
    bool started,complete,thermalAvailable;
    int errors,cargoOffers,remoteSwitches;
    bool remoteFrag,remoteSmoke,remoteLeft,remoteRight,remoteRelease,wrongAction,observing;
    int nativeBindings;
    string last="Waiting for pilot",reason="",cargoReply="";
    readonly HashSet<string> checks=new();
    static readonly string[] required={"tab","cycle","noCrouch","reverse","padCycle","frag","smoke","cancel",
        "lean","leanLeft","nightFree","strike","optical","fpv","modalTab","altN","hold","release",
        "command","combat","cargo","reinforce","clean"};
    public Dictionary<string,object> AgenticState()
    {
        var state=new Dictionary<string,object>{
            {"started",started},{"complete",complete},{"last",last},{"reason",reason},{"checks",checks.Count},
            {"cargoOffers",cargoOffers},{"cargoReply",cargoReply},{"thermalAvailable",thermalAvailable},{"errors",errors},
            {"observing",observing},{"remoteFrag",remoteFrag},{"remoteSmoke",remoteSmoke},{"remoteLeft",remoteLeft},
            {"remoteRight",remoteRight},{"remoteSwitches",remoteSwitches},{"remoteRelease",remoteRelease},
            {"wrongAction",wrongAction},{"nativeBindings",nativeBindings}
        };
        foreach(string name in required)state[name]=checks.Contains(name);
        return state;
    }
    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic")){enabled=false;return;}
        try
        {
            observing=Config.Bind("Probe","Monitor",false,"Observe server input only.").Value;
            if(observing){script=Observe().GetEnumerator();return;}
            hooks=new Harmony("leo.vcs.actions");
            var injection=new HarmonyMethod(typeof(VcsPeerTest),nameof(Simulate));
            void Device(Type t,params string[] methods)
            {
                foreach(string n in methods)
                {
                    var m=AccessTools.Method(t,n);
                    if(m==null)throw new MissingMethodException(t.Name,n);
                    hooks.Patch(m,transpiler:injection);
                }
            }
            Device(typeof(TacticalInput),"Sample","get_Control","get_Alt","get_Reverse","get_GrenadePressed",
                "get_LeanRight","get_LeanLeft","get_InteractPressed","get_ToggleStrikeTarget","get_StrikePressed",
                "get_DroneThermalPressed","NightVisionGuard","Match");
            Device(typeof(VcsView),"get_Blocked");
            Device(typeof(Vcs),"Down","ReadInput");
            Device(typeof(VcsLean),"get_AdsQ");
            Device(typeof(VcsKit),"Commands");
            Device(typeof(KitNumbers),"Pressed");
            Device(typeof(VcsScout),"Commands");
            Device(typeof(VcsTactical),"Inputs");
            Device(typeof(VcsCommand),"Ready","Press","Handle");
            Device(typeof(VcsDeployment),"Commands");
            script=Run().GetEnumerator();
        }
        catch(Exception e){Fail(e);}
    }
    void OnDestroy(){Input();hooks?.UnpatchSelf();}
    void Fail(Exception ex)
    {
        Input();started=complete=true;reason=last+" / "+ex.GetBaseException().Message;
        errors++;Logger.LogError(reason);
    }
    void LateUpdate()
    {
        if(complete||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try
        {
            if(!script.MoveNext()){Input();complete=true;}
        }
        catch(Exception ex){Fail(ex);}
    }
    void Check(string key,bool ok)
    {
        last=key;
        if(!ok)throw new InvalidOperationException($"index {VcsLink.Index} slot {VcsKit.Slot} roster {Vcs.Roster} wheel {VcsTactical.Selected} command {VcsCommand.Open} / {Vcs.Notice}");
        checks.Add(key);
        Logger.LogInfo("Action passed / "+key);
    }
    // Evaluate the real guard with a false native result, even if the native game
    // has another reason to inhibit goggles. Never toggle the user's NV settings.
    static bool Guard()
    {
        object[] value={false};
        AccessTools.Method(typeof(TacticalInput),"NightVisionGuard").Invoke(null,value);
        return (bool)value[0];
    }
    // Exercise the real map lookup with a synthetic successful Rewired result,
    // without modifying the global player bindings. An unbound action has no
    // matching native action to suppress, so still verify policy and edge.
    bool Consumes(string action,KeyCode key,string phase)
    {
        var type=typeof(TacticalInput);
        var input=GameManager.playerInput;
        var edge=Enum.Parse(AccessTools.Inner(type,"Edge"),phase);
        if(!(bool)AccessTools.Method(type,"Claim").Invoke(null,new object[]{key})||
           !(bool)AccessTools.Method(type,"Match").Invoke(null,new[]{(object)key,edge}))return false;
        if(input==null||!input.controllers.maps.ButtonMapsWithAction(Rewired.ControllerType.Keyboard,action,true)
            .Any(m=>m.enabled&&m.keyCode==key))return true;
        nativeBindings++;
        return (bool)AccessTools.Method(type,"Consumed").Invoke(null,new[]{(object)input,action,edge});
    }
    IEnumerable<int> Settle(float seconds,KeyCode hold=KeyCode.None,bool ads=false)
    {
        float until=Time.unscaledTime+seconds;
        while(Time.unscaledTime<until)yield return Input(ads:ads,held:hold);
    }
    // In a peer run this side is strictly passive. Observe the authoritative
    // lease and input packets, not local UI, expected prompts or pose labels.
    IEnumerable<int> Observe()
    {
        while(!team)
        {
            team=Squad.Live.FirstOrDefault(x=>x&&x.Server&&VcsFpv.Ready(x));
            yield return 0;
        }
        NavigationPolicy.Hold(team);
        started=true;last="Awaiting remote lease";
        Player caller=null;
        uint token=0;
        int prior=-1;
        while(true)
        {
            var n=VcsLink.ControlledMember(team);
            if(n<0)
            {
                if(token!=0){remoteRelease=VcsLink.Assignment(team)==0;last="Lease released";yield break;}
                yield return 0;continue;
            }
            if(!caller)caller=VcsLink.Controller(team);
            if(!caller||VcsLink.Controller(team)!=caller||VcsLink.Local)
                throw new InvalidOperationException("Controller changed unexpectedly");
            uint next=VcsLink.Assignment(team);
            if(next!=token)
            {
                if(n==prior||n!=(token==0?0:1-prior))throw new InvalidOperationException("Unexpected lease order");
                if(token!=0)remoteSwitches++;
                token=next;prior=n;last="Remote member "+n;
            }
            if(VcsLink.TryInput(team,n,out var i))
            {
                wrongAction|=i.Fire||i.Crouch||i.Prone||i.Sprint;
                remoteFrag|=n==1&&i.Slot==6;remoteSmoke|=n==1&&i.Slot==7;
                remoteLeft|=i.Aim&&i.Lean<-.45f;remoteRight|=i.Aim&&i.Lean>.45f;
            }
            yield return 0;
        }
    }
    static T Field<T>(Type t,string name)=>(T)AccessTools.Field(t,name).GetValue(null);
    static bool Entry(string name)=>Field<List<VcsCommand.Item>>(typeof(VcsCommand),"items").Any(item=>item.Label==name&&item.Run!=null);
    IEnumerable<int> Wheel(int index,float x,float y)
    {
        last="Wheel "+index;
        float deadline=Time.unscaledTime+2;
        while(!VcsTactical.Open)
        {
            if(Time.unscaledTime>deadline)throw new TimeoutException("MMB did not open the wheel");
            yield return Input(wheel:true,x:x,y:y);
        }
        if(VcsTactical.Selected!=index)throw new InvalidOperationException("Wheel sector "+VcsTactical.Selected);
        yield return Input();
    }
    IEnumerable<int> Run()
    {
        float parked=0;
        while(!team)
        {
            if(GameManager.GetLocalPlayer<Player>(out var player)&&player&&player.HQ&&player.Aircraft&&
                !player.AircraftSpawnPending&&player.Aircraft.IsLanded()&&player.Aircraft.rb&&
                player.Aircraft.rb.linearVelocity.sqrMagnitude<4&&DynamicMap.i)
            {
                if(parked==0)parked=Time.unscaledTime;
                if(Time.unscaledTime-parked>1.6f)
                    team=Squad.Live.FirstOrDefault(x=>x&&x.Initialized&&VcsFpv.Ready(x)&&SquadOwnership.CanCommand(x,player)&&
                        VcsRules.Eligible(x,0)&&VcsRules.Eligible(x,1));
            }
            else parked=0;
            yield return Input();
        }
        last="Acquire FPV squad";
        if(DynamicMap.mapMaximized)DynamicMap.i.Minimize();
        if(team.Server)NavigationPolicy.Hold(team);
        VcsLink.Take(team,0);
        while(VcsLink.Pending)yield return Input();
        if(VcsLink.Local!=team)throw new InvalidOperationException("Lease declined");
        started=true;
        float until=Time.unscaledTime+.85f;
        while(!VcsView.Active||Time.unscaledTime<until)
        {
            if(Time.unscaledTime>until+5)throw new TimeoutException("Soldier camera unavailable");
            yield return Input();
        }
        uint first=VcsLink.Assignment(team);
        yield return Input(KeyCode.Tab);
        bool opened=Vcs.Roster&&Vcs.CursorIndex==0&&!TacticalInput.CycleAttempt&&TacticalInput.FootRoster&&
            Field<bool>(typeof(VcsCommand),"rosterPointer");
        yield return Input(held:KeyCode.Tab);
        bool heldOpen=Vcs.Roster&&!TacticalInput.SwitchMember;
        yield return Input(up:KeyCode.Tab);
        heldOpen&=Vcs.Roster;
        yield return Input(KeyCode.Tab);
        Check("tab",opened&&heldOpen&&VcsLink.Index==0&&!Vcs.Roster&&!TacticalInput.SwitchMember&&
            !Field<bool>(typeof(VcsCommand),"rosterPointer")&&VcsLink.Assignment(team)==first);
        yield return Input();
        yield return Input(KeyCode.Tab,true);
        bool issued=TacticalInput.SwitchMember&&!TacticalInput.PlainTab(true)&&!TacticalInput.CrewKey(KeyCode.Tab);
        while(VcsLink.Pending)yield return Input(control:true);
        Check("cycle",issued&&VcsLink.Index==1&&VcsLink.Local==team&&VcsLink.Assignment(team)!=first&&!Vcs.Roster);
        yield return Input(control:true);
        Check("noCrouch",VcsLink.Index==1&&!Vcs.Current.Crouch&&!TacticalInput.SwitchMember);
        yield return Input();
        until=Time.unscaledTime+.45f;
        while(Time.unscaledTime<until)yield return Input();
        yield return Input(KeyCode.Tab,true,reverse:true);
        while(VcsLink.Pending)yield return Input();
        Check("reverse",VcsLink.Index==0&&!Vcs.Roster&&!Vcs.Current.Sprint);
        foreach(var frame in Settle(.4f))yield return frame;
        yield return Input(pad:true);
        while(VcsLink.Pending)yield return Input();
        Check("padCycle",VcsLink.Index==1&&!Vcs.Roster);
        foreach(var frame in Settle(.45f))yield return frame;
        bool follow=VcsFollow.Active(team);
        yield return Input(KeyCode.G);
        Check("frag",VcsKit.Slot==6&&TacticalInput.GrenadePressed&&VcsFollow.Active(team)==follow);
        foreach(var frame in Settle(.32f))yield return frame;
        yield return Input(KeyCode.G);
        Check("smoke",VcsKit.Slot==7&&VcsFollow.Active(team)==follow);
        foreach(var frame in Settle(.32f))yield return frame;
        yield return Input(KeyCode.X);
        Check("cancel",VcsKit.Slot==0&&!VcsGrenades.Charging);
        yield return Input();
        yield return Input(KeyCode.E,ads:true);
        Check("lean",Vcs.Current.Aim&&Vcs.Current.Lean>0&&TacticalInput.LeanRight&&!TacticalInput.InteractPressed);
        foreach(var frame in Settle(.36f,KeyCode.E,true))yield return frame;
        foreach(var frame in Settle(.28f))yield return frame;
        yield return Input(KeyCode.Q,ads:true);
        Check("leanLeft",Vcs.Current.Aim&&Vcs.Current.Lean<0&&TacticalInput.LeanLeft&&!VcsCommand.Open);
        foreach(var frame in Settle(.36f,KeyCode.Q,true))yield return frame;
        foreach(var frame in Settle(.28f))yield return frame;
        yield return Input(held:KeyCode.V);
        Check("hold",Consumes("Switch View",KeyCode.V,"Hold"));
        yield return Input(up:KeyCode.V);
        Check("release",Consumes("Switch View",KeyCode.V,"Up"));
        yield return Input();
        yield return Input(KeyCode.N);
        Check("nightFree",!Guard()&&!TacticalInput.StrikePressed&&!TacticalInput.DroneThermalPressed);
        yield return Input();
        yield return Input(KeyCode.B);
        yield return Input();
        yield return Input(KeyCode.E,ads:true);
        Check("optical",TacticalInput.ToggleStrikeTarget&&!TacticalInput.LeanRight&&!TacticalInput.InteractPressed);
        yield return Input();
        yield return Input(KeyCode.N);
        Check("strike",VcsKit.Optical&&Guard()&&TacticalInput.StrikePressed&&!TacticalInput.DroneThermalPressed&&
            Consumes("Night Vis",KeyCode.N,"Down"));
        yield return Input();
        yield return Input(KeyCode.B);
        yield return Input();
        var numberedKit=VcsKit.Numbers(team.Members[VcsLink.Index]);
        int receiver=numberedKit.Number(VcsKit.Count);
        if(receiver!=numberedKit.Count||receiver!=5||numberedKit.SlotAt(2)!=3||numberedKit.SlotAt(4)!=7)throw new InvalidOperationException("Incorrect five-key rifleman loadout");
        yield return Input(KeyCode.Alpha0+receiver);
        yield return Input();
        yield return Input(KeyCode.Tab,true);
        Check("modalTab",VcsScout.Open&&!TacticalInput.SwitchMember&&VcsLink.Index==1&&!VcsLink.Pending);
        yield return Input();
        bool wasThermal=VcsScout.ThermalChannel;
        yield return Input(KeyCode.N,modifier:true);
        Check("altN",!TacticalInput.DroneThermalPressed&&VcsScout.ThermalChannel==wasThermal&&!TacticalInput.CrewKey(KeyCode.N));
        yield return Input();
        thermalAvailable=VcsThermal.Available;
        yield return Input(KeyCode.N);
        Check("fpv",VcsScout.Open&&Guard()&&!TacticalInput.StrikePressed&&TacticalInput.DroneThermalPressed&&VcsScout.ThermalChannel==thermalAvailable);
        yield return Input();
        yield return Input(KeyCode.Keypad0+receiver);
        yield return Input();
        if(VcsScout.Open)throw new InvalidOperationException("Numpad did not close the selected drone receiver");
        yield return Input(KeyCode.Q);
        Check("command",VcsCommand.Open&&!TacticalInput.LeanLeft);
        yield return Input(KeyCode.Backspace);
        for(int i=0;i<5;i++)yield return Input();
        foreach(var frame in Wheel(2,7,0))yield return frame;
        Check("combat",VcsCommand.Open&&(Entry("Hold fire")||Entry("Weapons free"))&&Entry("Take cover"));
        yield return Input(KeyCode.Backspace);
        for(int i=0;i<5;i++)yield return Input();
        foreach(var frame in Wheel(4,0,-7))yield return frame;
        if(!VcsCommand.Open||!Entry("Cargo Delivery"))throw new InvalidOperationException("No Cargo Delivery action under Support");
        yield return Input(KeyCode.RightArrow);
        yield return Input(KeyCode.Return);
        until=Time.unscaledTime+4f;
        while(VcsTransport.CargoWaiting&&Time.unscaledTime<until)yield return Input();
        cargoOffers=VcsTransport.SupplyRows.Count;
        cargoReply=VcsTransport.SupplyStatus??"";
        Check("cargo",VcsCommand.Open&&Field<int>(typeof(VcsCommand),"supplyPage")==1&&!VcsTransport.CargoWaiting&&
            (cargoOffers>0||cargoReply.Length>0));
        yield return Input(KeyCode.Backspace);
        for(int i=0;i<5;i++)yield return Input();
        foreach(var frame in Wheel(6,-7,0))yield return frame;
        Check("reinforce",VcsDeployment.Open&&Field<bool>(typeof(VcsDeployment),"compact"));
        yield return Input(KeyCode.Backspace);
        yield return Input();
        Check("clean",!VcsCommand.Busy&&!VcsDeployment.Open&&!VcsTactical.Blocked&&!VcsScout.Open&&VcsLink.Local==team&&VcsLink.Index==1);
        VcsLink.Release();
    }
}
