using System.Collections.Generic;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Keep real mortar shell inventory visible to Nuclear Option's native
    // station / supply-truck system. Do not hand out shells: only native rearm
    // is allowed to increase the underlying Gun magazine reserve.
    internal static class MortarSupply
    {
        private sealed class Snapshot
        {
            internal int Rounds;
            internal float NextPoll;
        }
        private static readonly Dictionary<Gun,Snapshot> previous=new Dictionary<Gun,Snapshot>();
        internal static void Reset(){previous.Clear();}
        internal static void Tick(Squad squad)
        {
            if(squad==null||!squad.Server||!squad.Initialized||squad.Mode!=SquadMode.Ground||squad.Vehicle.disabled)return;
            foreach(var member in squad.Members)
            {
                if(member==null||member.Role!=Role.Mortar||member.Model.Dead||member.Part.hitPoints<=0)continue;
                var gun=member.Weapon as Gun;
                if(gun==null)continue;
                Snapshot s;
                if(!previous.TryGetValue(gun,out s))previous[gun]=s=new Snapshot{Rounds=-1};
                if(Time.time<s.NextPoll)continue;
                s.NextPoll=Time.time+0.75f;
                // Disabled stowed guns do not refresh Weapon.ammo every frame.
                // They still need an accurate native station inventory so a
                // supply request can be recognized and the amount delivered
                // by the game remains finite.
                // Use the same inventory calculation as every other gun.
                // The reserved shell is still carried during reload; the old
                // duplicate calculation temporarily removed it from logistics.
                int actual=SquadSupply.GunAmmo(gun);
                int old=s.Rounds;
                // Prefer real loaded+reserve magazines; unlike generic rearm
                // scripts, never reset ammunition to full when supply is absent.
                if(gun.ammo!=actual)gun.ammo=actual;
                if(actual==old)continue;
                s.Rounds=actual;
                if(old>=0&&actual>old)CombatIdleBudget.WakeNow(squad);
                var stations=F.Get<WeaponStation[]>(member.Turret,"weaponStations");
                if(stations==null||stations.Length==0||stations[0]==null)continue;
                var station=stations[0];
                if(!station.Weapons.Contains(gun))
                {
                    if(Plugin.MortarDebug.Value)Plugin.Log.LogWarning("Mortar supply: native station does not contain this mortar Gun; logistics may not see it.");
                    continue;
                }
                station.AssessAmmo();
                station.AccountAmmo();
                station.Updated();
                SquadNet.Dirty=true;
                if(Plugin.MortarDebug.Value)
                    Plugin.Log.LogInfo("Mortar supply inventory ["+squad.Vehicle.persistentID.Id+"]: "+old+" -> "+actual+" shells (native rearm only)");
            }
        }
    }

    // Native Gun.Rearm folds the already-loaded shell into the reserve count.
    // For these single-shell mortars that duplicates one round on every partial
    // refill. Let the native supply/RPC/station flow run, then reconcile only
    // our infantry inventory to the exact delivered amount.
    [HarmonyLib.HarmonyPatch(typeof(Gun),"Rearm")]
    internal static class MortarRearmInventory
    {
        private static bool IsOwned(Gun gun)
        {
            var s=gun.attachedUnit==null?null:gun.attachedUnit.GetComponent<Squad>();
            if(s==null||s.Members==null)return false;
            foreach(var m in s.Members)if(m!=null&&(m.Weapon==gun||m.Secondary==gun))return true;
            return false;
        }
        private static void Prefix(Gun __instance,int __0,out int __state)
        {
            __state=-1;if(!IsOwned(__instance))return;
            int total=SquadSupply.GunAmmo(__instance);
            __state=Mathf.Clamp(total+Mathf.Max(0,__0),0,__instance.GetFullAmmo());
        }
        private static void Postfix(Gun __instance,int __state)
        {
            if(__state<0)return;
            int cap=Mathf.Max(1,F.Get<int>(__instance,"magazineCapacity"));int loaded=__state==0?0:(__state-1)%cap+1;
            F.Set(__instance,"bulletsLoaded",loaded);F.Set(__instance,"magazines",(__state-loaded)/cap);
            F.Set(__instance,"timeUntilReload",0f);__instance.ammo=__state;
            var s=__instance.attachedUnit.GetComponent<Squad>();CombatIdleBudget.WakeNow(s);SquadNet.Dirty=true;
        }
    }
}
