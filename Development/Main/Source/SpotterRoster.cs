using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace NOInfantry.Squads
{
    internal static class VcsRosterOrder
    {
        internal static int[] IncludeSpotter(int[] order,int spotter,int sniper)
        {
            if(spotter<0||Array.IndexOf(order,spotter)>=0)return order;
            int at=Array.IndexOf(order,sniper);
            if(at<0)return order;
            var result=new List<int>(order);
            result.Insert(at+1,spotter);
            return result.ToArray();
        }
    }

    // Only alter the displayed rows. Cargo counts and mounts keep their catalogue IDs.
    [HarmonyPatch]
    internal static class VcsSpotterRoster
    {
        static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(NativeCargoView),"BuildRoster");
            yield return AccessTools.Method(typeof(NativeCargoView),"Filter");
        }
        static int[] original,expanded;
        static int[] Display(int[] order)
        {
            if(!ReferenceEquals(order,original))
            {
                expanded=VcsRosterOrder.IncludeSpotter(order,
                    Array.FindIndex(Catalog.Specs,s=>s.Key=="FIELD_SPOTTER"),
                    Array.FindIndex(Catalog.Specs,s=>s.Key=="SNIPER_TEAM"));
                original=order;
            }
            return expanded;
        }
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            foreach(var instruction in instructions)
            {
                yield return instruction;
                if(instruction.opcode==OpCodes.Ldsfld&&instruction.operand is FieldInfo field&&
                    field.DeclaringType.Name=="CargoRosterOrder"&&field.Name=="Indices"&&field.FieldType==typeof(int[]))
                    yield return new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(VcsSpotterRoster),nameof(Display)));
            }
        }
    }
}
