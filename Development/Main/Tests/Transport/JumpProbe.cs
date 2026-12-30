using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;

// This fixture observes a saved AI airframe. It never writes a flight plan,
// moves a pilot, spawns a soldier, advances a chute or commands a release.
[BepInPlugin(Guid,"Private AI passenger paradrop","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    const string Guid="leo.vcs.jumpproof";
    const int Size=10;
    static VcsPeerTest self;
    Harmony hooks;
    ConfigEntry<int> step;
    Player player;
    Aircraft ride,parked;
    MountedUnit mount;
    Squad team;
    Member[] original;
    Member rider;
    GlobalPosition mark,origin,openedAt;
    uint carrier,teamId,token,requestId;
    int index=-1,errors,orders,acks,stepSeen,observedMode=-1,requestedMode=-1,peakOpen,seenChutes;
    float start,lastLog,orderedAt,settleAt,openedTime,initialDistance,distance,progress,travel,releaseHeight;
    float releaseRange,canopyLoss,canopyTravel,landedRange,elapsed,dropTime;
    bool ready,joining,aboard,ordering,accepted,route,pilot,approach,release,opened,descending,guidedAim,landed,done;
    bool retained=true;
    string reason="",reply="",state="",phase="";
    readonly bool[] witnessed=new bool[Size];

    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        self=this;
        step=Config.Bind("Probe","Step",0,"1 claim the mission cargo, 2 straight drop, 3 guided drop");
        hooks=new Harmony(Guid);
        hooks.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
        hooks.Patch(AccessTools.Method(typeof(VcsOrders),"Send"),
            prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Sending)));
        hooks.Patch(AccessTools.Method(typeof(VcsOrders),"Receipt"),
            prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Receipt)));
    }
    void OnDestroy(){hooks?.UnpatchSelf();self=null;}
    // Keep the normal Ibis payload. Bound the framework's hardpoint telemetry.
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        if(type=="UtilityHelo1"&&__result.TryGetValue("sets",out var value)&&value is List<Dictionary<string,object>> rows)
            foreach(var row in rows)row.Remove("mounts");
    }
    static void Sending(byte[] __0)
    {
        if(!self||!self.ordering||__0==null||__0.Length<4)return;
        self.requestId=BitConverter.ToUInt32(__0,0);self.orders++;
    }
    static void Receipt(MapOrderReceipt.Result __0)
    {
        if(!self||self.requestId==0||__0.Id!=self.requestId)return;
        self.acks++;self.reply=__0.Text??"";
        self.accepted=__0.Accepted>0;
    }
    static void Check(bool good,string text){if(!good)throw new InvalidOperationException(text);}
    static float Range(GlobalPosition a,GlobalPosition b)=>ParaFlight.Horizontal(a-b).magnitude;
    string Trace()=>$"step={stepSeen} team={teamId} aircraft={carrier} mode={team?.Mode} pilot={state} "+
        $"phase={phase} lease={token} command={requestId} reply={reply} notice={Vcs.Notice} "+
        $"distance={distance:F0} flight={elapsed:F1}s chuteLoss={canopyLoss:F1} chutes={seenChutes}";
    public Dictionary<string,object> AgenticState()=>new(){
        {"ready",ready},{"aboard",aboard},{"step",stepSeen},{"carrier",carrier},{"teamId",teamId},{"token",token},
        {"orders",orders},{"acks",acks},{"accepted",accepted},{"reply",reply},{"route",route},{"pilot",pilot},
        {"approach",approach},{"distance",distance},{"startRange",initialDistance},{"progress",progress},{"travel",travel},
        {"markX",mark.x},{"markZ",mark.z},{"requestedMode",requestedMode},{"jumpMode",observedMode},
        {"phase",phase},{"pilotState",state},{"released",release},{"releaseHeight",releaseHeight},{"releaseRange",releaseRange},
        {"dropTime",dropTime},{"opened",opened},{"descending",descending},{"canopyLoss",canopyLoss},{"canopyTravel",canopyTravel},
        {"peakOpen",peakOpen},{"chutes",seenChutes},{"guidedAim",guidedAim},{"landed",landed},{"landedRange",landedRange},
        {"alive",team?team.AliveCount:0},{"retained",retained},{"elapsed",elapsed},{"done",done},
        {"errors",errors},{"reason",reason},{"trace",Trace()}
    };

    bool FindRide()
    {
        if(!GameManager.GetLocalPlayer<Player>(out player)||!player||!player.HQ||!player.Aircraft||
            !player.Aircraft.IsLanded()||player.Aircraft.rb.linearVelocity.sqrMagnitude>4f)return false;
        parked=player.Aircraft;
        if(!ride)ride=FindObjectsOfType<Aircraft>().FirstOrDefault(a=>a&&a.IsServer&&!a.Player&&a!=parked&&
            a.HQ.Value==player.HQ&&Transport.IsIbis(a.definition)&&!a.IsLanded()&&Transport.Fresh(a).Length==1);
        if(!ride)return false;
        mount=Transport.Fresh(ride).SingleOrDefault();
        if(!mount||!VcsCabin.Eligible(ride,mount)||!ride.LocalSim||ride.radarAlt<50||
            !VcsAirMission.Plan(ride,out var old,out _)||Mathf.Abs(old.z+19100)>15)return false;
        if(start==0)start=Time.time;
        if(Time.time-start<.8f)return false;
        carrier=ride.persistentID.Id;
        Check(Transport.SeatsUsed(ride)==Size&&ParachuteKit.Available(mount)&&
            mount.definition.unitPrefab.GetComponent<Squad>().Spec.Key=="PARATROOPER","Missing the ten airborne paratroopers");
        return true;
    }
    void Claim()
    {
        if(!joining)
        {
            if(step.Value!=1)return;
            joining=true;stepSeen=1;
            VcsManifest.Request(ride,mount);
        }
        var s=VcsLink.Local;
        if(!s||s.Mode!=SquadMode.Carried||s.CarrierId!=carrier||!VcsView.Seated||!VcsJourney.Tracking)return;
        var occupants=Transport.Carried(ride);
        Check(s.Server&&s.Spec.Key=="PARATROOPER"&&ParachuteKit.Available(s)&&s.AliveCount==Size&&
            occupants.Length==1&&occupants[0]==s&&Transport.Fresh(ride).Length==0&&Transport.SeatsUsed(ride)==Size,
            "The live paratroopers did not replace the original cargo mount");
        team=s;teamId=s.Vehicle.persistentID.Id;token=VcsLink.Assignment(s);index=VcsLink.Index;
        Check(index==VcsRules.Leader(s)&&index>=0&&token!=0&&VcsLink.Controls(player,s),"Passenger control was not granted");
        original=s.Members.ToArray();rider=original[index];aboard=true;
    }
    // Use real terrain and the same two landing checks as the order handler.
    // Avoid a roof or slope if the first mark no longer has a clear footprint.
    static bool SelectSite(bool straight,out GlobalPosition site)
    {
        foreach(float x in straight?new[]{27877f,27930f,27817f}:new[]{28025f,27965f,27922f})
        foreach(float z in new[]{-18860f,-18922f,-18788f})
        {
            if(!AircraftLandingZones.Surface(new GlobalPosition(x,139,z),out var surface)||
                !ParachutePlan.LandingZone(surface,out var center))continue;
            bool clear=true;
            foreach(var d in new[]{Vector3.forward,Vector3.right,Vector3.back,Vector3.left})
            {
                var sample=(center.ToLocalPosition()+d*24f).ToGlobalPosition();
                if(!ParachutePlan.LandingZone(sample,out var edge)||Mathf.Abs(edge.y-center.y)>3f){clear=false;break;}
            }
            if(clear){site=center;return true;}
        }
        site=default;return false;
    }
    void Command()
    {
        if(step.Value!=2&&step.Value!=3)return;
        bool straight=step.Value==2;
        Check(SelectSite(straight,out mark),"No clear landing area around the intended mark");
        Check(ride&&!ride.Player&&!ride.IsLanded()&&team.Mode==SquadMode.Carried,"Jump must begin in flight");
        origin=ride.GlobalPosition();initialDistance=Range(origin,mark);
        Check(initialDistance>800,"Mission started too close to the drop");
        stepSeen=step.Value;requestedMode=straight?0:2;orderedAt=Time.time;
        ordering=true;
        try{VcsJourney.OrderJump(mark.ToLocalPosition(),straight);}
        finally{ordering=false;}
        Check(orders==1&&requestId!=0,"Passenger command did not issue exactly one jump order");
        Logger.LogInfo($"Requested mode {requestedMode}, range {initialDistance:F0} m to {mark.x:F0}, {mark.z:F0}");
    }
    void TrackPilot()
    {
        Check(ride&&!ride.disabled&&ride.IsServer&&!ride.Player&&ride.persistentID.Id==carrier&&
            !ride.IsLanded(),"The original AI Ibis left the airborne delivery");
        var aviator=ride.pilots.FirstOrDefault(p=>p);
        var current=aviator?F.Get<PilotBaseState>(aviator,"currentState"):null;
        state=current?.GetType().Name??"";
        if(VcsAirPolicy.Trip(ride,out var plan,out _,out _)&&plan.Method==Insertion.Parachute&&
           plan.Authored&&plan.AuthoredJumpMode==requestedMode&&Range(plan.Site,mark)<8f)route=true;
        pilot|=route&&current is InfantryTransportPilotState;
        var position=ride.GlobalPosition();distance=Range(position,mark);
        progress=Mathf.Max(progress,initialDistance-distance);
        travel=Mathf.Max(travel,Range(position,origin));
        approach|=pilot&&progress>20f&&travel>30f;
        if(team.Mode!=SquadMode.Paradropping)return;
        Check(accepted&&route&&pilot&&team.CarrierId==carrier,"Uncommanded drop or changed aircraft");
        release=true;dropTime=elapsed;releaseRange=distance;releaseHeight=(position-mark).y;
        Check(releaseHeight>45f,"Drop began too close to the ground");
    }
    void ObserveChutes()
    {
        var f=team.Flight;
        Check(f!=null&&!f.RopeMode&&!f.VerticalSpawnDescent&&f.Members.Length==Size,
            "Expected native airborne release from the Ibis");
        observedMode=f.JumpMode;
        Check(observedMode==requestedMode,"The selected jump type did not reach actual canopy physics");
        guidedAim|=f.HasLZ&&Range(f.LZ,mark)<8f;
        int now=0;
        for(int i=0;i<Size;i++)
        {
            var member=f.Members[i];
            if(member.Phase!=FlightPhase.Chute)continue;
            now++;
            if(!witnessed[i]){witnessed[i]=true;seenChutes++;}
        }
        peakOpen=Math.Max(peakOpen,now);
        var leader=f.Members[index];
        phase=leader.Phase.ToString();
        if(leader.Phase!=FlightPhase.Chute)return;
        var pos=team.transform.TransformPoint(leader.Position).ToGlobalPosition();
        if(!opened){opened=true;openedAt=pos;openedTime=Time.time;}
        canopyLoss=Mathf.Max(canopyLoss,openedAt.y-pos.y);
        canopyTravel=Mathf.Max(canopyTravel,Range(openedAt,pos));
        descending|=canopyLoss>8f&&Time.time-openedTime>.9f&&VcsView.Active&&!VcsView.Seated;
    }
    void Frame()
    {
        if(!ready){ready=FindRide();return;}
        if(!aboard){Claim();return;}
        retained&=team&&team.Vehicle&&team.Vehicle.persistentID.Id==teamId&&team.Members.SequenceEqual(original)&&
            VcsLink.Local==team&&VcsLink.Index==index&&team.Members[index]==rider&&VcsLink.Assignment(team)==token&&
            VcsLink.Controls(player,team)&&rider.Part&&rider.Part.hitPoints>0&&!rider.Model.Dead&&player.Aircraft==parked;
        Check(retained,"Passenger changed or control was lost");
        if(requestedMode<0){Command();return;}
        elapsed=Time.time-orderedAt;
        Check(acks==0||accepted,"Jump order rejected: "+reply);
        if(!release)TrackPilot();
        if(team.Mode==SquadMode.Paradropping)ObserveChutes();
        if(team.Mode==SquadMode.Ground)
        {
            Check(release&&descending&&team.CarrierId==0,"Passenger returned to ground without an observed parachute descent");
            landed=true;phase="Ground";
            landedRange=Range(rider.Part.transform.position.ToGlobalPosition(),mark);
            bool feet=team.AliveCount==Size&&team.Members.All(m=>m.Part&&m.Part.hitPoints>0&&m.Hitbox.enabled)&&
                VcsMotor.Driver(rider)!=null&&VcsView.Active&&!VcsView.Seated;
            if(!feet)settleAt=0;
            else if(settleAt==0)settleAt=Time.time;
            else if(Time.time-settleAt>2f)done=true;
        }
    }
    bool peerCommand;
    Player passenger;
    // The client claims the manifest and orders the drop. The host can only
    // observe the normal authoritative assignment and the existing pilot.
    void PeerFrame()
    {
        bool server=NetworkManagerNuclearOption.i.Server.Active;
        stepSeen=step.Value;
        if(!ready)
        {
            if(!GameManager.GetLocalPlayer<Player>(out player)||!player||!player.HQ||!player.Aircraft)return;
            parked=player.Aircraft;
            if(!ride)ride=FindObjectsOfType<Aircraft>().FirstOrDefault(a=>a&&a!=parked&&!a.Player&&
                a.HQ.Value==player.HQ&&Transport.IsIbis(a.definition)&&a.GlobalPosition().y>200&&Transport.Fresh(a).Length==1);
            if(!ride)return;
            mount=Transport.Fresh(ride).SingleOrDefault();
            if(!mount||!VcsCabin.Eligible(ride,mount)||!ParachuteKit.Available(mount))return;
            carrier=ride.persistentID.Id;
            ready=true;return;
        }
        if(!aboard)
        {
            if(!server&&!joining&&step.Value==11)
            {
                joining=true;
                VcsManifest.Request(ride,mount);
            }
            if(server)
            {
                team=Transport.Carried(ride).FirstOrDefault(t=>t&&VcsLink.Assignment(t)!=0);
                if(!team)return;
                passenger=VcsLink.Controller(team);
                if(!passenger)return;
                token=VcsLink.Assignment(team);
                Check(token!=0&&passenger!=player&&team.Server&&VcsLink.Local!=team,"Host stole passenger lease");
                index=VcsRules.Leader(team);
            }
            else
            {
                team=VcsLink.Local;
                if(!team||team.CarrierId!=carrier||!VcsView.Seated||!VcsJourney.Tracking)return;
                Check(!team.Server&&VcsLink.Index==VcsRules.Leader(team),"Remote leader not granted");
                index=VcsLink.Index;
            }
            if(team.Mode!=SquadMode.Carried||team.AliveCount!=Size)return;
            original=team.Members.ToArray();teamId=team.Vehicle.persistentID.Id;
            rider=original[index];aboard=true;return;
        }
        retained&=team&&team.Vehicle&&team.Vehicle.persistentID.Id==teamId&&team.Members.SequenceEqual(original)&&
            player.Aircraft==parked&&team.Members[index]==rider&&(server?
              VcsLink.Assignment(team)==token&&VcsLink.Controls(passenger,team)&&VcsLink.Local!=team:
              VcsLink.Local==team&&VcsLink.Index==index);
        Check(retained,"Passenger assignment or carrier changed");
        if(!server&&!peerCommand&&step.Value==12)
        {
            peerCommand=true;
            Check(SelectSite(true,out mark),"No clear landing area");
            ordering=true;
            try{VcsJourney.OrderJump(mark.ToLocalPosition(),true);}
            finally{ordering=false;}
            Check(orders==1&&requestId!=0,"Expected a single order");
        }
        if(!server&&acks>0)Check(accepted,"Rejected: "+reply);
        if(team.Mode==SquadMode.Carried)
        {
            if(server&&VcsAirPolicy.Trip(ride,out var plan,out _,out _)&&plan.Method==Insertion.Parachute&&
                plan.Authored&&plan.AuthoredJumpMode==0)route=true;
            return;
        }
        if(team.Mode==SquadMode.Paradropping)
        {
            release=true;
            var f=team.Flight;
            if(f?.Members==null||f.Members.Length!=Size)return;
            observedMode=f.JumpMode;
            int open=0;
            for(int i=0;i<Size;i++)
            {
                if(f.Members[i]?.Phase!=FlightPhase.Chute)continue;
                if(!witnessed[i]){witnessed[i]=true;seenChutes++;}
                open++;
            }
            peakOpen=Math.Max(peakOpen,open);
            phase=f.Members[index]?.Phase.ToString()??"";
            if(f.Members[index]?.Phase==FlightPhase.Chute)
            {
                var world=team.transform.TransformPoint(f.Members[index].Position).ToGlobalPosition();
                if(!opened){openedAt=world;opened=true;}
                canopyLoss=Mathf.Max(canopyLoss,openedAt.y-world.y);
                descending|=canopyLoss>15f&&(server||VcsView.Active&&!VcsView.Seated);
            }
        }
        if(release&&team.Mode==SquadMode.Ground&&team.CarrierId==0&&team.AliveCount==Size&&
            (server||VcsView.Active&&!VcsView.Seated))
        {
            landed=true;phase="Ground";
            if(settleAt==0)settleAt=Time.time;
            if(Time.time-settleAt>1.5f)done=true;
        }
    }
    void LateUpdate()
    {
        if(!self||done||errors>0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try
        {
            if(step.Value>=10)PeerFrame();else Frame();
            if(Time.unscaledTime>=lastLog)
            {lastLog=Time.unscaledTime+4f;Logger.LogInfo(Trace());}
        }
        catch(Exception ex){errors++;reason=ex.GetBaseException().Message;Logger.LogError(Trace()+" "+ex);}
    }
}
