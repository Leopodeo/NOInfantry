using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsRecoilless
    {
        static VehicleDefinition Mobile=>TeamIndex>=0&&TeamIndex<Catalog.Definitions.Count?
            Catalog.Definitions[TeamIndex]:null;

        // The core concatenates all ordinary mounts with all parachute mounts.
        // Simply appending a team would change every existing chute option ID.
        // Yield our two mounts after all pre-existing options everywhere the
        // core builds a manifest, including compact bays and additional rows.
        [HarmonyPostfix,HarmonyPatch(typeof(Catalog),"get_InfantryMounts")]
        static void CargoOrder(ref IEnumerable<WeaponMount> __result)
        {
            if(TeamIndex<0||TeamIndex>=Catalog.CargoMounts.Count)return;
            __result=Tail(__result,Catalog.MountFor(TeamIndex,false),Catalog.MountFor(TeamIndex,true));
        }
        static IEnumerable<WeaponMount> Tail(IEnumerable<WeaponMount> mounts,WeaponMount plain,WeaponMount drop)
        {
            foreach(var m in mounts)if(m!=plain&&m!=drop)yield return m;
            if(plain)yield return plain;
            if(drop&&drop!=plain)yield return drop;
        }

        // The native value sort is unstable for equal-priced vehicles. Let it
        // sort the exact original roster first, then append the two VCS rows.
        [HarmonyPatch(typeof(Encyclopedia),"SortByValue")]
        static class StockSort
        {
            static void Prefix(Encyclopedia __instance,out byte __state)
            {
                __state=0;
                if(Mobile&&__instance.vehicles.Remove(Mobile))__state|=1;
                if(Emplacement&&__instance.vehicles.Remove(Emplacement))__state|=2;
            }
            static void Finalizer(Encyclopedia __instance,byte __state)
            {
                if((__state&1)!=0)__instance.vehicles.Add(Mobile);
                if((__state&2)!=0)__instance.vehicles.Add(Emplacement);
            }
        }

        // Nuclear Option serializes a flat definition index in addition to
        // Mirage prefab hashes. Leave the established aircraft, vehicles,
        // missiles, buildings, factions and stores on their original indices.
        // Re-run this stable partition whenever the encyclopedia is reloaded.
        [HarmonyPostfix,HarmonyPatch(typeof(Encyclopedia),"AfterLoad",new Type[0]),HarmonyPriority(Priority.First)]
        static void Index(Encyclopedia __instance)
        {
            if(!Mobile||!Emplacement||!Round||TeamIndex>=Catalog.CargoMounts.Count)return;
            var ids=__instance.IndexLookup;
            if(ids==null||ids.Count==0)return;
            var standard=Catalog.MountFor(TeamIndex,false);
            var airborne=Catalog.MountFor(TeamIndex,true);
            var tail=new List<INetworkDefinition>(5);
            int next=0;
            for(int i=0;i<ids.Count;i++)
            {
                var id=ids[i];
                if(ReferenceEquals(id,Mobile)||ReferenceEquals(id,Emplacement)||ReferenceEquals(id,Round)||
                    ReferenceEquals(id,standard)||ReferenceEquals(id,airborne))
                {tail.Add(id);continue;}
                if(next!=i){ids[next]=id;id.LookupIndex=next;}
                ++next;
            }
            foreach(var id in tail){ids[next]=id;id.LookupIndex=next++;}
            if(__instance.missiles.Remove(Round))__instance.missiles.Add(Round);
            // RHIB and drone installers append their cargo after infantry.
            // Keep those established option numbers in each aircraft too.
            void Last(List<WeaponMount> mounts)
            {
                if(mounts==null)return;
                if(mounts.Remove(standard))mounts.Add(standard);
                if(airborne!=standard&&mounts.Remove(airborne))mounts.Add(airborne);
            }
            Last(__instance.weaponMounts);
            foreach(var d in __instance.aircraft)
            {
                if(!d||!d.unitPrefab||!d.unitPrefab.TryGetComponent<Aircraft>(out var a)||
                    !a.weaponManager||a.weaponManager.hardpointSets==null)continue;
                foreach(var set in a.weaponManager.hardpointSets)Last(set?.weaponOptions);
            }
        }

        // Gun.SpawnBullet delegates a guidedProjectile to the authoritative
        // Spawner but can still fall through to BulletSim on a remote peer.
        // The native missile replica already supplies this round's body, hit
        // and detonation. Retain the normal gun's audio and flash callbacks.
        [HarmonyPrefix,HarmonyPatch(typeof(BulletSim),"AddBullet")]
        static bool SingleReplica(Gun ___gun)
        {
            if(!___gun||!___gun.info||___gun.info.shortName!=AmmoName||!Round)return true;
            return !___gun.attachedUnit||___gun.attachedUnit.IsServer||
                F.Get<MissileDefinition>(___gun,"guidedProjectile")!=Round;
        }
    }
}
