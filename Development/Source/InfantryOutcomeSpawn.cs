using System;
using System.Collections.Generic;
using HarmonyLib;
using NuclearOption.SavedMission;

namespace NOInfantry.Squads
{
    internal static class InfantryOutcomeSpawn
    {
        private static bool IsNamedSquad(SavedUnit unit) =>
            unit is SavedVehicle vehicle && !string.IsNullOrEmpty(vehicle.UniqueName) &&
            vehicle.type?.StartsWith(Catalog.Prefix, StringComparison.Ordinal) == true;

        [HarmonyPatch(typeof(MissionObjectivesFactory), "GetUnspawnedUnits")]
        private static class ExcludeScriptedSquadsFromStartup
        {
            private static readonly System.Reflection.FieldInfo unitsToSpawn = AccessTools.Field(
                AccessTools.TypeByName("NuclearOption.SavedMission.Outcomes.SpawnUnitOutcome"), "UnitsToSpawn");

            private static void Postfix(IReadOnlyList<Outcome> __0, HashSet<SavedUnit> __result)
            {
                if (__result.Count == 0) return;
                var deferred = new HashSet<string>(StringComparer.Ordinal);
                foreach (var outcome in __0)
                    if (unitsToSpawn != null && unitsToSpawn.DeclaringType.IsInstanceOfType(outcome) &&
                        F.Get<SavedOutcome>(outcome, "SavedOutcome")?.UniqueName != "Mission Start Default Spawn Units" &&
                        unitsToSpawn.GetValue(outcome) is List<SavedUnit> scripted)
                        foreach (var unit in scripted)
                            if (IsNamedSquad(unit)) deferred.Add(unit.UniqueName);
                // Native startup excludes by object reference. An authored name
                // still identifies the same squad if mission loading copied it.
                if (deferred.Count > 0)
                    __result.RemoveWhere(unit => IsNamedSquad(unit) && deferred.Contains(unit.UniqueName));
            }
        }

        [HarmonyPatch(typeof(Spawner), nameof(Spawner.SpawnSavedUnit))]
        private static class RejectDuplicateScriptedSquad
        {
            private static bool Prefix(SavedUnit __0)
            {
                if (!IsNamedSquad(__0) || GameManager.gameState == GameState.Editor) return true;
                if (!UnitRegistry.TryGetUnit(__0.UniqueName, out var existing, true) ||
                    existing == null || existing.definition?.jsonKey != ((SavedVehicle)__0).type ||
                    existing.GetComponent<Squad>() == null) return true;
                Plugin.Log.LogInfo("Skipped duplicate mission infantry spawn: " + __0.UniqueName);
                return false;
            }
        }
    }
}
