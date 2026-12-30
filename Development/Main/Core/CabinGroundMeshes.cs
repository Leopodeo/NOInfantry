using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Both stock cargo paths bake the whole ground formation into flat meshes
    // under the cargo root. Those meshes are unrelated to CabinPassengers and
    // keep their original ground spacing. Don't instantiate them in the first
    // place. Leave attachment, drag/mass, damage registration and release alone.
    [HarmonyPatch]
    internal static class CabinGroundMeshes
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(MountedUnit),nameof(MountedUnit.AttachToHardpoint));
            yield return AccessTools.Method(typeof(CarriedUnit),nameof(CarriedUnit.Initialize));
        }

        // Match only the two stock mesh filter queries inside the two methods above.
        // No changes to the shared prefab, the global renderer APIs or ground LODs.
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions,MethodBase __originalMethod)
        {
            int filters=0;
            foreach(var instruction in instructions)
            {
                if(instruction.opcode==OpCodes.Callvirt && instruction.operand is MethodInfo method &&
                    method.DeclaringType==typeof(GameObject) && method.Name=="GetComponentsInChildren" &&
                    method.IsGenericMethod)
                {
                    var args=method.GetParameters();
                    var type=method.GetGenericArguments()[0];
                    string wrapper=null;
                    if(type==typeof(MeshFilter)&&args.Length==0)wrapper=nameof(CargoFilters);
                    else if(type==typeof(MeshFilter)&&args.Length==1&&args[0].ParameterType==typeof(List<MeshFilter>))
                        wrapper=nameof(FillCargoFilters);
                    if(wrapper!=null)
                    {
                        filters++;
                        instruction.opcode=OpCodes.Call;
                        instruction.operand=AccessTools.Method(typeof(CabinGroundMeshes),wrapper);
                    }
                }
                yield return instruction;
            }
            if(filters!=1)Plugin.Log.LogWarning("Check passenger mesh query in "+__originalMethod.Name+": found "+filters);
        }

        private static MeshFilter[] CargoFilters(GameObject prefab) =>
            prefab.TryGetComponent<Squad>(out _) ? Array.Empty<MeshFilter>() : prefab.GetComponentsInChildren<MeshFilter>();

        private static void FillCargoFilters(GameObject prefab,List<MeshFilter> filters)
        {
            if(prefab.TryGetComponent<Squad>(out _))filters.Clear();
            else prefab.GetComponentsInChildren(filters);
        }
    }
}
