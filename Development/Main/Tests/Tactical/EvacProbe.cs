using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;

// Private NO Agentic probe. Scripts one injury and calls the usual command
// writer. Does not move the squad, edit pilots, force doors, heal or fly.
[BepInPlugin("leo.vcs.evac","VCS evacuation probe","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    Harmony hooks;
    ConfigEntry<int> step;
    static VcsPeerTest self;
    Squad team,lift;
    Member casualty,patient;
    int buddy=-1,original,rewards;
    bool healthyStayed=true,paidEarly;
    bool readout,desk,opened,closed;
    static void Readout(Unit __1)
    {
        if(self&&self.stage==3&&self.ride&&__1==self.ride&&self.Ground&&
           Event.current!=null&&Event.current.type==EventType.Repaint&&
           VcsTransport.CommandLabel(self.team)=="TRACK RIDE")self.readout=true;
    }
    static void Desk()
    {
        if(self&&self.stage==3&&self.Ground&&VcsTransport.Menu&&
           Event.current!=null&&Event.current.type==EventType.Repaint)self.desk=true;
    }
    float received;
    Rearmer fieldStores;
    bool storesChecked,storesConserved=true;
    static void BeforeReward(NuclearOption.Networking.Player __0,out float __state) =>
        __state=__0?__0.Allocation:0;
    static void AfterReward(FactionHQ __instance,NuclearOption.Networking.Player __0,Unit __1,float __2,
        FactionHQ.RewardType __4,float __state)
    {
        if(!self||self.stage<2||__4!=FactionHQ.RewardType.None||__1||!__0||
           !GameManager.GetLocalPlayer<Player>(out var player)||player!=__0||
           !Mathf.Approximately(__2,VcsMedicalEvac.RescueValue))return;
        self.rewards++;
        self.received+=__0.Allocation-__state;
        self.paidEarly|=!self.returning||!self.lift||self.lift.Mode!=SquadMode.Ground||
            self.patient==null||self.patient.Part.hitPoints<99;
    }
    Aircraft pilotCraft,ride;
    GlobalPosition initial,footStart,buddyStart,formationStart,routeGoal;
    bool routeIssued,aiMoved;
    float footProgress,buddyProgress,formationProgress;
    float parkedSince,retryTake;
    int leader,stage,errors;
    uint token,squadId;
    ulong owner;
    float nextReport,requested,remaining,recalledAt,clockAtRecall,moved;
    bool down,inbound,protectedTime,boarding,stabilized,carried,returning,deployed,complete,recalled,
        clockResumed,recovered,restored,interrupted,ownerChanged;
    string reason="",prior="",response="";
    VcsMedicalEvac.Stage phase;

    bool Ground=>team&&VcsLink.Local==team&&VcsLink.Index==leader&&team.Mode==SquadMode.Ground&&
        VcsMotor.Driver(team.Members[leader])!=null;
    string Pilot=>ride&&ride.pilots!=null?ride.pilots.FirstOrDefault(x=>x!=null)?.currentState?.GetType().Name??"none":"missing";
    float TimeLeft=>VcsMedical.Patient(casualty) is VcsMedical.Wound w?w.Expires-Time.time:0;
    float Distance=>ride&&team?Vector3.Distance(ride.transform.position,team.transform.position):-1f;

    // Only the scripted status-desk step may open the menu while the test
    // window is minimized. Keep every other blocker and all gameplay intact.
    static bool DeskFocus()=>Application.isFocused||self&&self.step.Value==11;
    static IEnumerable<CodeInstruction> Focus(IEnumerable<CodeInstruction> code)
    {
        var native=AccessTools.PropertyGetter(typeof(Application),"isFocused");
        var test=AccessTools.Method(typeof(VcsPeerTest),nameof(DeskFocus));
        foreach(var op in code)
        {
            if(op.Calls(native))op.operand=test;
            yield return op;
        }
    }
    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        step=Config.Bind("Probe","Step",0,"1 request, 2 recall inbound, 3 release after recovery or recall, 4 issue an AI route after treatment, 11 inspect incoming aircraft");
        self=this;
        hooks=new Harmony("leo.vcs.evac");
        hooks.Patch(AccessTools.PropertyGetter(typeof(VcsView),"Blocked"),
            transpiler:new HarmonyMethod(typeof(VcsPeerTest),nameof(Focus)));
        var read=AccessTools.Method(typeof(VcsTransport),"PickupHud");
        var detail=AccessTools.Method(typeof(VcsTransport),"StatusDesk");
        if(read!=null)hooks.Patch(read,postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Readout)));
        if(detail!=null)hooks.Patch(detail,postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Desk)));
        hooks.Patch(AccessTools.Method(typeof(FactionHQ),"RewardPlayer"),
            prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(BeforeReward)),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(AfterReward)));
        hooks.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
    }
    void OnDestroy(){hooks?.UnpatchSelf();self=null;}
    // Compress framework telemetry only. No change to mounts or stock AI.
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        if(type=="UtilityHelo1"&&__result.TryGetValue("sets",out var value)&&value is List<Dictionary<string,object>> rows)
            foreach(var row in rows)row.Remove("mounts");
    }
    void Send(TacticalTask task)
    {
        if(!Ground||VcsLink.Assignment(team)!=token)throw new Exception("No matching ground assignment");
        AccessTools.Method(typeof(VcsTactical),"Send").Invoke(null,new object[]{team,task});
        response=Vcs.Notice??"";
        Logger.LogInfo("Evac command "+task+"  "+response);
    }
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"stage",stage},{"controlled",Ground},{"down",down},{"inbound",inbound},{"protected",protectedTime},
        {"readout",readout},{"desk",desk},{"closed",closed},
        {"storesChecked",storesChecked},{"storesConserved",storesConserved},
        {"pilot",Pilot},{"phase",phase.ToString()},{"distance",Distance},{"moved",moved},
        {"boarding",boarding},{"stabilized",stabilized},{"carried",carried},{"returning",returning},
        {"deployed",deployed},{"complete",complete},{"recovered",recovered},{"recalled",recalled},
        {"clockResumed",clockResumed},{"hp",patient?.Part?.hitPoints??casualty?.Part?.hitPoints??0},
        {"healthyStayed",healthyStayed},{"rewards",rewards},{"paidEarly",paidEarly},{"credited",received},{"restored",restored},
        {"routeIssued",routeIssued},{"aiMoved",aiMoved},{"footProgress",footProgress},
        {"buddyProgress",buddyProgress},{"formationProgress",formationProgress},
        {"interrupted",interrupted},{"ownerChanged",ownerChanged},{"errors",errors},{"reason",reason},
        {"response",response},{"notice",Vcs.Notice??""}
    };
    // After handback, use the same move packet the native tactical map
    // sends. Measure progress toward that point from three independent
    // positions. Dismount motion or rotating in place cannot satisfy this.
    void Route()
    {
        var root=team.transform.position;
        var away=ParaFlight.Horizontal(root-ride.transform.position);
        if(away.sqrMagnitude<1)away=team.transform.forward;
        foreach(float yaw in new[]{0f,30f,-30f,60f,-60f,90f,-90f,120f,-120f,155f,-155f,180f})
        {
            var goal=root+Quaternion.Euler(0,yaw,0)*away.normalized*36f;
            if(!WalkSurface.GroundNear(goal,team.Vehicle,null,.04f,3,3,out var floor)||
               !WalkSurface.Free(floor,team.Vehicle,null)||!WalkSurface.Segment(root,floor,team.Vehicle,null))continue;
            routeGoal=floor.ToGlobalPosition();
            footStart=team.MemberMotion[leader].GlobalWorld;
            buddyStart=team.MemberMotion[buddy].GlobalWorld;
            formationStart=root.ToGlobalPosition();
            MapOrderReceipt.Send(MapOrderReceipt.Route(MapOrderReceipt.NextId(),new[]{team},routeGoal,false));
            if(MapRoutes.Count(team)>0){routeIssued=true;return;}
        }
        throw new Exception("No open AI route near the receiving area");
    }
    float Progress(GlobalPosition start,GlobalPosition current)=>
        ParaFlight.Horizontal(routeGoal-start).magnitude-ParaFlight.Horizontal(routeGoal-current).magnitude;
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
                team=Squad.Live.FirstOrDefault(x=>x&&x.Initialized&&x.Server&&(x.Spec.Key=="STANDARD_SQUAD"||x.Spec.Key=="PARA_SUPPLY")&&(x.transform.position-player.Aircraft.transform.position).sqrMagnitude<100f*100f&&SquadOwnership.CanCommand(x,player));
                if(!team||team.Mode!=SquadMode.Ground||(leader=VcsRules.Leader(team))<0)return;
                foreach(var id in player.HQ.factionUnits)
                    if(id.TryGetUnit(out var unit)&&unit is Aircraft a&&a&&a!=player.Aircraft&&a.Player==null&&a.autopilot is AutopilotHelo)
                    {ride=a;break;}
                if(!ride)return;
                pilotCraft=player.Aircraft;owner=team.CommandOwner;squadId=team.Vehicle.persistentID.Id;
                initial=team.transform.position.ToGlobalPosition();
                NavigationPolicy.Hold(team);
                stage=1;
            }
            if(stage==1&&!VcsLink.Local&&Time.time>=retryTake&&player.Aircraft==pilotCraft&&VcsLink.CanEnter(player))
            {
                VcsLink.Take(team,leader);
                retryTake=Time.time+.45f;
            }
            if(!team||!team.Vehicle||!ride||ride.disabled)throw new Exception("Lost squad or AI Ibis");
            ownerChanged|=team.CommandOwner!=owner||team.Vehicle.persistentID.Id!=squadId;
            if(stage==1&&Ground&&step.Value==1)
            {
                token=VcsLink.Assignment(team);
                casualty=team.Members.First(m=>m.RuntimeIndex!=leader&&m.Role==Role.Rifle&&VcsRules.Eligible(team,m.RuntimeIndex));
                original=team.AliveCount;
                if(SupportTeams.Supply(team.Spec))
                {
                    if(!team.TryGetComponent(out fieldStores)||fieldStores.Capacity<137)
                        throw new Exception("Test team has no finite supply station");
                    fieldStores.Capacity=137;
                }
                buddy=team.Members.First(m=>m.RuntimeIndex!=leader&&m!=casualty&&VcsRules.Eligible(team,m.RuntimeIndex)).RuntimeIndex;
                casualty.Part.TakeDamage(0,0,0,0,casualty.Part.hitPoints+1,PersistentID.None);
                stage=2;
            }
            if(stage>=2&&stage<6)interrupted|=VcsLink.Local!=team||VcsLink.Index!=leader||VcsLink.Assignment(team)!=token;
            if(stage==2&&VcsMedical.Down(casualty)&&!VcsRules.Eligible(team,casualty.RuntimeIndex)&&!casualty.Model.Dead)
            {
                down=true;remaining=TimeLeft;requested=Time.time;
                Send(TacticalTask.Evacuate);stage=3;
            }
            VcsMedicalEvac.Status(team,out byte value,out uint idRide);
            phase=(VcsMedicalEvac.Stage)value;
            bool reserved=ride.persistentID.Id==idRide&&VcsMedicalEvac.Assigned(ride);
            if(!lift&&stage==3&&phase==VcsMedicalEvac.Stage.Boarding)
            {
                lift=Squad.Live.FirstOrDefault(x=>x&&x!=team&&x.SpecIndex==team.SpecIndex&&
                    x.CarrierId==ride.persistentID.Id&&x.Mode==SquadMode.Boarding);
                if(lift)patient=lift.Members[casualty.RuntimeIndex];
            }
            if(stage>=2)healthyStayed&=team.Mode==SquadMode.Ground&&team.CarrierId!=ride.persistentID.Id;
            if(lift)healthyStayed&=lift.AliveCount==1&&team.AliveCount+lift.AliveCount==original&&
                VcsMedicalEvac.Absence(casualty)=="EVAC"&&patient.Role==casualty.Role&&
                !VcsRules.Eligible(team,casualty.RuntimeIndex);
            if(fieldStores&&lift)
            {
                storesChecked=true;
                storesConserved&=fieldStores.Capacity>0&&fieldStores.Capacity<=137&&
                    lift.TryGetComponent<Rearmer>(out var duplicate)&&duplicate.Capacity==0&&!duplicate.AvailableForMission;
            }
            bool onRide=lift&&lift.CarrierId==ride.persistentID.Id;
            if(stage==3)
            {
                inbound|=reserved&&VcsMedicalEvac.Waiting(team)&&VcsMedicalEvac.CanCancel(team)&&
                    phase==VcsMedicalEvac.Stage.Inbound&&ride.Player==null&&Ground;
                protectedTime|=inbound&&Time.time-requested>1.3f&&TimeLeft>remaining-.3f&&VcsMedicalEvac.Waiting(team);
                if(step.Value==11&&readout&&!opened)
                {
                    VcsTransport.RequestMenu(team);
                    opened=VcsTransport.Menu;
                }
                if(step.Value==2&&protectedTime&&VcsMedicalEvac.CanCancel(team))
                {
                    if(opened&&VcsTransport.Menu)AccessTools.Method(typeof(VcsTransport),"Close").Invoke(null,null);
                    closed=!VcsTransport.Menu;
                    clockAtRecall=TimeLeft;recalledAt=Time.time;
                    Send(TacticalTask.CancelEvac);stage=4;
                }
                boarding|=reserved&&onRide&&lift.Mode==SquadMode.Boarding&&phase==VcsMedicalEvac.Stage.Boarding;
                stabilized|=boarding&&patient!=null&&!VcsMedical.Down(patient)&&Mathf.Abs(patient.Part.hitPoints-24)<.1f;
                carried|=reserved&&onRide&&lift.Mode==SquadMode.Carried;
                returning|=carried&&reserved&&phase==VcsMedicalEvac.Stage.Returning&&onRide;
                deployed|=returning&&onRide&&lift.Mode==SquadMode.Deploying;
                complete|=returning&&phase==VcsMedicalEvac.Stage.Complete&&!VcsMedicalEvac.Assigned(ride);
                if(complete&&Ground&&lift&&lift.Mode==SquadMode.Ground&&!VcsMedical.Down(patient)&&
                    VcsRules.Eligible(lift,patient.RuntimeIndex)&&patient.Part.hitPoints>99&&!patient.Model.Dead)
                {
                    moved=Vector3.Distance(initial.ToLocalPosition(),lift.transform.position);
                    recovered=true;stage=5;
                }
            }
            if(stage==4)
            {
                recalled|=phase==VcsMedicalEvac.Stage.Aborted&&!VcsMedicalEvac.Assigned(ride)&&
                    !VcsMedicalEvac.CanCancel(team)&&!VcsMedicalEvac.Waiting(team)&&Ground&&VcsMedical.Down(casualty);
                if(recalled&&Time.time-recalledAt>1.1f&&TimeLeft>0&&TimeLeft<clockAtRecall-.8f&&Ground)
                {clockResumed=true;stage=5;}
            }
            if(stage==5&&step.Value==3&&Ground)
            {VcsLink.Release();stage=6;}
            if(stage==6&&!VcsLink.Local&&!VcsView.Active)
            {
                restored=VcsLink.Assignment(team)==0&&team.Members.All(m=>VcsMotor.Driver(m)==null)&&
                    !VcsMedicalEvac.Assigned(ride)&&team.Mode==SquadMode.Ground&&player.Aircraft==pilotCraft&&
                    !ownerChanged&&!interrupted&&!VcsTactical.Blocked;
            }
            if(stage==6&&recovered&&restored&&step.Value==4)
            {Route();stage=7;}
            if(stage==7&&!aiMoved)
            {
                footProgress=Progress(footStart,team.MemberMotion[leader].GlobalWorld);
                buddyProgress=Progress(buddyStart,team.MemberMotion[buddy].GlobalWorld);
                formationProgress=Progress(formationStart,team.transform.position.ToGlobalPosition());
                aiMoved=footProgress>3&&buddyProgress>3&&formationProgress>4&&team.HasDestination&&
                    !VcsLink.Local&&!VcsView.Active&&!ownerChanged&&VcsLink.Assignment(team)==0&&
                    team.Members.All(m=>VcsMotor.Driver(m)==null)&&!VcsMedical.Down(patient);
            }
            string state=stage+"  "+phase+"  "+team.Mode+"  "+Pilot;
            if(state!=prior||Time.time>nextReport)
            {
                prior=state;nextReport=Time.time+8f;
                Logger.LogInfo("Evac "+state+"  distance "+Distance.ToString("0.0")+" altitude "+ride.radarAlt.ToString("0.0")+
                    " speed "+ride.rb.velocity.magnitude.ToString("0.0")+" health "+casualty?.Part?.hitPoints+"  "+response);
            }
        }
        catch(Exception ex){errors++;reason=ex.GetBaseException().Message;Logger.LogError(ex);}
    }
}
