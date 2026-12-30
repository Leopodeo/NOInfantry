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
        // Only buildings that actually lose HP need a record. Retain the intact
        // value across vacancies and changes of occupant without retaining the map.
        private sealed class Integrity
        {
            internal float Maximum;
            internal PersistentID Source=PersistentID.None;
        }
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<MapBuilding,Integrity> health=
            new System.Runtime.CompilerServices.ConditionalWeakTable<MapBuilding,Integrity>();
        private static Integrity NewHealth(MapBuilding _) => new Integrity();

        // Debris is already calculated after structural protection. A direct hit
        // on a person still follows the separate, ordinary indoor damage rule.
        [ThreadStatic] internal static UnitPart DebrisRecipient;
        internal static float Injury(float fraction, float roll)
        {
            if(!(fraction>0f)||float.IsInfinity(fraction)||roll<0f||roll>=fraction)return 0f;
            return UnityEngine.Mathf.Min(75f,100f*fraction);
        }
        internal static float CollapseDamage(float roll) => UnityEngine.Mathf.Lerp(75f,150f,roll);

        private static void Prefix(MapBuilding __instance,MapBuildingSet ___buildingSet,
            float ___hitPoints,PersistentID __5,out float __state)
        {
            __state=float.NaN;
            if(___buildingSet==null||!___buildingSet.IsServer||!(___hitPoints>=0f))return;
            __state=___hitPoints;
            // Destruct can run synchronously inside TakeDamage, before its postfix.
            if(UrbanShelter.HasReservation(__instance))
                health.GetValue(__instance,NewHealth).Source=__5;
        }

        private static void Postfix(MapBuilding __instance,float ___hitPoints,float __state,PersistentID __5)
        {
            // The game calls DestroyBuilding only below zero. The fatal hit has
            // exactly one consequence for occupants, in Destruct below.
            if(!(__state>___hitPoints)||!(___hitPoints>=0f))return;
            var record=health.GetValue(__instance,NewHealth);
            record.Maximum=UnityEngine.Mathf.Max(record.Maximum,__state);
            float fraction=(__state-___hitPoints)/record.Maximum;
            UrbanShelter.StructuralHit(__instance,false,fraction,__5);
        }

        internal static void Collapse(MapBuilding building,float hp)
        {
            var dealer=hp<0f&&health.TryGetValue(building,out var record)?record.Source:PersistentID.None;
            health.Remove(building);
            UrbanShelter.StructuralHit(building,true,1f,dealer);
        }
    }

    // Only the native destruction event counts. Streamed-out buildings, squad
    // movement, scene shutdown, and disabled shelter settings are harmless.
    [HarmonyPatch(typeof(MapBuilding),"Destruct")]
    internal static class UrbanBuildingCollapse
    {
        private static void Prefix(MapBuilding __instance,float ___hitPoints)
        {
            if(UrbanShelter.HasReservation(__instance))
                UrbanBuildingHits.Collapse(__instance,___hitPoints);
        }
    }

    internal static partial class UrbanShelter
    {
        internal static bool HasReservation(MapBuilding building)=>occupants.ContainsKey(building);

        internal static bool UnderRoof(Squad s,int index)
        {
            if(!Alive(s,index))return false;
            if(Inside(s,index))return true;
            var c=s.Passage;
            if(c==null||(c.Mask&(1<<index))==0)return false;
            var foot=s.Members[index].Part.transform.position;
            // A transfer across the room to another wall has a different exit
            // plane. In that case consult the actual roof above the walker.
            if(c.TranslateTogether||c.Windows.Outward.sqrMagnitude<.8f)
                return c.Building&&RoomShell(c.Building,foot)!=null;
            return UnityEngine.Vector3.Dot(foot-c.Center.ToLocalPosition(),c.Windows.Outward)<0f;
        }

        internal static void StructuralHit(MapBuilding building,bool collapsed,float fraction,PersistentID dealer)
        {
            if(!occupants.TryGetValue(building,out var s)||s==null||!s.Server||!s.Initialized||
                s.Vehicle==null||s.Vehicle.disabled||s.Mode!=SquadMode.Ground)return;
            if(approaches.TryGetValue(s,out var a)&&a.Building==building)
            {
                if(collapsed)CancelApproach(s);
                return;
            }
            if(s.ShelterBuilding!=building&&s.Passage?.Building!=building)return;
            if(collapsed)occupants.Remove(building);
            int exposed=0,hurt=0;
            for(int i=0;i<s.Members.Length;i++)
            {
                if(!UnderRoof(s,i))continue;
                exposed++;
                var roll=UnityEngine.Random.value;
                var damage=collapsed?UrbanBuildingHits.CollapseDamage(roll):UrbanBuildingHits.Injury(fraction,roll);
                if(!(damage>0f))continue;
                var part=s.Members[i].Part;
                var previous=UrbanBuildingHits.DebrisRecipient;
                try
                {
                    UrbanBuildingHits.DebrisRecipient=part;
                    part.TakeDamage(0f,0f,0f,0f,damage,dealer);
                    hurt++;
                }
                finally{UrbanBuildingHits.DebrisRecipient=previous;}
            }
            if(hurt>0)SquadNet.Dirty=true;
            if(!collapsed)return;
            // Drop protection and keep survivors at their actual feet. Reusing
            // ShelterOutside here would warp them back to the approach queue.
            s.ExitBlocked=false;s.ExitBlockedSince=0;s.NextExitProbe=0;
            s.ShelterWindows?.Dispose();s.ShelterWindows=null;
            s.ShelterSlots=s.ShelterOutside=null;s.ShelterInsideMask=0;s.ShelterCoverPoses=null;
            s.CombatShelter=false;
            CombatSafety.ReleaseTriggers(s);
            for(int i=0;i<s.Members.Length;i++)
                if(Alive(s,i))MemberNavigation.Reseed(s,i,s.Members[i].Part.transform.position);
            InfantryDiagnostics.Event("city_collapse",s,building.name+" inside="+exposed+" hurt="+hurt+" alive="+s.AliveCount);
            FinishExit(s);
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
