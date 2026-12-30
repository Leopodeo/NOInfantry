using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;

// Private NO Agentic input fixture. It never writes the chamber, projectile,
// ammunition, helpers, camera, firing state or reload progress.
[BepInPlugin("leo.vcs.cannon","VCS 120 mm crew and controls probe","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    static VcsPeerTest running;
    readonly PullCheck pull=new();
    Harmony hooks;
    ConfigEntry<int> action,resume;
    Squad team;
    Member gunner;
    Gun gun;
    Aircraft original;
    ulong owner;
    Member[] members;
    GlobalPosition[] start,last;
    int[] movedFrames;
    int stage,errors,faults,ammo=-1,missiles=-1,emitted,readyCrew,peakCrew,walkers;
    int gesture,phase,completed,partialSamples,dragMask,movingMask;
    float parkedAt,stable,gestureTime,walked,pitchAtLaunch,frameDelay;
    Vector2 from,to;
    Vector3 pointer;
    Transform carriage;
    Renderer oldTube,part;
    Vector3 firstPosition;
    Quaternion firstRotation;
    bool oldHidden;
    bool down,held,up,inject,paused,clicked,finished,restored,retained=true;
    string reason="";

    bool Controlling=>team&&VcsLink.Local==team&&VcsLink.Index==0&&VcsView.Active&&
        team.Mode==SquadMode.Ground&&team.Members[0]==gunner&&VcsMotor.Driver(gunner)!=null;
    bool Deployed=>team&&gunner!=null&&Emplacements.Deployed(team,gunner,team.WalkingSpeed)&&
        !team.HasDestination&&!team.HoldFire&&team.DugIn;
    bool AimStable=>Controlling&&Deployed&&VcsKit.Slot==2&&VcsKit.DrawTime<=0&&
        !VcsCannonLoad.Active&&Mathf.Abs(Vcs.Pitch+5)<.2f&&Mathf.Abs(Mathf.DeltaAngle(Vcs.Yaw,12))<.2f;
    // The usual crew accessor may clean a stale lease. Inspect the backing
    // table directly so sampling cannot make the handback assertion pass.
    object crewTable;
    MethodInfo findCrew;
    readonly object[] lookup=new object[2];
    bool ClearOfCrew
    {
        get
        {
            if(!team||gunner==null||findCrew==null)return false;
            lookup[0]=team;lookup[1]=null;
            return !(bool)findCrew.Invoke(crewTable,lookup);
        }
    }
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"selected",stage>=3},{"control",stage>=4&&Controlling},{"deployed",Deployed},
        {"following",VcsFollow.Active(team)},{"clearance",clearanceSamples},{"slot",VcsKit.Slot},{"aim",stable>.42f&&AimStable},{"ready",VcsCannonLoad.Ready},
        {"active",VcsCannonLoad.Active},{"focus",VcsCannonLoad.Focused},
        {"step",VcsCannonLoad.Step},{"progress",VcsCannonLoad.Progress},
        {"dragging",VcsCannonLoad.Dragging},{"gesture",gesture},{"phase",phase},
        {"paused",paused},{"tapRejected",clicked},{"steps",completed},{"dragMask",dragMask},{"movingMask",movingMask},
        {"samples",partialSamples},{"finished",finished},{"shells",ammo},{"missiles",missiles},
        {"emitted",emitted},{"elevation",pitchAtLaunch},{"crew",readyCrew},{"peakCrew",peakCrew},
        {"pulls",pull.Count},{"peaks",pull.PeakMask},{"turned",pull.MotionMask},{"returned",pull.ReturnMask},
        {"photos",pull.Images},{"peak",pull.Peak},{"turn",pull.Turn},{"framePull",pull.FramePull},{"rigClear",pull.Cleared},
        {"walkers",walkers},{"walked",walked},{"retained",retained},{"restored",restored},
        {"clear",ClearOfCrew},{"errors",errors},{"faults",faults},{"reason",reason},{"notice",Vcs.Notice??""}
    };

    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        running=this;
        crewTable=AccessTools.Field(typeof(VcsCannonCrew),"crews").GetValue(null);
        findCrew=AccessTools.Method(crewTable.GetType(),"TryGetValue");
        action=Config.Bind("Probe","Gesture",0,"1 clicks only. 2 through 7 operate one handle or shell each.");
        resume=Config.Bind("Probe","Resume",0,"Release a held in-progress photograph by gesture number.");
        hooks=new Harmony("leo.vcs.cannon");
        foreach(var method in new[]{AccessTools.Method(typeof(VcsTailor),"Dress"),AccessTools.Method(typeof(CannonFinish),"Build")})
            hooks.Patch(method,prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(TimeAtlas)),
                postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(RecordAtlas)));
        hooks.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
        var input=new HarmonyMethod(typeof(VcsPeerTest),nameof(Controls));
        hooks.Patch(AccessTools.PropertyGetter(typeof(VcsView),"Blocked"),transpiler:input);
        hooks.Patch(AccessTools.Method(typeof(Vcs),"ReadInput"),transpiler:input);
        hooks.Patch(AccessTools.Method(typeof(VcsCannonLoad),"PollPointer"),
            transpiler:new HarmonyMethod(typeof(VcsPeerTest),nameof(DragControls)));
        hooks.Patch(AccessTools.Method(typeof(Spawner),"SpawnMissile",new[]{typeof(MissileDefinition),
            typeof(Vector3),typeof(Quaternion),typeof(Vector3),typeof(Unit),typeof(Unit)}),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Emission)));
        Application.logMessageReceived+=Log;
    }
    static void TimeAtlas(out long __state)=>__state=System.Diagnostics.Stopwatch.GetTimestamp();
    static void RecordAtlas(System.Reflection.MethodBase __originalMethod,long __state)
    {
        double ms=(System.Diagnostics.Stopwatch.GetTimestamp()-__state)*1000.0/System.Diagnostics.Stopwatch.Frequency;
        running.Logger.LogInfo($"ATLAS_COST {__originalMethod.DeclaringType.Name} mainMs={ms:F3}");
    }
    void OnDestroy()
    {
        Application.logMessageReceived-=Log;
        hooks?.UnpatchSelf();if(running==this)running=null;
    }
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        // Only trim optional hardpoint descriptions from the runner reply.
        if(type=="UtilityHelo1"&&__result.TryGetValue("sets",out var value)&&value is List<Dictionary<string,object>> rows)
            foreach(var row in rows)row.Remove("mounts");
    }
    void Log(string text,string trace,LogType kind)
    {
        if(stage<3||kind==LogType.Warning||kind==LogType.Log)return;
        if(faults++==0&&reason.Length==0)reason=text.Substring(0,Math.Min(132,text.Length));
    }
    static void Emission(MissileDefinition __0,Quaternion __2,Unit __5,Missile __result)
    {
        var q=running;
        if(!q||q.stage<3||!q.team||__0!=InfantryProjectiles.CannonShell||
            __5!=q.team.Vehicle||!__result||!__result.IsServer)return;
        q.emitted++;
        q.pitchAtLaunch=Mathf.Asin((__2*Vector3.forward).y)*Mathf.Rad2Deg;
        q.Logger.LogInfo($"Atlas shell {q.emitted} at {q.pitchAtLaunch:0.0} deg, gesture {q.gesture}, step {VcsCannonLoad.Step}");
    }
    // The isolated background profile has no OS focus. Keep all normal menu,
    // ownership, map, loading and pause checks. Drive aim with mouse deltas.
    static IEnumerable<CodeInstruction> Controls(IEnumerable<CodeInstruction> instructions)
    {
        var focus=AccessTools.PropertyGetter(typeof(Application),"isFocused");
        var raw=AccessTools.Method(typeof(Input),"GetAxisRaw");
        foreach(var op in instructions)
        {
            if(op.Calls(focus)){op.opcode=OpCodes.Ldc_I4_1;op.operand=null;}
            else if(op.Calls(raw))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Axis));
            yield return op;
        }
    }
    static float Axis(string name)
    {
        if(!running||running.stage<4||!running.Controlling||VcsKit.Slot!=2||VcsCannonLoad.Active)
            return Input.GetAxisRaw(name);
        float scale=Vcs.LookScale*VcsKit.Sensitivity(Vcs.Aim);
        // The Ibis is slightly left of the gun. Aim away from it into open sky.
        if(name=="Mouse X")return Mathf.Clamp(Mathf.DeltaAngle(Vcs.Yaw,12),-2,2)/scale;
        if(name=="Mouse Y")return Mathf.Clamp(-5-Vcs.Pitch,-1,1)*(Vcs.LookInverted?1:-1)/scale;
        return Input.GetAxisRaw(name);
    }

    // Only the reload pointer reads our per-frame synthetic left button.
    // The scenario drives actual fire, RMB, R and F8/F9 through the runner.
    static bool Send=>running&&running.inject;
    static Vector3 Pixel()=>Send?running.pointer:Input.mousePosition;
    static bool Press(int k)=>k==0&&Send?running.down:Input.GetMouseButtonDown(k);
    static bool Hold(int k)=>k==0&&Send?running.held:Input.GetMouseButton(k);
    static bool Lift(int k)=>k==0&&Send?running.up:Input.GetMouseButtonUp(k);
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

    static void Require(bool good,string message)
    {if(!good)throw new InvalidOperationException(message);}
    static bool Visible(Vector2 point)=>point.x>=1&&point.y>=1&&point.x<Screen.width-1&&point.y<Screen.height-1;
    static readonly string[] parts={"Vertical block","Spent rim","Unitary round","Unitary round","Unitary round","Vertical block"};
    void ObservePart()
    {
        Require(carriage&&carriage.gameObject.activeInHierarchy&&oldTube&&oldTube.forceRenderingOff,
            "The original carriage is missing or the fixed barrel is still visible");
        // These child names contain literal slashes. Reading the actual mesh
        // transforms independently catches a UI-only or disconnected reload.
        if(!part)return;
        var t=part.transform;
        if(!part.enabled||part.forceRenderingOff||!part.gameObject.activeInHierarchy)return;
        if(Vector3.Distance(t.localPosition,firstPosition)>.015f||Quaternion.Angle(t.localRotation,firstRotation)>4f)
            movingMask|=1<<completed;
    }
    void Gesture()
    {
        // LateUpdate prepares exactly one set of samples for the next input
        // frame. The game must grab the handle and detect release on its own.
        down=up=false;
        if(phase==0&&completed==1)
        {
            Require(!VcsCannonLoad.Dragging,"A manual drag was still active during ejection");
            if(VcsCannonLoad.Step==1)
            {
                ObservePart();return;
            }
            Require(VcsCannonLoad.Step==2&&(movingMask&2)!=0&&ammo==24,"No automatic case movement");
            completed=2;
            Logger.LogInfo("Atlas automatic ejection complete without an input");
        }
        if(phase==0)
        {
            if(action.Value==gesture||action.Value==0||!VcsCannonLoad.Focused)return;
            Require(action.Value==gesture+(gesture==2?2:1)&&gesture<7,"Skipped or repeated probe gesture");
            Require(VcsCannonLoad.Step==completed&&ammo==24&&!VcsCannonLoad.Ready,"Wrong start state for gesture");
            from=VcsCannonLoad.From;to=VcsCannonLoad.To;
            if(!Visible(from)||!Visible(to)||Vector2.Distance(from,to)<4f)
            {
                frameDelay+=Time.unscaledDeltaTime;
                Require(frameDelay<2f,$"Control outside the visible image or too short | {from} to {to}, step {completed}");
                return;
            }
            if(frameDelay<.18f){frameDelay+=Time.unscaledDeltaTime;return;}
            gesture=action.Value;frameDelay=0;
            part=carriage.GetComponentsInChildren<MeshRenderer>(true)
                .FirstOrDefault(r=>r.name=="VCS / 120 / "+parts[completed]&&r.gameObject.activeInHierarchy);
            Require(part,"Missing moving mesh for "+parts[completed]);
            firstPosition=part.transform.localPosition;firstRotation=part.transform.localRotation;
            ObservePart();
            // Approach the part from behind and well off its centreline.
            var direction=(to-from).normalized;
            var sideways=new Vector2(-direction.y,direction.x);
            var original=from;
            for(int i=0;i<4;i++)
            {
                var shift=(-direction*(i<2?.205f:.11f)+sideways*(i%2==0?.106f:-.106f))*Screen.height;
                if(!Visible(from+shift)||!Visible(to+shift))continue;
                from+=shift;to+=shift;break;
            }
            Require((from-original).magnitude>Screen.height*.12f,"Test needs an off-centre grab");
            Logger.LogInfo($"OFFSET_GRAB step={completed} offset={(from-original).magnitude:F1} height={Screen.height}");
            Logger.LogInfo($"Atlas gesture {gesture} at {Screen.width} x {Screen.height}, {from} to {to}, step {completed}");
            inject=true;held=false;pointer=from;phase=1;return;
        }
        if(phase==1)
        {
            down=held=true;phase=2;gestureTime=0;return;
        }
        if(phase==2)
        {
            Require(VcsCannonLoad.Dragging,"Press failed to pick up control "+gesture);
            phase=3;
        }
        if(phase==3)
        {
            if(gesture!=1&&VcsCannonLoad.Step==completed&&VcsCannonLoad.Dragging)
            {
                var p=VcsCannonLoad.Progress;
                if(p>.07f&&p<.92f)
                {
                    partialSamples++;
                    dragMask|=1<<completed;
                    ObservePart();
                }
                // Pause only the synthetic mouse in the middle of placing and
                // pushing the round. The camera, hands, soldiers and gun keep moving.
                if((gesture==5||gesture==6)&&resume.Value<gesture&&p>=.4f&&p<.85f)
                {paused=true;return;}
                paused=false;
                if(gestureTime<.68f)
                {
                    gestureTime+=Mathf.Min(.04f,Time.unscaledDeltaTime);
                    pointer=Vector2.Lerp(from,to,Mathf.SmoothStep(0,1,gestureTime/.62f));
                    return;
                }
            }
            paused=held=false;up=true;phase=4;return;
        }
        if(phase==4){inject=false;phase=5;frameDelay=0;return;}
        frameDelay+=Time.unscaledDeltaTime;
        if(frameDelay<.18f)return;
        Require(!VcsCannonLoad.Dragging,"Control stuck after button release");
        if(gesture==1)
        {
            Require(VcsCannonLoad.Focused&&VcsCannonLoad.Step==0&&VcsCannonLoad.Progress<.05f&&
                !VcsCannonLoad.Ready&&ammo==24&&emitted==1,"Bare click advanced the chamber");
            clicked=true;
        }
        else
        {
            if(VcsCannonLoad.Step==completed&&frameDelay<2)return;
            Require((dragMask&(1<<completed))!=0,"Skipped intermediate movement on step "+completed);
            Require((movingMask&(1<<completed))!=0,"The physical part failed to move on step "+completed);
            Require(VcsCannonLoad.Step==completed+1||completed==5&&(VcsCannonLoad.Step==7||VcsCannonLoad.Ready),
                $"Gesture {gesture} advanced from {completed} to {VcsCannonLoad.Step}, progress {VcsCannonLoad.Progress:0.00}");
            completed++;
            if(completed==1)
            {
                part=carriage.GetComponentsInChildren<MeshRenderer>(true)
                    .FirstOrDefault(r=>r.name=="VCS / 120 / Spent rim");
                Require(part,"Missing ejecting stub");firstPosition=part.transform.localPosition;firstRotation=part.transform.localRotation;
            }
        }
        frameDelay=0;phase=0;
    }

    // Sample the real animated crew in LateUpdate with a disabled lens.
    // No rendering, camera movement, gun movement or actor writes.
    int clearanceSamples;
    void CheckClearance()
    {
        if(clearanceSamples>0||readyCrew<1||!VcsCannonLoad.Focused)return;
        var m=VcsCannonCrew.Helper(gunner,0)??VcsCannonCrew.Helper(gunner,1);
        var pose=m.Part.GetComponent<SoldierAppearance>();
        if(!pose||!pose.visual||!pose.headBone||!pose.pelvisBone)return;
        var meshes=pose.visual.GetComponentsInChildren<Renderer>(false).Where(r=>r.enabled&&
            !r.forceRenderingOff&&r.shadowCastingMode!=UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly).ToArray();
        if(meshes.Length==0)return;
        var prior=meshes.Select(r=>r.shadowCastingMode).ToArray();
        var go=new GameObject("Clearance probe");
        go.SetActive(false);
        var lens=go.AddComponent<Camera>();lens.enabled=false;
        var mask=new ReloadClearance();
        try
        {
            foreach(var center in new[]{pose.headBone.position+Vector3.up*.12f,
                Vector3.Lerp(pose.pelvisBone.position,pose.headBone.position,.6f)})
            for(int yaw=0;yaw<360;yaw+=45)
            foreach(int tilt in new[]{-32,0,32})
            {
                go.transform.rotation=Quaternion.Euler(tilt,yaw,0);
                foreach(bool near in new[]{true,false})
                {
                    go.transform.position=center-go.transform.forward*(near?.31f:1.75f);
                    try
                    {
                        mask.Mask(lens,team,gunner);
                        bool covered=meshes.Any(r=>r.forceRenderingOff||
                            r.shadowCastingMode==UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly);
                        Require(near==covered,"Incorrect crew clearance at "+yaw+" / "+tilt);
                    }
                    finally{mask.Restore();}
                    for(int i=0;i<meshes.Length;i++)
                        Require(!meshes[i].forceRenderingOff&&meshes[i].shadowCastingMode==prior[i],
                            "Crew renderer did not restore");
                    clearanceSamples++;
                }
            }
        }
        finally{UnityEngine.Object.Destroy(go);}
        Logger.LogInfo("Crew camera checks and restores passed "+clearanceSamples);
    }

    void ObserveCrew()
    {
        int present=0,arrived=0;
        Member prior=null;
        for(int i=1;i<members.Length;i++)
        {
            var m=members[i];
            if(!m.Part||m.Part.hitPoints<=0||m.Model==null||m.Model.Dead)continue;
            var here=m.Part.transform.position.ToGlobalPosition();
            float delta=ParaFlight.Horizontal(here-last[i]).magnitude;
            if(delta>.001f&&delta<.45f)movedFrames[i]++;
            last[i]=here;
        }
        for(int role=0;role<2;role++)
        {
            var m=VcsCannonCrew.Helper(gunner,role);
            if(m==null)continue;
            int i=Array.IndexOf(members,m);
            Require(i>0&&m!=prior&&m.Owner==team&&m.Part&&m.Part.hitPoints>0&&m.Model!=null&&
                !m.Model.Dead&&VcsMotor.Driver(m)==null,"Helper was not a distinct living AI member");
            prior=m;
            if(Vector3.Distance(m.Part.transform.position,gunner.Part.transform.position)>3.5f)continue;
            present++;
            float distance=ParaFlight.Horizontal(last[i]-start[i]).magnitude;
            if(distance>.3f&&movedFrames[i]>=3)
            {
                arrived++;walked=Mathf.Max(walked,distance);
            }
        }
        readyCrew=Mathf.Min(present,VcsCannonCrew.Ready(gunner));
        peakCrew=Mathf.Max(peakCrew,readyCrew);
        walkers=Mathf.Max(walkers,arrived);
    }

    void LateUpdate()
    {
        if(!running||errors!=0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try{Observe();}
        catch(Exception ex)
        {
            inject=down=held=up=false;errors++;
            reason=ex.GetBaseException().Message;Logger.LogError(ex);
        }
    }
    void Observe()
    {
        if(!GameManager.GetLocalPlayer<Player>(out var player)||!player.HQ||!player.Aircraft)return;
        if(stage==0)
        {
            if(!player.Aircraft.IsLanded()||player.Aircraft.rb.linearVelocity.sqrMagnitude>4||!DynamicMap.i)return;
            team=Squad.Live.FirstOrDefault(x=>x&&x.Initialized&&x.Spec.Key=="CANNON120"&&SquadOwnership.CanCommand(x,player));
            if(!team||VcsRules.Leader(team)!=0||team.Members[0].Role!=Role.Mortar)return;
            original=player.Aircraft;owner=team.CommandOwner;gunner=team.Members[0];
            gun=gunner.Weapon as Gun;
            Require(gun&&CannonRules.IsGun(gun)&&CannonRules.IsLauncher(gunner),"Actual native cannon and launcher missing");
            NavigationPolicy.Hold(team);parkedAt=Time.time;stage=1;
        }
        if(stage==1&&Time.time-parkedAt>2&&Deployed)
        {DynamicMap.i.Maximize();parkedAt=Time.time;stage=2;}
        if(stage==2&&Time.time-parkedAt>.55f)
        {
            DynamicMap.i.UnselectAll();DynamicMap.i.SelectIcon(team.Vehicle);
            if(!NativeInfantryPage.Selection(DynamicMap.i).Contains(team))return;
            members=team.Members.ToArray();
            Require(members.Length==8&&team.AliveCount==8,"Expected one full Atlas team");
            carriage=gunner.Part.transform.Find("120mm field gun");
            Require(carriage,"No deployed field gun model");
            oldTube=carriage.Find("Elevating120mm barrel/120mm cannon").GetComponent<Renderer>();
            oldHidden=oldTube.forceRenderingOff;
            start=members.Select(m=>m.Part.transform.position.ToGlobalPosition()).ToArray();
            last=start.ToArray();movedFrames=new int[members.Length];stage=3;
        }
        if(stage<3)return;
        retained&=team&&team.CommandOwner==owner&&player.Aircraft==original&&team.AliveCount==8&&
            members.SequenceEqual(team.Members)&&gunner.Weapon==gun&&SquadOwnership.CanCommand(team,player);
        ammo=SquadSupply.GunAmmo(gun);missiles=ShortAT.Remaining(gunner.Secondary);
        if(stage==3&&Controlling&&Deployed)stage=4;
        if(stage<4)return;
        stable=AimStable?stable+Mathf.Min(.06f,Time.deltaTime):0;
        if(Controlling)
        {
            pull.Observe("Atlas");ObserveCrew();CheckClearance();Gesture();
            finished|=completed==6&&!VcsCannonLoad.Active&&VcsCannonLoad.Ready&&ammo==24&&emitted==1;
        }
        if(!VcsView.Active&&!VcsLink.Local&&!VcsLink.Pending&&emitted==2&&finished)
        {
            var c=CameraStateManager.i;
            restored=c&&c.followingUnit==original&&(c.currentState==c.cockpitState||c.currentState==c.chaseState)&&
                !VcsVehicle.Active&&!VcsVehicle.Pending&&!VcsCannonLoad.Active&&ClearOfCrew&&retained&&
                members.All(m=>VcsMotor.Driver(m)==null)&&!DynamicMap.mapMaximized&&
                oldTube&&oldTube.forceRenderingOff==oldHidden;
        }
    }
}
