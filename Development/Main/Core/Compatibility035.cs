using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Discovered by the existing Plugin.Awake Harmony.PatchAll call.
    [HarmonyPatch]
    internal static class Compatibility035
    {
        private static readonly FieldInfo gridParent = AccessTools.Field(typeof(GridLabels), "majorParent");

        // Map input becomes active before the terrain scene creates the grid.
        // Leave the minimap and cursor unchanged until the map can fully open.
        [HarmonyPrefix, HarmonyPatch(typeof(DynamicMap), "Maximize")]
        private static bool MapReady(DynamicMap __instance)
        {
            GridLabels grid = __instance.gridLabels;
            if (!grid) return false;
            return gridParent == null || (gridParent.GetValue(grid) as GameObject) != null;
        }

        // Use the native mass/cost panel for delivered equipment. Never set WeaponInfo.cargo
        // on the shared definition. Flight, loadout validation and release all use that object.
        private static bool IsPayload(bool nativeCargo, WeaponMount mount)
        {
            if (nativeCargo) return true;
            if (!mount || String.IsNullOrEmpty(mount.jsonKey)) return false;
            string key = mount.jsonKey;
            return key == "LEO_GRASSHOPPER_SUPPLY_GLIDER"
                || key == "LEO_GRASSHOPPER_SUPPLY_GLIDER_PYLON"
                || key == "LEO_RHIB_MOUNT"
                || IsDrone(key)
                || (key.StartsWith("LEO_INF_", StringComparison.Ordinal)
                    && (key.EndsWith("_CARGO", StringComparison.Ordinal)
                        || key.EndsWith("_CARGO_CHUTES", StringComparison.Ordinal)));
        }

        private static bool IsDrone(string key)
        {
            return key == "LEO_RECON_DRONE_POD" || key == "LEO_RECON_DRONE_BAY"
                || key == "LEO_RECON_DRONE_PALLET";
        }

        private static string PayloadLabel(string label, WeaponMount mount)
        {
            return mount && IsDrone(mount.jsonKey) ? "Drone" : label;
        }

        [HarmonyTranspiler, HarmonyPatch(typeof(AircraftSelectionMenu), "DisplayInfo", new Type[] {typeof(WeaponMount)})]
        private static IEnumerable<CodeInstruction> DisplayCargo(IEnumerable<CodeInstruction> instructions)
        {
            var original = new List<CodeInstruction>(instructions);
            var result = new List<CodeInstruction>(original);
            FieldInfo cargo = AccessTools.Field(typeof(WeaponInfo), "cargo");
            bool found = false;
            for (int i = result.Count - 1; i >= 0; i--)
            {
                if (result[i].opcode == OpCodes.Ldstr && (string)result[i].operand == "Cargo")
                {
                    result.Insert(i+1, new CodeInstruction(OpCodes.Ldarg_1));
                    result.Insert(i+2, new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(Compatibility035), "PayloadLabel")));
                    continue;
                }
                if (result[i].opcode != OpCodes.Ldfld || !System.Object.Equals(result[i].operand, cargo)) continue;
                result.Insert(i+1, new CodeInstruction(OpCodes.Ldarg_1));
                result.Insert(i+2, new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(Compatibility035), "IsPayload")));
                found = true;
            }
            if (found) return result;
            Plugin.Log.LogWarning("NO Infantry: unrecognized weapon info panel, using native cargo labels.");
            return original;
        }

        // A destroyed Unity component can remain a dictionary key. Keep reference counts
        // and the game's own field-of-view, range, line-of-sight and priority tests.
        [HarmonyPrefix, HarmonyPatch(typeof(FactionHQ), "TryGetLasedTargetInView")]
        private static bool BeforeLaserSearch(Transform __0, ref Unit __3, ref bool __result,
            Dictionary<Unit,int> ___lasedUnits)
        {
            if (!__0 || ___lasedUnits == null)
            {
                __3 = null;
                __result = false;
                return false;
            }
            if (___lasedUnits.Count == 0) return true;
            List<Unit> stale = null;
            foreach (var pair in ___lasedUnits)
            {
                if (pair.Key) continue;
                if (stale == null) stale = new List<Unit>();
                stale.Add(pair.Key);
            }
            if (stale != null)
                foreach (Unit unit in stale) ___lasedUnits.Remove(unit);
            return true;
        }
    }
}
