using System.Collections.Generic;using System.Linq;using UnityEngine;
using HarmonyLib;
using NuclearOption.SavedMission;
namespace NOInfantry.Squads {
// A custom bay is an editable container in the loadout screen. An unused
// container has no payload to select in flight. Leave the saved mount and
// all of its hardpoint indices intact for the next edit, rearm or MP spawn.
[HarmonyPatch(typeof(WeaponManager),"LoadHardpointSet")]
internal static class EmptyCustomCargo {
 static void Prefix(Aircraft ___aircraft,ref Loadout.Mount __1){
    if(__1.MountType!=MountType.Cargo||__1.CargoLoad?.CarriedUnits?.Count>0)return;
    var a=___aircraft;
    if(a!=null && !InfantryCargoPanel.Editing(a) && (a.networked||a.NetId!=0||a.persistentID.IsValid||a.IsServer) &&
       Transport.Supported(a.definition))__1=default;
 }
}
// After a drop keep the native station number stable for RPCs and the held
// trigger guard, but clear its label on both the 2D and physical displays.
[HarmonyPatch(typeof(CombatHUD),"ShowWeaponStation")]
internal static class SpentCargoReadout {
 internal static bool Empty(WeaponStation station){
    if(station==null||!station.Cargo||station.GetAmmoTotal()!=0)return false;
    foreach(var w in station.Weapons)if(w is UnitCargo||w is RecoveredCargo)return true;
    return false;
 }
 static void Prefix(ref WeaponStation __0){if(Empty(__0))__0=null;}
}
internal static class CargoSelectionRefresh {
static readonly HashSet<Aircraft> pending=new HashSet<Aircraft>();
internal static void Reset(){pending.Clear();}
internal static void Request(Aircraft a){if(a!=null)pending.Add(a);}
// SetActiveStation alone only updates the manager. The native next/previous
// controls also update CombatHUD and tell the other cockpit displays.
static void Select(Aircraft a,WeaponStation station){
 var manager=a.weaponManager;
 manager.SetActiveStation(station.Number);
 var hud=CombatHUD.i;
 if(hud!=null&&F.Get<Aircraft>(hud,"aircraft")==a)hud.ShowWeaponStation(station);
 F.Get<System.Action>(manager,"OnStationChanged")?.Invoke();
}
internal static void Boarded(Aircraft a,WeaponStation station){
 var manager=a.weaponManager;
 var current=F.Get<WeaponStation>(manager,"currentWeaponStation");
 if(current==null||!a.weaponStations.Contains(current)||
     MenuFlightSafety.CargoStation(current)&&current.GetAmmoTotal()==0)
     Select(a,station);
 F.Get<System.Action>(manager,"OnWeaponsLoaded")?.Invoke();
}
internal static void Tick(){if(pending.Count==0)return;foreach(var a in pending.ToArray()){pending.Remove(a);if(a==null||a.disabled||a.weaponManager==null)continue;Refresh(a);}}
internal static void Refresh(Aircraft a){
 var current=F.Get<WeaponStation>(a.weaponManager,"currentWeaponStation");
 // Classify the station independently of its exhausted native mount index.
 bool cargoSelected=MenuFlightSafety.CargoStation(current);
 if(cargoSelected)MenuFlightSafety.ArmFor(a);
 foreach(var s in a.weaponStations){if(!s.Weapons.Any(w=>w is MountedUnit||w is UnitCargo||w is RecoveredCargo||w is RescuedPilotCargo||w is FieldCargoWeapon))continue;s.AssessAmmo();var available=s.Weapons.Where(w=>w!=null&&w.GetAmmoTotal()>0&&w.gameObject.activeInHierarchy).ToArray();if(available.Length>0){int prior=F.Get<int>(s,"weaponIndex");var chosen=prior>=0&&prior<s.Weapons.Count&&available.Contains(s.Weapons[prior])?s.Weapons[prior]:available[0];int index=s.Weapons.IndexOf(chosen);F.Set(s,"weaponIndex",index);s.WeaponInfo=chosen.info;}s.SalvoInProgress=false;s.AccountAmmo();s.Updated();}
 // Keep an empty cargo station selected instead of automatically switching to
 // missiles. Remaining cargo may still be released on the same held gesture.
 if(current==null||current.GetAmmoTotal()==0){
    var next=cargoSelected?a.weaponStations.FirstOrDefault(s=>MenuFlightSafety.CargoStation(s)&&s.GetAmmoTotal()>0):a.weaponStations.FirstOrDefault(s=>s.GetAmmoTotal()>0);
    if(next!=null&&next!=current)Select(a,next);
    else if(SpentCargoReadout.Empty(current)&&CombatHUD.i!=null&&F.Get<Aircraft>(CombatHUD.i,"aircraft")==a
        &&F.Get<WeaponStation>(CombatHUD.i,"currentWeaponStation")==current)CombatHUD.i.ShowWeaponStation(null);
 }
 F.Get<System.Action>(a.weaponManager,"OnWeaponsLoaded")?.Invoke();
}
}}
