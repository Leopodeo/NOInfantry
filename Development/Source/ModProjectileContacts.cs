using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    [HarmonyPatch(typeof(Missile),"DetectCollisions")]
    internal static class ModProjectileContacts
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var linecast=AccessTools.Method(typeof(Physics),nameof(Physics.Linecast),
                new[]{typeof(Vector3),typeof(Vector3),typeof(RaycastHit).MakeByRefType(),typeof(int)});
            var filter=AccessTools.Method(typeof(ModProjectileContacts),nameof(Linecast));
            foreach(var instruction in instructions)
            {
                if(!instruction.Calls(linecast))
                {
                    yield return instruction;
                    continue;
                }
                var weapon=new CodeInstruction(OpCodes.Ldarg_0);
                weapon.labels.AddRange(instruction.labels);
                weapon.blocks.AddRange(instruction.blocks);
                yield return weapon;
                yield return new CodeInstruction(OpCodes.Call,filter);
            }
        }

        private static bool Linecast(Vector3 from,Vector3 to,out RaycastHit hit,int layers,Missile round)
        {
            var definition=round.definition;
            bool infantryShot=InfantryProjectiles.IndirectShell(definition)||
                definition!=null&&(definition==InfantryProjectiles.Rocket||definition==InfantryProjectiles.LightRocket);
            return infantryShot?ShotPath.Linecast(from,to,out hit,layers):Physics.Linecast(from,to,out hit,layers);
        }
    }
}
