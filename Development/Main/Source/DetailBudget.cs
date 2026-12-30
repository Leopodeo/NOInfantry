using HarmonyLib;
using System.Collections.Generic;
using System.Reflection.Emit;

namespace NOInfantry.Squads
{
    // Keep the native field-of-view, orthographic, LOD bias and 28% pre-roll.
    // Replace only the redundant unconditional 100 m floor for wide views.
    // SoldierAppearance still honors visible bodies, special animations and
    // extra cameras. Far walkers retain their own per-member gait phases.
    [HarmonyPatch(typeof(InfantryViewCache),"DetailedPose")]
    internal static class VcsDetailBudget
    {
        internal static bool MatchStock;
        internal static float FloorSquared()=>MatchStock?10000f:1600f;
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code=new List<CodeInstruction>(instructions);
            int index=code.FindIndex(IsFloor);
            if(index>=0&&code.FindLastIndex(IsFloor)==index)
            {
                code[index].opcode=OpCodes.Call;
                code[index].operand=AccessTools.Method(typeof(VcsDetailBudget),nameof(FloorSquared));
            }
            return code;
        }
        static bool IsFloor(CodeInstruction op)=>op.opcode==OpCodes.Ldc_R4&&op.operand is float f&&f==10000f;
    }
}
