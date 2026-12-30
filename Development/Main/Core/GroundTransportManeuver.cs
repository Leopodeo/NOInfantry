using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class GroundTransport
    {
        private static readonly float[] repositionBearings = { 0f, 35f, -35f, 70f, -70f, 115f, -115f, 180f };
        private static readonly float[] laneOffsets = { 0f, -1f, 1f };
        private readonly struct FailedDismountMove
        {
            internal readonly GlobalPosition Goal;
            internal readonly float Until;
            internal FailedDismountMove(GlobalPosition goal, float until) { Goal = goal; Until = until; }
        }

        // 0.7.49.17: A short move borrows the native pathfinder; it never becomes a mission or map order.
        private static GlobalPosition DriverGoal(Transfer order) =>
            order.LocalMoveGoal != default && order.Vehicle.GetDestination() == order.LocalMoveGoal
                ? order.VehicleGoal : order.Vehicle.GetDestination();

        private static bool ManualMoveContinues(Transfer order)
        {
            if (!order.PlayerMovePending) return false;
            var carrier = order.Vehicle;
            var path = F.Get<PathfindingAgent>(carrier, "pathfinder");
            // StopImmediately clears the native path to the current position,
            // while GetDestination still returns the old order. Pathfind may
            // adjust the goal's height, so compare only horizontal coordinates.
            if (carrier.GetDestination() == order.PlayerMoveGoal && path != null &&
                HorizontalDistanceSq(F.Get<GlobalPosition>(path,"targetPos"),order.PlayerMoveGoal) <= 5f * 5f &&
                HorizontalDistanceSq(carrier.transform.position.ToGlobalPosition(), order.PlayerMoveGoal) > 5f * 5f)
                return true;
            order.PlayerMovePending = false;
            return false;
        }

        private static void CancelAutoAction(Transfer order, bool playerRoute)
        {
            order.MissileRelease = false;
            if (order.AutomaticRelease)
                order.AutomaticRelease = order.Unloading = order.Assault = order.HeldAssault = order.ReservedExit = false;
            if (order.PostureOwned && !order.Unloading)
            {
                if (playerRoute) order.HandOffToPlayer();
                else order.Resume();
            }
            order.PostureOwned = order.LocalMoveActive = false;
            order.LastDecision = DismountDecision.Passing;
            order.DecisionSince = 0f;
            order.NextReposition = 0f;
            order.LocalMoveOrigin = default;
            order.LastFailedMove = order.PreviousFailedMove = default;
        }

        private static void PublishDecision(Transfer order, DismountBattle battle, DismountDecision decision)
        {
            order.Battle = battle;
            if(measurements!=null && measurements.TryGetValue(order,out var t) && t.Event>=0f && t.Initial==null)
            {
                t.Initial=decision.ToString();
                t.Evaluated=Time.time-clockStart;
            }
            if (order.LastDecision == decision) return;
            order.LastDecision = decision;
            order.DecisionSince = Time.time;
            InfantryDiagnostics.Event("ground_dismount_decision", order.Squad,
                $"carrier={order.Vehicle.persistentID.Id} decision={decision} threat={battle.ContactId} foot={battle.HostileFoot:F1} armor={battle.HostileArmor:F1} air={battle.AirPressure:F1} ownWeapons={battle.CarrierFirepower:F1} support={battle.Support:F1} incoming={battle.Incoming:F1}");
        }

        private static bool UpdateLocalMove(Transfer order)
        {
            if (!order.LocalMoveActive) return false;
            var carrier = order.Vehicle;
            if (carrier.GetDestination() != order.LocalMoveGoal)
            {
                // Native AI can also reroute a carrier. Leave that accepted route in place.
                order.HandOffToPlayer();
                order.PostureOwned = false;
                return false;
            }
            var at = carrier.transform.position.ToGlobalPosition();
            bool arrived = HorizontalDistanceSq(at, order.LocalMoveGoal) <= 3f * 3f;
            bool underFire = Mathf.Max(order.IncomingAt, order.AirIncomingAt) > order.LocalMoveStarted;
            if (!arrived &&
                HorizontalDistanceSq(at, order.LocalMoveOrigin) < order.LocalMoveLimitSq &&
                Time.time < order.LocalMoveUntil && !underFire)
                return true;
            if (!arrived && !underFire)
            {
                // Cool down stalled destinations so retries can actually find a different lane.
                order.PreviousFailedMove = order.LastFailedMove;
                order.LastFailedMove = new FailedDismountMove(order.LocalMoveGoal,
                    Time.time + Plugin.GroundDismountManeuverSeconds.Value * 3f);
            }
            order.StopLocalMove();
            order.NextExitCheck = Time.time + .6f;
            return true;
        }

        private static void ApplyDismountPosture(Transfer order, DismountDecision decision)
        {
            // We may have braked onto a span after reserving the lane. Give the
            // driver back the original route instead of holding where no exit fits.
            if (decision != DismountDecision.Passing && OnNativeBridge(order.Vehicle))
            {
                if (order.PostureOwned) order.Resume();
                order.PostureOwned = false;
                return;
            }
            switch (decision)
            {
                case DismountDecision.Passing:
                    if (order.PostureOwned) order.Resume();
                    order.PostureOwned = false;
                    return;
                case DismountDecision.Outmatched:
                    HoldForDecision(order);
                    // Escalate from a temporary halt to a bounded move away from contact.
                    if (Time.time >= order.DecisionSince + Plugin.GroundDismountHoldTimeout.Value)
                        TryReposition(order, seekExit: false, awayOnly: true);
                    return;
                case DismountDecision.NoSafeExit:
                    // Stock movement rejects new destinations on a bridge. Let its existing route clear it.
                    if (!order.PostureOwned && order.Battle.AirPressure >= AirCoverRequired && SafeToKeepRoute(order)) return;
                    HoldForDecision(order);
                    // Another vehicle owns this aisle for a few seconds. Do
                    // not turn across it as soon as the driver stops.
                    if(order.LaneConflict && Time.time-order.DecisionSince<4f)
                    {
                        order.NextExitCheck=Mathf.Min(order.NextExitCheck,Time.time+.35f);
                        return;
                    }
                    TryReposition(order, seekExit: true);
                    return;
            }
        }

        private static void HoldForDecision(Transfer order)
        {
            order.Stop();
            order.PostureOwned = order.Holding;
        }

        private static bool OnNativeBridge(GroundVehicle carrier) =>
            F.Get<PathfindingAgent>(carrier, "pathfinder")?.IsOnBridge() == true;

        private static bool UnavailableLocalWaypoint(Transfer order, GlobalPosition point)
        {
            if (RecentlyFailed(order.LastFailedMove, point) || RecentlyFailed(order.PreviousFailedMove, point))
                return true;
            foreach (var other in active.Values)
            {
                if (other == order || !other.LocalMoveActive || !ValidPassengers(other) ||
                    other.Vehicle.IsSlung() || other.Vehicle.HQ.Value != order.Vehicle.HQ.Value) continue;
                float clearance = (other.Vehicle.definition.length + order.Vehicle.definition.length) * .5f + 2f;
                if (HorizontalDistanceSq(point, other.LocalMoveGoal) < clearance * clearance) return true;
            }
            return false;
        }

        private static bool RecentlyFailed(FailedDismountMove attempt, GlobalPosition point) =>
            Time.time < attempt.Until && HorizontalDistanceSq(point, attempt.Goal) < 5f * 5f;

        private static bool SafeToKeepRoute(Transfer order)
        {
            var carrier = order.Vehicle;
            var path = F.Get<PathfindingAgent>(carrier, "pathfinder");
            if (path == null || carrier.GetHoldPosition()) return false;
            if (path.IsOnBridge()) return true;
            if (carrier.rb == null) return false;
            var battle = order.Battle;
            if (!battle.HasFront && battle.AirPressure <= 0f) return false;
            var point = battle.AirPressure >= AirCoverRequired || !battle.HasFront ? battle.AirPoint : battle.FrontGlobal;
            var toward = Flat(point.ToLocalPosition() - carrier.transform.position).normalized;
            return Vector3.Dot(Flat(carrier.rb.velocity), toward) < -.5f;
        }

        private static void TryReposition(Transfer order, bool seekExit, bool awayOnly = false)
        {
            var vehicle = order.Vehicle;
            var path = F.Get<PathfindingAgent>(vehicle, "pathfinder");
            if (!order.PostureOwned || order.OriginalHold || order.LocalMoveActive ||
                Time.time < order.NextReposition || order.Speed > StopSpeed ||
                path == null || path.IsOnBridge() || vehicle.rb == null || vehicle.rb.isKinematic) return;
            order.NextReposition = Time.time + Plugin.GroundDismountManeuverSeconds.Value;

            var at = vehicle.transform.position;
            var battle = order.Battle;
            var threat = battle.HasFront ? battle.FrontGlobal.ToLocalPosition() :
                battle.AirPressure > 0f ? battle.AirPoint.ToLocalPosition() : at;
            var away = Flat(at - threat).normalized;
            var heading = Flat(vehicle.transform.forward).normalized;
            if (heading.sqrMagnitude < .9f) return;
            if (away.sqrMagnitude < .9f) away = heading;
            if (order.DecisionSince + Plugin.GroundDismountHoldTimeout.Value <= Time.time)
                InfantryDiagnostics.Event("ground_dismount_escalation", order.Squad,
                    $"carrier={vehicle.persistentID.Id} decision={order.LastDecision} attempting a local clearance move");
            float distance = Plugin.GroundDismountManeuverDistance.Value;
            float best = float.NegativeInfinity;
            float bestClearance = float.NegativeInfinity;
            Vector3 destination = default;
            Vector3 clearance = default;
            bool allowClearance = seekExit && !battle.NeedCover && battle.AirPressure < AirCoverRequired &&
                Time.time >= order.DecisionSince + Plugin.GroundDismountHoldTimeout.Value;
            foreach (float bearing in repositionBearings)
            {
                var direction = Quaternion.AngleAxis(bearing, Vector3.up) * away;
                float separation = Vector3.Dot(direction, away);
                if ((awayOnly && separation < .25f) || (battle.NeedCover && separation < -.15f)) continue;
                if (!LocalLane(order, heading, direction, distance, out var end)) continue;
                var endpoint = end.ToGlobalPosition();
                if (UnavailableLocalWaypoint(order, endpoint) || order.LocalMoveOrigin != default &&
                    HorizontalDistanceSq(endpoint, order.LocalMoveOrigin) < 5f * 5f) continue;
                // Escalation can clear a narrow lane a little at a time without requiring an exit at every step.
                float continueScore = Vector3.Dot(direction, heading) + separation;
                if (allowClearance && separation >= 0f && continueScore > bestClearance)
                {
                    bestClearance = continueScore;
                    clearance = end;
                }
                var behind = end - direction * 8f;
                bool hasRally = WalkSurface.GroundNear(behind, order.Squad.Vehicle, vehicle, .04f, 1.3f, 1.3f, out var feet) &&
                    WalkSurface.Free(feet, order.Squad.Vehicle, vehicle) &&
                    ExitIsClear(vehicle, end, feet) &&
                    UsableMusterArea(vehicle, order.Squad, feet, feet, Vector3.Cross(Vector3.up, direction), direction);
                if (seekExit && !hasRally) continue;
                float protection = 0f;
                if (hasRally && !CombatRouteScore(vehicle, order.Squad, battle, end, feet, out protection) && seekExit) continue;
                float score = separation * 2f + Vector3.Dot(direction, heading) + (hasRally ? 2f : 0f) + protection;
                if (score <= best) continue;
                best = score;
                destination = end;
            }
            if (float.IsNegativeInfinity(best))
            {
                if (float.IsNegativeInfinity(bestClearance)) return;
                destination = clearance;
            }

            var target = destination.ToGlobalPosition();
            var previousGoal = order.LocalMoveGoal;
            order.LocalMoveGoal = target;
            vehicle.SetHoldPosition(false);
            vehicle.UnitCommand.SetDestination(target, false);
            if (vehicle.GetDestination() != target)
            {
                order.LocalMoveGoal = previousGoal;
                vehicle.SetHoldPosition(true);
                return;
            }
            order.LocalMoveActive = true;
            order.LocalMoveOrigin = at.ToGlobalPosition();
            order.LocalMoveStarted = Time.time;
            order.LocalMoveUntil = Time.time + Plugin.GroundDismountManeuverSeconds.Value;
            order.LocalMoveLimitSq = distance * distance * 3f;
            InfantryDiagnostics.Event("ground_dismount_reposition", order.Squad,
                $"carrier={vehicle.persistentID.Id} decision={order.LastDecision} waypoint={target}");
        }

        private static bool LocalLane(Transfer order, Vector3 heading, Vector3 direction, float distance, out Vector3 end)
        {
            // Screen the short corridor before sending the native order. Recheck the real hatch after arrival.
            var vehicle = order.Vehicle;
            var hull = vehicle.transform.position;
            end = default;
            if (!WalkSurface.GroundNear(hull, order.Squad.Vehicle, vehicle, .04f, 2f, 3f, out var origin))
                return false;
            var side = Vector3.Cross(Vector3.up, direction);
            foreach (float offset in laneOffsets)
            {
                var start = origin + side * offset * Mathf.Max(1.4f, vehicle.definition.width * .55f);
                if (!WalkSurface.GroundNear(start, order.Squad.Vehicle, vehicle, .04f, .8f, .8f, out start) ||
                    !WalkSurface.Step(start, start + direction * distance,
                        order.Squad.Vehicle, vehicle, .04f, out var finish)) return false;
                if (offset == 0f) end = finish;
            }
            // A sharp local turn also needs clearance beyond the current hull.
            return Vector3.Dot(heading, direction) > .4f ||
                WalkSurface.Free(origin + heading * (vehicle.definition.length * .5f + 1f), order.Squad.Vehicle, vehicle);
        }
    }
}
