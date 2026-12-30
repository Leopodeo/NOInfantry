using System.Runtime.CompilerServices;
using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using static NOInfantry.Squads.GroundTransport;

namespace NOInfantry.Squads
{
    // The real transfer remains owned by NOInfantry. These optional values
    // expire with that transfer, including on mission unload or reassignment.
    internal static partial class VcsGroundTransport
    {
        private sealed class PassengerState
        {
            internal PassengerTrip Trip;
            internal PassengerStop ExitRequest;
            internal UnitCommand.Command PreviousCommand;
        }
        private static readonly ConditionalWeakTable<Transfer,PassengerState> states = new();
        private static PassengerState State(Transfer order) => states.GetOrCreateValue(order);

        // Stock pauses a vehicle to board, then replays its route as AI.
        // Keep the sender of a player's pre-existing destination when our
        // passenger pauses that trip. Leave ordinary transfers untouched.
        [HarmonyPatch(typeof(Transfer), nameof(Transfer.Stop))]
        private static class CaptureRoute
        {
            static void Prefix(Transfer __instance, out bool __state)
            {
                __state = false;
                var vehicle = __instance.Vehicle;
                if (__instance.Holding || !vehicle || !vehicle.UnitCommand ||
                    VcsLink.Assignment(__instance.Squad) == 0 && !VcsVehicle.HasCrew(vehicle)) return;
                State(__instance).PreviousCommand = vehicle.UnitCommand.GetCommandCached();
                __state = vehicle.GetHoldOrderedByPlayer();
            }
            static void Postfix(Transfer __instance, bool __state)
            {
                if (__state && __instance.Holding && __instance.Vehicle)
                    __instance.Vehicle.SetHoldPosition(true, true);
            }
        }

        static void KeepPlayerHold(Transfer order)
        {
            if (order.Holding && order.Vehicle && order.Vehicle.GetHoldOrderedByPlayer() &&
                states.TryGetValue(order, out _)) order.Holding = false;
        }

        [HarmonyPatch(typeof(Transfer), nameof(Transfer.HandOffToPlayer))]
        private static class Handoff
        {
            static void Prefix(Transfer __instance) => KeepPlayerHold(__instance);
        }

        [HarmonyPatch(typeof(Transfer), nameof(Transfer.Resume))]
        private static class RestoreRoute
        {
            static void Prefix(Transfer __instance) => KeepPlayerHold(__instance);

            static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                var stock = AccessTools.Method(typeof(UnitCommand), nameof(UnitCommand.SetDestination),
                    new[] {typeof(GlobalPosition), typeof(bool), typeof(bool)});
                var restore = AccessTools.Method(typeof(RestoreRoute), nameof(Issue));
                foreach (var op in instructions)
                {
                    if (stock != null && op.Calls(stock))
                    {
                        yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(op);
                        yield return new CodeInstruction(OpCodes.Call, restore);
                    }
                    else yield return op;
                }
            }

            static void Issue(UnitCommand command, GlobalPosition goal, bool player, bool group, Transfer order)
            {
                if (!player && !group && goal == order.RestoreGoal && states.TryGetValue(order, out var state)
                    && state.PreviousCommand.player && state.PreviousCommand.FromPlayer) ResumeCarrierCommand(order);
                else command.SetDestination(goal, player, group);
            }
        }

        // Drive requests at the native host cadence. Keep the original tick for
        // validation, boarding, staggered exit, escorts and carrier recovery.
        [HarmonyPatch(typeof(GroundTransport), nameof(GroundTransport.Tick))]
        private static class Requests
        {
            static void Prefix()
            {
                if (Time.time < nextTick) return;
                foreach (var order in active.Values)
                {
                    if (!states.TryGetValue(order, out var state) ||
                        state.ExitRequest == null && state.Trip == null) continue;
                    if (!ValidPassengers(order) || order.Boarding || order.Squad.Mode != SquadMode.Carried ||
                        !order.Squad.Server || order.Unloading)
                    {
                        state.ExitRequest = null;
                        state.Trip = null;
                        continue;
                    }
                    if (state.ExitRequest != null) TickPassengerStop(order);
                    else if (order.Vehicle.IsSlung() || ModCompatibility.PlayerDriving(order.Vehicle)) state.Trip = null;
                    else TickPassengerTrip(order);
                }
            }
        }

        [HarmonyPatch(typeof(GroundTransport), "ManualMoveContinues")]
        private static class PassengerPriority
        {
            static bool Prefix(Transfer __0, ref bool __result)
            {
                if (!states.TryGetValue(__0, out var state) ||
                    state.ExitRequest == null && state.Trip == null) return true;
                __result = true;
                return false;
            }
        }

        [HarmonyPatch(typeof(GroundTransport), nameof(RecordDestination))]
        private static class NewRoute
        {
            static void Prefix(GroundVehicle __0, GlobalPosition __1, bool __2)
            {
                if (!__0 || !__0.IsServer || !active.TryGetValue(__0.persistentID.Id, out var order) ||
                    order.Vehicle != __0 || !states.TryGetValue(order, out var state) ||
                    !__2 && order.LocalMoveGoal != default && __1 == order.LocalMoveGoal) return;
                if (state.ExitRequest != null) EndPassengerStop(order, false);
                state.Trip = null;
            }
        }

        [HarmonyPatch(typeof(GroundTransport), nameof(Unload))]
        private static class ExplicitUnload
        {
            static void Postfix(GroundVehicle __0, bool __1)
            {
                if (!__0 || !active.TryGetValue(__0.persistentID.Id, out var order) ||
                    order.Vehicle != __0 || !states.TryGetValue(order, out var state)) return;
                state.Trip = null;
                if (__1) state.ExitRequest = null;
            }
        }

        [HarmonyPatch(typeof(GroundTransport), nameof(Status))]
        private static class Description
        {
            static void Postfix(GroundVehicle __0, bool __1, ref string __result)
            {
                if (!__0 || !active.TryGetValue(__0.persistentID.Id, out var order) ||
                    order.Vehicle != __0 || order.Unloading || !states.TryGetValue(order, out var state) ||
                    !ValidPassengers(order) || order.Squad.Mode != SquadMode.Carried) return;
                string status = state.ExitRequest?.Status ?? state.Trip?.Status;
                if (status == null) return;
                string prefix = __1 ? order.Squad.Spec.Name + " · " : "";
                __result = prefix + order.Squad.AliveCount + "/" + Capacity(__0.definition) +
                    (__1 ? "\n" : " · ") + status;
            }
        }

        // A passenger report holds only the visible client-side ramp. Extend
        // its stock timeout by a frame at most, never close an active ramp.
        static GroundTransportHatch mirroredHatch;
        static float mirrorUntil;
        static void MirrorPassenger(GroundVehicle vehicle, bool open)
        {
            if (!vehicle || vehicle.IsServer) return;
            if (!open) { mirroredHatch = null; mirrorUntil = 0f; return; }
            GroundTransportHatch.Hold(vehicle.persistentID.Id, boarding: Passenger(vehicle));
            mirroredHatch = vehicle.GetComponent<GroundTransportHatch>();
            mirrorUntil = Time.unscaledTime + 2.25f;
        }

        [HarmonyPatch(typeof(GroundTransportHatch), "LateUpdate")]
        private static class ReplicatedRamp
        {
            static void Prefix(GroundTransportHatch __instance)
            {
                if (ReferenceEquals(__instance, mirroredHatch) && Time.unscaledTime < mirrorUntil)
                    __instance.openUntil = Mathf.Max(__instance.openUntil, Time.time + .001f);
            }
        }
    }
}
