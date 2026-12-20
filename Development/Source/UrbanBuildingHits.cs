using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace NOInfantry.Squads
{
    [HarmonyPatch(typeof(MapBuilding),nameof(MapBuilding.TakeDamage))]
    internal static class UrbanBuildingHits
    {
        private static void Prefix(MapBuilding __instance,MapBuildingSet ___buildingSet,
            float __0,float __1,float __2,float __3,float __4,PersistentID __5)
        {
            if(___buildingSet==null||!___buildingSet.IsServer||
                !UrbanShelter.TryGetOccupiedSquad(__instance,out var squad))return;

            // Relay one hit to one occupant before the native impact can destroy the shelter.
            // UnitPart applies the existing shelter protection and handles damage attribution.
            for(int i=0;i<squad.Members.Length;i++)
            {
                var member=squad.Members[i];
                if(!UrbanShelter.Inside(squad,i)||member.Part.hitPoints<=0||member.Model.Dead||
                    FieldOperators.Detached(member))continue;
                member.Part.TakeDamage(__0,__1,__2,__3,__4,__5);
                return;
            }
        }
    }

    [HarmonyPatch]
    internal static class UrbanBuildingBulletHits
    {
        private static MethodBase TargetMethod() =>
            AccessTools.Method(AccessTools.Inner(typeof(BulletSim),"Bullet"),"TrajectoryTrace");

        private static bool VisualOnly(bool visualOnly,IDamageable hit,Unit owner) =>
            visualOnly&&(owner==null||!owner.IsServer||!(hit is MapBuilding building)||
                !UrbanShelter.TryGetOccupiedSquad(building,out _));

        private static PersistentID Dealer(IDamageable hit,Unit owner) =>
            hit is MapBuilding&&owner!=null?owner.persistentID:PersistentID.None;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> source,MethodBase __originalMethod)
        {
            var code=new List<CodeInstruction>(source);
            var locals=__originalMethod.GetMethodBody().LocalVariables;
            if(locals.Count<3||locals[2].LocalType!=typeof(IDamageable))
                throw new InvalidOperationException("Native bullet collision local changed.");

            var noDealer=AccessTools.PropertyGetter(typeof(PersistentID),nameof(PersistentID.None));
            var takeDamage=AccessTools.Method(typeof(IDamageable),nameof(IDamageable.TakeDamage));
            var visualOnly=AccessTools.Method(typeof(UrbanBuildingBulletHits),nameof(VisualOnly));
            var dealer=AccessTools.Method(typeof(UrbanBuildingBulletHits),nameof(Dealer));
            for(int i=0;i<code.Count;i++)
            {
                var instruction=code[i];
                if(instruction.IsLdarg(6))
                {
                    // The host also sees collision traces for remotely fired guns.
                    yield return instruction;
                    yield return new CodeInstruction(OpCodes.Ldloc_2);
                    yield return new CodeInstruction(OpCodes.Ldarg_3);
                    yield return new CodeInstruction(OpCodes.Call,visualOnly);
                    continue;
                }
                if(instruction.Calls(noDealer)&&i+1<code.Count&&code[i+1].Calls(takeDamage))
                {
                    instruction.opcode=OpCodes.Ldloc_2;
                    instruction.operand=null;
                    yield return instruction;
                    yield return new CodeInstruction(OpCodes.Ldarg_3);
                    yield return new CodeInstruction(OpCodes.Call,dealer);
                    continue;
                }
                yield return instruction;
            }
        }
    }
}
