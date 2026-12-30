using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
namespace NOInfantry.Squads
{
    // Native UnitDebug runs synchronously inside SetFollowingUnit, before the
    // orbit camera binds. A weapon-row overflow aborts BOTH operations.
    [HarmonyPatch(typeof(UnitDebug),"UpdateWeaponDisplay")]
    internal static class InfantrySpectatorWeapons
    {
        internal static bool Enabled=true;
        private static bool Prefix(UnitDebug __instance,Unit __0)
        {
            if(!Enabled||__0==null||__0.GetComponent<Squad>()==null)return true;
            var rows=F.Get<Array>(__instance,"weaponStationDisplays");
            var infos=F.Get<List<WeaponInfo>>(__instance,"weaponInfoToShow");infos.Clear();
            foreach(var row in rows)AccessTools.Method(row.GetType(),"Hide").Invoke(row,null);
            var groups=__0.weaponStations.Where(w=>w!=null&&w.WeaponInfo!=null)
                .GroupBy(w=>w.WeaponInfo.weaponName).OrderBy(g=>g.Key).Take(rows.Length).ToArray();
            Faction faction;GameManager.GetLocalFaction(out faction);
            bool visible=faction==null||__0.HQ.Value!=null&&faction==((FactionHQ)__0.HQ.Value).faction;
            F.Get<GameObject>(__instance,"weaponStationsPanel").SetActive(visible&&!PlayerSettings.cinematicMode);
            for(int i=0;i<groups.Length;i++)
            {
                var row=rows.GetValue(i);var info=groups[i].First().WeaponInfo;infos.Add(info);
                AccessTools.Method(row.GetType(),"Show").Invoke(row,new object[]{__0,info});
                // Preserve native text and callbacks, aggregate same-name guns
                // even though their immutable metadata are separate instances.
                var stations=F.Get<List<WeaponStation>>(row,"weaponStations");
                var callback=(Action)Delegate.CreateDelegate(typeof(Action),row,AccessTools.Method(row.GetType(),"WeaponStationDebug_OnFired"));
                foreach(var station in groups[i])if(!stations.Contains(station)){stations.Add(station);station.OnUpdated+=callback;}
                AccessTools.Method(row.GetType(),"UpdateText").Invoke(row,null);
            }
            return false;
        }
    }
    [HarmonyPatch(typeof(CameraStateManager),"SetFollowingUnit")]
    internal static class InfantrySpectatorBounds
    {
        private static void Prefix(Unit __0)
        {
            var s=__0==null?null:__0.GetComponent<Squad>();if(s==null||!s.Initialized)return;
            float radius=2f;
            foreach(var m in s.Members)if(!m.Model.Dead&&m.Part.hitPoints>0)
                radius=Mathf.Max(radius,Vector3.Distance(m.Part.transform.position,s.transform.position)+1f);
            s.Vehicle.maxRadius=Mathf.Clamp(radius,2f,40f);
        }
    }
}
