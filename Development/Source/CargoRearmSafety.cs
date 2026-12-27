using System.Linq;using HarmonyLib;using NuclearOption.SavedMission;
namespace NOInfantry.Squads {
internal static class CargoRearmSafety {
internal static bool HasPassengers(Aircraft a){return a!=null&&!a.disabled&&a.persistentID.IsValid&&(FieldCabin.HasLoad(a)||CSAR.Count(a)>0||Squad.Live.Any(s=>s!=null&&!s.Vehicle.disabled&&s.CarrierId==a.persistentID.Id&&(s.Mode==SquadMode.Carried||s.Mode==SquadMode.Boarding||s.Mode==SquadMode.Deploying&&s.Deployment!=null&&!s.Deployment.AirframeClear||s.Mode==SquadMode.Paradropping&&s.Flight!=null&&(s.Flight.Waiting>0||s.Flight.Roping>0))));}
internal static bool Blocked(Aircraft a,Loadout proposed){return a!=null&&Transport.Supported(a.definition)&&HasPassengers(a)&&(CargoBayOccupancy.ForLoadout(a)!=CargoBayOccupancy.ForLoadout(a,proposed)||a.loadout!=null&&proposed!=null&&!a.loadout.SameManifest(proposed));}
internal const string Reason="Unload or finish deploying embarked infantry, pilots and emplacements before changing the aircraft weapon/cargo loadout. Existing passengers and native cargo were kept.";
}
// Block before native preview/rearm updates replace the old loadout or spawn
// new weapons. Restore dropdowns so the visible selection matches retained state.
[HarmonyPatch(typeof(LoadoutSelector),"UpdateWeapons")]
internal static class InfantryRearmMenuGuard {
static bool Prefix(LoadoutSelector __instance){var a=F.Get<Aircraft>(__instance,"aircraft");if(a==null)return true;var proposed=(Loadout)AccessTools.Method(typeof(LoadoutSelector),"GenerateLoadoutFromDropdowns").Invoke(__instance,null);if(!CargoRearmSafety.Blocked(a,proposed))return true;
var rows=F.Get<System.Collections.Generic.List<WeaponSelector>>(__instance,"weaponSelectors");foreach(var row in rows){int i=System.Array.IndexOf(a.weaponManager.hardpointSets,F.Get<HardpointSet>(row,"hardpointSet"));if(i>=0&&i<a.loadout.WeaponSlots().Count)row.SetValue(a.loadout.WeaponSlots()[i]);}
var panel=__instance.GetComponent<InfantryCargoPanel>();if(panel!=null){F.Set(panel,"notice",CargoRearmSafety.Reason);AccessTools.Method(typeof(InfantryCargoPanel),"RefreshView").Invoke(panel,null);}TransportUI.Notice(CargoRearmSafety.Reason);return false;}
}
// Native programmatic rearm also passes this generated property setter. Keep
// the authoritative server's old loadout intact if an occupied bay would change.
[HarmonyPatch(typeof(Aircraft),"set_Networkloadout")]
internal static class InfantryRearmStateGuard {
static bool Prefix(Aircraft __instance,Loadout __0){if(!__instance.IsServer||!CargoRearmSafety.Blocked(__instance,__0))return true;TransportUI.NoticeFor(__instance,CargoRearmSafety.Reason);Plugin.Log.LogWarning(CargoRearmSafety.Reason);return false;}
}
}

namespace NOInfantry.Squads {
[HarmonyLib.HarmonyPatch(typeof(WeaponManager),"SpawnWeapons")]
internal static class InfantryOccupiedSpawnGuard {
    static bool Prefix(Aircraft ___aircraft)
    {
        var a=___aircraft;
        // A late join can see the live recovered squad before the native
        // stations. Its first SpawnWeapons is replication, not a local rearm.
        // On the server and in the loadout editor retain all existing guards.
        if(a==null||TransportSession.Replica(a)||!Transport.Supported(a.definition)||
            !CargoRearmSafety.HasPassengers(a))return true;
        TransportUI.NoticeFor(a,CargoRearmSafety.Reason);
        Plugin.Log.LogWarning("Preserved existing weapon/cargo objects instead of respawning a manifest with embarked survivors.");
        return false;
    }
}}
