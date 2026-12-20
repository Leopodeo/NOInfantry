using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    [HarmonyPatch]
    internal static class ShelterTrackPosition
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Constructor(typeof(TrackingInfo),new[]{typeof(Unit)});
            yield return AccessTools.Method(typeof(TrackingInfo),"GetPosition");
            yield return AccessTools.Method(typeof(FactionHQ),"GetKnownPosition");
            yield return AccessTools.Method(typeof(FactionHQ),"IsTargetPositionAccurate");
            yield return AccessTools.Method(typeof(TargetCam),"SingleTargetPositionAndSize");
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var original=AccessTools.Method(typeof(GlobalPositionExtensions),"GlobalPosition",new[]{typeof(Unit)});
            var replacement=AccessTools.Method(typeof(UrbanShelter),nameof(UrbanShelter.TargetPosition));
            foreach(var instruction in instructions)
            {
                if(instruction.Calls(original))instruction.operand=replacement;
                yield return instruction;
            }
        }
    }

    [HarmonyPatch(typeof(TrackingInfo),"UpdateInfo")]
    internal static class ShelterSpotUpdate
    {
        private static void Prefix(TrackingInfo __instance,ref GlobalPosition __0)
        {
            // Replace the live root sample and preserve explicit reported positions.
            if(__instance.TryGetUnit(out var unit)&&UrbanShelter.Observe(unit,out var center,out _)&&
                __0.Equals(unit.GlobalPosition()))__0=center.ToGlobalPosition();
        }
    }

    [HarmonyPatch(typeof(HUDBoresightState),"DisplayLead")]
    internal static class ShelterBoresightPosition
    {
        private static Vector3 Position(Transform target) =>
            target.TryGetComponent<Squad>(out var squad)&&UrbanShelter.Observe(squad.Vehicle,out var center,out _)
                ?center:target.position;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> source)
        {
            var code=new List<CodeInstruction>(source);
            var getTransform=AccessTools.PropertyGetter(typeof(Component),nameof(Component.transform));
            var getPosition=AccessTools.PropertyGetter(typeof(Transform),nameof(Transform.position));
            var replacement=AccessTools.Method(typeof(ShelterBoresightPosition),nameof(Position));
            for(int i=0;i<code.Count;i++)
            {
                var instruction=code[i];
                if(i>=2&&code[i-2].opcode==OpCodes.Ldarg_2&&code[i-1].Calls(getTransform)&&instruction.Calls(getPosition))
                {
                    instruction.opcode=OpCodes.Call;
                    instruction.operand=replacement;
                }
                yield return instruction;
            }
        }
    }
}
