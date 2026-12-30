using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using NuclearOption.SavedMission;

namespace NOInfantry.Squads
{
    internal static class NativeAircraftTransportAssignment
    {
        private sealed class Assignment
        {
            internal MissionPosition.PositionResult Goal;
        }

        private static readonly ConditionalWeakTable<Aircraft,Assignment> assignments =
            new ConditionalWeakTable<Aircraft,Assignment>();

        private static bool Eligible(Aircraft aircraft) =>
            aircraft != null && aircraft.IsServer && aircraft.Player == null &&
            !aircraft.disabled && Transport.Supported(aircraft.definition);

        private static bool Valid(Aircraft aircraft, MissionPosition.PositionResult goal) =>
            goal.Objective != null && goal.Objective.Status == ObjectiveStatus.Running &&
            goal.Objective.FactionHQ == aircraft.NetworkHQ;

        private static bool TryObjective(Unit unit, out MissionPosition.PositionResult result)
        {
            if (!(unit is Aircraft aircraft) || !aircraft.IsServer || aircraft.Player != null ||
                aircraft.disabled || !Transport.Supported(aircraft.definition))
                return MissionPosition.TryGetClosestObjectivePosition(unit, out result);

            if (assignments.TryGetValue(aircraft, out var assignment))
            {
                if (Valid(aircraft, assignment.Goal))
                {
                    result = assignment.Goal;
                    return true;
                }
                assignments.Remove(aircraft);
            }

            if (!MissionPosition.TryGetClosestObjectivePosition(unit, out result)) return false;
            if (Valid(aircraft, result)) assignments.GetOrCreateValue(aircraft).Goal = result;
            return true;
        }

        private static bool KeepObjectiveInRange(GlobalPosition from, GlobalPosition to, float range,
            AIHeloTransportState state)
        {
            var aircraft = F.Get<Aircraft>(state, "aircraft");
            return (Eligible(aircraft) && assignments.TryGetValue(aircraft, out var assignment) &&
                assignment.Goal.Position == to && Valid(aircraft, assignment.Goal)) ||
                FastMath.InRange(from, to, range);
        }

        [HarmonyPatch(typeof(AIHeloTransportState), "TransportCombatVehicle")]
        private static class PreserveObjective
        {
            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                var code = instructions.ToList();
                var objective = AccessTools.Method(typeof(MissionPosition), nameof(MissionPosition.TryGetClosestObjectivePosition),
                    new[] {typeof(Unit), typeof(MissionPosition.PositionResult).MakeByRefType()});
                var range = AccessTools.Method(typeof(FastMath), nameof(FastMath.InRange),
                    new[] {typeof(GlobalPosition), typeof(GlobalPosition), typeof(float)});
                if (objective == null || range == null)
                {
                    Plugin.Log.LogWarning("Native transport objective pinning skipped: missing game methods.");
                    return code;
                }
                var objectiveCalls = code.Where(i => i.Calls(objective)).ToList();
                var rangeCalls = objectiveCalls.Count == 1 ? code.Skip(code.IndexOf(objectiveCalls[0])+1).Where(i => i.Calls(range)).Take(1).ToList() : new List<CodeInstruction>();
                if (objectiveCalls.Count != 1 || rangeCalls.Count != 1 ||
                    code.IndexOf(objectiveCalls[0]) >= code.IndexOf(rangeCalls[0]))
                {
                    Plugin.Log.LogWarning("Native transport objective pinning skipped: unrecognized game method.");
                    return code;
                }

                objectiveCalls[0].operand = AccessTools.Method(typeof(NativeAircraftTransportAssignment), nameof(TryObjective));
                var instruction = rangeCalls[0];
                var index = code.IndexOf(instruction);
                instruction.opcode = OpCodes.Ldarg_0;
                instruction.operand = null;
                code.Insert(index + 1, new CodeInstruction(OpCodes.Call,
                    AccessTools.Method(typeof(NativeAircraftTransportAssignment), nameof(KeepObjectiveInRange))));
                return code;
            }
        }

        [HarmonyPatch(typeof(AIHeloTransportState), nameof(AIHeloTransportState.LeaveState))]
        private static class ReleaseNativeAssignment
        {
            private static void Postfix(AIHeloTransportState __instance)
            {
                var aircraft = F.Get<Aircraft>(__instance, "aircraft");
                if (aircraft != null) assignments.Remove(aircraft);
            }
        }
    }
}
