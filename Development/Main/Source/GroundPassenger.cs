using System.Collections.Generic;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;
using static NOInfantry.Squads.GroundTransport;

namespace NOInfantry.Squads
{
    internal static partial class VcsGroundTransport
    {
        // The lifetime of a requested drop is exactly the existing passenger
        // assignment. A saved mission route is never converted into a drop.
        private sealed class PassengerTrip
        {
            internal Player RequestedBy;
            internal GlobalPosition Point, LastPosition;
            internal float LastMotion, NextExitCheck;
            internal string Status = "DRIVING TO LZ";
        }

        // A passenger may pause the transfer without starting a deployment.
        // During the pause the original trip still belongs to the carrier.
        private sealed class PassengerStop
        {
            internal Player Owner;
            internal GlobalPosition Waypoint;
            internal bool InTransit;
            internal float ReadyAt;
            internal string Status = "BRAKING";
        }

        private static bool CurrentPassenger(Squad squad, out Transfer order)
        {
            order = null;
            return squad != null && squad.Initialized && squad.Server && squad.Mode == SquadMode.Carried &&
                squad.CarrierId != 0 && active.TryGetValue(squad.CarrierId, out order) &&
                order.Squad == squad && ValidPassengers(order) && !order.Boarding;
        }

        private static bool InheritedRoute(GroundVehicle carrier, PathfindingAgent path, out GlobalPosition point)
        {
            point = default;
            if (path == null) return false;
            if (TryHeldWaypoint(carrier, out point)) return true;
            if (carrier.GetHoldPosition()) return false;
            // StopImmediately clears the path but leaves GetDestination intact.
            point = F.Get<GlobalPosition>(path, "targetPos");
            return point != default && HorizontalDistanceSq(point, carrier.transform.position.ToGlobalPosition()) > 25f;
        }

        internal static bool PassengerPlan(Squad squad, out GlobalPosition point, out string status)
        {
            point = default;
            status = null;
            if (!CurrentPassenger(squad, out var order)) return false;
            if (State(order).ExitRequest != null)
            {
                point = order.Vehicle.transform.position.ToGlobalPosition();
                status = State(order).ExitRequest.Status;
                return true;
            }
            if (State(order).Trip != null)
            {
                point = State(order).Trip.Point;
                status = State(order).Trip.Status;
                return true;
            }
            var carrier = order.Vehicle;
            if (order.Unloading || carrier.IsSlung() || ModCompatibility.PlayerDriving(carrier) ||
                !InheritedRoute(carrier, F.Get<PathfindingAgent>(carrier, "pathfinder"), out point)) return false;
            status = "EXISTING ROUTE";
            return true;
        }

        private static bool CanRequestExit(Player p, Squad s, GroundVehicle v, out Transfer order)
        {
            return CurrentPassenger(s, out order) && v && order.Vehicle == v && s.CarrierId == v.persistentID.Id &&
                VcsLink.Controls(p, s) && SquadOwnership.CanCommand(s, p) && p.HQ == v.HQ.Value;
        }

        internal static void MirrorExit(GroundVehicle vehicle, bool open) =>
            MirrorPassenger(vehicle, open);

        internal static string PrepareExit(Player p, Squad s, GroundVehicle v, out bool accepted)
        {
            accepted = false;
            if (!CanRequestExit(p, s, v, out var order)) return "Take control of a passenger first.";
            if (State(order).ExitRequest != null)
            {
                accepted = State(order).ExitRequest.Owner == p;
                return accepted ? State(order).ExitRequest.Status : "Another passenger requested this stop.";
            }
            if (VcsVehicle.TransportCrew(v)) return "Wait for the crew to stop, then dismount.";
            if (!v.isActiveAndEnabled || !v.rb || !v.UnitCommand || v.IsSlung() || ModCompatibility.PlayerDriving(v))
                return "Wait for an available AI driver.";
            var path = F.Get<PathfindingAgent>(v, "pathfinder");
            if (path == null || path.IsOnBridge()) return "Wait until the driver clears the bridge.";
            if (order.Unloading || order.Holding || order.LocalMoveActive || order.PostureOwned ||
                order.Assault || order.Recovery || escorts.ContainsKey(v))
                return "The crew is already handling a transport order.";
            var cmd = v.UnitCommand.GetCommandCached();
            bool routed = InheritedRoute(v, path, out var prior);
            if (v.GetHoldOrderedByPlayer() || cmd.isUnitGroupCommand || F.Get<Transform>(path, "movingTarget") ||
                State(order).Trip != null && State(order).Trip.RequestedBy != p ||
                cmd.FromPlayer && cmd.player != p && (routed || v.rb.linearVelocity.sqrMagnitude > 1f))
                return "Another driver or commander controls this route.";

            var stop = new PassengerStop {
                Owner = p, Waypoint = State(order).Trip?.Point ?? prior,
                InTransit = !v.GetHoldPosition() && (State(order).Trip != null || routed)
            };
            State(order).PreviousCommand = cmd;
            order.Stop();
            if (!order.Holding) return "The driver cannot stop here.";
            State(order).ExitRequest = stop;
            accepted = true;
            return "Stopping for dismount. Wait for the doors.";
        }

