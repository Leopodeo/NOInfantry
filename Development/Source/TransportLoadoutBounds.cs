using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using NuclearOption.SavedMission;

namespace NOInfantry.Squads
{
    // Mirage stores a packed count. The last argument of these two specific
    // calls is only the validation bound, never part of the packet format.
    // Leave all other collections and the infantry protocol untouched.
    internal static class TransportLoadoutBounds
    {
        // A full Mercator requires 60 infantry mounts alongside its stock stations.
        private const int Original=16, Expanded=80;
        internal static int Limit { get; private set; }=Original;

        internal static void Install(Harmony harmony)
        {
            MethodInfo read=AccessTools.Method(typeof(LoadoutWriters),"ReadLoadout");
            MethodInfo write=AccessTools.Method(typeof(LoadoutWriters),"WriteLoadout");
            var transpiler=AccessTools.Method(typeof(TransportLoadoutBounds),nameof(Expand));
            try
            {
                if(read==null||write==null)throw new MissingMethodException("Loadout serializer pair unavailable.");
                foreach(var method in new[]{read,write})
                {
                    if(Site(PatchProcessor.GetOriginalInstructions(method),method)<0)
                        throw new InvalidOperationException("Unrecognized mount list in "+method.Name);
                }
                harmony.Patch(read,transpiler:new HarmonyMethod(transpiler));
                harmony.Patch(write,transpiler:new HarmonyMethod(transpiler));
                Limit=Expanded;
                Plugin.Log.LogInfo("Transport loadout read/write bounds extended to "+Limit+" mounts.");
            }
            catch(Exception e)
            {
                foreach(var method in new[]{read,write})
                    if(method!=null)harmony.Unpatch(method,transpiler);
                Plugin.Log.LogWarning("Retaining native loadout bounds. "+e.Message);
            }
        }

        private static int Site(IList<CodeInstruction> code,MethodBase method)
        {
            string expected=method.Name=="ReadLoadout"?"ReadList":"WriteList";
            for(int i=1;i<code.Count;i++)
            {
                if(code[i].opcode!=OpCodes.Call||!(code[i].operand is MethodInfo m)||
                    m.DeclaringType?.FullName!="Mirage.Serialization.CollectionExtensions"||
                    m.Name!=expected||!m.IsGenericMethod||m.GetGenericArguments().SingleOrDefault()!=typeof(Loadout.Mount))continue;
                var bound=code[i-1];
                if((bound.opcode==OpCodes.Ldc_I4_S||bound.opcode==OpCodes.Ldc_I4)&&Convert.ToInt32(bound.operand)==Original)return i-1;
            }
            return -1;
        }

        private static IEnumerable<CodeInstruction> Expand(IEnumerable<CodeInstruction> instructions,MethodBase original)
        {
            var code=instructions.ToList();
            int index=Site(code,original);
            if(index<0)throw new InvalidOperationException("Loadout mount list changed before patching.");
            code[index].opcode=OpCodes.Ldc_I4;
            code[index].operand=Expanded;
            return code;
        }
    }
}
