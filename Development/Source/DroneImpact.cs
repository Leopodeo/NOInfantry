using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class DroneImpact
    {
        internal static MissileDefinition Native;
        private static readonly System.Reflection.MethodInfo detonate=AccessTools.Method(typeof(Missile),"Detonate");

        internal static void Install(Encyclopedia e)
        {
            Native=e.missiles.FirstOrDefault(d=>d!=null&&d.jsonKey=="AGM_heavy");
        }

        private static void BindNativeCredit(DroneFlight drone,Aircraft owner)
        {
            // Score ownership lives on the native damage record. The drone
            // stays uncrewed so it never takes over the pilot's active aircraft.
            if(!owner.IsServer||!owner.persistentID.IsValid)return;
            if(!UnitRegistry.TryGetPersistentUnit(owner.persistentID,out var record))
            {
                record=new PersistentUnit(owner,owner.persistentID);
                UnitRegistry.persistentUnitLookup[owner.persistentID]=record;
            }
            var pilot=drone.LaunchPilot;
            record.player=pilot!=null&&pilot.HQ==drone.HQ?pilot:null;
        }

        [HarmonyPatch(typeof(UnitPart),nameof(UnitPart.TakeDamage))]
        private static class DroneBlastDamage
        {
            private static bool Prefix(UnitPart __instance,PersistentID __5)
            {
                if(!ReconDroneAirframe.Is(__instance.parentUnit)||!__5.IsValid)return true;
                if(__5.TryGetUnit(out var source)&&ReconDroneAirframe.Is(source))return false;
                // A blast can resolve after the striking drone has been retired.
                return !UnitRegistry.TryGetPersistentUnit(__5,out var record)||record==null||
                    F.Get<UnitDefinition>(record,"definition")?.jsonKey!=ReconDroneAirframe.Key;
            }
        }

        internal static void Explode(DroneFlight drone,Unit target,RaycastHit hit)
        {
            var owner=drone.Airframe.Aircraft;
            BindNativeCredit(drone,owner);
            if(Native==null||Spawner.i==null||detonate==null)return;
            var impact=Spawner.i.SpawnMissile(Native,hit.point,Quaternion.LookRotation(drone.Direction),Vector3.zero,target,owner);
            if(impact==null)return;
            // Use the original game's yield, effect, damage and replicated explosion.
            impact.Arm();
            detonate.Invoke(impact,new object[]{hit.normal,true,hit.collider.gameObject.layer==PhysicsLayers.Statics});
        }
    }
}
