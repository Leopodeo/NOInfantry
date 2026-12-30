using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Do not change the target's signature. Only a genuine infantry observer
    // benefits, and only during the game's pairwise optical check.
    internal static class InfantryOptics
    {
        private static bool Infantry(Unit unit)
        {
            if (!(unit is GroundVehicle vehicle) || !vehicle || vehicle.disabled ||
                !Catalog.Is(vehicle.definition) || !vehicle.TryGetComponent<Squad>(out var squad)) return false;
            return squad.Initialized && squad.Mode != SquadMode.Carried && squad.Exposed;
        }

        // VisualCheck first gathers a candidate list and only then considers
        // each signature. Both limits must grow together. Radar is separate.
        internal static float ScanRadius(float native, TargetDetector observer)
        {
            if (native <= 0f || observer is Radar || !Infantry(observer.GetAttachedUnit())) return native;
            return native * Plugin.InfantryOpticalMultiplier.Value;
        }

        private static float InfantrySignature(Unit target,TargetDetector observer,bool infantryObserver)
        {
            var native=target.GetVisibility();
            if(native<=0f)return native;
            float bonus=infantryObserver?Plugin.InfantryOpticalMultiplier.Value:1f;
            // Custom signatures already contain the reduced baseline and the
            // firing increase. Scaling the detector again would hide that increase.
            float scale=InfantryVisibility.Matched?InfantryVisibility.RangeScale(target.GetComponent<Squad>().Spec):1f;
            float mag=observer.GetVisualMagnification();
            float limit=observer.GetVisualRange();
            if((infantryObserver||scale<1f)&&mag>0&&limit>0)
                native=Mathf.Min(native,limit*scale/mag);
            return native*bonus;
        }

        internal static float PairSignature(Unit target, TargetDetector observer)
        {
            if(observer is Radar||!Infantry(target))return target.GetVisibility();
            return InfantrySignature(target,observer,Infantry(observer.GetAttachedUnit()));
        }

        // The extra annulus must never add a tank, plane, structure or other
        // non-infantry target that was outside the observer's original scan.
        private static float ScanSignature(Unit target, TargetDetector observer)
        {
            if (observer is Radar)return target.GetVisibility();
            bool expanded=Infantry(observer.GetAttachedUnit());
            if (Infantry(target))return InfantrySignature(target,observer,expanded);
            if(!expanded)return target.GetVisibility();
            float radius = observer.GetVisualRange();
            if ((target.transform.position-observer.GetScanPoint().position).sqrMagnitude > radius*radius) return 0f;
            return target.GetVisibility();
        }

        private static IEnumerable<CodeInstruction> Adjust(IEnumerable<CodeInstruction> original, bool scan)
        {
            var code = new List<CodeInstruction>(original);
            var signature = AccessTools.Method(typeof(Unit), nameof(Unit.GetVisibility));
            var range = AccessTools.Field(typeof(TargetDetector), "visualRange");
            int get = code.FindIndex(i => i.Calls(signature));
            int gather = scan ? code.FindIndex(i => i.LoadsField(range)) : -1;
            // Keep the entire native operation on an unfamiliar game build.
            if (get < 0 || (scan && (gather < 0 || gather >= get))) {
                Plugin.Log.LogWarning("Infantry optical bonus unavailable for this detector layout.");
                return code;
            }
            var argument = new CodeInstruction(OpCodes.Ldarg_0);
            argument.labels.AddRange(code[get].labels);
            code[get].labels.Clear();
            code[get].opcode = OpCodes.Call;
            code[get].operand = AccessTools.Method(typeof(InfantryOptics),scan?nameof(ScanSignature):nameof(PairSignature));
            code.Insert(get, argument);
            if (scan)
            {
                code.Insert(gather+1, new CodeInstruction(OpCodes.Ldarg_0));
                code.Insert(gather+2, new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(InfantryOptics),nameof(ScanRadius))));
            }
            return code;
        }

        [HarmonyPatch(typeof(TargetDetector), "VisualCheck")]
        private static class Scan
        {
            static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
                => Adjust(instructions, true);
        }
        [HarmonyPatch(typeof(TargetDetector), "InVisualRange")]
        private static class Pair
        {
            static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
                => Adjust(instructions, false);
        }
    }
}
