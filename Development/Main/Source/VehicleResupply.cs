using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        // Manual fire calls Weapon.Fire directly. Stock WeaponStation.Fire is
        // normally responsible for requesting a reload after that call. Rejoin
        // that path without simulating another shot or editing the magazine.
        static void ServiceManualWeapons(Station seat,Mount fired=null)
        {
            if(seat.Door||(!seat.Weapons&&!seat.Helm)||seat.Mounts.Length==0)return;
            var vehicle=seat.Ground;
            if(!vehicle||!vehicle.IsServer||vehicle.disabled||vehicle.HasRequestedRearm)return;
            var clock=seat.Mounts[0];
            if(fired==null&&Time.time<clock.NextServiceCheck)return;
            clock.NextServiceCheck=Time.time+1f;
            if(!vehicle.NetworkHQ||vehicle.IsSlung())return;
            var controller=vehicle.NetworkHQ.RearmMissionController;
            if(!controller||!controller.IsServer)return;
            bool need=false,low=false;
            foreach(var mount in seat.Mounts)
            {
                var store=mount.Weapon;
                var rack=mount.Rack;
                if(!store||!store.info||!(store.info.massPerRound>0)||store.info.nuclear||store.info.cargo||
                    rack==null||rack.OwnerUnit!=vehicle||!vehicle.weaponStations.Contains(rack))continue;
                bool mlrs=vehicle.definition&&vehicle.definition.jsonKey=="Truck2-MLRS"&&mount.Missile;
                if(!store.Rearmable&&!mlrs)continue;
                int capacity=store.GetFullAmmo(),total=store.GetAmmoTotal();
                if(capacity<=0||total<0||total>=capacity)continue;
                // Keep native transport dispatch and service displays aware
                // of the missing rounds even after a manual launch or handover.
                rack.AccountAmmo();
                need=true;
                if(total==0||total<capacity*Mathf.Clamp01(store.RequestRearmLevel))low=true;
            }
            // Do not divert a logistics vehicle for a mostly full magazine.
            // A stopped crew next to a rearmer can still top up at any level.
            if(need&&(low||controller.TryGetRearmer(vehicle,out _)))vehicle.RequestRearm();
        }

        // The native station divides delivered ammunition evenly across
        // launchers and drops the remainder. A partial pallet can therefore
        // lose every rocket when fewer shots arrive than there are launchers.
        // Allocate only paid rounds, keeping native launcher timers and RPCs.
        [HarmonyPatch(typeof(WeaponStation),nameof(WeaponStation.Rearm))]
        static class MlrsTubeDistribution
        {
            static bool Prefix(WeaponStation __instance,int __0)
            {
                var v=__instance.OwnerUnit as GroundVehicle;
                var banks=__instance.Weapons;
                if(__0<=0||!v||!v.definition||v.definition.jsonKey!="Truck2-MLRS"||
                   banks==null||banks.Count<2)return true;
                foreach(var bank in banks)
                    if(!(bank is MissileLauncher)||!bank||bank.attachedUnit!=v||!bank.info)return true;
                int remaining=__0;
                foreach(var bank in banks)
                {
                    int n=Mathf.Min(remaining,bank.GetFullAmmo()-bank.GetAmmoTotal());
                    if(n<=0)continue;
                    bank.Rearm(n,__instance);
                    remaining-=n;
                    if(remaining==0)break;
                }
                __instance.AccountAmmo();
                __instance.Updated();
                return false;
            }
        }
    }
}