        private static bool HasPassengerStop(Transfer order)
        {
            var v = order.Vehicle;
            return v && v.isActiveAndEnabled && !v.disabled && v.rb && v.UnitCommand &&
                !v.IsSlung() && !ModCompatibility.PlayerDriving(v) && order.Holding &&
                v.GetHoldPosition() && !v.GetHoldOrderedByPlayer() &&
                v.GetDestination() == order.VehicleGoal;
        }

        private static void EndPassengerStop(Transfer order, bool resume)
        {
            var stop = State(order).ExitRequest;
            var trip = State(order).Trip;
            var v = order.Vehicle;
            State(order).ExitRequest = null;
            order.ReservedExit = false;
            if (!resume || !HasPassengerStop(order))
            {
                // A new native command or a human driver has priority.
                State(order).Trip = null;
                // Keep a newly issued player hold. The stock handoff would
                // otherwise clear that hold while releasing our own brake.
                if (v && v.GetHoldOrderedByPlayer()) order.Holding = false;
                order.HandOffToPlayer();
                return;
            }
            if (trip != null && order.Speed <= StopSpeed &&
                HorizontalDistanceSq(v.transform.position.ToGlobalPosition(), trip.Point) <= 12f * 12f)
            {
                TickPassengerTrip(order);
                if (order.Unloading) return;
            }
            order.Resume(false);
            if (!stop.InTransit || HorizontalDistanceSq(v.transform.position.ToGlobalPosition(), stop.Waypoint) < 4f)
                return;
            // Normal automatic carrier recovery intentionally ignores short
            // routes. An explicit cancellation also restores the last 25 m.
            order.RestoreGoal = stop.Waypoint;
            ResumeCarrierCommand(order);
            // The native callback clears older trips. Reattach only our own
            // matching, successfully resumed assignment, never a later move.
            if (trip != null && v.GetDestination() == trip.Point &&
                v.UnitCommand.GetCommandCached().player == trip.RequestedBy)
            {
                trip.LastPosition = v.transform.position.ToGlobalPosition();
                trip.LastMotion = Time.time;
                trip.Status = "DRIVING TO LZ";
                State(order).Trip = trip;
            }
        }

        internal static string CancelExit(Player p, Squad s, GroundVehicle v, out bool accepted)
        {
            accepted = false;
            if (!CanRequestExit(p, s, v, out var order) || State(order).ExitRequest == null || State(order).ExitRequest.Owner != p)
                return "No passenger stop to cancel.";
            EndPassengerStop(order, true);
            accepted = true;
            return "Stop cancelled. Staying aboard.";
        }

        private static void TickPassengerStop(Transfer order)
        {
            if (!HasPassengerStop(order))
            {
                EndPassengerStop(order, false);
                return;
            }
            if (order.AutoDismount && HasIncomingMissile(order))
            {
                // Hand the existing brake back to NOInfantry's emergency
                // decision and exit-lane checks without resuming the route.
                State(order).ExitRequest = null;
                State(order).Trip = null;
                order.PlayerMovePending = order.ReservedExit = false;
                order.ReleaseHeading();
                order.PostureOwned = order.Holding;
                order.NextExitCheck = 0f;
                CheckMissileDismount(order);
                return;
            }
            if (!VcsLink.Controls(State(order).ExitRequest.Owner, order.Squad))
            {
                EndPassengerStop(order, true);
                return;
            }
            CheckPassengerExit(order, out _, out _, out _);
        }

