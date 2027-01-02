using System;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal sealed partial class InfantryTransportPilotState : PilotBaseState
    {
        private readonly InfantrySortiePlan plan;
        private Insertion method;
        private GlobalPosition site;
        private Vector3 runDirection;
        private float hoverHeight, deadline, nextAssessment, nextAttempt, releasedAt, lastReject, nextDropReview;
        private byte jumpMode;
        private GlobalPosition approachOrigin;
        private AIInsertionRelease.Solution dropPlan;
        private bool fixedWing, approach, releaseStarted, finished, restoreHotDrop, previousHotDrop;
        private int remaining;
        private bool measuredOpenRamp;
        private float streamHalfSpan;
        private bool brakingLeg,passedBrake;
        private GlobalPosition brakePoint;
        private bool climbBeforeIngress;
        private GlobalPosition climbCentre;
        private float climbSide,climbRadius;
        private float climbUntil,climbLimit,lastDanger;
        private float sampleAt,previousHeight,attainable=float.PositiveInfinity;
        private float settledFor;
        private int initialLoad;

        // Count fresh and returned teams alike. A non-jump passenger staying
        // seated must not hold an aircraft over the LZ after the last jumper.
        private int TotalLoad() => Transport.Fresh(aircraft).Length+Transport.Carried(aircraft).Length;
        private int PendingLoad() => method!=Insertion.Parachute?TotalLoad():
            Transport.Fresh(aircraft).Count(ParachuteKit.Available)+
            Transport.Carried(aircraft).Count(ParachuteKit.Available);
        private bool StandardWaiting() =>
            Transport.Fresh(aircraft).Any(c=>ParachuteKit.Available(c)&&!Steerable(c))||
            Transport.Carried(aircraft).Any(s=>ParachuteKit.Available(s)&&!ParachutePlan.Capable(s.Spec));

        internal InfantryTransportPilotState(InfantrySortiePlan plan) => this.plan=plan;
        // Opt in only within the local passenger autopilot override.
        internal bool PassengerAutopilot;
        private bool AssistedRotor => aircraft.Player==null||(PassengerAutopilot&&aircraft.LocalSim);
        internal Insertion Method => method;
        internal bool ReleaseStarted => releaseStarted;
        internal bool KeepAssignedTask => !finished;
        internal void CancelForReplacement() => finished=true;
        internal AIInsertionRelease.Solution DropPlan => dropPlan;

        public override void EnterState(Pilot pilot)
        {
            Initialize(pilot);
            this.pilot=pilot;
            fixedWing=AIAircraftPolicy.FixedWing(aircraft);
            lightRotor=!fixedWing&&AIAircraftPolicy.LightRotor(aircraft);
            if(!fixedWing&&AssistedRotor&&aircraft.autopilot!=null&&plan.Method!=Insertion.Parachute)
            {
                try
                {
                    var hover=F.Get<object>(aircraft.autopilot,"hoverController");
                    if(hover!=null)neutralCollective=F.Get<float>(hover,"hoverThrottle");
                }
                catch(MissingFieldException){neutralCollective=-1f;}
            }
            plan.BeginTransit(aircraft);
            method=plan.Method;
            site=plan.Site;
            remaining=PendingLoad();
            initialLoad=TotalLoad();
            settledFor=0f;
            deadline=Time.time+Mathf.Clamp(95f+Flat(site-aircraft.transform.position.ToGlobalPosition()).magnitude/36f,95f,420f);
            ResetArrival(aircraft.GlobalPosition());
            runDirection=Flat(site-aircraft.transform.position.ToGlobalPosition()).normalized;
            if(runDirection.sqrMagnitude<.5f)runDirection=Flat(aircraft.transform.forward).normalized;
            stateDisplayName="Infantry transport Â· "+MethodName(method);
            if(method==Insertion.Parachute)ConfigureJump();
            Plugin.Log.LogInfo($"AI infantry sortie {aircraft.persistentID.Id}: {plan.Purpose}, {MethodName(method)}, {remaining} squads, goal offset={Flat(site-plan.Goal).magnitude:F0} m, interruptions={plan.Interruptions}.");
        }

        public override void UpdateState(Pilot pilot) {}

        public override void FixedUpdateState(Pilot pilot)
        {
            if(finished||aircraft==null||aircraft.disabled||aircraft.Player!=null||aircraft.autopilot==null)return;
            if(!releaseStarted&&(!AIAircraftPolicy.AllowsRelease(aircraft)||aircraft.GetFuelLevel()<.09f))
            {
                Finish(false,"release disabled or low fuel");
                return;
            }

            if(method==Insertion.Parachute&&!dropPlan.Valid)
            {Finish(false,"no reachable airborne release plan");return;}
            var position=aircraft.transform.position.ToGlobalPosition();
            var delta=Flat(site-position);
            float distance=delta.magnitude;
            bool cleared=releaseStarted&&!CabinOccupied();
            if(method==Insertion.Ground)
            {
                bool settled=distance<28f&&Transport.GroundSafe(aircraft)&&
                    Mathf.Abs(aircraft.rb.velocity.y)<.6f&&Flat(aircraft.rb.velocity).sqrMagnitude<1f;
                settledFor=settled?settledFor+Time.fixedDeltaTime:0f;
            }

            if(releaseStarted)
            {
                if(cleared)remaining=PendingLoad();
                if(cleared&&remaining==0){Finish(true,"troops clear of aircraft");return;}
                if(cleared&&jumpMode!=0&&StandardWaiting())
                {
                    ConfigureJump(standardOnly:true);
                    if(!dropPlan.Valid){Finish(true,"ordinary chute load retained without a release solution");return;}
                    releaseStarted=false;
                    deadline=Time.time+145f;
                    return;
                }
                if(cleared&&Time.time-releasedAt>22f)
                {
                    bool anyDelivered=TotalLoad()<initialLoad;
                    Finish(anyDelivered,"retained cargo was unable to leave safely");
                    return;
                }
                if(!cleared&&Time.time-releasedAt>80f&&Time.time>=nextAssessment)
                {
                    nextAssessment=Time.time+3f;
                    if(ReseatUnexited() && !CabinOccupied())
                    {
                        Finish(TotalLoad()<initialLoad,"blocked exit; intact squads retained aboard");
                        return;
                    }
                    // A partially dismounted squad keeps its original identity.
                    // Hold the safe posture until its remaining members clear.
                    stateDisplayName="Infantry transport Â· waiting for blocked exit";
                }
            }
            else if(Time.time<nextAssessment && plan.Interruptions>0 &&
                missileWarningSystem!=null && missileWarningSystem.IsWarning())
            {
                // A short repeat alert can start and clear between the scheduled
                // assessments. Require the full quiet window again before release.
                plan.MayUnloadAt=Time.time+TransportPauseProgress.ClearForRelease;
            }
            else if(Time.time>=nextAssessment)
            {
                nextAssessment=Time.time+1.5f;
                plan.SampleFuel(aircraft);
                bool threatened=missileWarningSystem!=null&&missileWarningSystem.IsWarning();
                if(threatened||Time.time>deadline||
                    plan.Purpose==InfantrySortiePlan.Intent.Rescue&&!AIAircraftPolicy.ValidPilot(plan.Pilot,aircraft)||
                    plan.Objective!=null&&plan.Objective.Status!=NuclearOption.SavedMission.ObjectiveStatus.Running)
                {Finish(false,threatened?"approach cancelled by missile warning":"approach cancelled",threatened);return;}

                if(method==Insertion.Parachute && jumpMode!=0 && Time.time>=nextDropReview)
                {
                    nextDropReview=Time.time+5f;
                    ReviewDropPlan();
                }

                // Recheck an automatic ground destination while there is still
                // time to change the approach. A late obstruction still gets the
                // normal footprint check. Never spend the cargo on a failed plan.
                plan.NoteApproach(aircraft);
                float transitSpeed=Flat(aircraft.rb.velocity).magnitude;
                float surveyRadius=Mathf.Max(700f,transitSpeed+transitSpeed*transitSpeed/10f);
                if(AIAircraftPolicy.ProtectedArrival(aircraft,plan,transitSpeed,out var protectedSite,out var protectedMethod))
                {
                    plan.Diverted=true;
                    SetAlternate(position,protectedSite,protectedMethod);
                    delta=Flat(site-position);
                    distance=delta.magnitude;
                }
                else if(AIAircraftPolicy.TryDivert(aircraft,plan,out var diversion))
                {
                    plan.Diverted=true;
                    SetAlternate(position,diversion,Insertion.Ground);
                    delta=Flat(site-position);
                    distance=delta.magnitude;
                }
                else if(plan.CanRelocate&&!plan.Diverted&&method!=Insertion.Parachute&&plan.AlternateAttempts==0&&
                    !AIAircraftPolicy.SiteSafe(aircraft,site.ToLocalPosition(),surveyRadius)&&TryAlternate(position))
                {
                    delta=Flat(site-position);
                    distance=delta.magnitude;
                }
                bool unsafeSite=distance<250f&&((!plan.Authored||plan.AutomaticMode)&&!AIAircraftPolicy.SiteSafe(aircraft,site.ToLocalPosition())||
                    method==Insertion.Ground&&!AIAircraftPolicy.GroundFootprint(aircraft,site.ToLocalPosition())||
                    method==Insertion.Rope&&!AIAircraftPolicy.GroundFootprint(aircraft,site.ToLocalPosition(),true));
                if(unsafeSite)
                {
                    if((plan.Authored&&!plan.AutomaticMode)||!TryAlternate(position)){Finish(false,"insertion area became unsafe");return;}
                    delta=Flat(site-position);
                    distance=delta.magnitude;
                }
            }
            Fly(position,delta,distance);
            // Do not reissue the first pass against the next group while
            // the previous jumpers are still physically in the doorway.
            if(remaining>0&&(!releaseStarted||cleared)&&Time.time>=nextAttempt && (releaseStarted ||
                Time.time>=plan.MayUnloadAt && (missileWarningSystem==null||!missileWarningSystem.IsWarning())))
            {
                // Sample a moving pass frequently. Keep the existing retry interval for
                // an actual release request so a refused exit cannot spam the station.
                bool ready=Ready(position,distance);
                nextAttempt=Time.time+(!ready&&approach&&(method==Insertion.Parachute||distance<35f) ? .1f : .75f);
                if(ready) TryRelease();
            }
        }

        private static bool Steerable(MountedUnit cargo) =>
            ParachutePlan.Capable(cargo.definition.unitPrefab.GetComponent<Squad>().Spec);

        private void ConfigureJump(bool standardOnly=false)
        {
            var cargo=Transport.Fresh(aircraft);
            var retained=Transport.Carried(aircraft);
            bool steerable=cargo.Any(Steerable)||retained.Any(s=>ParachutePlan.Capable(s.Spec));
            jumpMode=standardOnly||!steerable?(byte)0:plan.Authored?plan.AuthoredJumpMode:(byte)2;
            approachOrigin=aircraft.transform.position.ToGlobalPosition();
            approach=false;
            dropPlan=default;
            float passengerCount=cargo.Where(c=>ParachuteKit.Available(c)&&(jumpMode==0||Steerable(c)))
                .Sum(c=>c.definition.unitPrefab.GetComponent<Squad>().Members.Length)+
                retained.Where(s=>ParachuteKit.Available(s)&&(jumpMode==0||ParachutePlan.Capable(s.Spec))).Sum(s=>s.AliveCount);
            float cabinLag=DeploymentTempo.Duration(PrimroseCompatibility.Is(aircraft.definition)?.7f:
                (Transport.IsIbis(aircraft.definition)?2.4f:3.1f)+
                Mathf.Min(6f,passengerCount*.25f*Plugin.AirdropPairInterval.Value));
            measuredOpenRamp=false;
            float exitAft=0f;
            streamHalfSpan=0f;
            if(AIInsertionRelease.RampForecast(aircraft,cargo,jumpMode!=0,out float mean,out exitAft,out streamHalfSpan))
                cabinLag=mean;
            // After a warning, allow the full planner to choose a safer pass.
            // Requiring an immediately reachable inbound line can force a return
            // into the very contact that interrupted the flight.
            if(!AIInsertionRelease.Plan(aircraft,approachOrigin,site,jumpMode,runDirection,cabinLag,out dropPlan,false,streamHalfSpan))
                return;
            if(exitAft>0f)dropPlan=AIInsertionRelease.WithRamp(dropPlan,cabinLag,exitAft);
            ParachutePlan.Set(aircraft,jumpMode,jumpMode!=0,site);
            float initialHeight=(approachOrigin-site).y;
            deadline+=Mathf.Max(0f,dropPlan.Height-initialHeight)/(fixedWing?10f:4f);
            nextDropReview=Time.time+5f;
            lastDanger=sampleAt=Time.time;
            previousHeight=initialHeight;
            attainable=float.PositiveInfinity;
            runDirection=dropPlan.Course;
            PrepareClimb(approachOrigin);
            Plugin.Log.LogInfo($"AI infantry {aircraft.persistentID.Id}: {ParachutePlan.Name(jumpMode)} release planned {ParaFlight.Horizontal(dropPlan.Drop-site).magnitude:F0} m from LZ at {dropPlan.Height:F0} m, risk {dropPlan.Risk:F1}, mean exit lead {dropPlan.LeadTime:F2}s, ramp aft {dropPlan.ExitAft:F1} m.");
        }

        private void ReviewDropPlan()
        {
            var here=aircraft.transform.position.ToGlobalPosition();
            float height=(here-site).y;
            if(!fixedWing&&Time.time-sampleAt>=24f)
            {
                float rate=(height-previousHeight)/(Time.time-sampleAt);
                // Measure the loaded aircraft, including battle damage. A
                // sustained level-off well short of plan calls for a reachable
                // pass at the height already gained, never a blind low drop.
                if(height>=AIInsertionRelease.MinimumHeight(jumpMode,800f)&&
                    height<dropPlan.Height-120f&&rate<2.5f&&aircraft.rb.velocity.y<3f)
                {
                    attainable=Mathf.Min(attainable,height+Mathf.Clamp(rate*20f,-45f,35f));
                    climbBeforeIngress=false;
                }
                previousHeight=height;
                sampleAt=Time.time;
            }
            if(!AIInsertionRelease.Review(aircraft,here,jumpMode,dropPlan,streamHalfSpan,approach,ref lastDanger,attainable,out var candidate,out float risk))return;
            float oldDepth=Flat(dropPlan.Drop-site).magnitude;
            float nextDepth=Flat(candidate.Drop-site).magnitude;
            Plugin.Log.LogInfo($"AI infantry {aircraft.persistentID.Id}: revised {ParachutePlan.Name(jumpMode)} pass {oldDepth:F0} to {nextDepth:F0} m, altitude {candidate.Height:F0}, current risk {risk:F2} to {candidate.Risk:F2}.");
            deadline+=Mathf.Max(0f,candidate.Height-dropPlan.Height)/(fixedWing?10f:4f);
            dropPlan=candidate;
            runDirection=candidate.Course;
            approach=false;
            PrepareClimb(here);
        }

        // Preserve room for the run-in when a fresh report calls for more
        // altitude. Forward flight sustains a climb much better than hovering.
        // Turn onto a climbing arc on the approach side of the objective.
        private void PrepareClimb(GlobalPosition position)
        {
            climbBeforeIngress=false;
            if(fixedWing||jumpMode==0||!dropPlan.Defended||aircraft.radarAlt<5f||
                !float.IsPositiveInfinity(attainable))return;
            var delta=Flat(site-position);
            float range=delta.magnitude;
            float depth=Flat(dropPlan.Drop-site).magnitude;
            float height=(position-site).y;
            float travel=Mathf.Max(0f,range-depth-dropPlan.Cruise*dropPlan.LeadTime-850f);
            float riseOnApproach=travel*.22f;
            climbUntil=dropPlan.Height-riseOnApproach-55f;
            if(climbUntil-height<240f||range<depth+350f)return;
            var velocity=Flat(aircraft.rb.velocity);
            var radial=-delta.normalized;
            var tangent=Vector3.Cross(Vector3.up,radial);
            float toward=Vector3.Dot(velocity,tangent);
            if(Mathf.Abs(toward)<4f)toward=Vector3.Dot(tangent,Flat(dropPlan.Commit-position));
            climbSide=toward<0f?1f:-1f;
            climbRadius=Mathf.Clamp(dropPlan.Cruise*dropPlan.Cruise/4f,650f,1500f);
            climbCentre=site-delta+radial*climbRadius;
            climbLimit=Time.time+(climbUntil-height)/7f+15f;
            climbBeforeIngress=true;
        }

        private bool StagingClimb(GlobalPosition position)
        {
            if(!climbBeforeIngress)return false;
            if(Time.time>=climbLimit||(position-site).y>=climbUntil||aircraft.radarAlt<4f||releaseStarted)
            {climbBeforeIngress=false;return false;}
            var offset=Flat(position-climbCentre);
            var heading=Quaternion.AngleAxis(climbSide*55f,Vector3.up)*offset.normalized;
            // Keep the aim point ahead, not almost vertically above the nose.
            // A steep aim vector makes the native rotor controller bleed off
            // forward speed and hunt for altitude through repeated pitch cycles.
            var aim=climbCentre+heading*climbRadius;
            float climbHeight=Mathf.Min(dropPlan.Height,(position-site).y+Flat(aim-position).magnitude*.32f);
            Forward(aim,climbHeight,dropPlan.Cruise);
            return true;
        }

        private bool TryAlternate(GlobalPosition position)
        {
            if(plan.AlternateAttempts++>=2)return false;
            var fresh=Transport.Fresh(aircraft);
            if(!AIAircraftPolicy.PlanAt(aircraft,plan.Goal,plan.Purpose,fresh.All(ParachuteKit.Available),out var alternate)||
                alternate.Method==method && Flat(alternate.Site-site).sqrMagnitude<9f||
                !AircraftLandingZones.Compatible(aircraft,alternate.Method,fresh))return false;
            if(plan.AutomaticMode&&alternate.Method==Insertion.Parachute)
                plan.AuthoredJumpMode=fresh.Any(Steerable)?(byte)2:(byte)0;
            SetAlternate(position,alternate.Site,alternate.Method);
            return true;
        }

        private void SetAlternate(GlobalPosition position,GlobalPosition point,Insertion operation)
        {
            site=plan.Site=point;
            method=plan.Method=operation;
            remaining=PendingLoad();
            runDirection=Flat(site-position).normalized;
            if(runDirection.sqrMagnitude<.5f)runDirection=Flat(aircraft.transform.forward).normalized;
            // Minor changes of site must not restart full-speed cruise.
            // Retain the deceleration leg until close enough to turn on final.
            if(plan.ShelteredApproach)
            {
                float remainingRange=Flat(site-position).magnitude;
                float entrySpeed=Flat(aircraft.rb.velocity).magnitude;
                // With a moderate entry speed, starting native hover 3 km
                // out commands acceleration. Keep the existing braking leg
                // until the desired speed is below actual approach speed.
                float taper=Mathf.Clamp(entrySpeed*entrySpeed*.37f,950f,3400f);
                approach|=remainingRange<Mathf.Max(taper,AIAircraftPolicy.BrakingRoom(entrySpeed));
                if(approach)passedBrake=true;
                else if(brakingLeg&&!passedBrake)
                {
                    float depth=Flat(plan.Goal-brakePoint).magnitude;
                    brakePoint=site+runDirection*Mathf.Min(0f,Flat(plan.Goal-site).magnitude-depth);
                }
            }
            else approach=false;
            ResetArrival(position);
            if(method==Insertion.Parachute)ConfigureJump();
            stateDisplayName="Infantry transport Â· "+MethodName(method);
            Plugin.Log.LogInfo($"AI infantry sortie {aircraft.persistentID.Id}: selected an alternate {MethodName(method)} site, {Flat(site-plan.Goal).magnitude:F0} m from the original goal.");
        }

        private bool ReseatUnexited()
        {
            bool recovered=false;
            var id=aircraft.persistentID.Id;
            foreach(var squad in Squad.Live)
            {
                if(squad==null||squad.CarrierId!=id||squad.Vehicle.disabled||squad.AliveCount==0)continue;
                bool aboard=squad.Mode==SquadMode.Paradropping&&squad.Flight?.Waiting==squad.AliveCount||
                    squad.Mode==SquadMode.Deploying&&squad.Deployment?.Inside(squad)==squad.AliveCount;
                if(!aboard)continue;
                int seat=Transport.ReturnSeat(aircraft,squad);
                if(seat<0)continue;
                squad.Deployment=null;
                AIDeliveredInfantry.Cancel(squad);
                squad.SetMode(SquadMode.Carried,id,seat);
                recovered=true;
            }
            if(recovered)RecoveredCargo.Sync();
            return recovered;
        }
        private float terrainDue,terrainPeak;
        private Vector3 arrivalOffset,hoverVelocity;
        private bool lightRotor,hookChecked;
        private float neutralCollective=-1f;
        private int arrivalGate;
        private static readonly float[] gateRange={2000f,1200f,800f,600f,450f,280f,180f,100f,60f,30f,10f,5f};
        private float hookRange,hookSide;
        private Vector3 hookExit;
        private bool CautiousApproach=>plan.ShelteredApproach||plan.Armor||plan.AirThreat||
            plan.Diverted||plan.Interruptions>0;
        private void ResetArrival(GlobalPosition position)
        {
            // The smoothed command is relative to the accepted site. Rebasing
            // on a redirect preserves the actual altitude over the new surface.
            hoverHeight=(position-site).y;
            terrainDue=0f;
            arrivalOffset=Vector3.zero;
            hookChecked=false;
            ResetStyle();
            hookRange=0f;
            hookSide=0f;
            arrivalGate=0;
        }

        private float HoverClearance(GlobalPosition position,GlobalPosition point,float height,
            RotorArrival arrival=default,float speed=0f)
        {
            float above=(position-site).y;
            float ground=above-Mathf.Max(0f,aircraft.radarAlt);
            var toward=Flat(point-position);
            float horizontal=toward.magnitude;
            if(Time.time>=terrainDue)
            {
                terrainDue=Time.time+.30f;
                terrainPeak=ground;
                var origin=position.ToLocalPosition();
                var velocity=Flat(aircraft.rb.velocity);
                // Survey the current track while turning and the intended leg.
                // Keep all samples relative to the LZ across world-origin shifts.
                float ceiling=Mathf.Max(0f,-above)+440f;
                if(LowLevel)ScoutLowRoute(origin,toward,above,ceiling,speed);
                for(int i=1;i<=4;i++)
                {
                    var offset=i<4?Vector3.ClampMagnitude(velocity*(1.55f*i),horizontal):
                        Vector3.ClampMagnitude(toward,Mathf.Max(18f,velocity.magnitude*3.2f));
                    if(Physics.Raycast(origin+offset+Vector3.up*ceiling,Vector3.down,out var hit,
                        ceiling+Mathf.Max(0f,aircraft.radarAlt)+80f,PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore))
                        terrainPeak=Mathf.Max(terrainPeak,above+(hit.point.y-origin.y));
                }
            }

            // Hover adds max(ground, destination elevation) itself. Count
            // that base only once. Ease up to a higher LZ while there is still
            // distance to climb, always clearing the terrain on the way.
            float elevation=(point-site).y;
            float baseHeight=Mathf.Max(ground,elevation);
            float upcoming=Mathf.Max(ground,terrainPeak);
            float target=height+Mathf.Max(upcoming,elevation-Mathf.Max(0f,horizontal-180f)*.13f);
            if(arrival.Enabled)
            {
                // When crossing a valley do not dive into it only to
                // have to climb back up to reach the final approach.
                if(!LowLevel||horizontal<350f)target=Mathf.Max(target,height+elevation);
                float margin=above-Mathf.Max(upcoming,elevation);
                hoverHeight=arrival.TrackHeight(hoverHeight,target,above,margin,speed,
                    aircraft.rb.linearVelocity.y,Time.fixedDeltaTime);
                return hoverHeight-baseHeight;
            }
            float rate=target>hoverHeight?14f:3.45f;
            hoverHeight=Mathf.MoveTowards(hoverHeight,target,rate*Time.fixedDeltaTime);
            // Bound the native height error even after a ridge falls away.
            // Arrest an excessive sink before the shallow touchdown flare.
            float sink=Mathf.Lerp(.75f,3.55f,Mathf.InverseLerp(2f,14f,above-ground));
            float recovery=Mathf.Clamp(-aircraft.rb.velocity.y-3.6f,0f,7f);
            hoverHeight=Mathf.Max(hoverHeight,above-sink+recovery);
            return hoverHeight-baseHeight;
        }

        private Vector3 FinalCourse(Vector3 delta,float distance,float speed,float aboveSite,out Vector3 heading)
        {
            var course=delta.normalized;
            var right=Vector3.Cross(Vector3.up,course);
            var velocity=Flat(aircraft.rb.linearVelocity);
            bool clear=(Tight||SelectedStyle==RotorStyle.Hook)&&lightRotor&&!CautiousApproach&&terrainPeak<28f;
            if(distance<(Tight?440f:540f))hookChecked=true;
            if(!hookChecked&&distance<=(Tight?715f:905f)&&clear&&speed>=17f&&speed*speed<8.5f*distance&&
                Vector3.Dot(course,velocity)>.94f*speed&&aircraft.transform.up.y>.84f&&
                aircraft.radarAlt>36f&&aboveSite>36f&&Mathf.Abs(aircraft.rb.linearVelocity.y)<10f)
            {
                hookChecked=true;
                hookSide=AIAircraftPolicy.HookSide(aircraft,site,course,distance,Tight);
                if(hookSide!=0f)
                {
                    hookRange=distance;
                    float angle=RotorArrival.HookAngle(0f,Tight);
                    hookExit=course*Mathf.Cos(angle)-right*(hookSide*Mathf.Sin(angle));
                    Plugin.Log.LogDebug($"AI infantry {aircraft.persistentID.Id}: {(hookSide>0f?"left":"right")} hook at {distance:F0} m, {speed:F0} m/s.");
                }
            }
            // Do not continue a turn after a new obstruction or overflight.
            // Aim remains continuous even when the path returns to direct.
            if(hookRange>0f&&(!clear||distance>hookRange||Vector3.Dot(course,velocity)<-.5f||speed*speed>9.6f*distance+45f))
                hookRange=0f;
            heading=hookRange>0f?Vector3.Lerp(hookExit,course,Mathf.InverseLerp(12f,65f,distance)):
                distance>45f?delta:runDirection;
            float bend=RotorArrival.Bend(distance,hookRange,hookSide,Vector3.Dot(velocity,right),Tight);
            return (course+right*bend).normalized;
        }

        private GlobalPosition ArrivalAim(Vector3 delta,float distance,float aboveSite,float end,float clearance,
            RotorArrival arrival,float speed,bool direct,out Vector3 heading)
        {
            float agl=Mathf.Max(0f,aircraft.radarAlt);
            float excess=Mathf.Min(aboveSite,agl)-clearance;
            bool steady=(arrival.Enabled||method==Insertion.Rope)&&distance<9f;
            Vector3 wanted;
            if(arrival.Enabled)
            {
                float lose=Confined&&!vertical?aboveSite-obstacleShelf:aboveSite-end;
                float demand=arrival.Speed(distance,speed,lose,excess,aboveSite-agl,direct,Flare?(lightRotor?1.18f:.52f):0f);
                demand=ProfileSpeed(demand,distance);
                wanted=FinalCourse(delta,distance,speed,aboveSite,out heading)*demand;
                if(Rolling&&distance<225f)
                {
                    heading=strip;
                    wanted=RollAim(delta,demand);
                }
                else if(steady)wanted=SteadyAim(delta,distance,wanted);
            }
            else
            {
                heading=distance>45f?delta:runDirection;
                float cap=AIAircraftPolicy.ArrivalSpeed(distance,aboveSite-end,excess,aboveSite-agl);
                if(!steady&&arrivalOffset.sqrMagnitude<.0001f&&cap>=1.8f*Mathf.Sqrt(distance))
                {
                    arrivalOffset=Vector3.zero;
                    return site;
                }
                wanted=new Vector3(Mathf.Sign(delta.x)*Mathf.Sqrt(Mathf.Abs(delta.x)),0f,
                    Mathf.Sign(delta.z)*Mathf.Sqrt(Mathf.Abs(delta.z)))*1.5f;
                if(steady)wanted=SteadyAim(delta,distance,wanted);
                wanted=Vector3.ClampMagnitude(wanted,cap);
            }
            hoverVelocity=wanted;
            float dt=Time.fixedDeltaTime;
            arrivalOffset.x=AIAircraftPolicy.ArrivalOffset(delta.x,arrivalOffset.x,wanted.x,dt);
            arrivalOffset.z=AIAircraftPolicy.ArrivalOffset(delta.z,arrivalOffset.z,wanted.z,dt);
            return site+arrivalOffset;
        }

        private Vector3 SteadyAim(Vector3 delta,float distance,Vector3 wanted)
        {
            var steady=Vector3.ClampMagnitude(delta*.38f-Flat(aircraft.rb.linearVelocity)*.15f,2.4f);
            return Vector3.Lerp(steady,wanted,Mathf.InverseLerp(6f,9f,distance));
        }

        private void Fly(GlobalPosition position,Vector3 delta,float distance)
        {
            if(method==Insertion.Parachute)
            {
                FlyReleasePass(position);
                return;
            }

            if(Rolling&&distance<65f)
            {
                if(OnWheels())rollingStop=true;
                if(rollingStop)
                {
                    if(aircraft.radarAlt<3.5f||OnWheels()){Brake();return;}
                    SelectedStyle=RotorStyle.Straight;
                }
            }
            if(method==Insertion.Ground&&distance<30f&&Transport.GroundSafe(aircraft))
            {
                Brake();
                return;
            }
            // Reduce exposure on a contested approach. Native terrain following
            // remains active. Leave room to slow down before the final descent.
            float approachHeight=plan.ShelteredApproach?34f:
                plan.CanRelocate?Mathf.Lerp(62f,95f,Mathf.InverseLerp(4600f,8000f,distance)):95f;
            // ProtectedArrival still surveys every flexible leg. Only a
            // threatened leg needs the extra kilometres of diversion reserve
            // and its own fixed brake point before the real approach starts.
            bool rotor=!fixedWing&&AssistedRotor&&neutralCollective>=0f&&neutralCollective<=1f&&
                (aircraft.autopilot is AutopilotHelo||aircraft.autopilot is AutopilotTiltwing);
            bool reserveLeg=plan.CanRelocate&&(!rotor||CautiousApproach||brakingLeg);
            float speed=Flat(aircraft.rb.linearVelocity).magnitude;
            float approachRange=AIAircraftPolicy.BrakingRoom(speed);
            if(reserveLeg&&!passedBrake&&plan.Interruptions==0)
            {
                // A last-second change straight from full cruise to a nearby
                // hover makes a loaded helicopter pitch up and climb in sight
                // of the very guns it is trying to avoid. Taper speed toward
                // a fixed approach point, with room to choose the final site.
                float leg=Flat(plan.Goal-position).magnitude;
                float margin=Mathf.Clamp(aircraft.GetAircraftParameters().maxSpeed*21f,1550f,2900f);
                if(!brakingLeg&&speed>68f&&leg>margin+1200f&&leg<margin+approachRange*2.7f+1150f)
                {
                    brakePoint=plan.Goal+Flat(position-plan.Goal).normalized*margin;
                    brakingLeg=true;
                }
                if(brakingLeg)
                {
                    var toBrake=Flat(brakePoint-position);
                    float horizontal=toBrake.magnitude;
                    // Hover slows with remaining range. Give it a fixed target
                    // so switching between reports cannot generate a false
                    // target velocity. Never fly through a closer diversion.
                    if(horizontal>800f&&distance>horizontal-120f&&Vector3.Dot(toBrake,delta)>0f)
                    {
                        float vertical=HoverClearance(position,brakePoint,approachHeight);
                        SetGear(false);
                        aircraft.GetControlsFilter().SetAutoHover(true);
                        aircraft.SetFlightAssist(false);
                        controlInputs.brake=0f;
                        aircraft.autopilot.Hover(brakePoint,vertical,toBrake);
                        return;
                    }
                    passedBrake=true;
                    approach=true;
                    terrainDue=0f;
                }
            }
            if(reserveLeg)
            {
                // Leave braking room for a late change of site short of
                // the objective, even before a protected LZ is available.
                float reserve=Mathf.Clamp(aircraft.GetAircraftParameters().maxSpeed*23f,1100f,3450f);
                approachRange+=Mathf.Max(0f,reserve-Flat(site-plan.Goal).magnitude);
            }
            float end=method==Insertion.Rope?RopeHeight():-.65f;
            float aboveSite=(position-site).y;
            var arrival=rotor?new RotorArrival(lightRotor,aircraft.GetAircraftParameters().maxSpeed,
                passedBrake||CautiousApproach,method==Insertion.Ground?aircraft.definition.spawnOffset.y:0f):default;
            approachRange=Mathf.Max(approachRange,arrival.Enabled?
                arrival.Entry(speed,Mathf.Max(approachHeight,aboveSite),end):
                AIAircraftPolicy.ArrivalRange(approachHeight,end,aboveSite));
            if(arrival.Enabled&&(RequestedStyle==RotorStyle.Combat||RequestedStyle==RotorStyle.Auto&&CautiousApproach))
                approachRange=Mathf.Max(approachRange,2580f);
            if(distance>approachRange&&!approach)
            {
                ResetArrival(position);
                Forward(site,approachHeight);
                return;
            }

            approach=true;
            // Enter the turn low enough to absorb the rotor lift from
            // braking. This is a clearance over the surveyed terrain.
            if(arrival.Enabled&&SelectedStyle==RotorStyle.Auto)SelectStyle(delta,distance);
            if(arrival.Enabled)approachHeight=Mathf.Min(approachHeight,LowLevel?(lightRotor?26f:34f):60f);
            float clearance=arrival.Enabled?arrival.Clearance(distance,speed,approachHeight,end):
                AIAircraftPolicy.ArrivalClearance(distance,speed,approachHeight,end);
            if(arrival.Enabled)
            {
                // A short hop need not climb to transit height to descend
                // again. Keep the terrain and overflight buffers intact.
                float floor=Mathf.Lerp(32f,approachHeight,Mathf.InverseLerp(200f,980f,distance));
                clearance=Mathf.Min(clearance,Mathf.Max(aircraft.radarAlt,floor));
                clearance=ProfileHeight(delta,distance,speed,end,clearance);
            }
            float hold=HoverClearance(position,site,clearance,arrival,speed);
            bool direct=arrival.Enabled&&TransportHover.Available&&!CautiousApproach&&terrainPeak<28f&&distance<510f;
            var aim=ArrivalAim(delta,distance,aboveSite,end,clearance,arrival,speed,direct,out var heading);
            SetGear(method==Insertion.Ground&&distance<=420f);
            // AutoHover is also responsible for braking the Ibis pusher
            // and positioning tiltwing nacelles. Keep it engaged. During
            // the glide only, avoid passing Hover's collective through
            // another, much slower climb-rate loop.
            bool glide=arrival.Enabled&&(Rolling||distance>40f||speed>12f||aboveSite>end+16f);
            aircraft.GetControlsFilter().SetAutoHover(true);
            aircraft.SetFlightAssist(false);
            controlInputs.brake=0f;
            if(direct)TransportHover.Apply(aircraft.autopilot,aim,hold,heading,
                hoverVelocity,Flat(aircraft.rb.linearVelocity),distance,lightRotor,Tight||Flare);
            else aircraft.autopilot.Hover(aim,hold,heading);
            if(glide)
            {
                float error=hoverHeight-aboveSite;
                // The height above the surveyed datum can be several metres
                // different from the wheel clearance along a real runway.
                if(Rolling&&distance<65f&&speed<16f&&aircraft.radarAlt<14f)
                {
                    float sink=Mathf.Lerp(1.05f,3.8f,Mathf.InverseLerp(.6f,11f,aircraft.radarAlt));
                    float ramp=Mathf.InverseLerp(65f,46f,distance);
                    error=Mathf.Lerp(error,-sink,ramp);
                }
                controlInputs.throttle=RotorArrival.Collective(neutralCollective,error,aircraft.rb.linearVelocity.y);
            }
            if(arrival.Enabled&&plan.Authored&&arrivalGate<gateRange.Length&&distance<=gateRange[arrivalGate])
            {
                do { arrivalGate++; }while(arrivalGate<gateRange.Length&&distance<=gateRange[arrivalGate]);
                Plugin.Log.LogDebug($"AI glide {aircraft.persistentID.Id} t={Time.time:F1} d={distance:F0} h={aboveSite:F1} agl={aircraft.radarAlt:F1} peak={terrainPeak:F1} v={speed:F1} vy={aircraft.rb.linearVelocity.y:F2} hcmd={clearance:F1} err={hoverHeight-aboveSite:F2} u={controlInputs.throttle:F2} axis={controlInputs.customAxis1:F2} free={glide} bend={hookRange>0f}");
            }
        }

        private void FlyReleasePass(GlobalPosition position)
        {
            if(StagingClimb(position))return;
            var course=dropPlan.Course;
            var delta=Flat(dropPlan.Commit-position);
            float along=Vector3.Dot(delta,course);
            float cross=(delta-course*along).magnitude;
            if(dropPlan.ExitAft>0f&&!releaseStarted)
            {
                // A long queue amplifies every difference between cruise and
                // actual speed. Use the same moving intercept for the missed-pass
                // gate and release so a slower approach can finish its run.
                var flatVelocity=Flat(aircraft.rb.velocity);
                if(Vector3.Dot(flatVelocity,course)>14f)
                {
                    var projected=jumpMode==0?AIInsertionRelease.StandardImpact(position,site,aircraft.rb.velocity,
                        flatVelocity.normalized,dropPlan.LeadTime,Plugin.ChuteSpeed.Value,dropPlan.ExitAft):
                        position+aircraft.rb.velocity*dropPlan.LeadTime-course*dropPlan.ExitAft;
                    along=Vector3.Dot(Flat((jumpMode==0?site:dropPlan.Drop)-projected),course);
                }
            }
            float height=(position-site).y;
            float alignment=Vector3.Dot(Flat(aircraft.transform.forward).normalized,course);
            float inboundDistance=fixedWing?1750f:850f;
            var inbound=dropPlan.Commit-course*inboundDistance;

            if(!releaseStarted)
            {
                if(along < -Mathf.Max(190f,dropPlan.Cruise*3.8f) ||
                    along < 340f && height < dropPlan.Height-34f)
                    approach=false;
                else if(height>=dropPlan.Height-45f && along>30f &&
                    (alignment>.72f&&cross<(fixedWing?310f:170f) ||
                     Flat(inbound-position).sqrMagnitude<(fixedWing?460f*460f:240f*240f)))
                    approach=true;
            }
            // The native ramp opens over several frames. Start it on the final
            // run, before the manifest commits, so the first wave can walk out
            // on schedule. A door request never consumes a cargo station.
            if(approach&&!releaseStarted&&((!fixedWing&&jumpMode==0)||dropPlan.ExitAft>0f)&&alignment>.8f&&
                DoorRouting.Mask(aircraft,DoorOperation.Air)==DoorRouting.Bit(0))
            {
                float speed=Vector3.Dot(aircraft.rb.velocity,course);
                float untilExit=Vector3.Dot(Flat(dropPlan.Drop-position),course);
                if(speed>14f&&untilExit>0f&&untilExit<speed*(dropPlan.LeadTime+4f))
                {
                    Transport.PrepareDropRamp(aircraft);
                    if(!measuredOpenRamp&&DoorRouting.Ready(aircraft,0))
                    {
                        measuredOpenRamp=true;
                        if(AIInsertionRelease.RampForecast(aircraft,Transport.Fresh(aircraft),jumpMode!=0,out float mean,out float aft,out streamHalfSpan))
                        {
                            dropPlan=AIInsertionRelease.WithRamp(dropPlan,mean,aft);
                            Plugin.Log.LogInfo($"AI infantry {aircraft.persistentID.Id}: open ramp mean exit {mean:F2}s, aft {aft:F1} m.");
                        }
                    }
                }
            }
            // After a turn the helicopter may still be beside the flight line.
            // Aim closer until lined up instead of flying parallel to the drop.
            float lead=fixedWing?2650f:1700f;
            if(approach&&!fixedWing&&!releaseStarted&&along>0f)
                lead=Mathf.Lerp(lead,520f,Mathf.InverseLerp(30f,145f,cross));
            var aim=approach||releaseStarted?dropPlan.Drop+course*lead:inbound;
            // The planned glide height is a minimum. A fixed-wing transport
            // already above it must not dive through its own release window.
            float flyHeight=dropPlan.Height;
            if(!fixedWing&&jumpMode!=0&&!releaseStarted)
            {
                // A rotorcraft can turn around a fixed approach point forever
                // without ever crossing the release ring. Once high enough,
                // guide through the moving glide boundary, not back to a
                // waypoint outside it. The actual jump still needs a clear path.
                var toward=Flat(site-position);
                float radius=Flat(site-dropPlan.Drop).magnitude;
                // A close launch starts inside the release ring. Leave enough
                // space to turn outbound and actually cross it on the return.
                if(radius>inboundDistance&&toward.magnitude>radius*.85f&&
                    height>=dropPlan.Height-90f&&toward.magnitude<radius+inboundDistance*2.5f)
                {
                    approach=true;
                    var direction=toward.sqrMagnitude>1f?toward.normalized:course;
                    aim=site-direction*Mathf.Max(0f,radius-lead);
                }
                if(radius>inboundDistance)
                    flyHeight=Mathf.Min(jumpMode==2?Plugin.AIHelicopterHahoHeight.Value:5200f,flyHeight+60f);
            }
            if(jumpMode!=0&&plan.Interruptions>0)
            {
                // A shorter intercept after evasion has a lower *minimum*
                // altitude. Retain the altitude already gained instead of
                // commanding a dive through the approach during the quiet period.
                float ceiling=jumpMode==2?Plugin.AIHelicopterHahoHeight.Value:fixedWing?6500f:5200f;
                flyHeight=Mathf.Max(flyHeight,Mathf.Min((approachOrigin-site).y,ceiling));
            }
            else if(fixedWing&&jumpMode!=0&&approach)
                flyHeight=Mathf.Max(flyHeight,Mathf.Min((approachOrigin-site).y,flyHeight+dropPlan.Cruise));
            // Revised plans can reduce the required altitude by more than
            // a kilometre in a single review. Treat that figure as a floor,
            // including while the last part of the stream walks to its exit.
            if(!fixedWing&&jumpMode!=0)
            {
                float vertical=aircraft.rb.velocity.y;
                float floor=height-Mathf.Clamp(18f+Mathf.Min(0f,vertical)*3f,-40f,18f);
                flyHeight=Mathf.Max(flyHeight,floor);
            }
            Forward(aim,flyHeight,dropPlan.Cruise);
        }

        private void Forward(GlobalPosition waypoint,float height,float plannedSpeed=0f)
        {
            aircraft.GetControlsFilter().SetAutoHover(false);
            aircraft.SetFlightAssist(true);
            SetGear(false);
            controlInputs.brake=0f;
            var aim=waypoint+Vector3.up*height;
            if(aircraft.autopilot is AutopilotPlane)
            {
                float stableSpeed=plannedSpeed>0f?plannedSpeed:Mathf.Max(86f,aircraft.GetAircraftParameters().landingSpeed*1.5f);
                float speed=aircraft.rb.velocity.magnitude;
                bool slowPass=streamHalfSpan>1f&&aircraft.radarAlt>95f&&
                    speed>aircraft.GetAircraftParameters().landingSpeed*1.25f&&
                    aircraft.transform.up.y>.91f&&aircraft.rb.velocity.y<5f;
                // Native air brakes open at idle. Retain normal throttle
                // authority in a turn, climbing or close to the ground.
                controlInputs.throttle=slowPass&&speed>stableSpeed*1.10f?0f:
                    Mathf.Clamp(.65f+(stableSpeed-speed)*.027f,slowPass?.06f:.35f,1f);
                // On the final glide run aim for the planned altitude above
                // the LZ, not a local terrain-following waypoint. Keep native
                // collision handling enabled throughout.
                bool followTerrain=method!=Insertion.Parachute||jumpMode==0||!approach;
                aircraft.autopilot.AutoAim(aim,true,false,false,.8f,38f,followTerrain,height,Vector3.zero);
            }
            else
            {
                float normalSpeed=Mathf.Clamp(aircraft.GetAircraftParameters().maxSpeed*.73f,34f,66f);
                Vector3 feed=plannedSpeed>0f&&approach?runDirection*Mathf.Clamp(plannedSpeed-normalSpeed,0f,6f):Vector3.zero;
                if(method==Insertion.Parachute&&jumpMode!=0)
                {
                    var current=aircraft.transform.position.ToGlobalPosition();
                    float rise=Flat(aim-current).magnitude*.32f;
                    height=Mathf.Min(height,(current-site).y+Mathf.Max(80f,rise));
                    aim=waypoint+Vector3.up*height;
                    // The native follow-terrain overload consumes radar height,
                    // while the plan is relative to the landing site.
                    height=Mathf.Max(95f,aircraft.radarAlt+(aim-current).y);
                }
                aircraft.autopilot.AutoAim(aim,height,feed,Vector3.zero,true);
            }
        }

        private void SetGear(bool deployed)
        {if(aircraft.gearDeployed!=deployed)aircraft.SetGear(deployed);}

        private void Brake()
        {
            SetGear(true);
            controlInputs.brake=1f;
            controlInputs.throttle=0f;
            controlInputs.pitch=controlInputs.yaw=controlInputs.roll=0f;
        }

        private bool Ready(GlobalPosition position,float distance)
        {
            switch(method)
            {
                case Insertion.Ground:
                    return settledFor>=.65f&&distance<28f&&Transport.GroundSafe(aircraft);
                case Insertion.Rope:
                    return distance<12f&&Mathf.Abs(aircraft.rb.linearVelocity.y)<1.1f&&FastRope.Validate(aircraft,out _);
                case Insertion.Parachute:
                    if(climbBeforeIngress||!Transport.JumpHeightSafe(aircraft,jumpMode,out _)||!AirDrop.Validate(aircraft,out _))return false;
                    if(approach&&AIInsertionRelease.Ready(dropPlan,jumpMode,position,aircraft.rb.velocity,aircraft.radarAlt,streamHalfSpan))return true;
                    if(!fixedWing&&!releaseStarted&&jumpMode!=0&&
                        AIInsertionRelease.TurningIntercept(dropPlan,jumpMode,position,aircraft.rb.velocity,aircraft.radarAlt,streamHalfSpan))
                    {
                        approach=true;
                        return true;
                    }
                    // During recovery, a valid direct glide can supersede an
                    // obsolete pass. Ordinary parachutes keep their impact check.
                    if(releaseStarted||jumpMode==0)return false;
                    if(!fixedWing &&
                        AIInsertionRelease.SafeGlide(dropPlan,jumpMode,position,aircraft.rb.velocity,aircraft.radarAlt,streamHalfSpan,true))
                        return true;
                    return (plan.Interruptions>0||(!fixedWing&&approach&&!dropPlan.Defended)) &&
                        AIInsertionRelease.SafeGlide(dropPlan,jumpMode,position,aircraft.rb.velocity,aircraft.radarAlt,streamHalfSpan,false);
                default:
                    return false;
            }
        }

        private static float RopeHeight() => (Plugin.FastRopeMinHeight.Value+Mathf.Min(Plugin.FastRopeMaxHeight.Value,25f))*.5f+2.2f;
        private static Vector3 Flat(Vector3 value){value.y=0f;return value;}

        private bool CabinOccupied()
        {
            var id=aircraft.persistentID.Id;
            foreach(var squad in Squad.Live)
                if(squad!=null&&squad.CarrierId==id&&!squad.Vehicle.disabled&&
                    (squad.Mode==SquadMode.Deploying&&squad.Deployment!=null&&!squad.Deployment.AirframeClear||
                    squad.Mode==SquadMode.Paradropping&&squad.Flight!=null&&(squad.Flight.Waiting>0||squad.Flight.Roping>0)))
                    return true;
            return false;
        }

        private void TryRelease()
        {
            int before=PendingLoad();
            if(plan.Authored&&method==Insertion.Ground&&!restoreHotDrop)
            {
                previousHotDrop=Transport.HotDrop(aircraft);
                Transport.SetHotDrop(aircraft.persistentID.Id,plan.HotDrop);
                restoreHotDrop=true;
            }
            AIAircraftPolicy.ActiveRelease=aircraft;
            string outcome;
            try { outcome=InfantryManifest.Release(aircraft,method,method==Insertion.Parachute&&jumpMode!=0?ParachutePlan.Capable:null); }
            finally { AIAircraftPolicy.ActiveRelease=null; }
            remaining=PendingLoad();
            if(remaining>=before)
            {
                if(Time.time>=lastReject)
                {
                    lastReject=Time.time+8f;
                    Plugin.Log.LogInfo($"AI infantry sortie {aircraft.persistentID.Id}: release deferred. {outcome}");
                }
                return;
            }
            if(!releaseStarted)
            {
                releasedAt=Time.time;
                if(method==Insertion.Parachute)
                    Plugin.Log.LogInfo($"AI infantry aircraft {aircraft.persistentID.Id}: {ParachutePlan.Name(ParachutePlan.For(aircraft).Mode)} release at {(aircraft.GlobalPosition()-site).y:F0} m above LZ, horizontal distance {Flat(aircraft.GlobalPosition()-site).magnitude:F0} m, planned exit {Flat(dropPlan.Drop-site).magnitude:F0} m.");
            }
            releaseStarted=true;
            stateDisplayName="Infantry transport Â· unloading";
        }

        internal void Assign(Squad squad) => AIDeliveredInfantry.Assign(squad,plan);

        private void Finish(bool delivered,string reason,bool evade=false)
        {
            finished=true;
            var info=F.Get<Pilot.FlightInfo>(pilot,"flightInfo");
            if(delivered&&info!=null)
            {
                info.LastCargoDelivery=Time.timeSinceLevelLoad;
                info.EnemyContact=true;
                info.DeliveredCargo=true;
            }
            bool takeoff=!fixedWing&&aircraft.IsLanded();
            AIAircraftPolicy.EndOrPause(aircraft,takeoff,delivered,evade,ref reason);
            // The assignment is spent only after the actual handoff. A
            // warning between steerable and conventional groups can resume it.
            if(delivered&&plan.Authored)AircraftLandingZones.RememberRelease(aircraft);
            int retained=TotalLoad();
            Plugin.Log.LogInfo($"AI infantry sortie {aircraft.persistentID.Id}: {reason}; {retained} squads retained.");
            PilotBaseState next=takeoff?(PilotBaseState)F.Get<AIHeloTakeoffState>(pilot,"AIHeloTakeoffState"):
                fixedWing?(PilotBaseState)F.Get<AIPilotLandingState>(pilot,"AILandingState"):F.Get<AIHeloLandingState>(pilot,"AIHeloLandingState");
            PilotBaseState combat=fixedWing?(PilotBaseState)F.Get<AIPilotCombatModes>(pilot,"AICombatState"):F.Get<AIHeloCombatState>(pilot,"AIHeloCombatState");
            next=evade&&!takeoff?combat??next:next??combat;
            if(next!=null)pilot.SwitchState(next);
        }

        public override void LeaveState()
        {
            if(aircraft!=null&&restoreHotDrop)
            {Transport.SetHotDrop(aircraft.persistentID.Id,previousHotDrop);restoreHotDrop=false;}
            if(aircraft!=null&&aircraft.Player==null&&aircraft.GetControlsFilter()!=null)
                aircraft.GetControlsFilter().SetAutoHover(false);
        }

        private static string MethodName(Insertion operation) => operation==Insertion.Ground?"ground unload":
            operation==Insertion.Rope?"fast rope":"parachute insertion";
    }

    internal static partial class AIAircraftPolicy
    {
        internal static Aircraft ActiveRelease;

        internal static void RecordDelivery(Aircraft carrier,Squad squad)
        {
            if(ActiveRelease!=carrier||carrier.pilots==null)return;
            foreach(var pilot in carrier.pilots)
                if(pilot!=null&&F.Get<PilotBaseState>(pilot,"currentState") is InfantryTransportPilotState sortie)
                {sortie.Assign(squad);return;}
        }

        [HarmonyPatch(typeof(AIHeloTransportState),"DeployCargo")]
        private static class PreventSingleStationFire
        {
            private static bool Prefix(AIHeloTransportState __instance)
            {
                var carrier=F.Get<Aircraft>(__instance,"aircraft");
                if(carrier==null||!carrier.IsServer||carrier.Player!=null)return true;
                var cargo=Transport.Fresh(carrier);
                if(cargo.Length==0)return true;
                if(!UsesInfantry(carrier,cargo))
                {
                    var station=F.Get<WeaponStation>(__instance,"cargoWeaponStation");
                    return station!=null&&station.Weapons.Any(w=>w is UnitCargo)&&
                        !station.Weapons.Any(w=>w is MountedUnit fresh&&Catalog.Is(fresh.definition));
                }
                // Infantry delivery uses the managed manifest. Native transport
                // still owns stock UnitCargo deliveries and their accounting.
                return false;
            }
        }
    }

    internal static class AIDeliveredInfantry
    {
        // A ground or rope diversion can put the squad a considerable walk
        // away from its task. Keep that leg through native reroutes, without
        // converting it to a player command or blocking individual cover.
        private sealed class Handoff
        {
            internal InfantrySortiePlan Plan;
            internal uint Revision;
            internal FactionHQ Faction;
            internal GlobalPosition Destination;
            internal bool Walking;
            internal float NextSample,LastProgress,BestRange;
        }
        private static readonly ConditionalWeakTable<Squad,Handoff> goals=new ConditionalWeakTable<Squad,Handoff>();

        internal static void Assign(Squad squad,InfantrySortiePlan plan)
        {
            if(squad==null||!squad.Server||plan==null)return;
            goals.Remove(squad);
            goals.Add(squad,new Handoff{Plan=plan,Revision=squad.GroundOrderRevision,Faction=squad.Vehicle.NetworkHQ});
        }

        internal static void Cancel(Squad squad)
        {
            if(squad==null||!goals.TryGetValue(squad,out var handoff))return;
            if(handoff.Walking&&squad.HasPendingObjective&&squad.PendingObjective==handoff.Destination)
                squad.HasPendingObjective=false;
            goals.Remove(squad);
        }

        private static bool Superseded(Squad s,Handoff leg)
        {
            var task=leg.Plan;
            return s.ManualDestination||s.HasPendingManualOrder||s.EditorHold||s.GroundPickupCarrier!=null||
                s.GroundOrderRevision!=leg.Revision||s.Vehicle.NetworkHQ!=leg.Faction||EditorWaypoints.Owns(s)||
                task.Objective!=null&&task.Objective.Status!=NuclearOption.SavedMission.ObjectiveStatus.Running||
                !ReferenceEquals(task.Contact,null)&&(task.Contact==null||task.Contact.disabled||task.Contact.NetworkHQ==leg.Faction);
        }

        internal static bool KeepDestination(Squad s,GlobalPosition incoming)
        {
            if(!goals.TryGetValue(s,out var leg)||!leg.Walking)return false;
            if(s.Mode!=SquadMode.Ground||!s.AutonomousObjectives||Superseded(s,leg))
            {Cancel(s);return false;}
            return ParaFlight.Horizontal(incoming-leg.Destination).sqrMagnitude>4f;
        }

        private static bool FootGoal(Squad s,Vector3 target,Vector3 inbound,out GlobalPosition result)
        {
            // Search the near side first when the exact marker is occupied.
            // Keep the search bounded and do it once per delivery.
            for(int i=0;i<17;i++)
            {
                float radius=i==0?0f:5f*(1<<((i-1)/4));
                float angle=i==0?0f:(i-1)%4*90f;
                var guess=target-Quaternion.AngleAxis(angle,Vector3.up)*inbound*radius;
                float relief=3f+radius*.6f;
                if(WalkSurface.GroundNear(guess,s.Vehicle,null,.04f,relief,relief+6f,out var foot)&&
                   WalkSurface.Free(foot,s.Vehicle,null))
                {result=foot.ToGlobalPosition();return true;}
            }
            result=default;
            return false;
        }

        internal static void GroundReady(Squad squad)
        {
            if(!squad.Server||!goals.TryGetValue(squad,out var leg))return;
            if(leg.Walking)
            {
                if(Time.time<leg.NextSample)return;
                leg.NextSample=Time.time+1f;
                var distance=ParaFlight.Horizontal(leg.Destination-squad.transform.position.ToGlobalPosition()).magnitude;
                if(distance<leg.BestRange-4f){leg.BestRange=distance;leg.LastProgress=Time.time;}
                if(distance<22f||!squad.AutonomousObjectives||Superseded(squad,leg)||Time.time-leg.LastProgress>90f)
                    Cancel(squad);
                return;
            }
            goals.Remove(squad);
            var plan=leg.Plan;
            if(Superseded(squad,leg))return;
            if(plan.Purpose==InfantrySortiePlan.Intent.Rescue&&squad.Spec.Key=="SAR_TEAM")
            {
                NavigationPolicy.SetSquad(squad,true);
                SFRescue.Set(squad,true);
                SFRescue.SetFieldMode(squad,true,null);
                return;
            }

            if(squad.Spec.HasMortar || squad.Spec.Key=="PARA_AA" || squad.Spec.Key=="MANPADS" || squad.Spec.Key=="RECON")
            {
                NavigationPolicy.Hold(squad);
                if(squad.Spec.HasMortar) { squad.MortarAutomatic=true;MortarFireControl.OnDesignated(squad); }
                return;
            }
            var toward=ParaFlight.Horizontal(plan.Goal.ToLocalPosition()-squad.transform.position);
            var goal=plan.Goal.ToLocalPosition();
            if(plan.Contact!=null)goal-=toward.normalized*Mathf.Min(170f,toward.magnitude);
            if(toward.sqrMagnitude<20f*20f||!FootGoal(squad,goal,toward.normalized,out var foot))
            {NavigationPolicy.SetSquad(squad,true);return;}
            if(plan.CanRelocate&&ParaFlight.Horizontal(plan.Site-plan.Goal).sqrMagnitude>100f*100f)
            {
                leg.Walking=true;
                leg.Destination=foot;
                leg.LastProgress=Time.time;
                leg.BestRange=toward.magnitude;
                goals.Add(squad,leg);
                NavigationPolicy.RememberObjective(squad,foot);
            }
            NavigationPolicy.SetSquad(squad,true);
            if(!squad.ManualDestination&&!squad.Combat.WalkingToCover&&!EditorWaypoints.Owns(squad))
                GroundMovement.SetDestination(squad,foot,false);
        }
    }
}
