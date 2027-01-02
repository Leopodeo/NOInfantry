using System;
using System.Collections.Generic;
using System.Linq;
using NuclearOption.SavedMission;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal sealed class InfantrySortiePlan
    {
        internal RotorStyle ArrivalStyle;
        internal enum Intent { Reinforce, Assault, Rescue }
        internal Intent Purpose;
        internal Insertion Method;
        internal GlobalPosition Goal, Site;
        internal bool Armor, AirThreat;
        internal bool Authored, HotDrop, AutomaticMode;
        internal int Interruptions;
        internal float MayUnloadAt;
        internal bool Diverted;
        // Persist the landing survey across native warning manoeuvres.
        internal float NextSurvey, ProtectedDepth, ReviewSiteAt;
        internal bool ShelteredApproach;
        internal GlobalPosition LastClear;
        internal bool HasClearLeg;
        internal float WarningAt;
        internal int AlternateAttempts;
        internal void NoteApproach(Aircraft a)
        {
            if(!CanRelocate||Diverted||Interruptions>0||Method==Insertion.Parachute)return;
            LastClear=a.GlobalPosition();
            HasClearLeg=true;
        }
        internal bool CanRelocate => (!Authored || AutomaticMode) && Purpose!=Intent.Rescue;
        internal byte AuthoredJumpMode;
        internal PilotDismounted Pilot;
        internal Objective Objective;
        internal Unit Contact;

        // A combat pilot checks a fixed tank percentage. For an interrupted
        // delivery also measure this particular airframe's observed consumption.
        private GlobalPosition departure;
        private float startTime, sampleTime, sampleLevel, peakBurn;
        private bool measured;
        internal void BeginTransit(Aircraft a)
        {
            if(measured)return;
            measured=true;
            departure=a.GlobalPosition();
            startTime=sampleTime=Time.time;
            sampleLevel=a.GetFuelLevel();
        }
        internal void SampleFuel(Aircraft a)
        {
            if(!measured)return;
            float elapsed=Time.time-sampleTime;
            if(elapsed<3f)return;
            float fuel=a.GetFuelLevel();
            peakBurn=Mathf.Max(peakBurn,(sampleLevel-fuel)/elapsed);
            sampleTime=Time.time;
            sampleLevel=fuel;
        }
        internal bool CanFinish(Aircraft a)
        {
            SampleFuel(a);
            float fuel=a.GetFuelLevel();
            if(!measured || Time.time-startTime<10f || peakBurn<=0f)return fuel>.20f;
            // Do not wait for the next consumption sample after sudden fuel loss.
            if(sampleLevel-fuel>.005f)return false;
            float trip=(a.GlobalPosition()-Site).magnitude+(Site-departure).magnitude;
            float cruise=Mathf.Max(20f,a.GetAircraftParameters().maxSpeed*.45f);
            // Preserve the existing transport reserve after both legs and
            // budget for unloading and approach. A rapidly falling tank fails.
            return fuel>.09f+peakBurn*(90f+trip/cruise);
        }
    }

    internal static partial class AIAircraftPolicy
    {
        private const float MissionRadius = 16000f;
        private static PilotDismounted[] downed = Array.Empty<PilotDismounted>();
        private static float refreshPilots;

        internal static bool FixedWing(Aircraft a) => a.autopilot is AutopilotPlane ||
            (DoorRouting.RearRampOnly(a.definition) && !HelicopterTransport.RampOnly(a.definition)) || PrimroseCompatibility.Is(a.definition);

        internal static bool FindPlan(Aircraft a, bool rescueAvailable, bool parachutes, out InfantrySortiePlan plan)
        {
            plan = null;
            parachutes &= Plugin.IndividualAirdrop.Value;
            var faction = a.NetworkHQ;
            if (faction == null || !MissionManager.IsRunning || !Transport.Supported(a.definition)) return false;
            var origin = a.transform.position;
            if (rescueAvailable && Plugin.CSAREnabled.Value && !FixedWing(a) && FindPilot(a, origin) is PilotDismounted pilot &&
                PlanAt(a, pilot.transform.position.ToGlobalPosition(), InfantrySortiePlan.Intent.Rescue, false, out plan))
            {
                plan.Pilot = pilot;
                return true;
            }

            var here = origin.ToGlobalPosition();
            if (MissionPosition.TryGetClosestPosition(faction, here, out var goal) &&
                MissionPosition.TryGetClosestObjective(faction, here, out var objective) &&
                objective != null && objective.Status == ObjectiveStatus.Running && objective.FactionHQ == faction &&
                (goal-here).sqrMagnitude <= MissionRadius*MissionRadius &&
                PlanAt(a, goal, InfantrySortiePlan.Intent.Reinforce, parachutes, out plan))
            {
                plan.Objective = objective;
                return true;
            }

            Unit nearest=null;
            float best=MissionRadius*MissionRadius;
            foreach (var unit in NativeContacts.For(faction))
            {
                if (!(unit is GroundVehicle) || unit.disabled) continue;
                float distance=(ReportedPosition(faction,unit)-origin).sqrMagnitude;
                if (distance>=best) continue;
                best=distance;nearest=unit;
            }
            if (nearest==null || !PlanAt(a, ReportedPosition(faction,nearest).ToGlobalPosition(),
                    InfantrySortiePlan.Intent.Assault, parachutes, out plan)) return false;
            plan.Contact=nearest;
            return true;
        }

        private static PilotDismounted FindPilot(Aircraft a, Vector3 at)
        {
            if (Time.time<refreshPilots-4f || Time.time>=refreshPilots)
            {
                refreshPilots=Time.time+3f;
                downed=UnityEngine.Object.FindObjectsOfType<PilotDismounted>();
            }
            float nearest=5000f*5000f;
            PilotDismounted result=null;
            foreach (var pilot in downed)
            {
                if (!ValidPilot(pilot,a) || RescueClaimed(pilot,a)) continue;
                float distance=(pilot.transform.position-at).sqrMagnitude;
                if (distance>=nearest || !CSAR.TryGround(pilot,null,out _,out _)) continue;
                nearest=distance;result=pilot;
            }
            return result;
        }

        internal static bool ValidPilot(PilotDismounted pilot, Aircraft a) =>
            pilot!=null && !pilot.disabled && pilot.HQ.Value==a.HQ.Value && !pilot.IsOnEjectionRail &&
            !pilot.IsSlung() && !F.Get<bool>(pilot,"captured") && F.Get<float>(pilot,"hitPoints")>0 &&
            !CSAR.Controlled(pilot) && !SFRescue.Controlled(pilot);

        internal static Vector3 ReportedPosition(FactionHQ faction,Unit unit)
        {
            if (faction.trackingDatabase.TryGetValue(unit.persistentID,out var contact) && contact!=null)
                return contact.GetPosition().ToLocalPosition();
            return unit.transform.position;
        }

        // Game emplacements are buildings, so a vehicle-only search treated an
        // operating emplacement next to a marker as an empty patch of ground.
        private static bool AffectsLanding(Unit unit)
        {
            if(unit==null||unit.disabled)return false;
            if(unit is GroundVehicle)return true;
            if(!(unit is Building)||unit.weaponStations==null)return false;
            foreach(var station in unit.weaponStations)
                if(station!=null&&station.Ammo>0&&station.WeaponInfo!=null)return true;
            return false;
        }

        // An automatic transport can use the last clear part of the same leg.
        // Nearby transports sharing a destination get separate ground reservations.
        // Nothing here changes the objective passed to the squad after delivery.
        internal static bool TryDivert(Aircraft a,InfantrySortiePlan plan,out GlobalPosition site)
        {
            site=default;
            if(!plan.CanRelocate||plan.Diverted||plan.Method==Insertion.Parachute||FixedWing(a))return false;
            var evidence=plan;
            if(plan.Interruptions==0||!plan.HasClearLeg)
            {
                evidence=null;
                for(int i=reservedSites.Count-1;i>=0;i--)
                {
                    var other=reservedSites[i];
                    if(other==null||other==a||other.disabled||other.NetworkHQ!=a.NetworkHQ||
                        !assignments.TryGetValue(other,out var assignment))continue;
                    var flight=assignment.Plan;
                    if(flight==null||!flight.HasClearLeg||flight.Interruptions==0||
                        Time.time-flight.WarningAt>45f||Time.time<flight.WarningAt||
                        ParaFlight.Horizontal(flight.Goal-plan.Goal).sqrMagnitude>700f*700f)continue;
                    evidence=flight;
                    break;
                }
            }
            if(evidence==null)return false;
            var leg=ParaFlight.Horizontal(evidence.LastClear-plan.Goal);
            var arrival=ParaFlight.Horizontal(a.GlobalPosition()-plan.Goal);
            if(leg.sqrMagnitude<100f*100f||leg.magnitude>4500f||
                evidence!=plan&&Vector3.Dot(leg.normalized,arrival.normalized)<.7f)return false;
            var cargo=Transport.Fresh(a);
            if(!AircraftLandingZones.Compatible(a,Insertion.Ground,cargo))return false;
            var direction=leg.normalized;
            var side=Vector3.Cross(Vector3.up,direction);
            // Bound the walk. Never re-centre the search on each subsequent
            // warning as the aircraft turns or two pilots can swap sites.
            float depth=Mathf.Min(2200f,leg.magnitude);
            for(int i=0;i<21;i++)
            {
                float across=(i%7+1)/2*100f*(i%2==0?1f:-1f);
                var sample=plan.Goal.ToLocalPosition()+direction*(depth-i/7*125f)+side*across;
                if(!TryLandSurface(sample,a,out var foot)||SiteReserved(a,foot)||
                    !SiteSafe(a,foot,700f)||!GroundFootprint(a,foot))continue;
                site=foot.ToGlobalPosition();
                return true;
            }
            return false;
        }

        internal static bool PlanAt(Aircraft a, GlobalPosition goal, InfantrySortiePlan.Intent purpose, bool parachutes,
            out InfantrySortiePlan plan)
        {
            plan=null;
            Vector3 point=goal.ToLocalPosition();
            var contacts=NativeContacts.For(a.NetworkHQ);
            bool armor=false, air=false;
            float nearest=10000f;
            foreach (var live in contacts)
            {
                var delta=ReportedPosition(a.NetworkHQ,live)-point;
                delta.y=0f;
                float squared=delta.sqrMagnitude;
                if (live is Aircraft && squared<3000f*3000f) air=true;
                if (!AffectsLanding(live) || squared>2300f*2300f) continue;
                nearest=Mathf.Min(nearest,Mathf.Sqrt(squared));
                if (live is GroundVehicle vehicle && vehicle.definition is VehicleDefinition def && (def.vehicleType==VehicleType.AFV || def.vehicleType==VehicleType.MBT))
                    armor=true;
            }
            bool fixedWing=FixedWing(a);
            var toward=Vector3.ProjectOnPlane(point-a.transform.position,Vector3.up);
            var approach=toward.sqrMagnitude>4f?toward.normalized:Vector3.ProjectOnPlane(a.transform.forward,Vector3.up).normalized;
            var side=Vector3.Cross(Vector3.up,approach);
            bool contested=nearest<700f;
            bool ropeEnabled=!fixedWing&&Plugin.FastRopeEnabled.Value&&DoorRouting.Mask(a,DoorOperation.Rope)!=0;
            parachutes &= Plugin.IndividualAirdrop.Value;
            bool rescue=purpose==InfantrySortiePlan.Intent.Rescue;
            float delayDistance=rescue?(contested?320f:75f):contested?(air?1080f:820f):160f;
            assignments.TryGetValue(a,out var previous);
            bool alternate = !rescue && previous != null &&
                previous.Plan != null && (!previous.Plan.Authored || previous.Plan.AutomaticMode) && previous.Plan.Goal == goal;
            // Only flexible orders get a wider search when normal sites are busy.
            // Score the walk as well as the site. Keep the requested goal for the
            // delivered squad, and avoid sending the aircraft past it on a retry.
            bool interrupted=alternate && previous.Plan.Interruptions>0;
            bool wider=!fixedWing&&!rescue&&(contested||interrupted||alternate);
            float walkBudget=wider?Mathf.Clamp(toward.magnitude*.8f,delayDistance,2200f):0f;
            var fallback=default(GlobalPosition);var rope=default(GlobalPosition);var airSite=default(GlobalPosition);
            float bestGround=float.PositiveInfinity,bestRope=float.PositiveInfinity,bestAir=float.PositiveInfinity;
            // Keep the drop behind or beside the objective and outside known
            // enemy concentrations. A second aircraft must use another site.
            for (int i=0;i<(wider?36:alternate?21:9);i++)
            {
                float depth=delayDistance+(i<9?i/3:((i-9)%6)/2)*(rescue?45f:125f);
                float lateral=i%3==0?0f:(i%3==1?1f:-1f)*(rescue?55f:120f);
                if (i>=9) lateral=((i-9)%2==0?1f:-1f)*(320f+((i-9)/6)*240f);
                if(i>=21)
                {
                    int row=(i-21)/5;
                    depth=walkBudget*(1f-.2f*row);
                    lateral=((i-21)%5-2)*Mathf.Min(250f,depth*.2f);
                }
                Vector3 sample=point-approach*depth+side*lateral;
                if (!TryLandSurface(sample,a,out var site) || SiteReserved(a,site)) continue;
                if (alternate && (previous.Plan.Site.ToLocalPosition()-site).sqrMagnitude < 100f*100f) continue;
                float score=depth+Mathf.Abs(lateral)*.7f;
                if(wider)
                {
                    float speed=Vector3.ProjectOnPlane(a.rb.velocity,Vector3.up).magnitude;
                    // If the trip has been interrupted, prefer a nearby suitable
                    // surface over returning to the same rejected destination.
                    float room=Mathf.Max(0f,toward.magnitude-speed-speed*speed/10f);
                    score+=Mathf.Max(0f,depth-room)*1.25f;
                    if(interrupted)score+=Vector3.Distance(a.transform.position,site)*1.5f;
                }
                bool dangerous=false;
                foreach(var unit in contacts)
                {
                    if(!AffectsLanding(unit))continue;
                    var separation=ReportedPosition(a.NetworkHQ,unit)-site;
                    separation.y=0f;
                    if(separation.sqrMagnitude<260f*260f){dangerous=true;break;}
                    score+=Mathf.Max(0f,(wider?walkBudget:800f)-separation.magnitude)*.65f;
                }
                if(dangerous)continue;
                if (!fixedWing && score<bestGround && GroundFootprint(a,site))
                {fallback=site.ToGlobalPosition();bestGround=score;}
                if (rescue || !GroundFootprint(a,site,true))continue;
                if (ropeEnabled && score<bestRope) {rope=site.ToGlobalPosition();bestRope=score;}
                if (parachutes && score<bestAir && ParachutePlan.LandingZone(site.ToGlobalPosition(),out var landing))
                {airSite=landing;bestAir=score;}
            }
            bool groundFound=!float.IsPositiveInfinity(bestGround),ropeFound=!float.IsPositiveInfinity(bestRope),
                airFound=!float.IsPositiveInfinity(bestAir);
            Insertion mode;
            GlobalPosition chosen;
            if ((fixedWing || contested || air) && airFound) { mode=Insertion.Parachute;chosen=airSite; }
            else if (groundFound) { mode=Insertion.Ground;chosen=fallback; }
            else if (ropeFound) { mode=Insertion.Rope;chosen=rope; }
            else if (airFound) { mode=Insertion.Parachute;chosen=airSite; }
            else return false;
            plan=new InfantrySortiePlan {
                Goal=goal, Site=chosen, Method=mode, Purpose=purpose, Armor=armor, AirThreat=air
            };
            return true;
        }

        internal static bool SiteSafe(Aircraft a,Vector3 position,float radius=260f)
        {
            foreach(var unit in NativeContacts.For(a.NetworkHQ))
            {
                if(!AffectsLanding(unit))continue;
                var delta=ReportedPosition(a.NetworkHQ,unit)-position;
                delta.y=0f;
                if(delta.sqrMagnitude<radius*radius)return false;
            }
            return true;
        }
        internal static bool TryLandSurface(Vector3 guess,Aircraft a,out Vector3 site)
        {
            site=default;
            if (!Physics.Raycast(new Vector3(guess.x,Datum.LocalSeaY+30000f,guess.z), Vector3.down, out var hit,
                    60000f,PhysicsLayers.StaticsMask, QueryTriggerInteraction.Ignore) ||
                hit.point.y<=Datum.LocalSeaY+.12f || Vector3.Dot(hit.normal,Vector3.up)<.83f ||
                hit.collider.GetComponentInParent<MapBuilding>()!=null || WalkSurface.Owner(hit.collider)!=null)
                return false;
            site=hit.point+Vector3.up*.04f;
            return WalkSurface.Free(site,a,null);
        }

        private static readonly Vector2[] Perimeter={
            new Vector2(1f,0f),new Vector2(0f,1f),new Vector2(-1f,0f),new Vector2(0f,-1f),
            new Vector2(.707f,.707f),new Vector2(-.707f,.707f),new Vector2(-.707f,-.707f),new Vector2(.707f,-.707f)
        };
        internal static bool GroundFootprint(Aircraft a,Vector3 site,bool accessOnly=false)
        {
            float radius=accessOnly?4f:Transport.IsIbis(a.definition)?11f:17f;
            float step=accessOnly?2.1f:1.15f;
            foreach (var offset in Perimeter)
            {
                var candidate=site+new Vector3(offset.x*radius,0f,offset.y*radius);
                if (!WalkSurface.GroundNear(candidate,a,null,.04f,step,step,out var surface) ||
                    (!accessOnly && ObstacleAbove(surface)!=null) ||
                    !WalkSurface.Free(surface,a,null) || !WalkSurface.Segment(site,surface,a,null))
                    return false;
            }
            return true;
        }

        private static Collider ObstacleAbove(Vector3 at)
        {
            return Physics.Raycast(at+Vector3.up*.2f,Vector3.up,out var hit,4f,PhysicsLayers.StaticsMask,
                QueryTriggerInteraction.Ignore)?hit.collider:null;
        }
    }
}