        private static bool CheckPassengerExit(Transfer order, out Vector3 gate, out Vector3 step, out Vector3 rally)
        {
            var stop = State(order).ExitRequest;
            var v = order.Vehicle;
            gate = step = rally = default;
            bool moving = order.Speed > StopSpeed || v.rb.linearVelocity.sqrMagnitude > StopSpeed * StopSpeed;
            if (moving || OnNativeBridge(v) || !TryRoute(v, order.Squad, out gate, out step, out rally, true))
            {
                stop.Status = moving ? "BRAKING" : "EXIT BLOCKED";
                stop.ReadyAt = 0f;
                order.ReservedExit = false;
                order.ReleaseHeading();
                return false;
            }
            order.LockHeading();
            order.ReservedExit = true;
            order.Gate = gate.ToGlobalPosition();
            order.Step = step.ToGlobalPosition();
            order.Rally = rally.ToGlobalPosition();
            if (stop.ReadyAt <= 0f) stop.ReadyAt = Time.time + GroundTransportHatch.OpeningSeconds;
            bool opened = Time.time >= stop.ReadyAt;
            if (!GameManager.IsHeadless && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                GroundTransportHatch.Hold(v.persistentID.Id, step);
                var hatch = v.GetComponent<GroundTransportHatch>();
                opened &= hatch && hatch.Fraction >= .999f;
            }
            stop.Status = opened ? "READY TO EXIT" : "OPENING DOORS";
            return opened;
        }

        internal static string ConfirmExit(Player p, Squad s, GroundVehicle v, out bool accepted)
        {
            accepted = false;
            if (!CanRequestExit(p, s, v, out var order) || State(order).ExitRequest == null ||
                State(order).ExitRequest.Owner != p || !HasPassengerStop(order))
                return "Request a safe stop before dismounting.";
            if (State(order).ExitRequest.Status != "READY TO EXIT" ||
                !CheckPassengerExit(order, out var gate, out var step, out var rally))
                return State(order).ExitRequest.Status;
            State(order).ExitRequest = null;
            if (State(order).Trip != null) order.ResumeVehicleRoute = false;
            order.PlayerMovePending = false;
            CommitUnload(order, rally);
            State(order).Trip = null;
            BeginDismount(order, gate, step, rally);
            // Stock includes time to open a closed hatch. This stop has
            // already waited for the ramp, so keep only the stagger.
            var release = s.Deployment?.ReleaseTimes;
            if (release != null)
                for (int i = 0; i < release.Length; i++)
                    if (release[i] >= 0f) release[i] -= GroundTransportHatch.OpeningSeconds;
            accepted = true;
            return "Squad dismounting.";
        }

        internal static string PassengerLz(Player player, Squad squad, GroundVehicle carrier,
            GlobalPosition mark, out bool accepted)
        {
            accepted = false;
            if (!CurrentPassenger(squad, out var order) || !carrier || order.Vehicle != carrier ||
                !VcsLink.Controls(player, squad) && !VcsDeployment.LiftPermit(player,squad,carrier) || !SquadOwnership.CanCommand(squad, player) ||
                carrier.HQ.Value != player.HQ || carrier.persistentID.Id != squad.CarrierId)
                return "Take control of a soldier aboard this vehicle first.";
            if (!carrier.isActiveAndEnabled || ModCompatibility.PlayerDriving(carrier) ||
                carrier.IsSlung() || !carrier.UnitCommand || !carrier.rb)
                return "The transport needs an available AI driver.";
            if (State(order).ExitRequest != null) return "Cancel the passenger stop before assigning a new LZ.";
            var path = F.Get<PathfindingAgent>(carrier, "pathfinder");
            if (path == null || path.IsOnBridge()) return "Wait for the driver to clear the bridge.";
            if (order.Unloading || order.PostureOwned || order.LocalMoveActive || order.Holding ||
                order.Assault || order.Recovery || escorts.ContainsKey(carrier))
                return "The crew is already carrying out a transport order.";
            if (carrier.GetHoldOrderedByPlayer()) return "The driver has a player hold order.";
            if (State(order).Trip != null && State(order).Trip.RequestedBy != player)
                return "Another passenger has assigned this trip.";
            var command = carrier.UnitCommand.GetCommandCached();
            bool routed = InheritedRoute(carrier, path, out var route);
            bool ownMove = command.player == player && command.position == carrier.GetDestination() &&
                (!routed || HorizontalDistanceSq(command.position, route) <= 25f);
            // Explicitly retasking your own move is allowed. Merely boarding
            // a vehicle must never replace a delivery, escort or group order.
            if (F.Get<Transform>(path, "movingTarget") || command.isUnitGroupCommand ||
                F.Get<List<VehicleWaypoint>>(carrier, "savedWaypoints")?.Count > 0 ||
                (!ownMove && (routed || carrier.rb.linearVelocity.sqrMagnitude > 1f)))
                return "Following the existing route. Dismount with E at a safe stop.";

            if (!(Mathf.Abs(mark.x) < 1e7f && Mathf.Abs(mark.y) < 1e7f && Mathf.Abs(mark.z) < 1e7f) ||
                !SquadCommandUI.TryMapGround(mark, out var ground) ||
                !WalkSurface.GroundNear(ground.ToLocalPosition(), squad.Vehicle, carrier, .04f, 1f, 1f, out var foot) ||
                !WalkSurface.Free(foot, squad.Vehicle, carrier))
                return "Choose open, dry land for the transport.";

            // The public SetDestination(..., true) substitutes the host player
            // on a listen server. Pass the authenticated sender through the
            // same native binding NOInfantry uses for its squad orders.
            var issued = destinations.GetOrCreateValue(carrier);
            uint revision = issued.MapRevision;
            if (!NativeDestinationApi.TrySend(carrier.UnitCommand, ground, player) ||
                issued.MapRevision == revision || carrier.UnitCommand.GetCommandCached().player != player ||
                issued.Target != carrier.GetDestination())
                return "The driver could not accept this route.";
            State(order).Trip = new PassengerTrip {
                RequestedBy = player, Point = issued.Target, LastMotion = Time.time,
                LastPosition = carrier.transform.position.ToGlobalPosition()
            };
            accepted = true;
            return "Driving to the LZ. The squad will dismount when clear.";
        }

