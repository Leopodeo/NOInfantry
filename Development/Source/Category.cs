using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace NOInfantry.Squads
{
    [HarmonyPatch]
    internal static class CategoryNames
    {
        // These four native filters compare a VehicleType's text to the catalogue label.
        // Route that specific conversion through our new category without changing Enum globally.
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(HUDOptions),"SetupList");
            yield return AccessTools.Method(typeof(InfoPanel_Faction),"SetupList");
            yield return AccessTools.Method(typeof(TargetListSelector),"SetupList");
            var browser=typeof(Encyclopedia).Assembly.GetType("NuclearOption.MissionEditorScripts.UnitBrowser",true);
            yield return AccessTools.Method(browser,"BuildVehicleTypeFilters");
        }
        internal static string Name(ref VehicleType type)
        {
            if((int)type==Catalog.Category)return "Infantry";
            if((int)type==FieldStructures.Category)return FieldStructures.CategoryName;
            return type.ToString();
        }
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var list=new List<CodeInstruction>(instructions);
            for(int i=0;i<list.Count-1;i++)
                if(list[i].opcode==OpCodes.Constrained&&Equals(list[i].operand,typeof(VehicleType))&&list[i+1].opcode==OpCodes.Callvirt)
                {
                    list[i].opcode=OpCodes.Nop;list[i].operand=null;
                    list[i+1].opcode=OpCodes.Call;list[i+1].operand=AccessTools.Method(typeof(CategoryNames),nameof(Name));
                }
            return list;
        }
    }
}
