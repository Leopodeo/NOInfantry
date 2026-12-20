using System;
using System.IO;
using System.Linq;
using HarmonyLib;
using Cysharp.Threading.Tasks;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class CargoEmptyChecks070
    {
        private static WeaponStation combat;
        private static int launches;
        private static int hookDispatches;
        private static Rewired.Player input;
        private static bool held;
        private static bool FireInput(Rewired.Player __instance,string __0,ref bool __result)
        {if(__instance!=input||__0!="Fire")return true;__result=held;return false;}
        private static bool CountLaunch(WeaponStation __instance,bool __runOriginal)
        {if(__instance!=combat)return true;if(__runOriginal)launches++;return false;}
        private static bool CountHook(bool __runOriginal)
        {if(__runOriginal)hookDispatches++;return false;}
        private static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        private static void Record(string text)
        {File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"cargo070.txt"),text+"\n");Plugin.Log.LogInfo("CARGO070 "+text);}
        internal static async UniTask Run(Player player,FactionHQ own,float y)
        {
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"cargo070.txt"),"Native empty-cargo selector/held-fire dispatch regression. Terminal combat LaunchMount intercepted; no hardware or remote acceptance claim.\n");
            var def=Encyclopedia.i.aircraft.First(d=>d.unitName.Contains("Ibis"));
            var sets=def.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets;
            var patch=new Harmony("NOInfantry.Cargo070Fixture");
            patch.Patch(AccessTools.Method(typeof(WeaponStation),"LaunchMount"),prefix:new HarmonyMethod(typeof(CargoEmptyChecks070),nameof(CountLaunch)){priority=Priority.Last});
            patch.Patch(AccessTools.Method(typeof(SlingloadHook),nameof(SlingloadHook.Fire)),prefix:new HarmonyMethod(typeof(CargoEmptyChecks070),nameof(CountHook)){priority=Priority.Last});
            patch.Patch(AccessTools.Method(typeof(Rewired.Player),"GetButton",new[]{typeof(string)}),prefix:new HarmonyMethod(typeof(CargoEmptyChecks070),nameof(FireInput)));
            var pilotObject=new GameObject("Inactive cargo070 input owner");pilotObject.SetActive(false);
            var pilot=pilotObject.AddComponent<Pilot>();
            input=Rewired.ReInput.players.GetPlayer(0);
            var controls=new PilotPlayerState();F.Set(controls,"pilot",pilot);F.Set(controls,"player",input);F.Set(controls,"pilotStrength",0f);
            var unrelated=new PilotPlayerState();F.Set(unrelated,"player",input);F.Set(unrelated,"pilotStrength",0f);
            var nativeControls=AccessTools.Method(typeof(PilotPlayerState),"PlayerControls");
            try
            {
                for(int native=0;native<2;native++)
                {
                    var loadout=new Loadout();bool armed=false,stock=false,withHook=false;int infantry=0;
                    foreach(var set in sets)
                    {
                        WeaponMount mount=null;
                        if(!withHook)mount=set.weaponOptions.FirstOrDefault(w=>w?.info!=null&&w.info.sling);
                        if(mount!=null)withHook=true;
                        else if(!armed)
                        {
                            mount=set.weaponOptions.FirstOrDefault(w=>w!=null&&!w.Cargo&&w.info!=null&&w.info.missile);
                            armed=mount!=null;
                        }
                        if(mount==null&&native==0&&infantry<2&&CargoConfiguration.Extra(set)){mount=Catalog.CargoMounts[10];infantry++;}
                        if(mount==null&&native==1&&!stock) {mount=set.weaponOptions.FirstOrDefault(w=>w!=null&&!Catalog.CargoMounts.Contains(w)&&w.name.IndexOf("Munitions",StringComparison.OrdinalIgnoreCase)>=0);stock|=mount!=null;}
                        loadout.WeaponSlots().Add(mount);
                    }
                    Check(withHook&&armed&&(native==0?infantry==2:stock),"Missing native cargo, missile, or sling hook hardpoint setup");
                    var a=Spawner.i.SpawnAircraft(null,def.unitPrefab,loadout,1,default(LiveryKey),new Vector3(native*180,y+60,0).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,null,"Cargo070",1,1);
                    a.HQ.Value=own;UnitRegistry.persistentUnitLookup[a.persistentID]=new PersistentUnit(a,a.persistentID);
                    await UniTask.Delay(160);
                    try{a.weaponManager.InitializeWeaponManager();}catch(NullReferenceException e){if(!e.StackTrace.Contains("OrganizeWeaponStations"))throw;}
                    a.enabled=false;foreach(var part in a.GetAllParts())if(part?.rb!=null){part.rb.isKinematic=true;part.rb.useGravity=false;}
                    var manager=a.weaponManager;
                    combat=a.weaponStations.First(s=>s.WeaponInfo!=null&&s.WeaponInfo.missile&&!s.Cargo&&s.GetAmmoTotal()>0);
                    var cargoStation=a.weaponStations.First(s=>s.Weapons.Any(w=>w is MountedUnit));
                    var cargo=cargoStation.Weapons.OfType<MountedUnit>().First();
                    var hookStation=a.weaponStations.First(s=>s.Weapons.Any(w=>w is SlingloadHook));
                    var hook=hookStation.Weapons.OfType<SlingloadHook>().First();
                    AccessTools.Property(typeof(Player),"Aircraft").SetValue(player,a,null);
                    Check(MenuFlightSafety.Local(a),"Native local aircraft not associated");
                    F.Set(manager,"currentWeaponStation",cargoStation);
                    // Reproduce the exact exhausted-index state produced by native LaunchMount.
                    // No manual ArmFor: empty selection must be safe even after an earlier release.
                    foreach(var s in a.weaponStations.Where(s=>s.Weapons.Any(w=>w is MountedUnit)))
                    {foreach(var w in s.Weapons){w.ammo=0;if(w is MountedUnit mounted)F.Set(mounted,"fired",true);}s.AccountAmmo();F.Set(s,"weaponIndex",s.Weapons.Count);}
                    MenuFlightSafety.AllowFire(false,false);
                    CargoSelectionRefresh.Refresh(a);
                    var current=F.Get<WeaponStation>(manager,"currentWeaponStation");
                    launches=0;manager.Fire();
                    Record("OBSERVE "+(native==0?"infantry":"stock cargo")+" exhausted index="+F.Get<int>(cargoStation,"weaponIndex")+"/"+cargoStation.Weapons.Count+" selectedCargo="+MenuFlightSafety.CargoStation(current)+" selected="+current.WeaponInfo.weaponName+" combatDispatches="+launches);
                    Check(current==cargoStation&&MenuFlightSafety.CargoStation(current)&&launches==0,"Empty cargo switched to combat or held fire dispatched a missile");
                    for(int i=0;i<20;i++){manager.Fire();CargoSelectionRefresh.Refresh(a);}
                    Check(F.Get<WeaponStation>(manager,"currentWeaponStation")==cargoStation&&launches==0,"Repeated empty-cargo refresh leaked combat fire");
                    hookDispatches=0;
                    Check(!MenuFlightSafety.CargoStation(hookStation),"Native sling hook was still treated as payload.");
                    manager.SetActiveStation(hookStation.Number);
                    hook.Fire(a,null,Vector3.zero,hookStation,default);
                    Check(hookDispatches==0,"Sling hook inherited the held cargo trigger.");
                    MenuFlightSafety.AllowFire(false,false);
                    hook.Fire(a,null,Vector3.zero,hookStation,default);
                    Check(hookDispatches==1,"Intentional sling hook command was blocked after release.");
                    F.Set(manager,"currentWeaponStation",cargoStation);
                    manager.Fire();
                    // Even explicit selection during the same cargo pull cannot inherit it.
                    manager.SetActiveStation(combat.Number);manager.Fire();combat.LaunchMount(a,null,default(GlobalPosition));
                    Check(launches==0,"Combat inherited cargo's held trigger");
                    MenuFlightSafety.AllowFire(false,false);manager.Fire();
                    Check(launches==1,"Intentional combat fire after release was blocked");
                    // Cargo remains usable without releasing between items; exhausted native
                    // indices do not make a remaining cargo station look like combat.
                    cargo.ammo=1;F.Set(cargo,"fired",false);cargoStation.AccountAmmo();
                    F.Set(manager,"currentWeaponStation",cargoStation);F.Set(cargoStation,"weaponIndex",cargoStation.Weapons.Count);
                    CargoSelectionRefresh.Refresh(a);
                    Check(F.Get<int>(cargoStation,"weaponIndex")<cargoStation.Weapons.Count&&MenuFlightSafety.StationFire(cargoStation,a),"Remaining cargo cannot continue on held fire");
                    // Exercise the patched native input boundary with the real Rewired
                    // player and fixture button state. Native body returns for low
                    // pilot strength; only its real prefix observes this input.
                    pilot.aircraft=a;launches=0;MenuFlightSafety.AllowFire(false,false);
                    held=true;nativeControls.Invoke(controls,null);
                    manager.SetActiveStation(combat.Number);nativeControls.Invoke(controls,null);manager.Fire();
                    Check(launches==0,"Native input boundary lost the cargo gesture after selection changed");
                    held=false;nativeControls.Invoke(unrelated,null);
                    Check(!MenuFlightSafety.StationFire(combat,a),"Unrelated player state cleared cargo latch");
                    nativeControls.Invoke(controls,null);held=true;nativeControls.Invoke(controls,null);manager.Fire();
                    Check(launches==1,"Native local release/next press did not restore combat");
                    held=false;nativeControls.Invoke(controls,null);
                    Record("PASS "+(native==0?"infantry":"stock cargo")+": empty station retained; no combat or sling hook dispatch inherited held cargo; fresh press restores both controls; remaining cargo stays usable; unrelated state cannot clear latch.");
                    AccessTools.Property(typeof(Player),"Aircraft").SetValue(player,null,null);
                }
            }
            finally{patch.UnpatchSelf();combat=null;input=null;UnityEngine.Object.Destroy(pilotObject);MenuFlightSafety.AllowFire(false,false);AccessTools.Property(typeof(Player),"Aircraft").SetValue(player,null,null);}
        }
    }
}
