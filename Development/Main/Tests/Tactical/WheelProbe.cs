using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;

// Standalone NO Agentic fixture. The runner does not supply a gamepad.
// Feed only LB and stick inputs to the actual wheel and turn the soldier
// toward the requested point. Orders, timers, movement and fire stay live.
[BepInPlugin("leo.vcs.wheel","VCS wheel and route probe","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    static VcsPeerTest current;
    Harmony hooks;
    ConfigEntry<int> step;
    Squad team;
    Aircraft parked;
    FactionHQ own,hostile;
    Unit tank;
    GameObject barrier;
    int leader,stage,errors,ammo,press,choice,frame,uses;
    float parkedSince,retryTake,began,nextReport,heldSince,duration,maxDrift,progress;
    GlobalPosition start,paused,aim,goal,coverStart;
    GlobalPosition[] original;
    uint token,revision;
    ulong owner;
    bool testFollow,followStarted,followInterrupted,followRestored;
    bool held,picked,first,queueIntact,emptySafe,resumed,overrode,assault,secured,defend,defended,
        friendlySafe,holdSafe,contact,watchContact,stopped,cover,protectedPose,restored,changed;
    string notice="",reason="",prior="";

    Member Me=>team?team.Members[leader]:null;
    bool Ground=>team&&VcsLink.Local==team&&VcsLink.Index==leader&&team.Mode==SquadMode.Ground&&VcsMotor.Driver(Me)!=null;
    VcsSquadTactics.Team Orders=>team?VcsSquadTactics.Find(team):null;
    int Ammo=>team?team.Members.Sum(m=>m.Weapon is Gun g&&g?g.GetAmmoTotal():0):0;
    float Gap(GlobalPosition a,GlobalPosition b)=>ParaFlight.Horizontal(a-b).magnitude;
    GlobalPosition Here=>team.transform.position.ToGlobalPosition();
    bool Matches()
    {
        if(team.GroundOrderRevision!=revision||!team.HasDestination||MapRoutes.Count(team)!=2)return false;
        var points=MapRoutes.Pending(team);
        return points.Length==2&&Gap(original[0],points[0])<.2f&&Gap(original[1],points[1])<.2f;
    }

    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        current=this;
        step=Config.Bind("Probe","Step",0,"1 start route, 2 release, 3 test follow during suppression");
        hooks=new Harmony("leo.vcs.wheel");
        hooks.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
        var input=new HarmonyMethod(typeof(VcsPeerTest),nameof(AllowFrameworkKeys));
        hooks.Patch(AccessTools.PropertyGetter(typeof(VcsView),"Blocked"),transpiler:input);
        hooks.Patch(AccessTools.Method(typeof(VcsTactical),"Inputs"),transpiler:input);
        hooks.Patch(AccessTools.Method(typeof(VcsPad),"Tick"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Pad)));
    }
    void OnDestroy()
    {
        current=null;hooks?.UnpatchSelf();
        if(barrier)Destroy(barrier);
    }
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        if(type=="UtilityHelo1"&&__result.TryGetValue("sets",out var value)&&value is List<Dictionary<string,object>> rows)
            foreach(var row in rows)row.Remove("mounts");
    }
    static IEnumerable<CodeInstruction> AllowFrameworkKeys(IEnumerable<CodeInstruction> instructions)
    {
        var focused=AccessTools.PropertyGetter(typeof(Application),"isFocused");
        foreach(var op in instructions)
        {
            if(op.Calls(focused)){op.opcode=OpCodes.Ldc_I4_1;op.operand=null;}
            yield return op;
        }
    }
    static void Pad()
    {
        var q=current;
        if(!q||!q.held)return;
        float angle=q.choice*Mathf.PI/5f;
        VcsTactical.Pad(true,new Vector2(Mathf.Sin(angle),Mathf.Cos(angle)),false,false,false,false);
    }
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"followStarted",followStarted},{"followInterrupted",followInterrupted},{"followRestored",followRestored},
        {"menu",VcsTransport.Menu},{"wheel",VcsTactical.Open},{"fireBlocked",team&&team.HoldFire},
        {"stage",stage},{"controlled",Ground},{"uses",uses},{"queue",original?.Length??0},{"area",first},
        {"queueIntact",queueIntact},{"emptySafe",emptySafe},{"resumed",resumed},{"maxDrift",maxDrift},
        {"duration",duration},{"progress",progress},{"override",overrode},{"assault",assault},{"secured",secured},
        {"defend",defend},{"defended",defended},{"friendlySafe",friendlySafe},{"holdSafe",holdSafe},
        {"contact",contact},{"watchContact",watchContact},{"stopped",stopped},{"cover",cover},
        {"pose",protectedPose},{"restored",restored},{"changed",changed},{"notice",notice},
        {"errors",errors},{"reason",reason}
    };
    void Check(bool ok,string detail){if(!ok)throw new Exception(detail+" / "+(Vcs.Notice??""));}
    Vector3 Eye=>Me.Part.transform.position+Vector3.up*1.62f;
    void Face(GlobalPosition p)
    {
        var rot=Quaternion.LookRotation(p.ToLocalPosition()-Eye).eulerAngles;
        Vcs.Yaw=rot.y;Vcs.Pitch=Mathf.DeltaAngle(0,rot.x);
    }
    GlobalPosition Floor(Vector3 desired)
    {
        if(!WalkSurface.GroundNear(desired,team.Vehicle,null,.04f,4f,4f,out var floor))
            throw new Exception("No test ground near "+desired.ToGlobalPosition());
        return floor.ToGlobalPosition();
    }
    void Route()
    {
        start=Here;
        foreach(int distance in new[]{36,68})
        {
            var p=Floor(start.ToLocalPosition()+Vector3.back*distance);
            MapOrderReceipt.Send(MapOrderReceipt.Route(MapOrderReceipt.NextId(),new[]{team},p,distance!=36));
        }
        original=MapRoutes.Pending(team);revision=team.GroundOrderRevision;
        Check(original.Length==2&&team.HasDestination,"Native route not queued");
        ammo=Ammo;
    }
    void Begin(TacticalTask action,GlobalPosition point)
    {
        aim=point;choice=action==TacticalTask.HoldFire?8:action==TacticalTask.Transport?9:(int)action;began=Time.time;press=1;
        Face(aim);
    }
    // Return true after the normal cursor, hold threshold and release
    // have issued a real tactical command. Read the actual projected mark.
    bool Issued(bool requireMark=true)
    {
        Face(aim);
        if(press==1&&Time.time-began>.25f){held=true;press=2;}
        if(press==2&&VcsTactical.Open&&VcsTactical.Selected==choice&&!(stage==30&&step.Value==4))
        {
            Check(!requireMark||VcsTactical.HasMark,"No ground or contact under the sight");
            picked=VcsTactical.AimingTarget;
            goal=(GlobalPosition)AccessTools.Field(typeof(VcsTactical),"mark").GetValue(null);
            frame=Time.frameCount;held=false;press=3;
        }
        if(press!=3||Time.frameCount<=frame||VcsTactical.Open)return false;
        press=0;uses++;notice=Vcs.Notice??"";
        Logger.LogInfo("Wheel "+(TacticalTask)choice+"  unit "+picked+"  "+notice);
        return true;
    }
    // Negative tests attempt exactly the untrusted target substitution a
    // host must reject. No order handler, receipt or target check is patched.
    void Direct(Unit target,TacticalTask action)
    {
        AccessTools.Field(typeof(VcsTactical),"hover").SetValue(null,target);
        AccessTools.Method(typeof(VcsTactical),"Send").Invoke(null,new object[]{team,action});
        notice=Vcs.Notice??"";
    }
    void Tank()
    {
        var point=Floor(team.transform.position+Vector3.back*116f).ToLocalPosition();
        var prefab=Encyclopedia.i.vehicles.First(x=>x&&x.jsonKey=="MBT1").unitPrefab;
        tank=Spawner.i.SpawnVehicle(prefab,(point+Vector3.up*.12f).ToGlobalPosition(),Quaternion.identity,Vector3.zero,hostile,"Test armor",1,true,null);
        Check(tank,"Could not stage a stationary test contact");
        tank.HQ.Value=hostile;
        if(!tank.persistentID.TryGetUnit(out var unit)||unit!=tank)
            UnitRegistry.persistentUnitLookup[tank.persistentID]=new PersistentUnit(tank,tank.persistentID);
        foreach(var turret in tank.GetComponentsInChildren<Turret>(true))turret.enabled=false;
        // A disabled turret does not stop a native vehicle driver. Keep
        // this target on its pad while the watch and cover orders run.
        foreach(var body in tank.GetComponentsInChildren<Rigidbody>(true))body.constraints=RigidbodyConstraints.FreezeAll;
        Physics.SyncTransforms();
        var report=new TrackingInfo(tank);
        report.UpdateInfo(tank.transform.position.ToGlobalPosition());report.lastSpottedTime=Time.timeSinceLevelLoad;
        own.trackingDatabase[tank.persistentID]=report;NativeContacts.Reset();
        aim=RocketFireControl.TargetPoint(tank).ToGlobalPosition();Face(aim);began=Time.time;
    }
    GlobalPosition WatchPoint()
    {
        Check(tank&&!tank.disabled,"Stationary target lost before ground selection");
        var at=tank.transform.position;
        // Pick bare terrain outside the reticle's 21-pixel contact cone.
        // A low-angle glance over the runway may hit a nearer terrain seam.
        // Validate the actual sight line before moving the stick.
        var eye=VcsView.Camera.transform.position;
        foreach(float offset in new[]{13f,-13f,17f,-17f,21f,-21f})
        foreach(float toward in new[]{6f,12f,0f})
        {
            var mark=Floor(at+Vector3.right*offset+Vector3.forward*toward).ToLocalPosition();
            var ray=mark-eye;
            var hits=Physics.RaycastAll(eye,ray.normalized,ray.magnitude+38f,ShotPath.PhysicalMask,QueryTriggerInteraction.Ignore);
            var first=hits.Where(h=>WalkSurface.Owner(h.collider)!=team.Vehicle).OrderBy(h=>h.distance).FirstOrDefault();
            if(!first.collider||WalkSurface.Owner(first.collider)||first.normal.y<.5f||
               ParaFlight.Horizontal(first.point-at).sqrMagnitude>24f*24f)continue;
            return mark.ToGlobalPosition();
        }
        throw new Exception("No verified ground mark near the test target");
    }
    void ReportWatch()
    {
        if(!tank){Logger.LogInfo("Wheel watch target gone");return;}
        int visible=0,armed=0;
        var point=RocketFireControl.TargetPoint(tank);
        foreach(var m in team.Members)
        {
            if(m==Me||m.Model.Dead||m.Part.hitPoints<=0||VcsMedical.Down(m)||FieldOperators.Detached(m))continue;
            var eye=m.Part.transform.position+Vector3.up*(m.CombatProne?.37f:1.45f);
            if(!ShotPath.Segment(eye,point,team.Vehicle,tank)||VcsGrenades.Blocked(eye,point))continue;
            visible++;
            if(m.Turret&&m.Turret.enabled&&m.Role!=Role.Mortar&&m.Weapon is Gun&&
               F.Get<WeaponStation>(m.Turret,"currentWeaponStation")!=null)armed++;
        }
        bool known=own.TryGetKnownPosition(tank,out var report);
        var delta=report-Orders.Sector;
        Logger.LogInfo("Wheel watch mark "+Orders.Sector+"  aim "+aim+"  contact "+report+
            "  gap "+ParaFlight.Horizontal(delta).magnitude+"  vertical "+delta.y+
            "  listed "+NativeContacts.For(own).Contains(tank)+"  known "+known+
            "  disabled "+tank.disabled+"  visibility "+tank.GetVisibility()+"  visible "+visible+"  armed "+armed);
    }
    void Wall()
    {
        coverStart=Here;
        barrier=GameObject.CreatePrimitive(PrimitiveType.Cube);
        barrier.name="Test concrete shield";
        barrier.transform.position=Floor(team.transform.position+Vector3.back*7f).ToLocalPosition()+Vector3.up*1.32f;
        barrier.transform.localScale=new Vector3(14f,2.7f,1f);
        barrier.layer=LayerMask.NameToLayer("Default");Physics.SyncTransforms();
    }
    void LateUpdate()
    {
        if(hooks==null||errors!=0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try
        {
            if(!GameManager.GetLocalPlayer<Player>(out var player)||player?.HQ==null)return;
            if(stage==0)
            {
                if(!player.Aircraft||!player.Aircraft.IsLanded()||player.Aircraft.rb.velocity.sqrMagnitude>.8f)
                {parkedSince=0;return;}
                if(parkedSince==0)parkedSince=Time.time;
                if(Time.time-parkedSince<1.6f||!CameraStateManager.i)return;
                own=player.HQ;
                hostile=MissionManager.CurrentMission.airbases.Where(b=>b!=null&&b.Airbase).Select(b=>b.Airbase.CurrentHQ).FirstOrDefault(h=>h&&h!=own);
                if(!hostile)return;
                team=Squad.Live.FirstOrDefault(x=>x&&x.Initialized&&x.Server&&x.Spec.Key=="STANDARD_SQUAD"&&SquadOwnership.CanCommand(x,player));
                if(!team||team.Mode!=SquadMode.Ground||(leader=VcsRules.Leader(team))<0)return;
                parked=player.Aircraft;owner=team.CommandOwner;
                NavigationPolicy.Hold(team);stage=1;
            }
            if(stage==1&&!VcsLink.Local&&Time.time>=retryTake&&player.Aircraft==parked&&VcsLink.CanEnter(player))
            {VcsLink.Take(team,leader);retryTake=Time.time+.45f;}
            if(stage>=2&&stage!=19&&stage!=36)changed|=!Ground||team.CommandOwner!=owner||VcsLink.Assignment(team)!=token;
            if(stage==1&&step.Value==4&&Ground)
            {
                token=VcsLink.Assignment(team);team.HoldFire=false;
                Begin(TacticalTask.HoldFire,Eye.ToGlobalPosition()+Vector3.forward*18);
                stage=30;
            }
            else if(stage==30&&Issued(false))
            {
                Check(team.HoldFire,"Wheel failed hold fire");
                stage=31;
            }
            else if(stage==31&&step.Value==5)
            {
                Begin(TacticalTask.HoldFire,aim);stage=32;
            }
            else if(stage==32&&Issued(false))
            {
                Check(!team.HoldFire,"Wheel did not restore weapons free");stage=33;
            }
            else if(stage==33&&step.Value==6)
            {
                Begin(TacticalTask.Transport,aim);stage=34;
            }
            else if(stage==34&&Issued(false))
            {
                Check(VcsTransport.Menu,"Transport desk did not open");stage=35;
            }
            else if(stage==35&&step.Value==7)
            {
                AccessTools.Method(typeof(VcsTransport),"Close").Invoke(null,null);
                Check(!VcsTransport.Menu,"Transport desk remained open");
                VcsLink.Release();stage=36;
            }
            else if(stage==36&&!VcsView.Active)
            {
                restored=!VcsLink.Local&&VcsLink.Assignment(team)==0&&team.Members.All(m=>VcsMotor.Driver(m)==null)&&
                    team.CommandOwner==owner&&player.Aircraft==parked&&!changed;
            }
            else if(stage==1&&(step.Value==1||step.Value==3)&&Ground)
            {
                Check(VcsFollow.Active(team),"Taking the leader did not activate follow");
                testFollow=step.Value==3;
                token=VcsLink.Assignment(team);team.HoldFire=false;
                Direct(parked,TacticalTask.Suppress);
                friendlySafe=Orders?.Suppress!=true&&notice.Contains("lost or obscured");
                Check(friendlySafe,"A friendly designation was not rejected by the host");
                Route();stage=2;
            }
            else if(stage==2&&Gap(start,Here)>1)
            {
                Check(!VcsFollow.Active(team)&&Matches(),"New map route did not override automatic follow");
                Begin(TacticalTask.Suppress,Floor(start.ToLocalPosition()+Vector3.back*24));stage=3;
            }
            else if(stage==3&&Issued())
            {
                var t=Orders;
                first=t!=null&&t.Suppress&&!t.Target&&!picked&&Matches();
                Check(first,"Area command replaced route or selected an unexpected target");
                heldSince=Time.time;paused=Here;stage=4;
                if(testFollow)
                {
                    VcsFollow.Toggle(team);
                    followStarted=VcsFollow.Active(team)&&MapRoutes.Count(team)==0;
                    Check(followStarted,"Follow did not set aside the original map route");stage=20;
                }
            }
            else if(stage==20&&!Orders.Suppress)
            {
                duration=Time.time-heldSince;
                followInterrupted=VcsFollow.Active(team)&&duration<1.25f;
                Check(followInterrupted,"Switching to follow did not interrupt the combat pause promptly");
                VcsFollow.Toggle(team);revision=team.GroundOrderRevision;
                followRestored=!VcsFollow.Active(team)&&Matches();
                Check(followRestored,"Second follow toggle lost a saved waypoint");stage=21;
            }
            else if(stage==21&&(progress=Gap(paused,Here))>2.2f&&Matches())
            {
                resumed=true;
                if(step.Value==2){VcsLink.Release();stage=19;}
            }
            else if(stage==4)
            {
                Check(Matches(),"Waypoint queue changed during a temporary fire pause");
                if(Orders.Suppress)
                {
                    maxDrift=Mathf.Max(maxDrift,Gap(paused,Here));
                    Check(!Orders.Target&&Ammo==ammo,"Empty ground triggered an engagement");
                    if(Time.time-heldSince>13.5f&&maxDrift<.65f)queueIntact=emptySafe=true;
                }
                else
                {
                    duration=Time.time-heldSince;
                    Check(duration>15f&&duration<17.3f&&queueIntact,"Fire pause expired early, late or moved the squad");
                    stage=5;
                }
            }
            else if(stage==5&&(progress=Gap(paused,Here))>2.2f&&Matches())
            {
                resumed=true;
                Begin(TacticalTask.Suppress,Floor(start.ToLocalPosition()+Vector3.back*24));stage=6;
            }
            else if(stage==6&&Issued())
            {
                Check(Orders.Suppress&&Matches(),"Second temporary pause did not start");
                Begin(TacticalTask.Assault,Floor(start.ToLocalPosition()+new Vector3(-3,0,-15)));stage=7;
            }
            else if(stage==7&&Issued())
            {
                overrode=!Orders.Suppress&&MapRoutes.Count(team)==1&&team.GroundOrderRevision!=revision;
                assault=overrode&&Orders.Posture==VcsSquadTactics.Form.Assault&&team.HasDestination;
                Check(assault,"Assault did not supersede the watched area and both waypoints");stage=8;
            }
            else if(stage==8&&!team.HasDestination&&Orders.Posture==VcsSquadTactics.Form.Defend&&
                Orders.Posts!=null&&Gap(Here,goal)<3)
            {
                secured=true;
                Begin(TacticalTask.Defend,Floor(start.ToLocalPosition()+new Vector3(-13,0,-9)));stage=9;
            }
            else if(stage==9&&Issued())
            {
                defend=Orders.Posture==VcsSquadTactics.Form.Defend&&team.HasDestination&&MapRoutes.Count(team)==1;
                Check(defend,"Defend did not route to the selected point");stage=10;
            }
            else if(stage==10&&!team.HasDestination&&Orders.Posts!=null&&Gap(Here,goal)<3)
            {
                defended=Orders.Posture==VcsSquadTactics.Form.Defend&&Orders.Posts.Length==team.Members.Length;
                team.HoldFire=true;ammo=Ammo;Tank();stage=11;
            }
            else if(stage==11)
            {
                Face(aim);
                if(Time.time-began>.5f&&VcsRecon.Sighted(Me,VcsMotor.Driver(Me),tank,out _))
                {
                    Direct(tank,TacticalTask.Suppress);
                    holdSafe=!Orders.Suppress&&notice.Contains("weapons free")&&Ammo==ammo;
                    Check(holdSafe,"Hold fire did not veto a valid contact");
                    team.HoldFire=false;
                    Begin(TacticalTask.Suppress,RocketFireControl.TargetPoint(tank).ToGlobalPosition());stage=12;
                }
            }
            else if(stage==12&&Issued())
            {
                contact=picked&&Orders.Suppress&&Orders.Target==tank;
                Check(contact,"Contact suppress did not retain the selected enemy");team.HoldFire=true;stage=13;
            }
            else if(stage==13&&!Orders.Suppress)
            {
                stopped=true;team.HoldFire=false;
                Begin(TacticalTask.Suppress,WatchPoint());stage=14;
            }
            else if(stage==14&&Issued())
            {
                Check(!picked&&Orders.Suppress,"Ground watch unexpectedly picked a direct contact");stage=15;
            }
            else if(stage==15&&Orders.Target==tank)
            {
                watchContact=true;team.HoldFire=true;
                aim=RocketFireControl.TargetPoint(tank).ToGlobalPosition();Face(aim);stage=16;
            }
            else if(stage==16)
            {
                Face(aim);
                if(!Orders.Suppress&&VcsRecon.Sighted(Me,VcsMotor.Driver(Me),tank,out _))
                {
                    Direct(tank,TacticalTask.Designate);
                    Check(Orders.Target==tank&&!Orders.Suppress,"Failed to share a priority contact under hold fire");
                    Wall();
                    Begin(TacticalTask.Cover,(Eye+new Vector3(20,8,2)).ToGlobalPosition());stage=17;
                }
            }
            else if(stage==17&&Issued(false))
            {
                cover=Orders.Posture==VcsSquadTactics.Form.Cover&&Orders.Posts!=null&&!team.HasDestination;
                Check(cover,"No posts assigned beside a verified shelter");stage=18;
            }
            else if(stage==18)
            {
                protectedPose|=team.Members.Any(m=>m!=Me&&m.CoverPose!=null&&
                    Vector3.Distance(m.Part.transform.position,Orders.Posts[m.RuntimeIndex].ToLocalPosition())<.7f)&&
                    Gap(Here,coverStart)<1;
                if(protectedPose&&step.Value==2){VcsLink.Release();stage=19;}
            }
            else if(stage==19&&!VcsLink.Local&&!VcsView.Active)
                restored=VcsLink.Assignment(team)==0&&team.Members.All(m=>VcsMotor.Driver(m)==null)&&
                    team.CommandOwner==owner&&player.Aircraft==parked&&!changed&&(testFollow?Matches():team.HoldFire);
            var state=stage+"  "+Orders?.Posture+"  "+Orders?.Suppress+"  "+MapRoutes.Count(team);
            if(prior!=state||Time.time>nextReport)
            {
                prior=state;nextReport=Time.time+3;
                if(stage==15||stage==16)ReportWatch();
                Logger.LogInfo("Wheel "+state+"  speed "+team.WalkingSpeed+"  slot "+VcsTactical.Selected+
                    "  press "+press+"  has target "+(Orders?.Target!=null)+"  drift "+maxDrift+"  "+notice);
            }
        }
        catch(Exception ex){errors++;held=false;reason=ex.GetBaseException().Message;Logger.LogError(ex);}
    }
}