        // Called from the normal host transfer tick. No movement, teleport,
        // extra pathfinder or separate passenger network object lives here.
        private static bool TickPassengerTrip(Transfer order)
        {
            var trip = State(order).Trip;
            var carrier = order.Vehicle;
            if (!carrier.UnitCommand || !SquadOwnership.CanCommand(order.Squad, trip.RequestedBy) ||
                carrier.UnitCommand.GetCommandCached().player != trip.RequestedBy ||
                carrier.GetHoldOrderedByPlayer() || carrier.GetDestination() != trip.Point)
            {
                State(order).Trip = null;
                return false;
            }
            var at = carrier.transform.position.ToGlobalPosition();
            if (HorizontalDistanceSq(at, trip.LastPosition) >= 4f)
            {
                trip.LastPosition = at;
                trip.LastMotion = Time.time;
            }
            if (HorizontalDistanceSq(at, trip.Point) > 12f * 12f || order.Speed > StopSpeed)
            {
                trip.Status = Time.time - trip.LastMotion > 20f ? "STALLED / NEW LZ" : "DRIVING TO LZ";
                return true;
            }
            if (Time.time < trip.NextExitCheck) return true;
            trip.NextExitCheck = Time.time + .75f;
            if (OnNativeBridge(carrier) || !TryRoute(carrier, order.Squad, out _, out _, out var rally, true))
            {
                trip.Status = "BLOCKED / NEW LZ";
                return true;
            }
            // Same reservation, door, exit checks and staggered deployment as
            // an explicit unload. Only an actual stop within the LZ qualifies.
            order.PlayerMovePending = false;
            State(order).Trip = null;
            CommitUnload(order, rally);
            return false;
        }

        private static void ResumeCarrierCommand(Transfer order)
        {
            var carrier = order.Vehicle;
            var prior = State(order).PreviousCommand;
            if (prior.player && prior.FromPlayer && prior.player.HQ == carrier.HQ.Value &&
                HorizontalDistanceSq(prior.position, order.RestoreGoal) <= 25f)
            {
                // Preserve both sender and formation flag when a passenger
                // pickup has paused an existing native player route.
                if (prior.isUnitGroupCommand && NativeDestinationApi.Method?.GetParameters().Length == 3)
                {
                    NativeDestinationApi.Method.Invoke(carrier.UnitCommand,
                        new object[] { order.RestoreGoal, prior.player, true });
                    return;
                }
                if (NativeDestinationApi.TrySend(carrier.UnitCommand, order.RestoreGoal, prior.player)) return;
            }
            carrier.UnitCommand.SetDestination(order.RestoreGoal, false);
        }
    }
}
