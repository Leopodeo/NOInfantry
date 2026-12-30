using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    // A joining client may receive a live ejection just before the originating
    // cockpit despawns. Finish rail travel, leaving free flight to the game.
    internal static class LostEjectionRail
    {
        static readonly AccessTools.FieldRef<EjectionSeat,float> position =
            AccessTools.FieldRefAccess<EjectionSeat,float>("railPosition");
        static readonly AccessTools.FieldRef<EjectionSeat,UnitPart> cockpit =
            AccessTools.FieldRefAccess<EjectionSeat,UnitPart>("cockpitPart");
        static readonly AccessTools.FieldRef<EjectionSeat,Rigidbody> body =
            AccessTools.FieldRefAccess<EjectionSeat,Rigidbody>("cockpitRB");
        static readonly float end=(float)AccessTools.Field(typeof(EjectionSeat),"RAIL_TIME").GetRawConstantValue();

        static float Travel(EjectionSeat seat)
        {
            ref float along=ref position(seat);
            if(along<end && (!cockpit(seat)||!body(seat)))along=end;
            return along;
        }

        [HarmonyPatch(typeof(EjectionSeat),"LateUpdate")]
        static class Visual
        {
            static void Prefix(EjectionSeat __instance,bool ___firing)
            {
                if(___firing)Travel(__instance);
            }
        }

        [HarmonyPatch]
        static class Physics
        {
            static MethodBase TargetMethod()
            {
                var asyncType=AccessTools.Method(typeof(EjectionSeat),"FirePhysics")
                    .GetCustomAttribute<System.Runtime.CompilerServices.AsyncStateMachineAttribute>()?.StateMachineType;
                return AccessTools.Method(asyncType,"MoveNext");
            }
            // Replace only the loop's distance read, never the offset calculation.
            // Reaching the native exit restores both colliders and resumes thrust.
            static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                var code=new List<CodeInstruction>(instructions);
                var field=AccessTools.Field(typeof(EjectionSeat),"railPosition");
                for(int i=0;i+2<code.Count;i++)
                {
                    if(!code[i].LoadsField(field)||code[i+1].opcode!=OpCodes.Ldc_R4||
                       (float)code[i+1].operand!=end||
                       (code[i+2].opcode!=OpCodes.Blt&&code[i+2].opcode!=OpCodes.Blt_S))continue;
                    code[i].opcode=OpCodes.Call;
                    code[i].operand=AccessTools.Method(typeof(LostEjectionRail),nameof(Travel));
                    return code;
                }
                Plugin.Log.LogWarning("BattleSpace: unrecognized ejection loop. Only the visual rail guard is active.");
                return code;
            }
        }
    }
}
