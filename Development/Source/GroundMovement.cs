using System;

using HarmonyLib;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Infantry is NOT a UGV: the original prefab has neither suspension wheels nor tracks.
    // Native vehicle propulsion cannot move it. Replace only ground locomotion; leave
    // UnitCommand, the Unit identity, target acquisition and networking intact.
    internal static class GroundMovement
    {
        private static readonly int GroundMask=PhysicsLayers.StaticsMask|PhysicsLayers.ShipsMask;
        private static readonly float[] avoidanceAngles={0,30,-30,65,-65,90,-90,115,-115};
        // No arrays allocated during path following; preserve an obstacle-bypass
        // direction briefly instead of choosing left one tick, right the next.
        private static readonly int[] preferPositive={1,3,5,7,0,2,4,6,8};
        private static readonly int[] preferNegative={2,4,6,8,0,1,3,5,7};


        internal static bool SetDestination(Squad s,GlobalPosition destination,bool manual=false,bool engagement=false,bool boardingApproach=false,bool coverApproach=false)
        {
            if(s==null||!s.Server||s.Mode!=SquadMode.Ground||s.Vehicle.disabled)return false;
            // Direct AI callers can bypass UnitCommand. Keep the pickup rally authoritative
            // through arrival and blocked retries, before changing any route or combat state.
            bool pickupOwned=s.GroundPickupCarrier!=null&&!boardingApproach;
            if(pickupOwned&&!manual)return false;
            try
            {
                Vector3 world=destination.ToLocalPosition();
                if(float.IsNaN(world.x)||float.IsNaN(world.y)||float.IsNaN(world.z)||float.IsInfinity(world.x)||float.IsInfinity(world.y)||float.IsInfinity(world.z))return false;
                if(manual){s.AfterShelterPickup=null;s.Combat.LeaveForOrder(s);}
                UrbanShelter.Exit(s);
                if(!coverApproach&&(manual||s.Combat.WalkingToCover))s.Combat.Interrupt(s);
                if(manual)NearbyGroundThreats.Cancel(s);
                if(manual&&!boardingApproach)
                {
                    s.EngagementPause.Override(EngagementLocomotion.Activity(s),Time.time);
                    AIDeliveredInfantry.Cancel(s);
                    s.GroundOrderRevision++;
                    // The transport tick retires the superseded transfer by revision.
                    // Release its rally now so a second player waypoint can be appended.
                    s.GroundPickupCarrier=null;
                    MapRoutes.ManualOrder(s);EditorWaypoints.Cancel(s);
                }
                if(!engagement)VehicleEngagement.Cancel(s);
                if(manual)s.ChargeOrder=null;
                // Native objectives can reissue an identical destination every few
                // seconds. Doing a full SetDestination here used to reset every
                // path attempt/cooldown, causing an unbounded retry loop.
                // A genuinely new destination still resets the planner below.
                if(!pickupOwned&&!coverApproach&&
                   Vector3.SqrMagnitude(s.Destination.ToLocalPosition()-world)<.25f&&s.ManualDestination==manual&&
                   (s.HasDestination||s.BlockedRetryAt>0))return true;
                if(manual&&!boardingApproach){s.EditorHold=false;s.AutonomousObjectives=false;s.HasPendingObjective=false;MortarOrders.Clear(s);}
                s.ThreatDetour.Clear();
                s.RootEscape=default;
                s.NextRootSupportCheck=0;
                s.Destination=destination;
                if(s.LocalPath!=null)s.LocalPath.Cancelled=true;s.LocalPath=null;s.LocalPathAttempts=0;
                F.Set(s.Vehicle,"destination",destination);F.Set(s.Vehicle,"commandedDestination",manual);
                s.Route=engagement||coverApproach?null:RoadRoute.Create(s);s.RouteRecoveries=0;
                s.BlockedRetryAt=0;s.AvoidanceSide=0;s.AvoidanceLockUntil=0;
                s.LastProgressDistance=float.MaxValue;s.NoProgressSeconds=0;
                s.HasDestination=true;s.ManualDestination=manual;SquadNet.Dirty=true;
                s.StalledSeconds=0;
                if (!s.AdaptiveGroundFormation) GroundFormation.Begin(s,false);
                MemberNavigation.Wake(s);
                CombatIdleBudget.WakeNow(s);
                InfantryDiagnostics.Event("movement_order",s,(boardingApproach?"pickup":coverApproach?"cover":manual?"manual":"mission")+
                    " destination="+world.ToString("F1"));
                // Native map orders automatically pack up any deployed MG/mortar.
                s.SetDugIn(false);
                return true;
            }
            catch(Exception ex){Plugin.Log.LogWarning("Infantry order conversion failed: "+ex.Message);return false;}
        }
        private static bool Terrain(Vector3 at,out RaycastHit hit)
        {return Physics.Raycast(at+Vector3.up*5f,Vector3.down,out hit,13f,GroundMask,QueryTriggerInteraction.Ignore)&&hit.point.y>=Datum.LocalSeaY-.05f&&hit.normal.y>=Mathf.Cos(Plugin.InfantrySlopeLimit.Value*Mathf.Deg2Rad);}
        internal static void Snap(Squad s)
        {
            if(s==null||s.Vehicle.rb==null)return;
            Vector3 pos;
            if(!WalkSurface.Ground(s.transform.position,s.Vehicle,null,Plugin.GroundHeight.Value,out pos))return;
            s.Vehicle.rb.position=pos;s.transform.position=pos;GroundPose.Capture(s);
        }
        private static void PlanLocal(Squad s,Vector3 goal)
        {
            if(s.LocalPath!=null)s.LocalPath.Cancelled=true;
            var here=s.transform.position;var delta=goal-here;delta.y=0;
            // Solve the local obstruction first. A faraway road waypoint
            // inside a parked vehicle made all retries fail at the same end.
            // A short probe often ends *inside* the building. Try to reach the
            // actual street or waypoint via its outside corners first. Keep
            // the bounded grid and road constraint for terrain and complex lots.
            var streetGoal=(here+Vector3.ClampMagnitude(delta,160f)).ToGlobalPosition();
            s.AvoidanceLockUntil=0;s.AvoidanceSide=0;
            float horizon=s.LocalPathAttempts==0?22f:s.LocalPathAttempts==1?48f:96f;
            if(delta.magnitude>horizon)goal=here+delta.normalized*horizon;
            s.LocalPathGoal=goal.ToGlobalPosition();s.LocalPathIndex=0;
            s.NextOpeningProbe=Time.time+.45f;
            // A local-path request means the open-terrain formation failed to
            // traverse directly. Tighten the ground squad for the detour.
            GroundFormation.RequestRecovery(s);
            float radius=s.LocalPathAttempts==0?12f:s.LocalPathAttempts==1?32f:64f;s.LocalPathAttempts++;
            // Let subsequent detours leave a blocked road corridor. A wall
            // or prop along a road must not constrain every retry to that wall.
            Func<Vector3,bool> corridor=s.Route!=null&&s.Route.FollowingRoads&&!s.ThreatDetour.Active&&s.LocalPathAttempts<=1
                ?(Func<Vector3,bool>)s.Route.InsideCorridor:null;
            s.LocalPath=LocalPaths.Request(s.Vehicle,here,goal,radius,Plugin.GroundHeight.Value,null,corridor,streetGoal:streetGoal);
            s.NoProgressSeconds=0;s.StalledSeconds=0;s.LastProgressDistance=float.MaxValue;
            InfantryDiagnostics.Event("local_detour",s,"attempt="+s.LocalPathAttempts+
                " radius_m="+radius.ToString("F0")+" road_constraint="+(corridor!=null));
        }
        private static void StopBlocked(Squad s,string reason)
        {
            GroundFormation.RequestRecovery(s);
            s.AvoidanceSide=0;s.AvoidanceLockUntil=0;
            if(s.LocalPath!=null)s.LocalPath.Cancelled=true;s.LocalPath=null;s.HasDestination=false;s.WalkingSpeed=0;s.SetDugIn(true);
            if(NearbyGroundThreats.RouteBlocked(s)){s.BlockedRetryAt=0;return;}
            // Never permanently discard an autonomous destination on the third obstruction.
            // Retry at a low cadence to avoid path-finding spikes in big battles.
            s.BlockedRetryAt=Time.time+(s.RouteRecoveries<3?4f:16f+s.Vehicle.persistentID.Id%11);
            s.BlockedGeometry=RouteObstacleStamp.Read(s.transform.position,s.Vehicle);
            // Throttled physical diagnostic only; it cannot change the path or order.
            if(Time.time>=s.NextBlockedSurfaceDiagnostic)
            {
                s.NextBlockedSurfaceDiagnostic=Time.time+20f;
                try { InfantryDiagnostics.Event("walk_surface_blocked",s,
                    WalkSurface.DescribeBlockedSurface(s.transform.position,s.Vehicle,Plugin.GroundHeight.Value)); }
                catch(Exception ex){Plugin.Log.LogWarning("Walk surface diagnostic failed: "+ex.Message);}
            }
            Plugin.Log.LogWarning("Infantry stopped at a safe blocked-route position: "+reason+" ("+s.Spec.Name+"). Manual priority is retained.");
            InfantryDiagnostics.Event("route_blocked",s,reason+
                " at="+s.transform.position.ToString("F1")+
                " destination="+s.Destination.ToLocalPosition().ToString("F1"));
        }
        private static void MoveRoot(Squad s,Vector3 next,Quaternion facing)
        {
            if(s.GroundFacing==null||s.GroundFacing.Length!=s.Members.Length)s.GroundFacing=new Quaternion[s.Members.Length];
            for(int i=0;i<s.Members.Length;i++)s.GroundFacing[i]=s.Members[i].Part.transform.rotation;
            s.Vehicle.rb.position=next;s.Vehicle.rb.rotation=facing;s.transform.SetPositionAndRotation(next,facing);GroundPose.Capture(s);
            for(int i=0;i<s.Members.Length;i++)
            {
                if(FieldOperators.Detached(s.Members[i]))continue;
                if(s.MemberMotion!=null&&i<s.MemberMotion.Length&&s.MemberMotion[i]!=null)
                    s.Members[i].Part.transform.position=s.MemberMotion[i].GlobalWorld.ToLocalPosition();
                s.Members[i].Part.transform.rotation=s.GroundFacing[i];
            }
        }
        // The native squad proxy can be trapped independently of the visible
        // walkers when a vehicle moves or is replaced by its wreck. Correct only
        // an existing overlap. Keep the requested goal and every member's feet.
        internal static bool RecoverRoot(Squad s,float dt)
        {
            if(!s.Server || !s.HasDestination || s.Mode!=SquadMode.Ground ||
                s.Vehicle.rb==null || s.ShelterSlots!=null || s.MemberMotion==null)return false;
            var here=s.Vehicle.rb.position;
            var next=here;
            bool surface=false;
            if(Time.time>=s.NextRootSupportCheck)
            {
                s.NextRootSupportCheck=Time.time+1f;
                surface=WalkSurface.RecoverTerrainHeight(here,s.Vehicle,null,Plugin.GroundHeight.Value,out next);
            }
            if(!surface && !s.RootEscape.TryStep(here,s.Vehicle,null,Plugin.GroundHeight.Value,2.2f*dt,out next,scenery:!s.BikeRiding))
                return false;
            if(surface)s.RootEscape=default;
            if(s.LocalPath!=null)s.LocalPath.Cancelled=true;
            s.LocalPath=null;
            s.LocalPathAttempts=0;
            s.StalledSeconds=s.NoProgressSeconds=0f;
            s.LastProgressDistance=float.MaxValue;
            MoveRoot(s,next,s.Vehicle.rb.rotation);
            return true;
        }

        private static bool Clear(Vector3 pos,Vector3 dir,float distance)
        {
            // Ray begins above walking terrain so sloped ground is not treated as a wall.
            RaycastHit hit;
            return !Physics.SphereCast(pos+Vector3.up*.95f,.32f,dir,out hit,distance+.25f,GroundMask,QueryTriggerInteraction.Ignore);
        }
        internal static void Tick(Squad s,float dt)
        {
            if(s==null||s.Vehicle.rb==null)return;
            float previousSpeed=s.WalkingSpeed;s.WalkingSpeed=0;s.Vehicle.speed=0;
            // Never drag a formation away from survivors blocked behind it.
            // Keep their command and individual bounded detours alive.
            if(s.HasDestination&&MemberNavigation.NeedsGroupWait(s))
            {s.NoProgressSeconds=0;s.StalledSeconds=0;s.SetDugIn(false);return;}
            if(!s.HasDestination)
            {
                // Native Guns intentionally disable themselves after their last shot.
                // Reapplying dig-in every physics step must not keep waking them.
                if(!s.DugIn)s.SetDugIn(true);
                if(s.BlockedRetryAt>0&&Time.time>=s.BlockedRetryAt&&(s.ManualDestination||s.AutonomousObjectives||EditorWaypoints.CanRetry(s)))
                {
                    if(s.BlockedGeometry!=RouteObstacleStamp.Read(s.transform.position,s.Vehicle))
                        s.RouteRecoveries=0;
                    s.BlockedRetryAt=0;s.RouteRecoveries=Mathf.Min(4,s.RouteRecoveries+1);s.HasDestination=true;s.LocalPathAttempts=0;
                    s.StalledSeconds=0;s.NoProgressSeconds=0;s.LastProgressDistance=float.MaxValue;
                    if(s.Route!=null)s.Route.Rebuild(s);
                    PlanLocal(s,s.Route==null?s.Destination.ToLocalPosition():s.Route.Waypoint(s).ToLocalPosition());
                    Plugin.Log.LogInfo("Retrying the existing infantry order after an obstruction; command ownership retained.");
                }
                return;
            }
            // Kinematic Rigidbody.velocity stays zero even while walking. Use
            // actual previous-frame step speed; only transition the emplacement
            // when walking genuinely stops/starts, not twice every game tick.
            s.SetDugIn(previousSpeed<=.02f);
            var rb=s.Vehicle.rb;
            Vector3 here=rb.position,target=s.Destination.ToLocalPosition();
            Vector3 forward=target-here;forward.y=0;
            float remaining=forward.magnitude;
            if(remaining<.65f)
            {
                s.ThreatDetour.Clear();
                if(!s.Combat.WalkingToCover)NavigationPolicy.Reached(s,s.Destination,s.ManualDestination);
                s.HasDestination=false;s.ManualDestination=false;s.StalledSeconds=0;SquadNet.Dirty=true;
                MemberNavigation.FinishWalk(s);
                s.SetDugIn(true);
                return;
            }
            if(s.LocalPath?.CornersOnly==true)
            {
                if(!s.LocalPath.Cancelled&&!s.LocalPath.Done)return;
                if(s.LocalPath.Cancelled||s.Route==null||!s.Route.UseStreet(s,s.LocalPath))s.LocalPath=null;
                else
                {
                    s.LocalPath.CornersOnly=false;
                    if(s.LocalPath.Points.Count>2)GroundFormation.RequestRecovery(s);
                }
                s.LastProgressDistance=float.MaxValue;s.NoProgressSeconds=0;
            }
            if(s.LocalPath==null&&s.Route!=null&&!s.ThreatDetour.Active)
            {
                var preview=s.Route.CompareStreet(s);
                if(preview!=null)
                {s.LocalPath=preview;s.LocalPathIndex=0;s.LocalPathGoal=s.Destination;return;}
            }
            float progress=remaining;bool changed=false;
            Vector3 steering=s.Route==null?forward:s.Route.Steer(s,previousSpeed,out progress,out changed);steering.y=0;
            Vector3 routeGoal=s.Route==null?target:s.Route.Waypoint(s).ToLocalPosition();
            Vector3 diversion=default;
            bool threatChanged=false;
            bool bypassThreat=!s.Combat.WalkingToCover&&s.ThreatDetour.Guide(s,routeGoal.ToGlobalPosition(),out diversion,out threatChanged);
            if(threatChanged)
            {
                if(s.LocalPath!=null)s.LocalPath.Cancelled=true;
                s.LocalPath=null;s.LocalPathAttempts=0;s.NoProgressSeconds=0;s.LastProgressDistance=float.MaxValue;
            }
            if(bypassThreat)
            {
                routeGoal=diversion;steering=diversion-here;steering.y=0;
                progress=steering.magnitude;changed|=threatChanged;
            }
            if(s.LocalPath!=null)
            {
                if(s.LocalPath.Cancelled){s.LocalPath=null;return;}
                if(!s.LocalPath.Done)
                {
                    // A car or door can move while the shared planner is still
                    // exploring side streets. Reclaim a verified direct walk
                    // without changing road, cover or threat-avoidance orders.
                    if(Time.time>=s.NextOpeningProbe&&remaining<=20f&&s.Route?.FollowingRoads!=true
                        &&!bypassThreat&&!s.BikeRiding)
                    {
                        s.NextOpeningProbe=Time.time+.6f;
                        if(WalkSurface.Step(here,target,s.Vehicle,null,Plugin.GroundHeight.Value,out _))
                        {
                            s.LocalPath.Cancelled=true;s.LocalPath=null;s.LocalPathAttempts=0;
                            s.LastProgressDistance=float.MaxValue;s.NoProgressSeconds=0;
                        }
                    }
                    return;
                }
                if(s.LocalPath.Points.Count==0)
                {
                    if(RecoverRoot(s,dt))return;
                    // If the nearby goal cannot be approached at all, acknowledge
                    // the obstruction. Keep the order, then allow wider searches
                    // on its next recovery instead of trapping it in short retries.
                    if(s.LocalPathAttempts==1&&s.RouteRecoveries==0&&remaining<=20f
                        &&!s.BikeRiding&&!bypassThreat&&s.Route?.FollowingRoads!=true
                        &&!s.Combat.WalkingToCover&&(s.ManualDestination||s.AutonomousObjectives||EditorWaypoints.CanRetry(s)))
                    {StopBlocked(s,"no progress toward nearby goal, waiting to retry");return;}
                    if(s.LocalPathAttempts<3){PlanLocal(s,routeGoal);return;}
                    if(LeaveBlockedRoad(s,target,bypassThreat))return;
                    StopBlocked(s,"no walkable local detour");return;
                }
                while(s.LocalPathIndex<s.LocalPath.Points.Count)
                {
                    var next=s.LocalPath.Points[s.LocalPathIndex].ToLocalPosition();var offset=next-here;offset.y=0;
                    if(offset.magnitude>.045f)break;s.LocalPathIndex++;changed=true;
                }
                if(s.LocalPathIndex==s.LocalPath.Points.Count)
                {
                    bool complete=s.LocalPath.ReachedGoal;s.LocalPath=null;changed=true;
                    if(!complete&&s.LocalPathAttempts<3){PlanLocal(s,routeGoal);return;}
                    if(!complete&&LeaveBlockedRoad(s,target,bypassThreat))return;
                    if(!complete){StopBlocked(s,"local detour ended at the nearest reachable position");return;}
                    s.LocalPathAttempts=0; // A later obstacle gets its own bounded recovery budget.
                }
                else{steering=s.LocalPath.Points[s.LocalPathIndex].ToLocalPosition()-here;steering.y=0;progress=steering.magnitude;}
            }
            if(changed){s.LastProgressDistance=float.MaxValue;s.NoProgressSeconds=0;}
            if(progress<s.LastProgressDistance-.15f){s.LastProgressDistance=progress;s.NoProgressSeconds=0;}else s.NoProgressSeconds+=dt;
            if(s.NoProgressSeconds>=1.5f&&s.LocalPath==null&&s.LocalPathAttempts<3){PlanLocal(s,routeGoal);return;}
            if(s.NoProgressSeconds>=8){StopBlocked(s,"no route progress");return;}
            Vector3 desired=steering.sqrMagnitude>.0001f?steering.normalized:forward/remaining;
            float step=Mathf.Min(Motorbikes.Speed(s)*dt,s.LocalPath!=null?Mathf.Min(progress,remaining):remaining);
            // Terrain and obstacle probes are deliberately cheap for 200+ soldiers.
            bool bypassLocked=s.LocalPath==null&&s.AvoidanceSide!=0&&Time.time<s.AvoidanceLockUntil;
            for(int i=0;i<avoidanceAngles.Length;i++)
            {
                int angleIndex=bypassLocked?(s.AvoidanceSide>0?preferPositive[i]:preferNegative[i]):i;
                float angle=avoidanceAngles[angleIndex];
                Vector3 dir=Quaternion.Euler(0,angle,0)*desired;
                Vector3 next=here+dir*step;
                // Native road bias must not forbid a planned local bypass.
                if(!bypassThreat&&s.Route!=null&&s.LocalPath==null&&!s.Route.InsideCorridor(next))continue;
                Vector3 grounded;
                if(!WalkSurface.Step(here,next,s.Vehicle,null,Plugin.GroundHeight.Value,out grounded))
                {
                    // Start planning on contact. Rotating a formation back and
                    // forth while looking for an opening strands its end slots.
                    if(i==0&&s.LocalPath==null&&s.LocalPathAttempts==0&&!s.BikeRiding)
                    {PlanLocal(s,routeGoal);return;}
                    continue;
                }
                if(Mathf.Abs(grounded.y-here.y)>.65f)continue;
                next=grounded;
                s.SetDugIn(false);
                MoveRoot(s,next,Quaternion.RotateTowards(rb.rotation,Quaternion.LookRotation(dir,Vector3.up),120f*dt));
                if(s.LocalPath==null&&angleIndex!=0&&!bypassLocked)
                {
                    s.AvoidanceSide=angle>0?1:-1;
                    s.AvoidanceLockUntil=Time.time+.65f;
                }
                else if(angleIndex==0&&!bypassLocked)s.AvoidanceSide=0;
                s.WalkingSpeed=step/Mathf.Max(dt,.0001f);s.Vehicle.speed=s.WalkingSpeed;
                s.StalledSeconds=0;
                return;
            }
            // If the squad cannot move for several seconds, cancel the impossible
            // destination and dig in instead of remaining permanently half-deployed.
            if(RecoverRoot(s,dt))return;
            s.StalledSeconds+=dt;
            if(s.StalledSeconds>=.65f)GroundFormation.RequestRecovery(s);
            if(s.StalledSeconds>=.2f&&s.LocalPathAttempts<3){PlanLocal(s,routeGoal);return;}
            if(s.StalledSeconds>=3f)
            {
                if(LeaveBlockedRoad(s,target,bypassThreat))return;
                StopBlocked(s,"physical obstruction");
            }
        }

        private static bool LeaveBlockedRoad(Squad s,Vector3 destination,bool threatDetour)
        {
            if(threatDetour||s.Route?.FollowingRoads!=true)return false;
            s.Route=null;
            s.LocalPathAttempts=0;
            s.AvoidanceSide=0;
            s.AvoidanceLockUntil=0;
            PlanLocal(s,destination);
            InfantryDiagnostics.Event("road_bypass",s,"local road access blocked; continuing the same order off road");
            return true;
        }
    }

    // Process commands after native server ownership/faction checks, before UGV pathfinding.
    [HarmonyPatch(typeof(GroundVehicle),"UnitCommand_ProcessSetDestination")]
    internal static class InfantryDestinationPatch
    {
        private static bool Prefix(GroundVehicle __instance,ref UnitCommand.Command __0)
        {
            var squad=__instance.GetComponent<Squad>();
            if(squad==null)return true;
            if(squad.Initialized&&squad.Server&&(NavigationPolicy.Allow(squad,__0.player)||SFRescue.IsGoal(squad,__0.position)))
            {
                if(__0.player==null&&!SFRescue.IsGoal(squad,__0.position)&&
                    AIDeliveredInfantry.KeepDestination(squad,__0.position))return false;
                var goal=__0.player==null?__0.position:UrbanShelter.StreetOrder(squad,__0.position);
                GroundMovement.SetDestination(squad,goal,__0.player!=null);
            }
            return false;
        }
    }
}
