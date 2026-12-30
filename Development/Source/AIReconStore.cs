using System.Collections.Generic;
using NuclearOption.Networking;
using System.Linq;
using NuclearOption.SavedMission;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Attach to individual release stores only. Do not spend a twelve-drone cargo
    // pallet or interrupt another sortie to investigate a single sighting.
    internal sealed class AIReconStore : MonoBehaviour
    {
        internal ReconDroneRack Rack;
        private float retry;

        private void OnEnable()
        {
            Rack=GetComponent<ReconDroneRack>();
            DroneDispatch.Stores.Add(this);
        }
        private void OnDisable()=>DroneDispatch.Stores.Remove(this);

        internal static bool Autonomous(Aircraft a)
        {
            if(a==null||a.disabled||!a.IsServer||a.Player!=null||a.NetworkHQ==null||
                !Plugin.AllowAIReconDrones.Value||a.pilots==null||a.rb==null||a.IsLanded())return false;
            bool piloted=false;
            foreach(var pilot in a.pilots)
            {
                if(pilot==null)continue;
                if(F.Get<bool>(pilot,"playerControlled")||F.Get<Player>(pilot,"player")!=null)return false;
                if(pilot.isActiveAndEnabled)piloted=true;
            }
            return piloted;
        }

        internal static void Prepare(Aircraft a,Airbase origin,Loadout loadout)
        {
            if(a==null||a.Player!=null||loadout==null)return;
            var mounts=loadout.WeaponSlots();
            var sets=a.weaponManager?.hardpointSets;
            bool needs=Plugin.AllowAIReconDrones.Value && a.IsServer && !a.disabled && a.NetworkHQ!=null &&
                sets!=null && DroneDispatch.Demand(a.NetworkHQ,a.GlobalPosition());
            bool kept=false;
            for(int i=0;i<mounts.Count;i++)
            {
                var store=mounts[i];
                if(!ReconDroneRack.IsStore(store?.info))continue;
                if(!needs||kept||store==ReconDroneRack.PalletMount)mounts[i]=null;
                else kept=true;
            }
            if(!needs||kept||origin==null||origin.CurrentHQ!=a.NetworkHQ)return;
            // A spare compatible station is allowed. Preserve occupied pylons,
            // native stock restrictions, conflict rules and the faction budget.
            float available=a.NetworkHQ.factionFunds;
            int n=Mathf.Min(sets.Length,mounts.Count);
            for(int i=0;i<n;i++)
                if(mounts[i]!=null)available-=WeaponChecker.GetMountCost(mounts[i],sets[i]);
            var allowed=new List<WeaponMount>();
            for(int i=0;i<n;i++)
            {
                var set=sets[i];
                if(mounts[i]!=null||set?.weaponOptions==null||!WeaponChecker.MountAllowedConflict(set,loadout))continue;
                var choice=set.weaponOptions.FirstOrDefault(m=>m!=null&&(m==ReconDroneRack.Mount||m==ReconDroneRack.BayMount));
                if(choice==null||WeaponChecker.GetMountCost(choice,set)>available)continue;
                allowed.Clear();
                WeaponChecker.GetAvailableWeaponsNonAlloc(null,set,origin,a.NetworkHQ,false,allowed);
                if(!allowed.Contains(choice))continue;
                mounts[i]=choice;
                return;
            }
        }

        internal static void Consider(Aircraft a)
        {
            if(!Autonomous(a)||a.weaponStations==null||a.transform.up.y<.6f||a.radarAlt<50f)return;
            foreach(var station in a.weaponStations)
            {
                if(station?.Weapons==null||!ReconDroneRack.IsStore(station.WeaponInfo))continue;
                foreach(var weapon in station.Weapons)
                {
                    if(weapon is not ReconDroneRack rack || rack==null || rack.attachedUnit!=a ||
                        rack.ammo<=0||!rack.IsAttached()||rack.Style==DroneReleaseStyle.Pallet||
                        !rack.TryGetComponent<AIReconStore>(out var store)||Time.time<store.retry)continue;
                    var job=DroneDispatch.Reserve(a.NetworkHQ,a.GlobalPosition(),true,false);
                    if(job==null)return;
                    bool queued=rack.Style==DroneReleaseStyle.Bay
                        ?DroneRackRelease.QueueScout(a,station,rack,job)
                        :LaunchTube(a,station,rack,job);
                    store.retry=Time.time+(queued?12f:3f);
                    if(!queued)job.Release();
                    return;
                }
            }
        }

        private static bool LaunchTube(Aircraft a,WeaponStation station,ReconDroneRack rack,DroneAssignment job)
        {
            if(!rack.TryTubeExit(a,out var exit,out var direction)||
               !ReconDrones.Launch(a,exit,job.HQ,out _,tubeDirection:direction,assignment:job))return false;
            rack.Consume(a,station);
            return true;
        }
    }
}
