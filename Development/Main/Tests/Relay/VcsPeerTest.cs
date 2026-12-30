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

// Private NO Agentic probe. The user build never references this assembly.
[BepInPlugin(Guid,"VCS Relay live exercise","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    const string Guid="leo.vcs.relay";
    static VcsPeerTest probe;
    Harmony hooks;
    ConfigEntry<int> step;
    Squad recon,crew;
    FieldWeapon mount;
    Unit lead,east,hill;
    float start,mapAt,nextSearch,dragTime,range,bearing,error=999,droneRange,impact;
    bool ready,picked,marked,reported,transferred,won,inject,held,down,up;
    int seen,errors,rounds,hits,aligned,gate,partialMask,drag,finished;
    Vector3 pointer;
    Vector2 from,to;
    string reason="";
    static DroneFlight scanning;
    static readonly System.Reflection.FieldInfo azimuth=AccessTools.Field(typeof(VcsScout),"azimuth");
    static readonly System.Reflection.FieldInfo tilt=AccessTools.Field(typeof(VcsScout),"tilt");
    bool Parked=>GameManager.GetLocalPlayer<Player>(out var p)&&p&&p.Aircraft&&
        p.Aircraft.IsLanded()&&!p.Aircraft.disabled&&p.Aircraft.rb.linearVelocity.sqrMagnitude<=4;
    bool Free=>!VcsLink.Local&&!VcsLink.Pending&&!VcsView.Active;
    bool On(Squad s)=>s&&VcsView.Active&&VcsLink.Local==s&&VcsLink.Index>=0;
    Member Gunner=>On(crew)?crew.Members[VcsLink.Index]:null;
    VcsDirect.Feed Feed=>VcsDirect.For(Gunner);
    bool AtGun=>Gunner!=null&&Feed?.Kind==VcsRecoilless.FeedKind&&Feed.Deployed&&
        VcsDirectLoad.Station&&VcsDirectLoad.Kind==VcsRecoilless.FeedKind&&mount&&mount.ReadyCrew>=mount.RequiredCrew&&
        VcsMotor.Driver(Gunner)?.Mount==mount;
    bool Loaded=>AtGun&&Feed.Ready&&VcsLink.Ammo>0&&VcsKit.Slot==2&&VcsKit.DrawTime<=0&&!VcsDirectLoad.Active;
    static bool Alive(Unit u)=>u&&!u.disabled;
    Unit Target=>seen==4?east:seen==6?hill:null;
    static void Assert(bool condition,string text)
    {if(!condition)throw new InvalidOperationException(text);}
    void Failure(string text)
    {
        if(errors++==0){reason=text;Logger.LogError(text);}
    }
    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        probe=this;step=Config.Bind("Probe","Step",0,"Scenario action.");
        hooks=new Harmony(Guid);
        hooks.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
        var focus=new HarmonyMethod(typeof(VcsPeerTest),nameof(Focus));
        hooks.Patch(AccessTools.PropertyGetter(typeof(VcsView),"Blocked"),transpiler:focus);
        hooks.Patch(AccessTools.Method(typeof(Vcs),"ReadInput"),transpiler:focus);
        hooks.Patch(AccessTools.Method(typeof(VcsDirectLoad),"PollPointer"),
            transpiler:new HarmonyMethod(typeof(VcsPeerTest),nameof(DragControls)));
        hooks.Patch(AccessTools.Method(typeof(Spawner),"SpawnMissile",new[]{typeof(MissileDefinition),
            typeof(Vector3),typeof(Quaternion),typeof(Vector3),typeof(Unit),typeof(Unit)}),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Emit)));
        hooks.Patch(AccessTools.Method(typeof(Missile),"Detonate"),
            prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Detonate)));
        var end=AccessTools.TypeByName("NuclearOption.SavedMission.Outcomes.EndGameOutcome");
        hooks.Patch(AccessTools.Method(end,"Complete"),postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Finish)));
        hooks.Patch(AccessTools.Method(typeof(ReconDrones),"Scan"),
            prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(BeginScan)),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(EndScan)));
        hooks.Patch(AccessTools.Method(typeof(FactionHQ),"RpcUpdateTrackingInfo"),
            prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Report)));
    }
    void OnDestroy()
    {
        hooks?.UnpatchSelf();probe=null;
    }
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        if(type!="UtilityHelo1"||!__result.TryGetValue("sets",out var value)||
            !(value is List<Dictionary<string,object>> rows))return;
        foreach(var row in rows)row.Remove("mounts");
    }
    static IEnumerable<CodeInstruction> Focus(IEnumerable<CodeInstruction> instructions)
    {
        var focus=AccessTools.PropertyGetter(typeof(Application),"isFocused");
        foreach(var op in instructions)
        {
            if(op.Calls(focus)){op.opcode=OpCodes.Ldc_I4_1;op.operand=null;}
            yield return op;
        }
    }
    static bool Send=>probe&&probe.inject;
    static Vector3 Pixel()=>Send?probe.pointer:Input.mousePosition;
    static bool Press(int k)=>k==0&&Send?probe.down:Input.GetMouseButtonDown(k);
    static bool Hold(int k)=>k==0&&Send?probe.held:Input.GetMouseButton(k);
    static bool Lift(int k)=>k==0&&Send?probe.up:Input.GetMouseButtonUp(k);
    static IEnumerable<CodeInstruction> DragControls(IEnumerable<CodeInstruction> instructions)
    {
        var pos=AccessTools.PropertyGetter(typeof(Input),"mousePosition");
        var press=AccessTools.Method(typeof(Input),"GetMouseButtonDown");
        var held=AccessTools.Method(typeof(Input),"GetMouseButton");
        var lift=AccessTools.Method(typeof(Input),"GetMouseButtonUp");
        var focus=AccessTools.PropertyGetter(typeof(Application),"isFocused");
        foreach(var op in instructions)
        {
            if(op.Calls(focus)){op.opcode=OpCodes.Ldc_I4_1;op.operand=null;}
            else if(op.Calls(pos))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Pixel));
            else if(op.Calls(press))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Press));
            else if(op.Calls(held))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Hold));
            else if(op.Calls(lift))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Lift));
            yield return op;
        }
    }


    static bool Visible(Vector2 point)=>point.x>=1&&point.y>=1&&point.x<Screen.width-1&&point.y<Screen.height-1;
    void Gesture()
    {
        down=up=false;
        if(finished>=4||!AtGun)return;
        if(drag==0)
        {
            if(!VcsDirectLoad.Focused||VcsDirectLoad.Step!=finished||Feed.Stage!=finished){dragTime=0;return;}
            if((dragTime+=Time.unscaledDeltaTime)<.35f)return;
            from=VcsDirectLoad.From;to=VcsDirectLoad.To;
            Assert(Visible(from)&&Visible(to)&&(to-from).sqrMagnitude>16,"Unreachable stroke "+finished+" "+from+" to "+to);
            Logger.LogInfo("VR-96 drag "+finished+" from "+from+" to "+to+" in "+Screen.width+" x "+Screen.height);
            inject=true;held=false;pointer=from;drag=1;return;
        }
        if(drag==1){down=held=true;drag=2;dragTime=0;return;}
        if(drag==2){Assert(VcsDirectLoad.Dragging,"Cannot begin stroke "+finished);drag=3;}
        if(drag==3)
        {
            if(VcsDirectLoad.Dragging&&dragTime<1.6f)
            {
                dragTime+=Mathf.Min(.04f,Time.unscaledDeltaTime);
                pointer=Vector2.Lerp(from,to,Mathf.SmoothStep(0,1,dragTime/.95f));return;
            }
            held=false;up=true;drag=4;return;
        }
        if(drag==4){inject=false;drag=5;dragTime=0;return;}
        if(Feed.Stage==finished+1||finished==3&&!Feed.Open)
        {finished++;drag=0;dragTime=0;return;}
        Assert((dragTime+=Time.unscaledDeltaTime)<3,"Stroke not accepted "+finished);
    }

    // Observers only. Neither conclusions nor objectives are signalled by this test.
    static void Finish(object __instance)
    {
        if(!probe)return;
        var saved=AccessTools.Field(__instance.GetType(),"SavedOutcome").GetValue(__instance);
        string name=(string)AccessTools.Field(saved.GetType(),"UniqueName").GetValue(saved);
        probe.won=name=="Finish";
        if(!probe.won)probe.Failure("Unexpected native ending "+name);
        probe.Logger.LogInfo("RELAY native conclusion "+name);
    }
    static void BeginScan(DroneFlight __0)=>scanning=__0;
    static void EndScan()=>scanning=null;
    static void Report(FactionHQ __instance,PersistentID __0)
    {
        var q=probe;
        if(!q||q.reported||scanning==null||!scanning.ReconOnly||scanning.HQ!=__instance||
            !q.recon||VcsScout.Flight(q.recon)!=scanning||!__0.TryGetUnit(out var unit)||!unit||unit.UniqueName!="Pathfinder")return;
        q.lead=unit;q.reported=true;
        q.droneRange=(unit.transform.position-scanning.Position.ToLocalPosition()).magnitude;
        q.Logger.LogInfo("RELAY drone #"+scanning.Id+" shared Pathfinder at "+q.droneRange+" m");
    }
    static void Emit(MissileDefinition __0,Vector3 __1,Vector3 __3,Unit __5,Missile __result)
    {
        var q=probe;
        if(!q||__0!=VcsRecoilless.Round||!__result||!__result.IsServer)return;
        q.rounds++;
        if(!q.AtGun||q.mount.Vehicle!=__5||!q.Target||!__result.GetComponent<RPGFlight>()||
            Mathf.Abs(__3.magnitude-VcsRecoilless.Velocity)>6)q.Failure("Unexpected VR-96 launch or missing operator");
        else if(!VcsBore.Solution(q.Gunner,1,out var tip,out _)||(__1-tip).sqrMagnitude>.0004f)
            q.Failure("Shot did not originate at the VR-96 muzzle");
        else q.Logger.LogInfo("RELAY shot "+q.rounds+" at "+q.Target.UniqueName+", "+q.range+" m "+q.bearing+" deg / velocity "+__3.ToString("F4"));
    }
    static void Detonate(Missile __instance)
    {
        var q=probe;
        if(!q||!__instance||!__instance.IsServer||__instance.definition!=VcsRecoilless.Round)return;
        ++q.hits;
        if(!q.Target)return;
        q.impact=Vector3.Distance(q.Target.transform.position,__instance.transform.position);
        q.Logger.LogInfo("RELAY detonation offset from "+q.Target.UniqueName+" "+(__instance.transform.position-q.Target.transform.position).ToString("F3"));
    }

    bool Down1,Down2;
    public Dictionary<string,object> AgenticState()=>new()
    {
        {"ready",ready},{"step",seen},{"reason",reason},{"errors",errors},{"notice",Vcs.Notice??""},
        {"elapsed",Time.time-start},{"parked",Parked},{"free",Free},{"blocked",VcsView.Blocked},{"picked",picked},
        {"operator",On(recon)},{"receiver",VcsScout.Open},{"rail",recon&&recon.DroneTeam!=null&&recon.DroneTeam.SettingUp},
        {"video",VcsScout.Video},{"power",VcsScout.Power},{"gate",gate>=4},{"marked",marked},
        {"report",reported},{"linkRange",droneRange},{"lead",Alive(lead)},{"transferred",transferred},
        {"crew",On(crew)},{"near",On(crew)&&mount&&VcsKit.Nearby==mount},{"station",AtGun},
        {"operators",mount?mount.ReadyCrew:0},{"fieldCrew",mount?mount.RequiredCrew:0},{"readyGun",Loaded},
        {"east",Alive(east)},{"hill",Alive(hill)},{"firstDown",Down1},{"secondDown",Down2},
        {"aim",Vcs.Aim>.99f},{"range",range},{"bearing",bearing},{"miss",error},{"aligned",aligned>4},
        {"rounds",rounds},{"detonations",hits},{"impact",impact},{"breech",Feed?.Open??false},
        {"slot",VcsKit.Slot},{"ammo",VcsLink.Ammo+VcsLink.Reserve},{"steps",finished},{"partial",partialMask},
        {"service",VcsDirectLoad.Focused},{"won",won}
    };
    void Find(Player p)
    {
        if(!Parked||!DynamicMap.i)return;
        if(!recon)recon=Squad.Live.FirstOrDefault(x=>x&&x.Initialized&&x.Spec.Key=="DRONE_TEAM"&&SquadOwnership.CanCommand(x,p));
        if(!crew)crew=Squad.Live.FirstOrDefault(x=>x&&x.Initialized&&x.Spec.Key=="CREWMEN"&&SquadOwnership.CanCommand(x,p));
        if(!mount)mount=FieldEmplacements.Live.FirstOrDefault(f=>VcsRecoilless.Is(f)&&f.Vehicle.NetworkHQ==p.HQ);
        if(!recon||!crew||!mount){reason="Waiting for both teams and the VR-96";return;}
        int leader=VcsRules.Leader(crew);
        if(leader<0||VcsRules.Leader(recon)<0||!mount.Gun)return;
        if(start==0)start=Time.time;
        if(Time.time-start<1.6f)return;
        Assert(crew.AliveCount==3&&recon.AliveCount==6,"Incorrect team size");
        Assert(mount.ReadyCrew==0&&!mount.CanFire&&mount.AssignedCrew==0,"Field weapon must start empty");
        Assert(VcsStation.Nearest(crew,crew.Members[leader])==mount,"F assignment out of reach");
        reason="";ready=true;
        Logger.LogInfo("RELAY parked. VR-96 "+(crew.Members[leader].Part.transform.position-mount.transform.position).magnitude+" m from crew");
    }
    void Select(Squad s)
    {
        if(picked||!Free||!DynamicMap.i)return;
        if(mapAt==0){DynamicMap.i.Maximize();mapAt=Time.unscaledTime;return;}
        if(Time.unscaledTime-mapAt<.6f)return;
        DynamicMap.i.UnselectAll();
        DynamicMap.i.SelectIcon(s.Vehicle);
        picked=NativeInfantryPage.Selection(DynamicMap.i).Contains(s);
    }
    void Targets()
    {
        if(Time.time<nextSearch)return;
        nextSearch=Time.time+.2f;
        if(!lead)UnitRegistry.TryGetUnit("Pathfinder",out lead,false);
        if(!east&&!Down1&&UnitRegistry.TryGetUnit("Eastbound",out var a,false))
        {
            east=a;
            Logger.LogInfo("RELAY east truck spawned at "+(Time.time-start)+", drone shared="+reported);
        }
        if(!ReferenceEquals(east,null)&&!Alive(east))Down1=true;
        if(!hill&&!Down2&&UnitRegistry.TryGetUnit("Hillside",out var b,false))
        {
            Assert(rounds>=1&&hits>=1&&!Alive(east),"Second truck active before first stop");
            hill=b;Down1=true;
            Logger.LogInfo("RELAY hill truck spawned at "+(Time.time-start));
        }
        if(!ReferenceEquals(hill,null)&&!Alive(hill))Down2=true;

    }
    // Only the operator's mouse-equivalent inputs are supplied. No spawning,
    // map orders, direct camera movement, lock selection or damage hooks.
    void Gimbal()
    {
        var eye=VcsView.Camera;
        if(!VcsScout.Video||!reported||!Alive(lead)||!eye)return;
        if(VcsScout.Mark==lead){marked=true;return;}
        Vector3 point=lead.transform.position+Vector3.up;
        var angles=Quaternion.LookRotation(point-eye.transform.position).eulerAngles;
        azimuth.SetValue(null,angles.y);
        tilt.SetValue(null,Mathf.DeltaAngle(0,angles.x));
        var v=eye.WorldToViewportPoint(point);
        gate=v.z>0&&Mathf.Abs(v.x-.5f)<.016f&&Mathf.Abs(v.y-.5f)<.016f?gate+1:0;
    }
    void Aim(Unit target)
    {
        if(!Alive(target)||!Loaded||!VcsBore.Solution(Gunner,1,out var tip,out var actual))
        {aligned=0;return;}
        var bore=VcsMotor.Driver(Gunner).Bore;
        Vector3 delta=RocketFireControl.TargetPoint(target)-tip;
        range=delta.magnitude;bearing=Quaternion.LookRotation(delta).eulerAngles.y;
        float speed=mount.Gun.info.muzzleVelocity;
        Assert(range>=mount.Gun.info.targetRequirements.minRange&&range<=mount.Gun.info.targetRequirements.maxRange,
            "Truck outside the native engagement envelope "+range);
        Assert(MortarBallistics.SolveLeadBranch(delta,Vector3.zero,speed,9.81f,1f,false,out var desired),"No ballistic solution");
        desired=(desired*speed+Vector3.up*(1.5f*9.81f*Time.fixedDeltaTime)).normalized;
        error=(desired-actual).magnitude*range;
        Vector3 euler=Quaternion.LookRotation(desired+bore.Axis.forward-actual).eulerAngles;
        Vcs.Yaw=euler.y;Vcs.Pitch=Mathf.DeltaAngle(0,euler.x);
        aligned=Vcs.Aim>.99f&&error<.39f?aligned+1:0;
    }
    void LateUpdate()
    {
        if(!probe||errors!=0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try
        {
            if(!GameManager.GetLocalPlayer<Player>(out var p)||!p||!p.HQ)return;
            if(!ready){Find(p);return;}
            if(seen!=step.Value)
            {
                seen=step.Value;picked=false;mapAt=0;aligned=0;
                Logger.LogInfo("RELAY step "+seen+" at "+(Time.time-start));
            }
            Targets();
            if(seen==1)
            {
                Select(recon);
                if(On(recon)&&!VcsScout.Open)Vcs.Yaw=Vcs.Pitch=0;
            }
            if(seen==2)Gimbal();
            if(seen==3)
            {
                if(Free&&Parked&&marked)transferred=true;
                Select(crew);
            }
            if(seen==4||seen==6)Aim(Target);
            if(seen==5)
            {
                if(Feed!=null&&Feed.Progress>0&&Feed.Progress<255)partialMask|=1<<Feed.Stage;
                Gesture();
            }
        }
        catch(Exception ex){Failure(ex.ToString());}
    }
}
