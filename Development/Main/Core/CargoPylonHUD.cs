using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using HarmonyLib;
namespace NOInfantry.Squads
{
    // Synthetic cargo stations are real weapon-manager entries, but the native
    // cockpit pylon diagram has a fixed number of painted physical pylons.
    [HarmonyPatch(typeof(PylonIndicator),"UpdateImages")]
    internal static class CargoPylonHUD
    {
        internal static Dictionary<int,List<Weapon>> Visible(Dictionary<int,List<Weapon>> source,PylonIndicator hud)
        {
            var a=F.Get<Aircraft>(hud,"attachedAircraft");
            if(a==null||!Transport.Supported(a.definition)||!a.weaponManager.hardpointSets.Any(CargoConfiguration.Extra))return source;
            var elements=F.Get<System.Array>(hud,"pylonElementSets");if(elements==null)return source;
            if(source.Keys.All(k=>k>=0&&k<elements.Length))return source;
            var visible=new Dictionary<int,List<Weapon>>();
            foreach(var pair in source)if(pair.Key>=0&&pair.Key<elements.Length)visible.Add(pair.Key,pair.Value);
            return visible;
        }
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var field=AccessTools.Field(typeof(WeaponManager),"HardpointsIndexes");
            foreach(var instruction in instructions)
            {
                yield return instruction;
                if(instruction.opcode==OpCodes.Ldfld&&Equals(instruction.operand,field))
                {yield return new CodeInstruction(OpCodes.Ldarg_0);yield return new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(CargoPylonHUD),nameof(Visible)));}
            }
        }
    }
}
