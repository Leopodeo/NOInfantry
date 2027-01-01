using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;

// The flight/peer cases observe a saved AI airframe. Only the solo floor
// case briefly poses the uncrewed AI Ibis and probes a refused release.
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
        step=Config.Bind("Probe","Step",0,"1 claim the mission cargo, 2 straight drop, 3 guided drop, 4 solo jump floor");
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
        $"distance={distance:F0} flight={elapsed:F1}s chuteLoss={canopyLoss:F1} chutes={seenChutes} "+
        $"LZ={guidedAim} animated={animated} marker={marker} lastETA={lastETA} error={etaError:F1}";
    public Dictionary<string,object> AgenticState()=>new(){
        {"ready",ready},{"aboard",aboard},{"step",stepSeen},{"carrier",carrier},{"teamId",teamId},{"token",token},
        {"orders",orders},{"acks",acks},{"accepted",accepted},{"reply",reply},{"route",route},{"pilot",pilot},
        {"approach",approach},{"distance",distance},{"startRange",initialDistance},{"progress",progress},{"travel",travel},
        {"markX",mark.x},{"markZ",mark.z},{"requestedMode",requestedMode},{"jumpMode",observedMode},
        {"phase",phase},{"pilotState",state},{"released",release},{"releaseHeight",releaseHeight},{"releaseRange",releaseRange},
        {"dropTime",dropTime},{"opened",opened},{"descending",descending},{"canopyLoss",canopyLoss},{"canopyTravel",canopyTravel},
        {"peakOpen",peakOpen},{"chutes",seenChutes},{"guidedAim",guidedAim},{"landed",landed},{"landedRange",landedRange},
        {"alive",team?team.AliveCount:0},{"retained",retained},{"elapsed",elapsed},{"done",done},
        {"errors",errors},{"reason",reason},{"trace",Trace()},
        {"animated",animated},{"firstETA",firstETA},{"countdown",countdown},{"marker",marker},
        {"suspension",suspension},{"releasedHarness",suspension&&landed&&(!rig||!rig.gameObject.activeInHierarchy)},
        {"etaError",etaError},{"etaValid",etaError>=0&&etaError<=Mathf.Max(10f,firstETA*.35f)},
        {"floorLow",floorLow},{"floorHigh",floorHigh},{"floorHover",floorHover},{"floorRefusal",floorRefusal},
        {"floorStraight",floorStraight},{"floorGuidedHeld",floorGuidedHeld},{"floorRope",floorRope},
        {"floorRefusalRetained",floorRefusalRetained},{"floorModesRetained",floorModesRetained},
        {"floorHoverSite",floorHoverSite},{"floorRetained",floorRetained},{"floorFinished",floorFinished}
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
        if(requestedMode!=0)
        {
            if(leader.Phase==FlightPhase.Chute)ObserveView();
            else if(firstETA>0&&etaError<0&&leader.Phase!=FlightPhase.Falling&&leader.Phase!=FlightPhase.Waiting)
                etaError=Mathf.Abs(Time.time-prediction);
        }
        if(leader.Phase!=FlightPhase.Chute)return;
        var pos=team.transform.TransformPoint(leader.Position).ToGlobalPosition();
        if(!opened){opened=true;openedAt=pos;openedTime=Time.time;}
        canopyLoss=Mathf.Max(canopyLoss,openedAt.y-pos.y);
        canopyTravel=Mathf.Max(canopyTravel,Range(openedAt,pos));
        descending|=canopyLoss>8f&&Time.time-openedTime>.9f&&VcsView.Active&&!VcsView.Seated;
    }
    float floorLow,floorHigh,floorHover;
    string floorRefusal="",floorHoverSite="";
    bool floorRefusalRetained,floorModesRetained;
    bool floorStraight,floorGuidedHeld,floorRope,floorRetained,floorFinished;
    void ProbeFloor()
    {
        stepSeen=4;
        Check(ride&&ride.IsServer&&!ride.Player&&ride!=parked&&ride.LocalSim&&mount&&mount.ammo>0,
            "Expected the original AI Ibis and loaded station");
        Check(SelectSite(true,out var site),"No clear terrain for the low-hover check");
        var spec=mount.definition.unitPrefab.GetComponent<Squad>().Spec;
        Check(ParachutePlan.Capable(spec)&&TransportPolicy.IndividualAirdrop,"Need a steerable squad with individual jumps enabled");
        var old=ParachutePlan.For(ride);
        var count=mount.ammo;
        int carried=Transport.Carried(ride).Length;
        var tail=ride.transform;
        var position=tail.position;
        var rotation=tail.rotation;
        var level=Quaternion.Euler(0,tail.eulerAngles.y,0);
        var turn=level*Quaternion.Inverse(rotation);
        var saved=ride.GetAllParts().Where(p=>p&&p.rb).Select(p=>p.rb).Concat(new[]{ride.rb}).Distinct()
            .Select(b=>new{body=b,point=b.position,angle=b.rotation}).ToArray();
        var velocity=ride.rb.linearVelocity;
        void Pose(Vector3 center,bool restore)
        {
            tail.SetPositionAndRotation(center,restore?rotation:level);
            foreach(var part in saved)
            {
                var p=restore?part.point:center+turn*(part.point-position);
                var q=restore?part.angle:turn*part.angle;
                // DoorRouting samples the ramp's Transform, while aircraft
                // parts can have their own interpolated Rigidbody. Move both
                // before trying any lanes within this one rendered frame.
                part.body.transform.SetPositionAndRotation(p,q);
                part.body.position=p;part.body.rotation=q;
            }
            if(!ride.rb.isKinematic)ride.rb.linearVelocity=restore?velocity:Vector3.zero;
            Physics.SyncTransforms();
            // Ask the native sensor to measure terrain, including the Ibis
            // spawn offset, rather than assigning a synthetic radarAlt value.
            ride.CheckRadarAlt();
        }
        float Height(float target)
        {
            var center=site.ToLocalPosition()+Vector3.up*(target+ride.definition.spawnOffset.y);
            Pose(center,false);
            if(Mathf.Abs(ride.radarAlt-target)>.025f)
                Pose(center+Vector3.up*(target-ride.radarAlt),false);
            Check(Mathf.Abs(ride.radarAlt-target)<.1f,$"Native AGL {ride.radarAlt:F3}, expected {target:F2}");
            return ride.radarAlt;
        }
        bool Intact()=>mount&&mount.ammo==count&&Transport.Fresh(ride).SingleOrDefault()==mount&&
            Transport.Carried(ride).Length==carried&&Transport.SeatsUsed(ride)==Size&&ParachuteKit.Available(mount);
        try
        {
            ParachutePlan.Set(ride,0,false,default);
            floorLow=Height(49.75f);
            Check(!AirDrop.Validate(ride,out var low,spec)&&low.Contains("50 m AGL"),"Missing standard jump warning: "+low);
            Check(!AutomaticInsertion.Choose(ride,mount,out _,out var blocked)&&blocked.Contains("50 m AGL"),
                "AUTO below minimum: "+blocked);
            // Never press the release control without first verifying its
            // interlock. The fixture never needs to put anyone in freefall.
            floorRefusal=InfantryManifest.ReleaseFresh(ride,mount,Insertion.Parachute);
            floorRefusalRetained=Intact();
            Check(floorRefusal.Contains("50 m AGL")&&floorRefusalRetained,"Low cargo attempt: "+floorRefusal);
            floorHigh=Height(50.25f);
            floorStraight=AirDrop.Validate(ride,out var high,spec)&&
                AutomaticInsertion.Choose(ride,mount,out var choice,out _)&&choice==Insertion.Parachute;
            Check(floorStraight,"Straight chute did not become eligible: "+high);
            foreach(byte mode in new byte[]{1,2})
            {
                ParachutePlan.Set(ride,mode,false,default);
                Check(!AirDrop.Validate(ride,out var why,spec)&&why.Contains(ParachutePlan.Name(mode))&&why.Contains("AGL"),
                    "Higher minimum lost: "+ParachutePlan.Name(mode)+" "+why);
                Check(AirDrop.Validate(ride,out _,spec,0),"Pilot mode displaced an explicit passenger straight jump");
            }
            floorGuidedHeld=true;
            floorModesRetained=Intact();
            Check(floorModesRetained,"Cargo changed during the upper threshold or passenger mode checks");
            // A clear centre is insufficient for the Ibis. The rear line
            // extends behind it, and every selected exit must be clear.
            // Keep the full set of stock exits and search the surrounding
            // open ground using the actual aircraft and native rope checks.
            var search=site.ToLocalPosition();
            bool lanes=false;
            string rope="No acceptable surface";
            for(int i=0;i<41&&!lanes;i++)
            {
                var test=search;
                if(i!=0)test+=Quaternion.Euler(0,45*((i-1)%8),0)*Vector3.forward*(12+12*((i-1)/8));
                if(!ParachutePlan.LandingZone(test.ToGlobalPosition(),out var landing))continue;
                site=landing;
                floorHover=Height(12f);
                lanes=FastRope.Validate(ride,out rope);
                if(lanes)
                {
                    foreach(var portal in FastRope.Portals(ride))
                    {
                        Check(FastRope.TryLane(ride,portal,out var lane,out var why),"Rope route changed: "+why);
                        floorHoverSite+=$"door {portal} at {site.x:F0}/{site.z:F0}, cable {lane.Top.y-lane.Foot.y:F2} m ";
                    }
                }
            }
            Check(lanes,"No valid low-hover site with all selected lanes: "+rope);
            floorRope=AutomaticInsertion.Choose(ride,mount,out var exit,out _)&&exit==Insertion.Rope&&
                !AirDrop.Validate(ride,out _,spec,0);
            Check(floorRope,"AUTO did not preserve the low-hover rope option");
        }
        finally
        {
            Pose(position,true);
            ParachutePlan.Set(ride,old.Mode,old.HasLZ,old.LZ,true);
        }
        floorRetained=Intact()&&player.Aircraft==parked&&!ride.Player;
        Check(floorRetained,"Cargo, parachutes or pilot changed");
        Logger.LogInfo($"Jump floor AGL {floorLow:F3} refused, {floorHigh:F3} straight only, {floorHover:F3} rope, station retained");
        done=true;
    }
    void Frame()
    {
        if(!ready){ready=FindRide();return;}
        if(step.Value==4)
        {
            try{ProbeFloor();}finally{floorFinished=true;}
            return;
        }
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
            if(firstETA>0&&etaError<0)etaError=Mathf.Abs(Time.time-prediction);
            landedRange=Range(rider.Part.transform.position.ToGlobalPosition(),mark);
            bool feet=team.AliveCount==Size&&team.Members.All(m=>m.Part&&m.Part.hitPoints>0&&m.Hitbox.enabled)&&
                VcsMotor.Driver(rider)!=null&&VcsView.Active&&!VcsView.Seated;
            if(!feet)settleAt=0;
            else if(settleAt==0)settleAt=Time.time;
            else if(Time.time-settleAt>2f)Finish();
        }
    }
    bool peerCommand,peerInit,animated,countdown,suspension;
    readonly List<Vector3> bands=new List<Vector3>(1200);
    void Finish()
    {
        if(suspension)Check(!rig||!rig.gameObject.activeInHierarchy,"The personal parachute rig survived the return to ground");
        done=true;
    }
    bool HarnessInView(Camera camera)
    {
        var belt=rig.Find("Shoulder harness");
        if(!belt||!belt.gameObject.activeInHierarchy||!belt.GetComponent<MeshRenderer>().enabled)return false;
        var mesh=belt.GetComponent<MeshFilter>().sharedMesh;
        if(!mesh||mesh.subMeshCount==0||mesh.GetIndexCount(0)==0)return false;
        mesh.GetVertices(bands);
        bool above=false,side=false;
        for(int i=0;i<bands.Count;i++)
        {
            var p=bands[i];
            above|=p.y>2;
            if(!side&&p.z>.12f&&p.z<.31f&&Mathf.Abs(p.x)>.17f&&Mathf.Abs(p.y)<.16f)
            {
                var v=camera.WorldToViewportPoint(belt.TransformPoint(p));
                side=v.z>0&&v.x>.005f&&v.x<.995f&&v.y>.01f&&v.y<.99f;
            }
            if(above&&side)return true;
        }
        return false;
    }
    int firstETA=-1,lastETA=-1;
    float prediction,etaError=-1,gripTime;
    Vector3 leftStart,rightStart;
    string marker="";
    Transform rig;
    // Sample the active rendered grips and the HUD's formatted output, not the
    // physics calculator. A passenger ETA cached before exit must not pass.
    static readonly System.Reflection.FieldInfo hudPhase=AccessTools.Field(typeof(VcsHud),"jumpPhase"),
        hudPoint=AccessTools.Field(typeof(VcsHud),"jumpPoint"),hudText=AccessTools.Field(typeof(VcsHud),"jumpText"),
        hudAssigned=AccessTools.Field(typeof(VcsHud),"realJumpPoint"),hudId=AccessTools.Field(typeof(VcsHud),"jumpId");
    void ObserveView()
    {
        var manager=CameraStateManager.i;
        if(!manager||!VcsView.Active||VcsView.Seated)return;
        if(!rig)
            foreach(Transform child in manager.transform)
                if(child.name=="BattleSpace / personal rig"&&child.gameObject.activeInHierarchy){rig=child;break;}
        if(rig&&!animated)
        {
            var left=rig.Find("Left brake");var right=rig.Find("Right brake");
            if(left&&right&&left.gameObject.activeInHierarchy&&right.gameObject.activeInHierarchy&&
                left.GetComponent<MeshRenderer>().enabled&&right.GetComponent<MeshRenderer>().enabled)
            {
                if(gripTime==0){gripTime=Time.time;leftStart=left.localPosition;rightStart=right.localPosition;}
                else if(Time.time-gripTime>.12f&&(leftStart-left.localPosition).sqrMagnitude>1e-6f&&
                    (rightStart-right.localPosition).sqrMagnitude>1e-6f)
                {
                    bool Projected(Transform handle)
                    {
                        var v=manager.mainCamera.WorldToViewportPoint(handle.position);
                        return v.z>0&&v.x>.025f&&v.x<.975f&&v.y>.025f&&v.y<.975f;
                    }
                    suspension|=HarnessInView(manager.mainCamera);
                    animated=suspension&&Projected(left)&&Projected(right);
                }
            }
        }
        if(!guidedAim||(FlightPhase)hudPhase.GetValue(null)!=FlightPhase.Chute||
            (uint)hudId.GetValue(null)!=teamId||!(bool)hudAssigned.GetValue(null)||
            Range((GlobalPosition)hudPoint.GetValue(null),mark)>=8f)return;
        string text=hudText.GetValue(null) as string;
        if(string.IsNullOrEmpty(text)||!text.StartsWith("LZ",StringComparison.Ordinal))return;
        int cut=text.IndexOf("ETA ",StringComparison.Ordinal);
        if(cut<0||text==marker)return;
        marker=text;
        var parts=text.Substring(cut+4).Split(':');
        if(parts.Length!=2||!int.TryParse(parts[0],out int minutes)||!int.TryParse(parts[1],out int seconds))return;
        lastETA=minutes*60+seconds;
        if(firstETA<0&&lastETA>2){firstETA=lastETA;prediction=Time.time+lastETA;}
        countdown|=firstETA>2&&lastETA<firstETA;
    }
    Player passenger;
    // The client claims the manifest and orders the drop. The host can only
    // observe the normal authoritative assignment and the existing pilot.
    // Headless clients have a live control lease but do not render a seat.
    // The rendered pass checks the camera and grip transforms separately.
    static bool Graphics=>SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null;
    void PeerFrame()
    {
        bool server=NetworkManagerNuclearOption.i.Server.Active;
        // A host can spend a minute in the saved mission before the remote
        // peer finishes loading. Do a fresh manifest lookup on both ends.
        if(!peerInit){peerInit=true;ready=false;ride=null;mount=null;carrier=0;requestedMode=2;}
        stepSeen=step.Value;
        if(!ready)
        {
            state="Waiting for local aircraft";
            if(!GameManager.GetLocalPlayer<Player>(out player)||!player||!player.HQ||!player.Aircraft)return;
            parked=player.Aircraft;
            state="Waiting for replicated Ibis manifest";
            if(!ride)ride=FindObjectsOfType<Aircraft>().FirstOrDefault(a=>a&&a!=parked&&!a.Player&&
                a.HQ.Value==player.HQ&&Transport.IsIbis(a.definition)&&Transport.Fresh(a).Length==1);
            if(!ride)return;
            mount=Transport.Fresh(ride).SingleOrDefault();
            if(!mount||!VcsCabin.Inspect(player,ride,mount,out _,out state))return;
            state="Waiting for airborne squad";
            if(!ParachuteKit.Available(mount)||mount.definition.unitPrefab.GetComponent<Squad>().Spec.Key!="PARATROOPER")return;
            state="Manifest ready";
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
                if(!team||team.CarrierId!=carrier||!VcsJourney.GuidedOption||Graphics&&!VcsView.Seated)
                {
                    if(joining)state=$"Client claim {team!=null} match={team&&team.CarrierId==carrier} guided={VcsJourney.GuidedOption} seat={VcsView.Seated} rendered={Graphics}";
                    return;
                }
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
        Check(retained,$"Passenger or carrier changed. Token {VcsLink.Assignment(team)} current {VcsLink.Index} parked {player.Aircraft==parked} owner {VcsLink.Controller(team)==passenger}");
        if(!server&&!peerCommand&&step.Value==12)
        {
            peerCommand=true;
            Check(SelectSite(false,out mark),"No clear landing area");
            ordering=true;
            try{VcsJourney.OrderJump(mark.ToLocalPosition(),false);}
            finally{ordering=false;}
            Check(orders==1&&requestId!=0,"Expected a single order");
        }
        if(!server&&acks>0)Check(accepted,"Rejected: "+reply);
        if(team.Mode==SquadMode.Carried)
        {
            if(server&&VcsAirPolicy.Trip(ride,out var plan,out _,out _)&&plan.Method==Insertion.Parachute&&
                plan.Authored&&plan.AuthoredJumpMode==requestedMode){mark=plan.Site;route=true;}
            return;
        }
        if(team.Mode==SquadMode.Paradropping)
        {
            release=true;
            var f=team.Flight;
            if(f?.Members==null||f.Members.Length!=Size)return;
            observedMode=f.JumpMode;
            guidedAim|=f.HasLZ&&Range(f.LZ,mark)<8f;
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
                descending|=canopyLoss>15f&&(server||!Graphics||VcsView.Active&&!VcsView.Seated);
                if(!server)ObserveView();
            }
            else if(!server&&firstETA>0&&etaError<0&&
                (f.Members[index]?.Phase==FlightPhase.Landing||f.Members[index]?.Phase==FlightPhase.Assembling))
                etaError=Mathf.Abs(Time.time-prediction);
        }
        if(release&&team.Mode==SquadMode.Ground&&team.CarrierId==0&&team.AliveCount==Size&&
            (server||!Graphics||VcsView.Active&&!VcsView.Seated))
        {
            landed=true;phase="Ground";
            if(!server&&firstETA>0&&etaError<0)etaError=Mathf.Abs(Time.time-prediction);
            landedRange=Range(rider.Part.transform.position.ToGlobalPosition(),mark);
            if(settleAt==0)settleAt=Time.time;
            if(Time.time-settleAt>1.5f)Finish();
        }
    }
    void LateUpdate()
    {
        if(!self||done||errors>0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try
        {
            if(step.Value>=10)PeerFrame();
            else if(NetworkManagerNuclearOption.i.Server.Active)Frame();
            if(Time.unscaledTime>=lastLog)
            {lastLog=Time.unscaledTime+4f;Logger.LogInfo(Trace());}
        }
        catch(Exception ex){errors++;reason=ex.GetBaseException().Message;Logger.LogError(Trace()+" "+ex);}
    }
}
