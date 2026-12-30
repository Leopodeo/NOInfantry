using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;

// The private fixture supplies a known, stationary contact in clear terrain.
// It never steers or changes the pilot, creates munitions or inflicts damage.
[BepInPlugin("leo.vcs.recon","VCS designation and support probe","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    static VcsPeerTest running;
    Harmony hooks;
    ConfigEntry<int> step;
    Squad team;
    Aircraft support,parked;
    Unit target;
    FactionHQ own,hostile;
    float parkedSince,retryTake;
    int leader,stage,errors,ammo=-1,assessments,priorityCalls;
    float nextReport,started;
    ulong owner;
    uint token;
    bool reported,hovered,denied,lased,observed,privateBeam,accepted,selected,responded,cooldown,
        noBeam,restored,spent,changed;
    string notice="",rejection="",reason="",prior="";

    Member Me=>team&&leader>=0?team.Members[leader]:null;
    bool Ground=>team&&VcsLink.Local==team&&VcsLink.Index==leader&&team.Mode==SquadMode.Ground&&VcsMotor.Driver(Me)!=null;
    PilotBaseState Pilot=>support&&support.pilots!=null?support.pilots.FirstOrDefault(x=>x!=null)?.currentState:null;
    int Ammo=>support&&support.weaponStations!=null?support.weaponStations.Where(w=>w!=null&&!w.Cargo).Sum(w=>w.Ammo):0;
    bool Designated=>team&&target&&VcsRecon.Marked(team)==target&&own.IsTargetLased(target);
    bool ValidTarget=>target&&!target.disabled&&target.NetworkHQ==hostile;
    bool Observed=>ValidTarget&&FieldSpotter.Observed(own,target,target.transform.position.ToGlobalPosition());
    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        running=this;
        step=Config.Bind("Probe","Step",0,"1 stage and observe, 2 put down binoculars, 3 release soldier");
        hooks=new Harmony("leo.vcs.recon");
        void After(System.Reflection.MethodInfo method,string name)=>hooks.Patch(method,postfix:new HarmonyMethod(typeof(VcsPeerTest),name));
        After(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),nameof(CountOnly));
        After(AccessTools.Method(typeof(AIHeloCombatState),"AssessHQTargets"),nameof(Assessed));
        After(AccessTools.Method(typeof(VcsRecon),"Prioritize"),nameof(Considered));
    }
    void OnDestroy(){running=null;hooks?.UnpatchSelf();}
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        if(type=="UtilityHelo1"&&__result.TryGetValue("sets",out var value)&&value is List<Dictionary<string,object>> rows)
            foreach(var row in rows)row.Remove("mounts");
    }
    static void Assessed(AIHeloCombatState __instance)
    {
        var q=running;
        if(!q||q.Pilot!=__instance||!VcsRecon.Assigned(q.support))return;
        q.assessments++;
        q.selected|=q.target&&F.Get<Unit>(__instance,"currentTarget")==q.target;
    }
    static void Considered(Aircraft __0,TrackingInfo __2)
    {
        var q=running;
        if(q&&__0&&__0==q.support&&q.target&&VcsRecon.Assigned(__0)&&
            __2!=null&&__2.TryGetUnit(out var unit)&&unit==q.target)q.priorityCalls++;
    }
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"stage",stage},{"controlled",Ground},{"pilot",Pilot?.GetType().Name??"none"},{"ammo",Ammo},
        {"reported",reported},{"hover",hovered},{"denied",denied},{"rejection",rejection},{"lased",lased},
        {"observed",observed},{"private",privateBeam},{"assigned",accepted},{"selected",selected},
        {"assessments",assessments},{"priority",priorityCalls},{"responded",responded},{"cooldown",cooldown},
        {"ammoSpent",spent},{"unmarked",noBeam},{"restored",restored},{"changed",changed},
        {"notice",notice},{"errors",errors},{"reason",reason}
    };
    void Send(TacticalTask task)
    {
        if(!Ground||VcsLink.Assignment(team)!=token)throw new Exception("No matching ground assignment");
        AccessTools.Method(typeof(VcsTactical),"Send").Invoke(null,new object[]{team,task});
        notice=Vcs.Notice??"";Logger.LogInfo("Recon command "+task+"  "+notice);
    }
    Vector3 Eye=>Me.Part.transform.position+Vector3.up*1.62f;
    Vector3 Site()
    {
        // Find an open lane south of the parked aircraft. Sample from the
        // actual soldier's eye so the normal host sight line remains in use.
        var eye=Eye;
        foreach(float range in new[]{500f,410f,330f,260f})
        for(int i=0;i<19;i++)
        {
            var axis=Quaternion.Euler(0,(i%2==0?1:-1)*((i+1)/2)*8f,0)*Vector3.back;
            var at=eye+axis*range;
            if(!Physics.Raycast(at+Vector3.up*160,Vector3.down,out var hit,180f,ShotPath.PhysicalMask,QueryTriggerInteraction.Ignore)||
               hit.normal.y<.985f||Mathf.Abs(hit.point.y-eye.y)>6||WalkSurface.Owner(hit.collider))continue;
            bool clear=true;
            foreach(float side in new[]{0f,1.8f,-1.8f})
            {
                var lane=hit.point+Vector3.up*.83f+Vector3.Cross(axis,Vector3.up)*side-eye;
                if(!ShotPath.Segment(eye,eye+lane-lane.normalized*3f,team.Vehicle,null))
                {clear=false;break;}
            }
            if(clear)return hit.point+Vector3.up*.17f;
        }
        throw new Exception("No unobstructed test lane");
    }
    void StageContact()
    {
        var point=Site();
        var prefab=Encyclopedia.i.vehicles.First(x=>x&&x.jsonKey=="MBT1").unitPrefab;
        target=Spawner.i.SpawnVehicle(prefab,point.ToGlobalPosition(),Quaternion.identity,Vector3.zero,hostile,"Test armor",1,true,null);
        if(!target)throw new Exception("Unable to stage a test contact");
        target.HQ.Value=hostile;
        if(!target.persistentID.TryGetUnit(out var unit)||unit!=target)
            UnitRegistry.persistentUnitLookup[target.persistentID]=new PersistentUnit(target,target.persistentID);
        foreach(var turret in target.GetComponentsInChildren<Turret>(true))turret.enabled=false;
        Physics.SyncTransforms();
        var info=new TrackingInfo(target);
        info.UpdateInfo(target.transform.position.ToGlobalPosition());info.lastSpottedTime=Time.timeSinceLevelLoad;
        own.trackingDatabase[target.persistentID]=info;NativeContacts.Reset();
        reported=NativeContacts.KnownEnemy(own,target);
        Logger.LogInfo("Recon target at "+point.ToGlobalPosition()+" distance "+Vector3.Distance(point,Eye));
    }
    void Aim()
    {
        var aim=Quaternion.LookRotation(RocketFireControl.TargetPoint(target)-Eye).eulerAngles;
        Vcs.Yaw=aim.y;Vcs.Pitch=Mathf.DeltaAngle(0,aim.x);
    }
    bool Pick()
    {
        var d=VcsMotor.Driver(Me);
        if(d==null||Time.time<d.ReadyAt||!VcsRecon.Sighted(Me,d,target,out _))return false;
        AccessTools.Method(typeof(VcsTactical),"Pick").Invoke(null,new object[]{team});
        bool hit=AccessTools.Field(typeof(VcsTactical),"hover").GetValue(null) as Unit==target;
        hovered|=hit;return hit;
    }
    void LateUpdate()
    {
        if(hooks==null||errors!=0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try
        {
            if(!GameManager.GetLocalPlayer<Player>(out var player)||player?.HQ==null)return;
            if(stage==0)
            {
                // Spawn can report briefly landed before the player's
                // suspension settles. Wait through a continuous stable
                // interval, as a pilot would before opening the map.
                if(!player.Aircraft||!player.Aircraft.IsLanded()||player.Aircraft.rb.velocity.sqrMagnitude>.8f)
                {parkedSince=0;return;}
                if(parkedSince==0)parkedSince=Time.time;
                if(Time.time-parkedSince<1.6f||!CameraStateManager.i)return;
                own=player.HQ;
                hostile=MissionManager.CurrentMission.airbases.Where(b=>b!=null&&b.Airbase).Select(b=>b.Airbase.CurrentHQ).FirstOrDefault(h=>h&&h!=own);
                if(!hostile)return;
                team=Squad.Live.FirstOrDefault(x=>x&&x.Initialized&&x.Server&&x.Spec.Key=="STANDARD_SQUAD"&&SquadOwnership.CanCommand(x,player));
                if(!team||team.Mode!=SquadMode.Ground||(leader=VcsRules.Leader(team))<0)return;
                foreach(var id in own.factionUnits)
                    if(id.TryGetUnit(out var unit)&&unit is Aircraft a&&a&&a!=player.Aircraft&&a.Player==null&&a.autopilot is AutopilotHelo)
                    {support=a;break;}
                if(!support)return;
                parked=player.Aircraft;owner=team.CommandOwner;
                NavigationPolicy.Hold(team);team.HoldFire=true;
                stage=1;
            }
            if(stage==1&&!VcsLink.Local&&Time.time>=retryTake&&player.Aircraft==parked&&VcsLink.CanEnter(player))
            {
                VcsLink.Take(team,leader);
                retryTake=Time.time+.45f;
            }
            if(!team||!team.Vehicle||!support||support.disabled)throw new Exception("Lost squad or AI Ibis");
            if(stage==1&&step.Value==1&&Ground&&Pilot is AIHeloCombatState&&Ammo>0)
            {
                token=VcsLink.Assignment(team);StageContact();started=Time.time;stage=2;
            }
            if(stage>=2&&stage<6)changed|=!Ground||team.CommandOwner!=owner||VcsLink.Assignment(team)!=token;
            if(stage>=2&&stage<5&&ValidTarget)Aim();
            if(stage==2&&Time.time-started>.12f&&VcsKit.Slot==0&&ValidTarget&&Pick())
            {
                Send(TacticalTask.Laser);rejection=notice;
                denied=!VcsRecon.Lasing(team)&&!own.IsTargetLased(target)&&!Observed&&rejection.Contains("binoculars");
                VcsKit.Equip(3);stage=3;
            }
            if(stage==3&&ValidTarget&&VcsKit.Slot==3&&VcsMotor.Driver(Me)?.Slot==3&&Pick())
            {
                Send(TacticalTask.Laser);
                lased=Designated;observed=Observed;privateBeam=!hostile.IsTargetLased(target)&&!own.IsTargetLased(team.Vehicle);
                if(!lased)throw new Exception("Laser command failed "+notice);
                ammo=Ammo;Send(TacticalTask.Strike);
                accepted=VcsRecon.Assigned(support)&&support.Player==null;
                if(accepted)
                {
                    Send(TacticalTask.Strike);cooldown=notice.Contains("busy");
                }
                stage=4;
            }
            if(ammo>=0&&Ammo<ammo)spent=true;
            if(stage==4)
            {
                responded|=accepted&&assessments>0&&priorityCalls>0&&selected;
                if(step.Value==2){VcsKit.Equip(0);stage=5;}
            }
            if(stage==5&&VcsKit.Slot==0&&VcsMotor.Driver(Me)?.Slot==0&&!VcsRecon.Lasing(team)&&
               !Observed&&(!target||!own.IsTargetLased(target)))
            {
                noBeam=true;
                if(step.Value==3){VcsLink.Release();stage=6;}
            }
            if(stage==6&&!VcsLink.Local&&!VcsView.Active)
                restored=VcsLink.Assignment(team)==0&&team.Members.All(m=>VcsMotor.Driver(m)==null)&&
                    player.Aircraft==parked&&team.CommandOwner==owner&&!VcsRecon.Lasing(team)&&!changed;
            string state=stage+"  "+Pilot?.GetType().Name+" ammo "+Ammo+" selected "+selected+" support "+accepted;
            if(state!=prior||Time.time>=nextReport)
            {
                prior=state;nextReport=Time.time+3;
                if(ValidTarget&&VcsView.Camera)
                {
                    var cam=VcsView.Camera;
                    var aim=RocketFireControl.TargetPoint(target)-cam.transform.position;
                    bool focused=VcsDatalink.TryFocus(out var contact,out _,out _)&&contact==target;
                    Logger.LogInfo("Recon sight  camera "+Vector3.Angle(aim,cam.transform.forward).ToString("F2")+
                        "  focus "+focused+"  symbols "+VcsDatalink.Count+"  marker "+VcsTactical.HasMark);
                }
                Logger.LogInfo("Recon "+state+" target "+ValidTarget+" sighted "+(Ground&&ValidTarget&&VcsRecon.Sighted(Me,VcsMotor.Driver(Me),target,out _))+
                    " pilot checks "+assessments+" calls "+priorityCalls+" slot "+VcsKit.Slot+"  "+notice);
            }
        }
        catch(Exception ex){errors++;reason=ex.GetBaseException().Message;Logger.LogError(ex);}
    }
}
