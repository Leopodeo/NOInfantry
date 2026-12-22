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
        // A game-only shelter damage rule. Only actual loss of building HP can
        // trigger a random virtual occupant penalty; no weapon inputs are used.
        internal const float OccupantPenaltyChance=.25f;
        internal const float OccupantHealthPenalty=20f;
        private struct Observation
        {
            internal Squad Squad;
            internal float Before;
        }

        internal static bool ShouldPenalize(float before,float after,float roll) =>
            !float.IsNaN(before)&&!float.IsNaN(after)&&before>after&&roll>=0f&&roll<OccupantPenaltyChance;

        private static void Prefix(MapBuilding __instance,MapBuildingSet ___buildingSet,
            float ___hitPoints,out Observation __state)
        {
            __state=default;
            if(___buildingSet==null||!___buildingSet.IsServer||___hitPoints<=0f||
                !UrbanShelter.TryGetOccupiedSquad(__instance,out var squad))return;
            __state=new Observation{Squad=squad,Before=___hitPoints};
        }

        private static void Postfix(float ___hitPoints,Observation __state)
        {
            var squad=__state.Squad;
            if(squad==null||squad.Vehicle.disabled||squad.ShelterSlots==null||
                !ShouldPenalize(__state.Before,___hitPoints,UnityEngine.Random.value))return;

            // Choose uniformly among living indoor members, not always index 0.
            int selected=-1,eligible=0;
            for(int i=0;i<squad.Members.Length;i++)
            {
                var member=squad.Members[i];
                if(!UrbanShelter.Inside(squad,i)||member.Part.hitPoints<=0||member.Model.Dead||
                    FieldOperators.Detached(member))continue;
                if(UnityEngine.Random.Range(0,++eligible)==0)selected=i;
            }
            if(selected<0)return;
            var part=squad.Members[selected].Part;
            part.hitPoints=UnityEngine.Mathf.Max(0f,part.hitPoints-OccupantHealthPenalty);
            SquadNet.Dirty=true;
            // Normal squad update owns casualties and replicated health.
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
