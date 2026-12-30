using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class GroundTransport
    {
        // Use the synchronized target assignment, which runs for both listen
        // hosts and dedicated servers. The change callback itself is host-only.
        [HarmonyPatch(typeof(Missile), "set_Network_targetID")]
        private static class CarrierMissileTarget
        {
            private static void Prefix(Missile __instance, out PersistentID __state) =>
                __state = __instance.targetID;

            private static void Postfix(Missile __instance, PersistentID __state)
            {
                if (!__instance.IsServer || __state == __instance.targetID) return;
                if (active.TryGetValue(__state.Id, out var previous))
                    previous.IncomingMissiles?.Remove(__instance);
                RecordMissileTarget(__instance);
            }
        }

        // SpawnMissile assigns the target before spawning the network object,
        // so IsServer can still be false during its first setter call.
        [HarmonyPatch]
        private static class CarrierMissileSpawn
        {
            private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
            {
                foreach (var method in AccessTools.GetDeclaredMethods(typeof(Spawner)))
                    if (method.Name == "SpawnMissile" && method.ReturnType == typeof(Missile))
                        yield return method;
            }

            private static void Postfix(Missile __result) => RecordMissileTarget(__result);
        }

        private static void RecordMissileTarget(Missile missile)
        {
            if(missile && missile.IsServer && missile.targetID.Id!=0 && missile.targetID.TryGetUnit(out var victim) && victim is Aircraft aircraft)
                CabinDefense.Alert(aircraft,missile);
            if (missile == null || !missile.IsServer ||
                !active.TryGetValue(missile.targetID.Id, out var order) ||
                !HostileMissile(order, missile)) return;
            if (order.IncomingMissiles == null) order.IncomingMissiles = new HashSet<Missile>();
            if (order.IncomingMissiles.Add(missile))
            {
                if(order.Squad!=null && order.Squad.Mode==SquadMode.Carried)Measure(order,"missile");
                order.NewMissileThreat = true;
                order.NextExitCheck = 0f;
                // Wake the host update as well as this carrier. A brief native
                // alert can disappear between two 180 ms transport updates.
                // Coalesce events and keep all checks in the normal update.
                if (order.AutoDismount && !order.Unloading && order.Squad?.Mode==SquadMode.Carried)
                    nextTick = 0f;
            }
        }

        private static bool HostileMissile(Transfer order, Missile missile) =>
            missile != null && !missile.disabled && order.Vehicle != null &&
            missile.targetID.Id == order.Vehicle.persistentID.Id &&
            missile.HQ.Value != null && missile.HQ.Value != order.Vehicle.HQ.Value;

        private static bool HasIncomingMissile(Transfer order)
        {
            if (order.IncomingMissiles == null || order.IncomingMissiles.Count == 0) return false;
            order.IncomingMissiles.RemoveWhere(missile => !HostileMissile(order, missile));
            return order.IncomingMissiles.Count > 0;
        }

        private static void CheckMissileDismount(Transfer order)
        {
            if (Time.time < order.NextExitCheck) return;
            if (order.LocalMoveActive)
            {
                // A new launch can interrupt an earlier maneuver. Give a
                // clearance move made for this same threat time to complete.
                if (order.NewMissileThreat) order.StopLocalMove();
                else if (UpdateLocalMove(order)) return;
            }
            order.NewMissileThreat = false;
            order.NextExitCheck = Time.time + .52f;
            if (OnNativeBridge(order.Vehicle))
            {
                PublishDecision(order, default, DismountDecision.NoSafeExit);
                ApplyDismountPosture(order, DismountDecision.NoSafeExit);
                return;
            }

            // Take over on the first transport tick after a new missile
            // assignment. Keep the physical rear-exit and clearance checks.
            if (TryExitRoute(order.Vehicle, order.Squad, out _, out _, out var rally, true, null, default))
            {
                order.Assault = order.HeldAssault = false;
                order.AutomaticRelease = order.MissileRelease = true;
                CommitUnload(order, rally);
                InfantryDiagnostics.Event("ground_missile_dismount", order.Squad,
                    $"carrier={order.Vehicle.persistentID.Id} braking for a hostile missile");
                order.PostureOwned = order.Holding;
                PublishDecision(order, default, DismountDecision.Fight);
                return;
            }

            PublishDecision(order, default, DismountDecision.NoSafeExit);
            ApplyDismountPosture(order, DismountDecision.NoSafeExit);
        }
    }
}
