using System.Collections.Generic;
using System.Runtime.CompilerServices;
using NuclearOption.SavedMission;
using NuclearOption.SavedMission.Objectives;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class GroundTransport
    {
        private static float AssaultDistance => Plugin.GroundDismountObjective.Value;
        private const float GoalMatchDistance = 250f;
        private const float RecoveryRange = 350f;
        private static float QuietSeconds => Plugin.GroundReboardQuiet.Value;
        private static readonly float[] exitBearings = { 0f, 35f, -35f, 58f, -58f };
        private sealed class Escort
        {
            internal Squad Squad;
            internal bool Assault;
            internal Objective Objective;
            internal Airbase CaptureSite;
            internal GlobalPosition Goal;
            internal uint SquadOrder, CarrierOrder;
            internal float QuietUntil, RetryAt;
            internal bool RecoveryLogged, Returning;
            internal float LastProgressAt, ClosestRange, RecoverySince;
            internal float WalkRate;
            internal bool WaitingForFoot;
            internal DismountBattle Battle;
        }

        private sealed class ConvoyPace
        {
            internal float Limit, Until, PreviousSpeed,ReverseLimit;
            internal bool Paced;
            internal GroundConvoyMotion Motion;
        }

        private static readonly Dictionary<GroundVehicle, Escort> escorts = new Dictionary<GroundVehicle, Escort>();
        private static readonly List<GroundVehicle> endedEscorts = new List<GroundVehicle>();
        private static readonly ConditionalWeakTable<GroundVehicle, ConvoyPace> speeds =
            new ConditionalWeakTable<GroundVehicle, ConvoyPace>();
        private static float HorizontalDistanceSq(GlobalPosition a, GlobalPosition b)
        {
            var delta = a - b;
            return delta.x * delta.x + delta.z * delta.z;
        }

        private static void CheckAutomaticDismount(Transfer order)
        {
            // 0.7.49.17: Allow one local native move to complete before requesting another exit.
            if (!ValidPassengers(order) || order.Vehicle.IsSlung() || Time.time < order.NextExitCheck ||
                UpdateLocalMove(order)) return;
            order.NextExitCheck=Time.time+.52f+(order.Vehicle.persistentID.Id%5)*.11f;
            bool staging = ChooseDeploymentGoal(order);
            if (!staging)
            {
                order.AssaultObjective = null;
                order.AssaultGoal = default;
                order.ApproachUntil = 0f;
            }
            var battle = ObserveBattle(order, staging, order.AssaultGoal);
            var decision = Decide(order, battle);
            if (decision == DismountDecision.Assault || decision == DismountDecision.Fight)
            {
                if (!OnNativeBridge(order.Vehicle) &&
                    TryExitRoute(order.Vehicle, order.Squad, out _, out _, out var rally, true, null, battle))
                    CommitUnload(order, rally);
                else decision = DismountDecision.NoSafeExit;
            }
            if (decision == DismountDecision.NoSafeExit && order.LastDecision != decision)
                Plugin.Log.LogInfo($"[Vehicle deployment] {order.Vehicle.persistentID.Id} waiting for clear exit, bridge={OnNativeBridge(order.Vehicle)}");
            PublishDecision(order, battle, decision);
            if (!order.Unloading)
            {
                ApplyDismountPosture(order, decision);
                return;
            }
            order.PostureOwned = order.Holding;
            order.AutomaticRelease = true;
            order.Assault = staging;
        }

        // A time estimate from actual group movement. No destinations, steering
        // instructions, waypoints, or individual carrier motion are required.
        private static bool GroupAdvancing(Transfer order, GlobalPosition goal)
        {
            var carrier = order.Vehicle;
            if (!(carrier.HQ.Value is FactionHQ faction)) return false;
            var center = carrier.transform.position.ToGlobalPosition();
            float groupRadius = Mathf.Clamp(CombatSector * 3f, 200f, 650f);
            float siteRadius = 0f;
            var mission = MissionManager.CurrentMission;
            if (mission != null && mission.airbases != null)
            {
                for (int i=0; i<mission.airbases.Count; i++)
                {
                    var site = mission.airbases[i];
                    if (site == null || HorizontalDistanceSq(site.Center, goal) > 25f*25f) continue;
                    siteRadius = Mathf.Clamp(site.CaptureRange, 0f, 2000f);
                    break;
                }
            }
            int closing = 0, leaving = 0;
            float totalSpeed = 0f;
            float front = float.PositiveInfinity;
            foreach (var id in faction.factionUnits)
            {
                if (!id.TryGetUnit(out var unit) || !(unit is GroundVehicle vehicle) ||
                    vehicle.disabled || vehicle.IsSlung() || vehicle.rb == null ||
                    vehicle.HQ.Value != faction || vehicle.GetComponent<Squad>() != null) continue;
                var position = vehicle.transform.position;
                if (HorizontalDistanceSq(position.ToGlobalPosition(), center) > groupRadius * groupRadius) continue;
                var offset = Flat(goal.ToLocalPosition() - position);
                var motion = Flat(vehicle.rb.velocity);
                float rate = Vector3.Dot(motion, offset.normalized);
                if (rate < -2f) leaving++;
                if (rate < 2f || rate < motion.magnitude * .5f) continue;
                closing++;
                totalSpeed += Mathf.Min(rate, 25f);
                front = Mathf.Min(front, offset.magnitude);
            }
            // Larger advances need more time to clear multiple occupied exits.
            if (closing < 2 || closing <= leaving) return false;
            float leadSeconds = Mathf.Min(105f, 55f + 10f * closing);
            float lead = Mathf.Min(AssaultDistance * 1.65f, leadSeconds * totalSpeed / closing);
            return front <= siteRadius + lead;
        }

        // Prefer a live carrier assignment. Do not promote every ordinary transit
        // destination to an assault. A group can still stage for a nearby base.
        private static bool ChooseDeploymentGoal(Transfer order)
        {
            order.HeldAssault = false;
            order.AssaultDriverGoal = default;
            if (AssaultDistance <= 0f) return false;
            var carrier = order.Vehicle;
            var issued = destinations.GetOrCreateValue(carrier);
            var driver = DriverGoal(order);
            if (NearAssignedDestination(carrier) && HorizontalDistanceSq(driver, issued.Target) <= 100f &&
                TryAssaultGoal(carrier, out var goal, out var objective) &&
                !ServedOrCaptured(order, goal, objective))
            {
                order.AssaultGoal = goal;
                order.AssaultDriverGoal = driver;
                order.AssaultObjective = objective;
                order.ApproachUntil = 0f;
                return true;
            }
            if ((!order.Holding || order.OriginalHold) && TryHeldWaypoint(carrier, out var held) &&
                !ServedOrCaptured(order, held, null))
            {
                order.HeldAssault = true;
                order.AssaultGoal = held;
                order.AssaultObjective = null;
                order.ApproachUntil = 0f;
                return true;
            }
            return TryAreaObjective(order);
        }

        private static bool ServedOrCaptured(Transfer order, GlobalPosition goal, Objective objective)
        {
            if (objective != null && !(objective is CaptureAirbaseObjective)) return false;
            if (objective == null && destinations.TryGetValue(order.Vehicle,out var route) &&
                route.ServedWaypoint != default && HorizontalDistanceSq(route.ServedWaypoint, goal) < 25f) return true;
            var sites = MissionManager.CurrentMission?.airbases;
            if (sites != null) foreach (var site in sites)
            {
                if (site == null || site.Airbase == null || !site.Capturable ||
                    HorizontalDistanceSq(site.Center, goal) > 25f * 25f) continue;
                return site.Disabled || site.Airbase.disabled || site.Airbase.CurrentHQ == order.Vehicle.HQ.Value;
            }
            return false;
        }

        // Mission capture/defend points apply even to stationary transports and
        // vehicles whose first driving waypoint is a later withdrawal order.
        private static bool TryAreaObjective(Transfer order)
        {
            var runner = MissionManager.Runner;
            float radius = AssaultDistance;
            if (radius <= 0f || order.Vehicle.HQ.Value == null) return false;
            var at = order.Vehicle.transform.position.ToGlobalPosition();
            float best = float.PositiveInfinity;
            bool early = false;
            Objective found = null;
            GlobalPosition goal = default;
            if (runner != null) foreach (var obj in runner.ActiveObjectives)
            {
                if (obj == null || obj.Status != ObjectiveStatus.Running ||
                    obj.FactionHQ != order.Vehicle.HQ.Value ||
                    !(obj is CaptureAirbaseObjective || obj is ReachWaypointsObjective || obj is ReachUnitsObjective) ||
                    !(obj is IObjectiveWithPosition points)) continue;
                foreach (var point in points.Positions)
                {
                    float d = HorizontalDistanceSq(at, point.Position);
                    if (!(d < best)) continue;
                    if (obj is CaptureAirbaseObjective)
                    {
                        if (ServedOrCaptured(order, point.Position, obj)) continue;
                    }
                    else if (!destinations.TryGetValue(order.Vehicle, out var route) || route.Used ||
                        HorizontalDistanceSq(route.Target, point.Position) > GoalMatchDistance * GoalMatchDistance ||
                        HorizontalDistanceSq(DriverGoal(order), route.Target) > 100f) continue;
                    bool ahead = d > radius * radius;
                    if (ahead)
                    {
                        if (!(obj is CaptureAirbaseObjective)) continue;
                        bool committed = order.ApproachUntil > Time.time && order.AssaultObjective == obj &&
                            HorizontalDistanceSq(order.AssaultGoal, point.Position) < 25f;
                        if (!committed && !GroupAdvancing(order, point.Position)) continue;
                    }
                    early = ahead;
                    best = d;
                    found = obj;
                    goal = point.Position;
                }
            }
            // Some missions drive a capture through AI orders without publishing a capture objective.
            // A live opposing base needs a converging group or actual presence in the capture area.
            var mission = MissionManager.CurrentMission;
            if (found == null && mission != null && mission.airbases != null)
            {
                for (int i = 0; i < mission.airbases.Count; i++)
                {
                    var site = mission.airbases[i];
                    if (site == null || site.Disabled || !site.Capturable || site.Airbase == null ||
                        site.Airbase.disabled || site.Airbase.CurrentHQ == null ||
                        site.Airbase.CurrentHQ == order.Vehicle.HQ.Value) continue;
                    float d = HorizontalDistanceSq(at, site.Center);
                    float edge = Mathf.Clamp(site.CaptureRange, 0f, 2000f);
                    float max = edge + radius * 1.65f + Mathf.Clamp(CombatSector * 3f, 200f, 650f);
                    if (!(d < best) || d > max * max) continue;
                    bool committed = order.ApproachUntil > Time.time && order.AssaultObjective == null &&
                        HorizontalDistanceSq(order.AssaultGoal, site.Center) < 25f;
                    if (d > edge * edge && !committed && !GroupAdvancing(order, site.Center)) continue;
                    best = d;
                    goal = site.Center;
                    early = d > edge * edge || d > radius * radius;
                }
            }
            if (best == float.PositiveInfinity) return false;
            // Remember a wave through braking and staggered ramp openings. Do not
            // refresh the timer from its own cached result.
            if (!early) order.ApproachUntil = 0f;
            else if (order.ApproachUntil <= Time.time || order.AssaultObjective != found ||
                HorizontalDistanceSq(order.AssaultGoal, goal) >= 25f)
                order.ApproachUntil = Time.time + Mathf.Max(12f, Plugin.GroundDismountMemory.Value);
            order.AssaultObjective = found;
            order.AssaultGoal = goal;
            return true;
        }

        private static bool DeploymentGoalCurrent(Transfer order)
        {
            // Validate the same goal after braking. Never swap in a different
            // objective underneath a reserved lane or rely on a polling cooldown.
            var previous = order.AssaultGoal;
            if (order.AssaultDriverGoal != default)
            {
                if (!destinations.TryGetValue(order.Vehicle, out var route) || route.Used ||
                    HorizontalDistanceSq(route.Target, order.AssaultDriverGoal) > 100f ||
                    !TryAssaultGoal(order.Vehicle, out var goal, out var objective) ||
                    HorizontalDistanceSq(previous, goal) > GoalMatchDistance * GoalMatchDistance ||
                    ServedOrCaptured(order, goal, objective)) return false;
                order.AssaultGoal = goal;
                order.AssaultObjective = objective;
                return true;
            }
            if (order.HeldAssault)
                return TryHeldWaypoint(order.Vehicle, out var held) && HorizontalDistanceSq(previous,held) < 25f &&
                    !ServedOrCaptured(order, held, null);
            return TryAreaObjective(order) && HorizontalDistanceSq(previous,order.AssaultGoal) <= 25f * 25f;
        }

        private static bool TryHeldWaypoint(GroundVehicle carrier,out GlobalPosition goal)
        {
            goal=default;
            if(!carrier.GetHoldPosition()||!(carrier.SavedUnit is SavedVehicle authored)||
               !authored.holdPosition||authored.waypoints==null)return false;
            var at=carrier.transform.position.ToGlobalPosition();
            if(authored.waypoints.Count==0)return false;
            // Do not skip ahead to a later waypoint while the carrier is stationary.
            var waypoint=authored.waypoints[0];
            if(waypoint==null||HorizontalDistanceSq(at,waypoint.position)>AssaultDistance*AssaultDistance)return false;
            var runner=MissionManager.Runner;
            string trigger=waypoint.objective;
            if(trigger!="Unit Spawn"&&(string.IsNullOrEmpty(trigger)||runner==null||
                !System.Linq.Enumerable.Any(runner.ActiveObjectives,o=>o!=null&&
                    o.Status==ObjectiveStatus.Running&&o.FactionHQ==carrier.HQ.Value&&
                    o.SavedObjective?.UniqueName==trigger)))return false;
            goal=waypoint.position;
            return true;
        }

        private static Unit NearbyDismountThreat(GroundVehicle carrier,Vector3 at,bool lookAhead=false)
        {
            if (!(carrier.HQ.Value is FactionHQ faction)) return null;
            // 0.7.49.17: A missing body still permits report-based proximity checks.
            Vector3 travel=lookAhead&&carrier.rb!=null?Vector3.ProjectOnPlane(carrier.rb.velocity,Vector3.up):Vector3.zero;
            float closest=float.PositiveInfinity;
            Unit nearest=null;
            foreach (var contact in NativeContacts.For(faction))
            {
                if (!HostileGroundContact(contact,faction)) continue;
                var troops=contact.GetComponent<Squad>();
                if(troops!=null&&troops.Mode!=SquadMode.Ground)continue;
                var delta = AIAircraftPolicy.ReportedPosition(faction, contact) - at;
                float radius = troops!=null ? Plugin.GroundDismountInfantry.Value : Plugin.GroundDismountVehicles.Value;
                if(radius>0f&&lookAhead)
                {
                    var direction=Vector3.ProjectOnPlane(delta,Vector3.up).normalized;
                    radius+=Mathf.Clamp(Vector3.Dot(travel,direction)*Plugin.GroundDismountLookAhead.Value,-radius*.40f,90f);
                }
                float distance=delta.x*delta.x+delta.z*delta.z;
                if(radius<=0f||Mathf.Abs(delta.y)>30f||distance>radius*radius||distance>=closest||
                    !ArmedGroundUnit(contact))continue;
                closest=distance;
                nearest=contact;
            }
            return nearest;
        }

        private static bool UsableMusterArea(GroundVehicle carrier,Squad squad,Vector3 lane,Vector3 rally,Vector3 right,Vector3 forward)
        {
            // A clear path down the centerline is insufficient on a bridge, an
            // elevated roadway, or a gap between parked vehicles. The squad
            // needs a connected shoulder to leave the ramp and spread out.
            foreach(float side in exitSides)
            {
                var edge=rally-right*Vector3.Dot(rally-lane,right)+right*(side*6.25f)-forward*1.6f;
                if(!WalkSurface.GroundNear(edge,squad.Vehicle,carrier,.04f,1.1f,1.2f,out var foot)||
                    !WalkSurface.Free(foot,squad.Vehicle,carrier))continue;
                var outer=foot+right*(side*1.4f);
                if(WalkSurface.GroundNear(outer,squad.Vehicle,carrier,.04f,.7f,.7f,out _)&&
                    WalkSurface.ConnectedGround(rally,foot,squad.Vehicle,carrier,.04f))return true;
            }
            // Tight streets can lack a wide shoulder. Require a connected
            // two-sided pocket and depth instead of relaxing the bridge check.
            if(OnNativeBridge(carrier))return false;
            var back=Flat(rally-lane).normalized;
            var across=Vector3.Cross(back,Vector3.up);
            float width=squad.AliveCount>6 ? 2.8f : 2.25f;
            foreach(float side in exitSides)
            {
                var probe=rally+across*(side*width);
                if(!WalkSurface.Step(rally,probe,squad.Vehicle,carrier,.04f,out var foot) ||
                   !WalkSurface.Free(foot,squad.Vehicle,carrier) ||
                   !WalkSurface.Step(foot,foot+back*2f,squad.Vehicle,carrier,.04f,out _))return false;
            }
            return WalkSurface.Step(rally,rally+back*3f,squad.Vehicle,carrier,.04f,out _);
        }
        private static readonly float[] exitSides={-1f,1f};

        private static bool TryAssaultGoal(GroundVehicle carrier, out GlobalPosition goal, out Objective matched)
        {
            goal = default;
            matched = null;
            var issued = destinations.GetOrCreateValue(carrier);

            var at = carrier.transform.position.ToGlobalPosition();
            if (MissionPosition.TryGetClosestObjective(carrier, out var native) &&
                native is CaptureAirbaseObjective && native.Status == ObjectiveStatus.Running &&
                native.FactionHQ == carrier.HQ.Value &&
                MissionPosition.TryGetClosestPosition(carrier, out var nativePosition) &&
                HorizontalDistanceSq(nativePosition, at) <= AssaultDistance * AssaultDistance &&
                HorizontalDistanceSq(nativePosition, issued.Target) <= GoalMatchDistance * GoalMatchDistance)
            {
                matched = native;
                goal = nativePosition;
                return true;
            }
            float best = GoalMatchDistance * GoalMatchDistance;
            var runner = MissionManager.Runner;
            if (runner != null)
            {
                foreach (var objective in runner.ActiveObjectives)
                {
                    if (objective == null || objective.Status != ObjectiveStatus.Running ||
                        objective.FactionHQ != carrier.HQ.Value) continue;
                    if ((objective is CaptureAirbaseObjective || objective is ReachWaypointsObjective) &&
                        objective is IObjectiveWithPosition positioned)
                    {
                        foreach (var target in positioned.Positions)
                            if (Consider(target.Position, issued.Target, at, ref best, ref goal)) matched = objective;
                    }
                    else if (objective is DestroyUnitObjective destroy)
                    {
                        var targets = F.Get<List<SavedUnit>>(destroy, "allItems");
                        if (targets == null) continue;
                        foreach (var target in targets)
                        {
                            var unit = target?.Unit;
                            if ((unit is GroundVehicle || unit is Building) && !unit.disabled &&
                                Consider(unit.transform.position.ToGlobalPosition(), issued.Target, at, ref best, ref goal))
                                matched = objective;
                        }
                    }
                }
            }
            if (matched == null && carrier.SavedUnit is SavedVehicle authored && authored.waypoints != null)
            {
                foreach (var waypoint in authored.waypoints)
                {
                    if (waypoint == null || HorizontalDistanceSq(waypoint.position, issued.Target) > 25f) continue;
                    Consider(waypoint.position, issued.Target, at, ref best, ref goal);
                }
            }

            return best < GoalMatchDistance * GoalMatchDistance;
        }

        private static bool Consider(GlobalPosition target, GlobalPosition driverGoal, GlobalPosition at,
            ref float best, ref GlobalPosition goal)
        {
            float match = HorizontalDistanceSq(target, driverGoal);
            if (match >= best || HorizontalDistanceSq(target, at) > AssaultDistance * AssaultDistance) return false;
            best = match;
            goal = target;
            return true;
        }

        private static void BeginEscort(Transfer order)
        {
            InfantryDiagnostics.Event("ground_escort_started", order.Squad,
                $"carrier={order.Vehicle.persistentID.Id} objective={order.AssaultObjective?.GetType().Name ?? "none"}");
            escorts[order.Vehicle] = new Escort
            {
                Squad = order.Squad,
                Assault = order.Assault,
                Objective = order.AssaultObjective,
                CaptureSite = order.Assault && (order.AssaultObjective == null || order.AssaultObjective is CaptureAirbaseObjective) ? CaptureSite(order) : null,
                Goal = order.AssaultGoal,
                Battle = order.Battle,
                SquadOrder = order.Squad.GroundOrderRevision,
                CarrierOrder = destinations.TryGetValue(order.Vehicle, out var route) ? route.MapRevision : 0u,
                QuietUntil = Mathf.Max(Time.time + QuietSeconds, order.ThreatUntil,
                    order.IncomingContact == null ? 0f : order.IncomingAt + Plugin.GroundDismountMemory.Value) // 0.7.49.17: Ground hits still extend escort recovery.
            };
        }

        private static Airbase CaptureSite(Transfer order)
        {
            Airbase nearest = null;
            float best = float.PositiveInfinity;
            foreach (var site in UnityEngine.Object.FindObjectsOfType<Airbase>())
            {
                if (site.disabled || site.CurrentHQ == order.Vehicle.HQ.Value) continue;
                var center = site.center == null ? site.transform.position : site.center.position;
                float distance = HorizontalDistanceSq(center.ToGlobalPosition(), order.AssaultGoal);
                if (distance >= best || distance > site.GetRadius() * site.GetRadius()) continue;
                best = distance;
                nearest = site;
            }
            return nearest;
        }

        private static void TickAssaultEscorts()
        {
            endedEscorts.Clear();
            foreach (var pair in escorts)
            {
                var carrier = pair.Key;
                var escort = pair.Value;
                var squad = escort.Squad;
                if (carrier == null || !carrier.IsServer || carrier.disabled || carrier.IsSlung() ||
                    squad == null || squad.Vehicle == null || !squad.Server || squad.Vehicle.disabled ||
                    squad.AliveCount == 0 || squad.Vehicle.HQ.Value != carrier.HQ.Value ||
                    !carrier.isActiveAndEnabled || ModCompatibility.PlayerDriving(carrier) ||
                    squad.GroundOrderRevision != escort.SquadOrder ||
                    destinations.TryGetValue(carrier, out var route) && route.MapRevision != escort.CarrierOrder)
                {
                    endedEscorts.Add(carrier);
                    continue;
                }

                // Stop following if another vehicle has been assigned either side of this pickup.
                if ((squad.GroundPickupCarrier != null && squad.GroundPickupCarrier != carrier) ||
                    (squad.Mode != SquadMode.Ground && squad.CarrierId != carrier.persistentID.Id) ||
                    (active.TryGetValue(carrier.persistentID.Id, out var assignment) && assignment.Squad != squad))
                {
                    endedEscorts.Add(carrier);
                    continue;
                }
                if (squad.Mode == SquadMode.Deploying || squad.Mode == SquadMode.Boarding ||
                    squad.GroundPickupCarrier == carrier) continue;
                if (squad.Mode != SquadMode.Ground)
                {
                    endedEscorts.Add(carrier);
                    continue;
                }

                if (squad.Combat.UnderFire || squad.Engagement != null)
                    escort.QuietUntil = Time.time + QuietSeconds;
                if (Time.time < escort.QuietUntil)
                {
                    escort.Returning = false;
                    escort.RecoverySince = 0f;
                }

                bool siteCaptured = escort.CaptureSite != null && !escort.CaptureSite.disabled &&
                    escort.CaptureSite.CurrentHQ == carrier.HQ.Value;
                // Keep troops on a live objective instead of immediately calling
                // them back at the 38 m arrival threshold and unloading again.
                if (escort.Assault && !siteCaptured && (escort.Objective is CaptureAirbaseObjective || escort.Objective is ReachWaypointsObjective) &&
                    escort.Objective.Status == ObjectiveStatus.Running && escort.Objective.FactionHQ == carrier.HQ.Value &&
                    MissionManager.Runner != null && MissionManager.Runner.ActiveObjectives.Contains(escort.Objective)) continue;
                // Do not recover a squad during a local advance. A blocked route must still allow pickup.
                if (escort.Assault && escort.Objective == null && escort.CaptureSite != null &&
                    !escort.CaptureSite.disabled && escort.CaptureSite.CurrentHQ != null &&
                    escort.CaptureSite.CurrentHQ != carrier.HQ.Value && squad.BlockedRetryAt <= 0f) continue;
                if (!escort.Assault && squad.HasDestination && squad.HasPendingObjective &&
                    squad.BlockedRetryAt <= 0f && HorizontalDistanceSq(squad.Destination, squad.PendingObjective) < 25f &&
                    HorizontalDistanceSq(squad.transform.position.ToGlobalPosition(), squad.Destination) > 38f * 38f &&
                    HorizontalDistanceSq(squad.transform.position.ToGlobalPosition(), squad.Destination) <= FootGoalLimitSq(squad)) continue;
                bool reached = !escort.Assault || siteCaptured ||
                    escort.Objective == null && (squad.BlockedRetryAt > 0f || !squad.HasDestination ||
                        HorizontalDistanceSq(squad.Destination,escort.Goal) > 38f * 38f) ||
                    escort.Objective is ReachUnitsObjective && squad.BlockedRetryAt > 0f ||
                    escort.Objective != null && escort.Objective.Status != ObjectiveStatus.Running ||
                    HorizontalDistanceSq(squad.transform.position.ToGlobalPosition(), escort.Goal) < 38f * 38f;
                if (!reached || Time.time < escort.QuietUntil || Time.time < escort.RetryAt ||
                    squad.ManualDestination || squad.HasPendingManualOrder || squad.ChargeOrder != null ||
                    SFRescue.Owns(squad) || IndirectFire.Owns(squad)) continue;

                escort.RetryAt = Time.time + 2.5f;
                if (ThreatNearPickup(carrier, squad))
                {
                    escort.QuietUntil = Time.time + QuietSeconds;
                    continue;
                }
                var foot = squad.transform.position;
                var from = carrier.transform.position;
                var away = Vector3.ProjectOnPlane(from - foot, Vector3.up);
                float range=away.magnitude;
                if (escort.RecoverySince <= 0f || range < escort.ClosestRange - 3f)
                {
                    if (escort.RecoverySince <= 0f) escort.RecoverySince=Time.time;
                    escort.ClosestRange=range;
                    escort.LastProgressAt=Time.time;
                }
                // A separated squad must not stay tied to a pathless or abandoned ride.
                // No reassignment or teleport. Release ordinary objective following.
                if (Time.time-escort.LastProgressAt>45f || Time.time-escort.RecoverySince>180f)
                {
                    InfantryDiagnostics.Event("ground_recovery_released",squad,
                        $"carrier={carrier.persistentID.Id} stalled at {range:F0} m");
                    endedEscorts.Add(carrier);
                    continue;
                }
                escort.Returning = range > RecoveryRange;
                if (escort.Returning)
                {
                    if(carrier.GetHoldPosition()&&carrier.SavedUnit is SavedVehicle held&&held.holdPosition)continue;
                    var meeting = foot + away.normalized * 27f;
                    if (WalkSurface.Ground(meeting, squad.Vehicle, carrier, .04f, out var ground) &&
                        HorizontalDistanceSq(carrier.GetDestination(), ground.ToGlobalPosition()) > 22f * 22f)
                        carrier.UnitCommand.SetDestination(ground.ToGlobalPosition(), false);
                    continue;
                }

                string outcome = Board(carrier, squad, out bool boarding, recovering:true);
                if (boarding) escort.RecoverySince=0f;
                if (boarding || !escort.RecoveryLogged)
                {
                    InfantryDiagnostics.Event("ground_escort_recovery", squad,
                        $"carrier={carrier.persistentID.Id}, range={away.magnitude:F0} m. {outcome}");
                    escort.RecoveryLogged = true;
                }
            }
            foreach (var carrier in endedEscorts) escorts.Remove(carrier);
        }

        // Keep contact dismounts local while a transport is available. Unattached infantry
        // retain their normal mission range. Manual commands never go through TryAcquire.
        internal static float FootGoalLimitSq(Squad squad)
        {
            foreach (var pair in escorts)
            {
                if (pair.Value.Squad != squad || pair.Key == null || pair.Key.disabled ||
                    pair.Key.HQ.Value != squad.Vehicle.HQ.Value || pair.Key.IsSlung()) continue;
                float limit = Mathf.Max(RecoveryRange, AssaultDistance);
                return limit * limit;
            }
            return float.PositiveInfinity;
        }

        private static bool ThreatNearPickup(GroundVehicle carrier, Squad squad)
        {
            return NearbyDismountThreat(carrier,squad.transform.position)!=null ||
                NearbyDismountThreat(carrier,carrier.transform.position)!=null;
        }

        private static float DistanceToLaneSq(Vector3 at,Vector3 a,Vector3 b)
        {
            var line=Flat(b-a);
            var delta=Flat(at-a);
            return (delta-line*Mathf.Clamp01(Vector3.Dot(delta,line)/Mathf.Max(.001f,line.sqrMagnitude))).sqrMagnitude;
        }

        private static bool ExitIsClear(GroundVehicle vehicle,Vector3 gate,Vector3 rally)
        {
            foreach(var order in active.Values)
            {
                var neighbor=order.Vehicle;
                if(neighbor==null || neighbor==vehicle || neighbor.disabled || neighbor.IsSlung() ||
                    neighbor.HQ.Value!=vehicle.HQ.Value)continue;
                var center=neighbor.transform.position;
                if(Mathf.Abs(center.y-rally.y)>4f || (center-rally).sqrMagnitude>45f*45f)continue;
                // The infantry walk mask does not include every vehicle collider.
                float clearance=neighbor.definition.width*.5f+1.25f;
                if(DistanceToLaneSq(center,gate,rally)<clearance*clearance)return false;
                if(!order.ReservedExit)continue;
                var other=order.Rally.ToLocalPosition();
                if(Flat(other-rally).sqrMagnitude<100f || DistanceToLaneSq(other,gate,rally)<25f)return false;
                if(!GroundTransportHatch.RearSill(neighbor,out var hull,out var sill))continue;
                var start=hull.transform.TransformPoint(sill);
                if(DistanceToLaneSq(rally,start,other)<16f || DistanceToLaneSq(gate,start,other)<6.25f ||
                    DistanceToLaneSq(start,gate,rally)<6.25f)return false;
                // Endpoints alone miss two diagonals crossing in the middle.
                float a=Vector3.Cross(rally-gate,start-gate).y, b=Vector3.Cross(rally-gate,other-gate).y;
                float c=Vector3.Cross(other-start,gate-start).y, d=Vector3.Cross(other-start,rally-start).y;
                if(a*b<0f && c*d<0f)return false;
            }
            foreach(var pair in escorts)
            {
                var unit=pair.Key;
                var foot=pair.Value.Squad;
                if(unit==null || unit==vehicle || unit.disabled || unit.HQ.Value!=vehicle.HQ.Value ||
                   foot==null || foot.Mode!=SquadMode.Ground)continue;
                var point=foot.transform.position;
                if(Mathf.Abs(point.y-rally.y)<3f && DistanceToLaneSq(point,gate,rally)<16f)return false;
            }
            return true;
        }

        // An empty transport remains a physical traffic obstacle after the
        // troop transfer is removed from active, including manual unloads.
        // Keep only recent exits, with no route changes or driver takeover.
        private struct RecentExit
        {
            internal GroundVehicle Vehicle;
            internal Squad Foot;
            internal float Ends;
        }
        private static readonly List<RecentExit> clearances=new List<RecentExit>();
        private static void RememberExit(GroundVehicle carrier,Squad foot)
        {
            for(int j=clearances.Count-1;j>=0;j--)
                if(!clearances[j].Vehicle||clearances[j].Vehicle==carrier)clearances.RemoveAt(j);
            clearances.Add(new RecentExit{Vehicle=carrier,Foot=foot,Ends=Time.time+30f});
        }

        private static void RefreshConvoySpeed()
        {
            for(int j=clearances.Count-1;j>=0;j--)
            {
                var item=clearances[j];
                if(!item.Vehicle||item.Vehicle.disabled||Time.time>item.Ends||
                    active.ContainsKey(item.Vehicle.persistentID.Id))clearances.RemoveAt(j);
            }
            foreach (var order in active.Values)
                if (ValidPassengers(order) && (order.Squad.Mode == SquadMode.Carried ||
                    order.Holding && order.Boarding || order.Squad.Mode == SquadMode.Deploying))
                    SetConvoySpeed(order.Vehicle, null);
            foreach (var pair in escorts)
                if (pair.Key != null && pair.Key.IsServer && pair.Value.Squad != null &&
                    pair.Value.Squad.Mode == SquadMode.Ground && pair.Value.Squad.GroundPickupCarrier==null)
                    SetConvoySpeed(pair.Key, pair.Value);
        }

        private static void SetConvoySpeed(GroundVehicle carrier, Escort escort)
        {
            if (carrier.disabled || carrier.rb == null || carrier.IsSlung() || ModCompatibility.PlayerDriving(carrier)) return;
            Vector3 forward = Vector3.ProjectOnPlane(carrier.transform.forward, Vector3.up).normalized;
            if (forward.sqrMagnitude < .5f) return;
            // StopImmediately only clears the path once. Native mission AI can
            // reissue it before the ramp opens. Keep braking through the existing
            // fixed-step speed limiter until the lane is released. Never touch
            // vertical velocity, a local clearance move or a player's controls.
            bool transferStop = active.TryGetValue(carrier.persistentID.Id, out var transfer) &&
                transfer.Vehicle == carrier && !transfer.LocalMoveActive &&
                (transfer.Holding && (transfer.Unloading || transfer.Boarding || transfer.PostureOwned) ||
                 transfer.Squad.Mode == SquadMode.Deploying && (transfer.AutomaticRelease || transfer.Squad.Deployment?.AirframeClear==false));
            float reverse=float.PositiveInfinity;
            float limit = transferStop ? 0f : float.PositiveInfinity;
            if (escort != null && !transferStop && !escort.Returning)
                limit = FollowInfantry(carrier,escort,forward);
            if(limit>0f)
            {
                foreach (var order in active.Values)
                {
                    RearRoom(carrier,order.Vehicle,forward,ref reverse);
                    ConsiderTraffic(carrier,order.Vehicle,forward,order.ReservedExit || order.Unloading ||
                        order.Boarding && order.Holding || order.Squad?.Mode==SquadMode.Deploying,ref limit);
                    ConsiderRampLane(carrier,order,forward,ref limit);
                }
                foreach(var gap in clearances)
                {
                    if(gap.Vehicle==carrier||gap.Vehicle.HQ.Value!=carrier.HQ.Value||
                       escorts.ContainsKey(gap.Vehicle))continue;
                    RearRoom(carrier,gap.Vehicle,forward,ref reverse);
                    ConsiderTraffic(carrier,gap.Vehicle,forward,Time.time<gap.Ends-26f,ref limit);
                    ConsiderFootTraffic(carrier,gap.Foot,forward,ref limit);
                }
                foreach (var pair in escorts)
                {
                    if(pair.Key==null || pair.Key.HQ.Value!=carrier.HQ.Value)continue;
                    RearRoom(carrier,pair.Key,forward,ref reverse);
                    if(!active.ContainsKey(pair.Key.persistentID.Id))
                        ConsiderTraffic(carrier,pair.Key,forward,false,ref limit);
                    ConsiderFootTraffic(carrier,pair.Value.Squad,forward,ref limit);
                }
            }

            if (float.IsPositiveInfinity(limit)&&float.IsPositiveInfinity(reverse)) return;
            var pace = speeds.GetOrCreateValue(carrier);
            if (Time.time>pace.Until || pace.Motion==null || !pace.Motion.enabled)pace.Paced=false;
            pace.Limit = limit;
            pace.ReverseLimit=reverse;
            pace.Until = Time.time + .32f;
            if (pace.Motion == null)
            {
                pace.Motion = carrier.gameObject.AddComponent<GroundConvoyMotion>();
                pace.Motion.Initialize(carrier);
            }
            pace.Motion.enabled = true;
        }

        internal static float LimitPace(GroundVehicle vehicle, float currentSpeed)
        {
            if (ModCompatibility.PlayerDriving(vehicle)) return currentSpeed;
            if (!speeds.TryGetValue(vehicle, out var pace) || Time.time > pace.Until) return currentSpeed;
            // Remove low-speed drive creep at the stop. Decelerate normally
            // from road speed, preserving steering, yaw and vertical motion.
            if(pace.Limit<=.01f && currentSpeed<.8f)return 0f;
            // The driver ahead can brake hard for a dismount. A near-zero
            // queue cap needs service braking now, not a long following coast.
            float braking=pace.Limit<1f&&currentSpeed>pace.Limit+1f?10.5f:6f;
            return Mathf.MoveTowards(currentSpeed, Mathf.Min(currentSpeed, pace.Limit), braking * Time.fixedDeltaTime);
        }

        internal static bool ApplyConvoyPace(GroundVehicle carrier)
        {
            if (carrier == null || carrier.disabled || !carrier.IsServer || carrier.rb == null || carrier.IsSlung() ||
                ModCompatibility.PlayerDriving(carrier) ||
                carrier.rb.isKinematic || !speeds.TryGetValue(carrier, out var pace) || Time.time > pace.Until)
                return false;
            Vector3 velocity = carrier.rb.velocity;
            Vector3 horizontal = new Vector3(velocity.x, 0f, velocity.z);
            if(!float.IsPositiveInfinity(pace.ReverseLimit))
            {
                var heading=Flat(carrier.transform.forward).normalized;
                float back=-Vector3.Dot(horizontal,heading);
                if(back>pace.ReverseLimit)
                {
                    horizontal+=heading*(back-pace.ReverseLimit);
                    carrier.rb.velocity=horizontal+Vector3.up*velocity.y;
                }
            }
            float speed = horizontal.magnitude;
            // The native driver applies throttle again between physics ticks.
            // Base the deceleration on our last output, not on a reaccelerated
            // velocity. Never add speed, modify yaw, or suppress vertical travel.
            float capped=speed;
            if (speed > pace.Limit && speed > .01f)
            {
                float input=pace.Paced?Mathf.Min(speed,Mathf.Max(pace.PreviousSpeed,pace.Limit)):speed;
                capped=LimitPace(carrier,input);
                carrier.rb.velocity=horizontal*(capped/speed)+Vector3.up*velocity.y;
            }
            pace.PreviousSpeed=capped;
            pace.Paced=true;
            return true;
        }
    }

    [DefaultExecutionOrder(750)]
    internal sealed class GroundConvoyMotion : MonoBehaviour
    {
        private GroundVehicle carrier;
        internal void Initialize(GroundVehicle vehicle) => carrier = vehicle;

        private void FixedUpdate()
        {
            if (!GroundTransport.ApplyConvoyPace(carrier)) enabled = false;
        }
    }
}
