using System.Collections.Generic;using System.Linq;using UnityEngine;
namespace NOInfantry.Squads {
internal static class CargoSelectionRefresh {
static readonly HashSet<Aircraft> pending=new HashSet<Aircraft>();
internal static void Reset(){pending.Clear();}
internal static void Request(Aircraft a){if(a!=null)pending.Add(a);}
internal static void Tick(){if(pending.Count==0)return;foreach(var a in pending.ToArray()){pending.Remove(a);if(a==null||a.disabled||a.weaponManager==null)continue;Refresh(a);}}
internal static void Refresh(Aircraft a){
 var current=F.Get<WeaponStation>(a.weaponManager,"currentWeaponStation");
 // Classify the station independently of its exhausted native mount index.
 bool cargoSelected=MenuFlightSafety.CargoStation(current);
 if(cargoSelected)MenuFlightSafety.ArmFor(a);
 foreach(var s in a.weaponStations){if(!s.Weapons.Any(w=>w is MountedUnit||w is RecoveredCargo||w is RescuedPilotCargo||w is FieldCargoWeapon))continue;s.AssessAmmo();var available=s.Weapons.Where(w=>w!=null&&w.GetAmmoTotal()>0&&w.gameObject.activeInHierarchy).ToArray();if(available.Length>0){int prior=F.Get<int>(s,"weaponIndex");var chosen=prior>=0&&prior<s.Weapons.Count&&available.Contains(s.Weapons[prior])?s.Weapons[prior]:available[0];int index=s.Weapons.IndexOf(chosen);F.Set(s,"weaponIndex",index);s.WeaponInfo=chosen.info;}s.SalvoInProgress=false;s.AccountAmmo();s.Updated();}
 // Keep an empty cargo station selected instead of automatically switching to
 // missiles. Remaining cargo may still be released on the same held gesture.
 if(current==null||current.GetAmmoTotal()==0){var next=cargoSelected?a.weaponStations.FirstOrDefault(s=>MenuFlightSafety.CargoStation(s)&&s.GetAmmoTotal()>0):a.weaponStations.FirstOrDefault(s=>s.GetAmmoTotal()>0);if(next!=null&&next!=current)a.weaponManager.SetActiveStation(next.Number);}
 F.Get<System.Action>(a.weaponManager,"OnWeaponsLoaded")?.Invoke();
}
}}
