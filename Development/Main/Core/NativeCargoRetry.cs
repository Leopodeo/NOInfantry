using System.Collections.Generic;
using UnityEngine;

namespace NOInfantry.Squads
{
    // A rejected native cargo trigger must not permanently consume a one-shot
    // station. Only track specific refused infantry weapons; never rearm a spent
    // cargo or mutate normal aircraft weapons.
    internal static class NativeCargoRetry
    {
        private sealed class Pending {internal Aircraft Aircraft; internal float LastCheck;}
        private static readonly Dictionary<MountedUnit,Pending> pending=new Dictionary<MountedUnit,Pending>();
        internal static void Reset(){pending.Clear();}
        internal static void Block(MountedUnit cargo,Aircraft carrier,string reason)
        {
            if(cargo==null||carrier==null||cargo.ammo<=0)return;
            if(!pending.ContainsKey(cargo))
                Plugin.Log.LogInfo("Infantry native cargo release refused (retry preserved): "+reason);
            pending[cargo]=new Pending{Aircraft=carrier};
        }
        internal static void RecoverFailedRail(MountedUnit cargo,Aircraft carrier,string reason)
        {
            if(cargo==null||carrier==null)return;
            // Native Fire may already have set fired=true before RailLaunch.
            // Restore only the one existing cargo, not a fresh replacement.
            if(cargo.ammo<=0)cargo.ammo=1;
            F.Set(cargo,"fired",false);
            Block(cargo,carrier,reason);
            NotifyStation(cargo);
        }
        private static void NotifyStation(MountedUnit cargo)
        {
            var station=F.Get<WeaponStation>(cargo,"weaponStation");
            if(station==null)return;
            int index=F.Get<int>(station,"weaponIndex");
            if(index>=station.Weapons.Count||index<0||station.Weapons[index]==null||station.Weapons[index].ammo<=0)
            {int next=station.Weapons.FindIndex(w=>w!=null&&w.ammo>0);if(next>=0){F.Set(station,"weaponIndex",next);station.WeaponInfo=station.Weapons[next].info;}}
            station.SalvoInProgress=false;station.AccountAmmo();station.Updated();
        }
        internal static void Tick()
        {
            if(pending.Count==0)return;
            var stale=new List<MountedUnit>();
            foreach(var pair in pending)
            {
                var cargo=pair.Key;var state=pair.Value;
                if(cargo==null||cargo.gameObject==null||!cargo.gameObject.activeSelf||
                   cargo.ammo<=0||state.Aircraft==null||state.Aircraft.disabled)
                {stale.Add(cargo);continue;}
                if(Time.unscaledTime-state.LastCheck<.25f)continue;
                state.LastCheck=Time.unscaledTime;
                // A pilot can retry with the SAME native cargo selector after
                // stopping on the ground or climbing into a safe airdrop zone.
                if(!Transport.GroundSafe(state.Aircraft)&&!Transport.DropSafe(state.Aircraft,cargo.definition.unitPrefab.GetComponent<Squad>().Spec)&&
                   !FastRope.Validate(state.Aircraft,out _))continue;
                if(F.Get<bool>(cargo,"fired"))F.Set(cargo,"fired",false);
                NotifyStation(cargo);
                Plugin.Log.LogInfo("Infantry native cargo ready for another deployment attempt after rejected release.");
                stale.Add(cargo);
            }
            foreach(var cargo in stale)pending.Remove(cargo);
        }
    }
}
