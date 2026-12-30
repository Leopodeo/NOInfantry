using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;

// A rendered host flies a player-owned Ibis, a remote peer commands the
// rifle squad. Only the test pilot's path and one initial injury are scripted.
// Both peers use ordinary commands. No manipulation of ownership, tickets,
// cargo, door queues, landed checks, health recovery or account balances.
[BepInPlugin("leo.vcs.rescueprobe","VCS rescue handover loopback","1.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    static VcsPeerTest self;
    ConfigEntry<int> step;
    Harmony hooks;
    Player player;
    Aircraft pilot;
    Squad team,patients;
    Member victim;
    int seen,errors,healthy,leader,rewards,mode;
    bool ready,host,accepted,declined,boarded,stabilized,carried,returning,delivered,healed;
    bool conserved=true,separate=true,early,foreign,departed;
    delegate bool TrackPickup(Squad s,out GlobalPosition mark);
    TrackPickup mark;
    bool tracked,prompt,claim,rejected,cleared;
    uint medId;
    GlobalPosition observed;
    float stable,received,travel,offset,clearance,climb,peak;
    Vector3 cruise;
    uint token;
    string reason="",prior="";
    VcsMedicalEvac.Stage phase;
    GlobalPosition goal,departure;
    Rigidbody[] bodies;
    bool Own=>team&&VcsLink.Local==team&&VcsLink.Index==leader;
    string Status=>VcsTransport.PilotStatus??"";

    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        self=this;
        step=Config.Bind("Probe","Step",0,"1 control, 2 injury, 3 request, 4 decline, 5 repeat, 6 accept, 7 return");
        hooks=new Harmony("leo.vcs.rescueprobe");
        var marker=AccessTools.Method(typeof(VcsMedicalEvac),"Mark");
        if(marker!=null)mark=(TrackPickup)Delegate.CreateDelegate(typeof(TrackPickup),marker);
        hooks.Patch(AccessTools.Method(typeof(VcsLink),"ClientMessage"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Receipt)));
        hooks.Patch(AccessTools.Method(typeof(VcsTransport),"Guidance"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Guidance)));
        hooks.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
        hooks.Patch(AccessTools.Method(typeof(FactionHQ),"RewardPlayer"),
            prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(BeforeReward)),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(AfterReward)));
    }
    static void Guidance()
    {
        if(self&&self.host&&self.seen==6&&self.Status=="PICK UP CASUALTIES"&&
            Event.current!=null&&Event.current.type==EventType.Repaint)self.prompt=true;
    }
    static void Receipt(InfantryPacket packet,bool __result)
    {
        // Require an explicit unavailable response from the host, not a local
        // timeout. This claim targets the reserved medical manifest directly.
        if(self&&!self.host&&self.claim&&__result&&packet.Kind==83&&packet.Data?.Length==18&&
           BitConverter.ToUInt32(packet.Data,0)!=0&&packet.Data[4]==2&&self.Own&&
           !VcsLink.Pending&&VcsLink.Assignment(self.team)==self.token)self.rejected=true;
    }
    void OnDestroy(){hooks?.UnpatchSelf();self=null;}
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        if(type=="UtilityHelo1"&&__result.TryGetValue("sets",out var value)&&value is List<Dictionary<string,object>> rows)
            foreach(var row in rows)row.Remove("mounts");
    }
    static void BeforeReward(Player __0,out float __state)=>__state=__0?__0.Allocation:0;
    static void AfterReward(FactionHQ __instance,Player __0,Unit __1,float __2,FactionHQ.RewardType __4,float __state)
    {
        if(!self||!self.host||!self.ready||__4!=FactionHQ.RewardType.None||__1||!__0||
           !Mathf.Approximately(__2,VcsMedicalEvac.RescueValue))return;
        self.rewards++;
        self.foreign|=__0!=self.player;
        self.received+=__0.Allocation-__state;
        self.early|=!self.carried||!self.departed||!self.patients||self.patients.Mode!=SquadMode.Ground||
            self.patients.Members[self.victim.RuntimeIndex].Part.hitPoints<99;
    }
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"ready",ready},{"host",host},{"step",seen},{"own",Own},{"active",team&&VcsLink.Assignment(team)!=0},
        {"down",victim!=null&&VcsMedical.Down(victim)},{"offered",VcsTransport.PilotOffer},
        {"accepted",accepted},{"declined",declined},{"boarding",boarded},{"stabilized",stabilized},
        {"tracked",tracked},{"pilotDisplay",prompt},{"reserved",rejected},{"cleared",cleared},
        {"carrierId",medId},{"pickupX",observed.x},{"pickupY",observed.y},{"pickupZ",observed.z},
        {"carried",carried},{"returning",returning},{"delivered",delivered},{"healed",healed},
        {"conserved",conserved},{"separate",separate},{"early",early},{"foreign",foreign},
        {"rewards",rewards},{"received",received},{"departed",departed},{"travel",travel},
        {"flight",mode},{"peakStep",peak},{"landed",pilot&&pilot.IsLanded()},{"steady",pilot&&Transport.GroundSafe(pilot)},
        {"phase",phase.ToString()},{"status",Status},{"errors",errors},{"reason",reason},{"notice",Vcs.Notice??""},
        {"empty",host&&pilot&&!VcsMedicalEvac.Assigned(pilot)&&!VcsTransport.Assigned(pilot)},
        {"seenTransfer",victim!=null&&VcsMedicalEvac.Absence(victim)=="EVAC"}
    };
    void LateUpdate()
    {
        if(!self||errors>0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try{Frame();}catch(Exception e){errors++;reason=e.GetBaseException().Message;Logger.LogError(e);}
    }
    void Frame()
    {
        if(!ready)
        {
            if(!GameManager.GetLocalPlayer<Player>(out player)||!player?.Aircraft||
               !player.Aircraft.IsLanded()||player.Aircraft.rb.velocity.sqrMagnitude>4f)return;
            if(stable==0)stable=Time.unscaledTime;
            if(Time.unscaledTime-stable<1.6f)return;
            team=Squad.Live.FirstOrDefault(x=>x&&x.Initialized&&x.Vehicle&&x.Spec.Key=="RIFLE_SQUAD"&&
                x.Mode==SquadMode.Ground&&(x.transform.position-player.Aircraft.transform.position).sqrMagnitude<100f*100f&&SquadOwnership.CanCommand(x,player)&&VcsRules.Leader(x)>=0);
            if(!team)return;
            host=team.Server;
            leader=VcsRules.Leader(team);healthy=team.AliveCount-1;
            victim=team.Members.First(m=>m.RuntimeIndex!=leader&&m.Role==Role.Rifle&&VcsRules.Eligible(team,m.RuntimeIndex));
            pilot=player.Aircraft;
            if(host)
            {
                NavigationPolicy.Hold(team);
                if(!Physics.Raycast(pilot.transform.position+Vector3.up*40,Vector3.down,out var hit,100f,
                    PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore))throw new Exception("No runway under Ibis");
                offset=pilot.transform.position.y-hit.point.y;
                bodies=pilot.GetAllParts().Where(p=>p&&p.rb).Select(p=>p.rb).Append(pilot.rb).Distinct().ToArray();
            }
            ready=true;
        }
        if(!player||!pilot||pilot.disabled||pilot.Player!=player||player.Aircraft!=pilot)
            throw new Exception(!player?"Pilot disconnected":!pilot?"Ibis removed":pilot.disabled?
                "Ibis disabled at "+pilot.radarAlt+" m, scripted flight phase "+mode:
                pilot.Player!=player?"Ibis reassigned in flight phase "+mode:"Pilot left the Ibis in phase "+mode);
        if(seen!=step.Value)
        {
            seen=step.Value;
            switch(seen)
            {
                case 1:VcsLink.Take(team,leader);break;
                case 2:victim.Part.TakeDamage(0,0,0,0,victim.Part.hitPoints+1,PersistentID.None);break;
                case 3:case 5:
                    if(!Own||!VcsMedical.Down(victim))throw new Exception("Assignment or injury missing");
                    AccessTools.Method(typeof(VcsTactical),"Send").Invoke(null,new object[]{team,TacticalTask.Evacuate});
                    break;
                case 4:VcsTransport.PilotReply(false);break;
                case 6:
                    goal=VcsTransport.PilotMarker;
                    if(ParaFlight.Horizontal(goal-team.transform.position.ToGlobalPosition()).magnitude>50)
                        throw new Exception("Offer did not contain the correct pickup point");
                    VcsTransport.PilotReply(true);
                    if(ParaFlight.Horizontal(goal-pilot.GlobalPosition()).magnitude>36f)BeginFlight(16);
                    break;
                case 7:
                    if(!returning)throw new Exception("Pilot has no receiving-base assignment");
                    goal=VcsTransport.PilotMarker;departure=pilot.GlobalPosition();
                    if(ParaFlight.Horizontal(goal-departure).magnitude<65)throw new Exception("Receiving base marker missing");
                    BeginFlight(42);break;
                case 8:
                    if(host||!returning||!patients||patients.Mode!=SquadMode.Carried||!Own)
                        throw new Exception("No live patient manifest to challenge");
                    claim=true;
                    VcsLink.Take(patients,victim.RuntimeIndex);
                    if(!VcsLink.Pending)throw new Exception("Client did not transmit passenger claim");
                    break;
            }
        }
        if(host)
        {
            VcsMedicalEvac.Status(team,out byte value,out _);
            phase=(VcsMedicalEvac.Stage)value;
        }
        else phase=(VcsMedicalEvac.Stage)(VcsSquadTactics.Find(team)?.Evac??0);
        if(phase==VcsMedicalEvac.Stage.Aborted&&!boarded)declined=true;
        if(!tracked&&mark!=null&&phase==VcsMedicalEvac.Stage.Inbound&&mark(team,out var point)&&
           VcsMedicalEvac.Approach(team)=="INBOUND"&&(point-team.transform.position.ToGlobalPosition()).sqrMagnitude<2500)
        {
            uint id;
            if(host)VcsMedicalEvac.Status(team,out _,out id);
            else id=VcsSquadTactics.Find(team)?.AircraftId??0u;
            if(id!=0&&new PersistentID{Id=id}.TryGetUnit(out var unit)&&unit is Aircraft escort&&escort&&
               escort.NetworkHQ==team.Vehicle.NetworkHQ&&
               (host?seen==6&&escort==pilot&&(point-goal).sqrMagnitude<.01f:
                Own&&escort!=pilot&&VcsTransport.CommandLabel(team)=="TRACK RIDE"))
            {tracked=true;observed=point;medId=id;}
        }
        if(tracked&&phase==VcsMedicalEvac.Stage.Returning&&!mark(team,out _))cleared=true;
        if(!host&&Own&&token==0)token=VcsLink.Assignment(team);
        separate&=team.Mode==SquadMode.Ground&&team.Vehicle&&!team.Vehicle.disabled&&
            (host?!VcsLink.Local:token==0||Own&&VcsLink.Assignment(team)==token&&!VcsDeath.Blocked);
        if(!patients&&seen>=2)
        {
            foreach(var s in Squad.Live)
                if(s&&s!=team&&s.Initialized&&s.SpecIndex==team.SpecIndex&&s.CarrierId!=0&&
                   (s.Mode==SquadMode.Boarding||s.Mode==SquadMode.Carried)){patients=s;break;}
        }
        if(host&&Status=="PICK UP CASUALTIES")accepted=true;
        if(patients)
        {
            var patient=patients.Members[victim.RuntimeIndex];
            boarded|=patients.Mode==SquadMode.Boarding&&phase==VcsMedicalEvac.Stage.Boarding;
            stabilized|=patient.Part&&Mathf.Abs(patient.Part.hitPoints-24)<.1f&&
                (patients.Mode==SquadMode.Boarding||patients.Mode==SquadMode.Carried);
            carried|=patients.Mode==SquadMode.Carried&&patients.AliveCount==1;
            returning|=carried&&phase==VcsMedicalEvac.Stage.Returning&&(!host||Status=="DELIVER TO BASE");
            // Native replication can publish the two squad records on adjacent
            // frames. Check conservation continuously on host, then at stable
            // states on the replica once the transfer marker and HP arrive.
            if(host||carried&&team.AliveCount==healthy||healed)
                conserved&=team.AliveCount==healthy&&patients.AliveCount==1&&patient.Role==victim.Role&&
                    victim.Part.hitPoints<=0&&patient.Part.hitPoints>0;
            delivered|=returning&&phase==VcsMedicalEvac.Stage.Complete;
            healed|=delivered&&patients.Mode==SquadMode.Ground&&patient.Part.hitPoints>99&&
                !patient.Model.Dead&&VcsRules.Eligible(patients,patient.RuntimeIndex)&&team.AliveCount==healthy;
        }
        if(host&&seen==7)
        {
            departed|=!pilot.IsLanded()&&pilot.radarAlt>8f;
            travel=Mathf.Max(travel,ParaFlight.Horizontal(pilot.GlobalPosition()-departure).magnitude);
        }
        var state=phase+" / "+Status+" / "+(patients?patients.Mode.ToString():"none");
        if(state!=prior)
        {
            prior=state;
            Logger.LogInfo("Medical peer "+state+" / movement "+mode+" / delivered "+delivered+" / credited "+received);
        }
    }

    void BeginFlight(float altitude)
    {
        mode=1;
        cruise=ParaFlight.Horizontal(pilot.rb.linearVelocity);
        climb=pilot.rb.linearVelocity.y;
        clearance=altitude+Mathf.Max(0,pilot.transform.position.y-goal.ToLocalPosition().y-offset);
        Logger.LogInfo("Test pilot leg "+ParaFlight.Horizontal(goal-pilot.GlobalPosition()).magnitude+" m, clearance "+clearance);
    }

    // Test pilot guidance only. The aircraft moves under ordinary physics
    // and remains owned by the player. Let the landing gear settle normally.
    void FixedUpdate()
    {
        if(!self||errors>0||!host||mode==0||!pilot||pilot.disabled||!MissionManager.IsRunning)return;
        var pos=pilot.transform.position;
        var end=goal.ToLocalPosition();
        var delta=ParaFlight.Horizontal(end-pos);
        float gap=delta.magnitude;
        float height=pos.y-end.y-offset;
        // A step change from vertical motion to cruise can kill the
        // pilot without damaging the aircraft. Limit both axes separately.
        if(mode==1&&height>=clearance-.55f)mode=2;
        if(mode==2&&gap<.65f&&cruise.sqrMagnitude<1f)mode=3;
        float dt=Time.fixedDeltaTime;
        var before=cruise+Vector3.up*climb;
        if(mode==4)
        {
            cruise=Vector3.zero;
            climb=Mathf.Clamp(pilot.rb.linearVelocity.y,-.52f,.09f);
        }
        else
        {
            float rise=mode<3?Mathf.Clamp((clearance-height)*.88f,-4f,5.25f):
                -Mathf.Clamp(height*.75f,.45f,4.6f);
            float cap=mode==2?Mathf.Min(20f,Mathf.Min(.93f*gap,Mathf.Sqrt(6.6f*gap))):0;
            cruise=Vector3.MoveTowards(cruise,delta.normalized*cap,dt*4.9f);
            climb=Mathf.MoveTowards(climb,rise,dt*4.6f);
            if(mode==3&&(height<.20f||pilot.IsLanded()&&pilot.radarAlt<.25f))mode=4;
        }
        var velocity=cruise+Vector3.up*climb;
        peak=Mathf.Max(peak,(velocity-before).magnitude);
        foreach(var body in bodies)
        {
            if(!body||body.isKinematic)continue;
            body.angularVelocity=Vector3.zero;
            body.linearVelocity=velocity;
        }
    }
}
