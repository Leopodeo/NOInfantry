using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;

// Private single-player fixture. The COIN, rifle, faction tracks, smoke volume
// and rendered lead marker are real. The flight path, reports and camera
// pursuit are repeatable test inputs, with RMB and F9 supplied by Agentic.
[BepInPlugin("leo.vcs.lead","VCS | Moving Cricket display test","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    const float Radius=405,Speed=134;
    static VcsPeerTest self;
    Harmony hooks;
    ConfigEntry<int> step;
    PropertyInfo tracked,leadPoint;
    Squad team;
    Member gunner;
    Gun gun;
    ulong owner;
    FactionHQ own,hostile;
    Aircraft cricket;
    Rigidbody[] bodies;
    GlobalPosition centre,initial,offAxisStart;
    PersistentID contact;
    object cloud;
    bool previousHold,coincident;
    int protectedHits,crewHits,ignoredReports,forgets;
    float coincidentPixels;
    int stage,action=-1,errors,frame=-1,frames,losses,passSamples,bridgeSamples;
    float parkedSince,retry,started,stable,last,held,minOffset=1,maxCue,maxDrift,metres,velocity,reportAt;
    bool reported,hip,acquired,retained,away,reacquired,released,repressed,removed,returned,obscured,clear,dead,restored;
    string sample="",reason="";
    bool Control=>team&&VcsLink.Local==team&&VcsView.Active&&VcsLink.Index==0&&team.Mode==SquadMode.Ground&&
        team.Members[0]==gunner&&VcsMotor.Driver(gunner)!=null;
    bool Active=>stage==2&&errors==0&&Control;
    void Awake()
    {
        VcsCaptureFrame.Attach(gameObject);
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        self=this;
        step=Config.Bind("Probe","Step",0,"0 acquire, 1 lead, 2 turn, 3 return, 4 drop, 5 report, 6 smoke, 7 clear, 8 disable, 9 zero sway");
        tracked=AccessTools.Property(typeof(VcsBearing),"Tracked");
        leadPoint=AccessTools.Property(typeof(VcsBearing),"LeadPoint");
        hooks=new Harmony("leo.vcs.lead");
        hooks.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
        // The only protected actor is the empty COIN created by this probe.
        // Leave its collision, weapon, sight, visibility and smoke logic intact.
        hooks.Patch(AccessTools.Method(typeof(UnitPart),"TakeDamage"),
            prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(ProtectAircraft)));
        // Pilots have a separate damageable path from the hull. A dead
        // pilot would invalidate the privately flown target before step 8.
        hooks.Patch(AccessTools.Method(typeof(Pilot),"ApplyDamage"),
            prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(ProtectCrew)));
        hooks.Patch(AccessTools.Method(typeof(FactionHQ),"RpcUpdateTrackingInfo"),
            prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(PauseContact)));
        var input=new HarmonyMethod(typeof(VcsPeerTest),nameof(AllowFrameworkKeys));
        hooks.Patch(AccessTools.PropertyGetter(typeof(VcsView),"Blocked"),transpiler:input);
        hooks.Patch(AccessTools.Method(typeof(Vcs),"ReadInput"),prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Point)),transpiler:input);
        hooks.Patch(AccessTools.Method(typeof(VcsDatalink),"Draw"),
            prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Report)),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Observe)));
    }
    void OnDestroy()
    {
        if(own)own.onForgetUnit-=Forgotten;
        if(cricket)cricket.onDisableUnit-=Disabled;
        self=null;hooks?.UnpatchSelf();
    }
    void Forgotten(PersistentID id){if(id==contact&&action==4)forgets++;}
    static bool ProtectAircraft(UnitPart __instance)
    {
        var test=self;
        if(!test||!test.cricket||__instance.parentUnit!=test.cricket||test.action==8)return true;
        test.protectedHits++;
        return false;
    }
    static bool ProtectCrew(Pilot __instance)
    {
        var test=self;
        if(!test||!test.cricket||__instance.aircraft!=test.cricket||test.action==8)return true;
        test.crewHits++;
        return false;
    }
    void Disabled(Unit unit)
    {
        if(unit==cricket&&action!=8&&stage==2)
            Logger.LogWarning("Lead / premature loss at "+action+" after protected hull hits "+protectedHits+
                ", crew hits "+crewHits+" "+Environment.StackTrace);
    }
    static bool PauseContact(FactionHQ __instance,PersistentID __0)
    {
        var test=self;
        if(!test||test.action!=4||__instance!=test.own||__0!=test.contact)return true;
        test.ignoredReports++;
        return false;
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
    void Failed(Exception ex){if(errors++==0){reason=ex.Message;Logger.LogError(ex);}}
    static void Point()
    {
        if(!self||!self.Active)return;
        try{self.Aim();}catch(Exception ex){self.Failed(ex);}
    }
    static void Report()
    {
        if(!self||!self.Active)return;
        try{self.Refresh();}catch(Exception ex){self.Failed(ex);}
    }
    static void Observe()
    {
        if(!self||!self.Active||self.frame==Time.frameCount)return;
        try{self.Measure();}catch(Exception ex){self.Failed(ex);}
    }
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>
    {
        {"stage",stage},{"action",action},{"control",Control},{"reported",reported},{"hip",hip},{"acquired",acquired},
        {"coincident",coincident},{"aimPixels",coincidentPixels},{"protectedHits",protectedHits},{"crewHits",crewHits},{"ignoredReports",ignoredReports},{"forgets",forgets},
        {"retained",retained},{"away",away},{"reacquired",reacquired},{"released",released},{"repressed",repressed},
        {"removed",removed},{"returned",returned},{"obscured",obscured},{"clear",clear},{"dead",dead},{"restored",restored},
        {"sample",sample},{"velocity",velocity},{"metres",metres},{"held",held},{"samples",passSamples},{"bridge",bridgeSamples},
        {"minOffset",minOffset},{"maxCue",maxCue},{"sway",maxDrift},{"losses",losses},{"errors",errors},{"reason",reason}
    };
    void Spawn()
    {
        if(tracked==null||leadPoint==null)throw new Exception("Use the expansion with VcsBearing.Tracked and LeadPoint");
        var model=Encyclopedia.i.aircraft.Single(d=>d.jsonKey=="COIN");
        var load=new Loadout();
        foreach(var set in model.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets)load.WeaponSlots().Add(null);
        centre=VcsLink.Feet.ToGlobalPosition();
        var position=centre.ToLocalPosition()+Vector3.forward*Radius+Vector3.up*168;
        cricket=Spawner.i.SpawnAircraft(null,model.unitPrefab,load,1,default(LiveryKey),position.ToGlobalPosition(),
            Quaternion.LookRotation(Vector3.right),Vector3.right*Speed,null,hostile,"Cricket pass",1,1);
        if(!cricket||!cricket.rb)throw new Exception("COIN did not spawn");
        cricket.HQ.Value=hostile;
        contact=cricket.persistentID;
        own.onForgetUnit+=Forgotten;
        cricket.onDisableUnit+=Disabled;
        if(!contact.TryGetUnit(out var unit)||unit!=cricket)
            UnitRegistry.persistentUnitLookup[contact]=new PersistentUnit(cricket,contact);
        cricket.enabled=false;
        foreach(var turret in cricket.GetComponentsInChildren<Turret>(true))turret.enabled=false;
        bodies=cricket.GetAllParts().Where(part=>part!=null&&part.rb).Select(part=>part.rb).Append(cricket.rb).Distinct().ToArray();
        foreach(var body in bodies)
        {
            if(body.isKinematic)continue;
            body.useGravity=false;
            body.constraints=RigidbodyConstraints.FreezePositionY|RigidbodyConstraints.FreezeRotationX|RigidbodyConstraints.FreezeRotationZ;
            body.linearVelocity=Vector3.right*Speed;
        }
        Physics.SyncTransforms();
        initial=cricket.transform.position.ToGlobalPosition();
        Logger.LogInfo("Lead / moving COIN spawned with "+bodies.Length+" bodies and a native "+gun.info.shortName);
    }
    // The test pilot supplies a constant-speed turn. The aircraft advances
    // under the physics engine. No synthetic projection or fake velocity getter.
    void FixedUpdate()
    {
        if(!Active||!cricket||cricket.disabled)return;
        // This is a scripted range aircraft. Leave the game's pilots
        // alone on every other aircraft, including the player's parked Ibis.
        if(cricket.pilots!=null)
            foreach(var pilot in cricket.pilots)
                if(pilot&&pilot.currentState!=null)pilot.SwitchState(null);
        var delta=cricket.rb.position-centre.ToLocalPosition();delta.y=0;
        var normal=delta.normalized;
        var v=Vector3.Cross(Vector3.up,normal)*Speed+normal*Mathf.Clamp((Radius-delta.magnitude)*2,-8,8);
        cricket.rb.rotation=Quaternion.LookRotation(v,Vector3.up);
        foreach(var body in bodies)
        {
            if(!body||body.isKinematic)continue;
            body.angularVelocity=Vector3.up*(Speed/Radius);
            body.linearVelocity=v;
        }
    }
    void Refresh()
    {
        if(!cricket||cricket.disabled||action==4)return;
        // Use the native discovery/forget pair so the threat tracker and map
        // share the lifetime of the HQ report. Refresh that same report in place.
        if(!own.trackingDatabase.TryGetValue(contact,out var info))
        {
            own.RpcUpdateTrackingInfo(contact);
            if(!own.trackingDatabase.TryGetValue(contact,out info))return;
        }
        info.UpdateInfo(cricket.transform.position.ToGlobalPosition());
        if(Time.time>=reportAt){NativeContacts.Reset();reportAt=Time.time+.2f;}
        reported|=NativeContacts.KnownEnemy(own,cricket)&&own.TryGetKnownPosition(cricket,out _);
    }

    // Stage a real grenade screen at the shooter's feet and let its normal
    // simulated opacity and radius determine when the sight line is obscured.
    void Smoke()
    {
        var type=AccessTools.Inner(typeof(VcsGrenades),"Throw");
        var grenade=Activator.CreateInstance(type,true);
        var path=cricket.transform.position-VcsLink.Feet;path.y=0;
        var p=VcsLink.Feet+path.normalized*2.7f;
        AccessTools.Field(type,"Smoke").SetValue(grenade,true);
        AccessTools.Field(type,"Position").SetValue(grenade,p.ToGlobalPosition());
        var clouds=(IList)AccessTools.Field(typeof(VcsGrenades),"smoke").GetValue(null);
        int n=clouds.Count;
        AccessTools.Method(typeof(VcsGrenades),"Detonate").Invoke(null,new[]{grenade});
        if(clouds.Count!=n+1)throw new Exception("No smoke volume from the test grenade");
        cloud=clouds[n];
    }
    void Aim()
    {
        if(action!=step.Value)
        {
            action=step.Value;started=Time.time;stable=0;frames=0;reportAt=0;
            if(action==4){own.DeregisterTrackedUnit(cricket);NativeContacts.Reset();}
            if(action==6)Smoke();
            if(action==7)AccessTools.Field(cloud.GetType(),"Start").SetValue(cloud,Time.time-27);
            if(action==8)cricket.DisableUnit();
        }
        if(action==8)return;
        if(!cricket||cricket.disabled)throw new Exception("COIN disabled before the invalidation step");
        var sight=cricket.transform.position-VcsView.Camera.transform.position;
        var point=sight.normalized;
        float age=Time.time-started;
        if(action==1||action==9)
        {
            var profile=gun.info;
            var correction=Quaternion.identity;
            if(action==9)
            {
                // Refine the moving aim using the real muzzle and bore. Only
                // camera input is driven. The marker is read after rendering.
                var drive=VcsMotor.Driver(gunner);
                VcsMotor.ShotLine(gunner,drive,out var muzzle,out var bore);
                sight=cricket.transform.position-muzzle;
                var forward=Quaternion.Euler(drive.Input.Pitch,drive.Input.Yaw,0)*Vector3.forward;
                correction=Quaternion.FromToRotation(bore,forward);
            }
            if(!VcsBearing.Predict(sight,cricket.rb.linearVelocity,profile.muzzleVelocity,profile.dragCoef,
                profile.gravMult,Time.fixedDeltaTime,out var aim))throw new Exception("No moving-aircraft solution");
            float blend=action==9?1:Mathf.SmoothStep(0,1,age/.67f);
            point=Vector3.Slerp(point,correction*aim,blend);
        }
        var angles=Quaternion.LookRotation(point).eulerAngles;
        float sway=action==1?Mathf.SmoothStep(0,1,(age-.48f)/.22f):0;
        Vcs.Yaw=Mathf.Repeat(angles.y+(action==2?26:0)+sway*1.12f*Mathf.Sin(10*age),360);
        Vcs.Pitch=Mathf.DeltaAngle(0,angles.x)+sway*.56f*Mathf.Cos(13*age);
    }
    bool Steady(bool matches,float duration=.23f)
    {
        if(!matches){stable=0;frames=0;return false;}
        if(frames++==0)stable=Time.time;
        return frames>=3&&Time.time-stable>=duration;
    }
    void Measure()
    {
        frame=Time.frameCount;
        var cam=VcsView.Camera;
        var trackedUnit=(Unit)tracked.GetValue(null);
        var cue=(Vector2)leadPoint.GetValue(null);
        bool shown=VcsBearing.LeadVisible&&trackedUnit&&trackedUnit==cricket;
        bool blank=!VcsBearing.LeadVisible&&ReferenceEquals(trackedUnit,null);
        bool valid=cricket&&!cricket.disabled;
        bool known=valid&&NativeContacts.KnownEnemy(own,cricket)&&own.TryGetKnownPosition(cricket,out _);
        bool blocked=valid&&VcsGrenades.Blocked(cam.transform.position,cricket.transform.position);
        var screen=valid?cam.WorldToScreenPoint(cricket.transform.position):default;
        var middle=new Vector2(Screen.width*.5f,Screen.height*.5f);
        var hull=(new Vector2(screen.x,Screen.height-screen.y)-middle)/Screen.height;
        var offset=(cue-middle)/Screen.height;
        float error=offset.magnitude;
        velocity=valid?cricket.rb.linearVelocity.magnitude:0;
        bool moving=valid&&velocity>112&&velocity<157&&
            (cricket.transform.position-initial.ToLocalPosition()).magnitude>5;
        bool onUnit=moving&&known&&!blocked&&Vcs.Current.Aim&&Vcs.Aim>.99f&&shown&&
            hull.magnitude<.06f&&error>.145f&&error<.36f&&offset.x>0;
        sample=FormattableString.Invariant($"step {action}, sight {Vcs.Aim:F2}, aircraft {hull.magnitude:F3} h, cue {error:F3} h, speed {velocity:F1}, shown {shown}, known {known}, smoke {blocked}, held {held:F2}s");
        if(Time.time>=last){last=Time.time+1;Logger.LogInfo(sample);}
        switch(action)
        {
            case 0:
                hip|=moving&&known&&blank&&!Vcs.Current.Aim&&Vcs.Aim<.01f&&hull.magnitude<.05f;
                acquired|=Steady(onUnit);
                break;
            case 1:
                if(!retained&&!shown)losses++;
                if(Time.time-started<.69f)
                {
                    if(shown&&hull.magnitude>.042f&&error>.038f)bridgeSamples++;
                    break;
                }
                bool follows=moving&&known&&!blocked&&Vcs.Current.Aim&&shown&&
                    hull.magnitude>.145f&&error<.063f&&(hull-offset).magnitude>.16f&&hull.x<0;
                if(follows&&frames==0)offAxisStart=cricket.transform.position.ToGlobalPosition();
                bool done=Steady(follows,.79f);
                if(follows&&!retained)
                {
                    passSamples=frames;held=Time.time-stable;
                    minOffset=Mathf.Min(minOffset,hull.magnitude);maxCue=Mathf.Max(maxCue,error);
                    maxDrift=Mathf.Max(maxDrift,Mathf.Abs(offset.x));
                    metres=(cricket.transform.position-offAxisStart.ToLocalPosition()).magnitude;
                    retained=done&&passSamples>=6&&metres>65&&maxDrift>.012f;
                }
                break;
            case 2:away|=Steady(known&&Vcs.Current.Aim&&hull.magnitude>.32f&&blank);break;
            case 3:
                if(!reacquired)reacquired=Steady(onUnit);
                else if(!released)released=Steady(!Vcs.Current.Aim&&blank);
                else repressed|=Steady(onUnit);
                break;
            case 4:removed|=Steady(valid&&forgets==1&&!own.trackingDatabase.ContainsKey(contact)&&!known&&!blocked&&Vcs.Current.Aim&&blank);break;
            case 5:returned|=Steady(onUnit);break;
            case 6:obscured|=Steady(known&&blocked&&Vcs.Current.Aim&&blank);break;
            case 7:clear|=Steady(onUnit);break;
            case 8:dead|=Steady(!valid&&Vcs.Current.Aim&&blank);break;
            case 9:
                coincidentPixels=error*Screen.height;
                coincident|=Steady(moving&&known&&!blocked&&Vcs.Current.Aim&&shown&&
                    hull.magnitude>.145f&&coincidentPixels<1.6f,.2f);
                break;
        }
    }
    void LateUpdate()
    {
        if(hooks==null||errors!=0||restored||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try
        {
            if(!GameManager.GetLocalPlayer<Player>(out var player)||player?.HQ==null)return;
            if(stage==0)
            {
                if(!player.Aircraft||!player.Aircraft.IsLanded()||player.Aircraft.rb.linearVelocity.sqrMagnitude>.8f)
                {parkedSince=0;return;}
                if(parkedSince==0)parkedSince=Time.time;
                if(Time.time-parkedSince<1.6f||!CameraStateManager.i)return;
                own=player.HQ;
                hostile=MissionManager.CurrentMission.airbases.Where(b=>b!=null&&b.Airbase).Select(b=>b.Airbase.CurrentHQ).FirstOrDefault(h=>h&&h!=own);
                if(!hostile)return;
                team=Squad.Live.FirstOrDefault(x=>x&&x.Initialized&&x.Server&&x.Spec.Key=="RIFLE_SQUAD"&&SquadOwnership.CanCommand(x,player));
                if(!team||VcsRules.Leader(team)!=0)return;
                gunner=team.Members[0];gun=gunner.Weapon as Gun;owner=team.CommandOwner;
                if(!gun)throw new Exception("No native rifle");
                previousHold=team.HoldFire;
                NavigationPolicy.Hold(team);team.HoldFire=true;stage=1;
            }
            if(stage==1&&!VcsLink.Local&&Time.time>=retry&&VcsLink.CanEnter(player))
            {VcsLink.Take(team,0);retry=Time.time+.45f;}
            if(stage==1&&Control&&VcsView.Camera){Spawn();stage=2;return;}
            if(stage!=2||VcsLink.Local||VcsView.Active||!dead)return;
            var camera=CameraStateManager.i;
            team.HoldFire=previousHold;
            restored=team.CommandOwner==owner&&team.Members.All(m=>VcsMotor.Driver(m)==null)&&
                camera.followingUnit==player.Aircraft&&(camera.currentState==camera.cockpitState||camera.currentState==camera.chaseState);
        }
        catch(Exception ex){Failed(ex);}
    }
}
