using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace NOInfantry.Squads
{
    // Native bullets retire below 2% of launch-speed squared. A legitimate
    // mortar's high arc crosses that speed at its apex and was disappearing
    // before impact. Keep native trace, gravity, collision, damage and lifetime;
    // exempt only this mod's mortar ammunition from the speed-based retirement.
    [HarmonyPatch]
    internal static class MortarProjectilePolicy
    {
        private static MethodBase TargetMethod()
        {
            var bullet=typeof(BulletSim).GetNestedType("Bullet",BindingFlags.Public|BindingFlags.NonPublic);
            if(bullet==null)throw new MissingMemberException("Native BulletSim.Bullet unavailable.");
            return AccessTools.Method(bullet,"TrajectoryTrace");
        }
        internal static float RetirementRatio(WeaponInfo info)
        {
            return info!=null&&(info.weaponName=="Infantry 81 mm mortar"||
                info.weaponName=="Infantry 120 mm mortar (ballistic)")?0f:.02f;
        }
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            int changed=0;
            foreach(var instruction in instructions)
            {
                if(instruction.opcode==OpCodes.Ldc_R4&&instruction.operand is float&&
                    Math.Abs((float)instruction.operand-.02f)<.000001f)
                {
                    var load=new CodeInstruction(OpCodes.Ldarg_2);load.labels.AddRange(instruction.labels);load.blocks.AddRange(instruction.blocks);
                    yield return load;yield return new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(MortarProjectilePolicy),nameof(RetirementRatio)));changed++;
                }
                else yield return instruction;
            }
            if(changed!=1)throw new InvalidOperationException("Native mortar retirement adapter expected one speed threshold; found "+changed+". Inspect the game version.");
        }
    }
}
