using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class KarTransportChecks
    {
        private static string Report => Path.Combine(BepInEx.Paths.GameRootPath, "kar-transport.txt");
        private static void Record(string line) => File.AppendAllText(Report, line + "\n");
        private static void Check(bool state, string error)
        {
            if (!state) throw new InvalidOperationException(error);
        }

        private static async UniTask WaitFor(Func<bool> ready, Func<string> error, float seconds)
        {
            float deadline = Time.realtimeSinceStartup + seconds;
            while (!ready() && Time.realtimeSinceStartup < deadline) await UniTask.Yield();
            Check(ready(), error());
        }

        internal static async UniTask Run(Player player,FactionHQ faction, float y)
        {
            File.WriteAllText(Report, "KAR 1.1.2 native cargo fixture.\n");
            await WaitFor(() => Encyclopedia.i.aircraft.Count(KarTransport.Available) == 2,
                () => "Expected two KAR carriers, found: " + string.Join(", ", Encyclopedia.i.aircraft.Where(d=>d.jsonKey.StartsWith("kar_", StringComparison.OrdinalIgnoreCase)).Select(d=>d.jsonKey)), 35f);
            foreach (var definition in Encyclopedia.i.aircraft.Where(d => d.jsonKey.StartsWith("kar_", StringComparison.OrdinalIgnoreCase)))
                Check(KarTransport.Is(definition) == definition.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets.Any(CargoConfiguration.Extra),
                    definition.unitName + " got incorrect cargo slots.");
            var defs = Encyclopedia.i.aircraft.Where(KarTransport.Available).ToArray();
            for (int i = 0; i < defs.Length; ++i) await Exercise(player,defs[i], faction, new Vector3(i * 35f, y, 0f), ifv: i != 0);
            CheckMenu(defs[0]);
        }

        private static async UniTask Exercise(Player player,AircraftDefinition definition, FactionHQ faction, Vector3 ground, bool ifv)
        {
            var prefab = definition.unitPrefab.GetComponent<Aircraft>();
            var sets = prefab.weaponManager.hardpointSets;
            int role = Array.FindIndex(sets, set => KarTransport.IsRoleSelector(prefab, set));
            int slot = Array.FindIndex(sets, CargoConfiguration.Extra);
            int nativeBay = Array.FindIndex(sets, set => string.Equals(set.name, "Cargo 2x", StringComparison.OrdinalIgnoreCase));
            var ifvTurret = sets[role].weaponOptions.First(m => m != null && KarTransport.Seats(prefab, m) == 6);
            var otherTurret = sets[role].weaponOptions.First(m => m != null && KarTransport.Seats(prefab, m) == 0);
            foreach (var set in sets.Where(CargoConfiguration.Extra))
                Check(set.hardpoints.Count == 1 && set.weaponOptions.Contains(Catalog.MountFor(0, false)),
                    "A KAR infantry selector has no native squad mount.");
            Check(KarTransport.Seats(prefab, null) == 9, "APC configuration has the wrong capacity.");
            var loadout = new Loadout();
            foreach (var set in sets) loadout.WeaponSlots().Add(null);
            loadout.WeaponSlots()[role] = ifv ? ifvTurret : null;
            int secondary=Array.FindIndex(sets,set=>string.Equals(set.name,"subturret",StringComparison.OrdinalIgnoreCase));
            loadout.WeaponSlots()[secondary]=sets[secondary].weaponOptions.First(m=>m!=null&&m.name=="kar_turret_12.7mm");
            string key = ifv ? GroundTransportEditor.MechanizedTeam : GroundTransportEditor.MechanizedSquad;
            int index = Array.FindIndex(Catalog.Specs, spec => spec.Key == key);
            var mount = Catalog.MountFor(index, false);
            loadout.WeaponSlots()[slot] = mount;
            var carrier = Spawner.i.SpawnAircraft(null, definition.unitPrefab, loadout, 1f, default(LiveryKey),
                (ground + Vector3.up * definition.spawnOffset.y).ToGlobalPosition(), Quaternion.identity, Vector3.zero,
                null, faction, "KAR transport fixture", 1f, 1f);
            Check(carrier != null, definition.unitName + " did not spawn.");
            carrier.HQ.Value = faction;
            await UniTask.Delay(900);
            try{carrier.weaponManager.InitializeWeaponManager();}
            catch(NullReferenceException error) when(error.StackTrace.Contains("OrganizeWeaponStations")) {}
            Check(Transport.Fresh(carrier).Length == 1, definition.unitName + " did not mount one infantry cargo.");
            Check(Transport.Capacity(carrier) == (ifv ? 6 : 9), definition.unitName + " resolved the wrong capacity.");
            var actualTurret = carrier.loadout.WeaponSlots()[role];
            carrier.loadout.WeaponSlots()[role] = otherTurret;
            CargoConfiguration.Validate(carrier);
            Check(carrier.loadout.WeaponSlots()[slot] == null, "A non-transport turret kept infantry cargo.");
            carrier.loadout.WeaponSlots()[role] = actualTurret;
            carrier.loadout.WeaponSlots()[slot] = mount;
            carrier.loadout.WeaponSlots()[nativeBay] = sets[nativeBay].weaponOptions.First(m => m != null);
            CargoConfiguration.Validate(carrier);
            Check(carrier.loadout.WeaponSlots()[slot] == null && carrier.loadout.WeaponSlots()[nativeBay] != null,
                "Ammo rack should displace infantry, preserving the KAR mount.");
            carrier.loadout.WeaponSlots()[nativeBay] = null;
            carrier.loadout.WeaponSlots()[slot] = mount;
            var cargo = Transport.Fresh(carrier).Single();
            CheckCargoIsolation(player,carrier,cargo);
            var carried = carrier.loadout.WeaponSlots()[role];
            Record($"{definition.jsonKey}: native cargo mounted; turret={carried?.name ?? "APC"}, seats={Transport.Capacity(carrier)}.");
            await WaitFor(() => Transport.GroundSafe(carrier),
                () => $"{definition.unitName} never reached a grounded stop at {carrier.transform.position}; landed={carrier.IsLanded()} velocity={carrier.rb.velocity}.", 12f);
            carrier.rb.velocity = carrier.transform.forward * (Plugin.GroundSpeed.Value + 2f);
            Check(!AutomaticInsertion.Choose(carrier, cargo, out _, out var reason) && reason == KarTransport.StopMessage && cargo.ammo == 1,
                "Moving carrier could spend its infantry cargo.");
            carrier.rb.velocity = Vector3.zero;
            var result = InfantryManifest.ReleaseFresh(carrier, cargo, Insertion.Auto);
            Check(cargo.ammo == 0, definition.unitName + " did not release its infantry cargo. " + result);
            var team = Squad.Live.Single(s => s.CarrierId == carrier.persistentID.Id && s.Mode == SquadMode.Deploying);
            Check(team.AliveCount == (ifv ? 6 : 9), "The released roster was incorrect.");
            await WaitFor(() => team.Mode == SquadMode.Ground,
                () => $"{definition.unitName} never finished rear dismount: {team.Mode}, ready={team.Deployment?.Ready}.", 35f);
            Record($"PASS: {definition.unitName} native cargo detached and all {team.AliveCount} soldiers completed dismount.");
            if(ifv)
            {
                team.Vehicle.SetHoldPosition(true);
                Check(Embark.Begin(team, carrier), "The stopped KAR carrier rejected reboarding.");
                await WaitFor(() => team.Mode == SquadMode.Carried,
                    () => $"KAR reboarding stalled: {team.Mode}, phases={string.Join(",", team.Boarding?.Phases ?? new byte[0])}.", 40f);
                Check(Transport.Carried(carrier).Single() == team && Transport.SeatsUsed(carrier) == 6,
                    "KAR reboarding lost the squad identity or counted passengers incorrectly.");
                Record("PASS: KAR IFV picked up the same 6-man squad without duplication.");
            }
        }

        private static void CheckCargoIsolation(Player player,Aircraft carrier,MountedUnit cargo)
        {
            var manager=carrier.weaponManager;
            var station=carrier.weaponStations.Single(s=>s.Weapons.Contains(cargo));
            var others=carrier.weaponStations.Where(s=>!MenuFlightSafety.CargoStation(s)&&s.Weapons.Count>0).ToArray();
            Check(others.Length>0,"KAR fixture had no native non-payload station.");
            var before=F.Get<WeaponStation>(manager,"currentWeaponStation");
            try
            {
                AccessTools.Property(typeof(Player),"Aircraft").SetValue(player,carrier,null);
                MenuFlightSafety.AllowFire(false,false);
                F.Set(manager,"currentWeaponStation",station);
                Check(MenuFlightSafety.StationFire(station,carrier),"Native KAR cargo trigger was blocked.");
                foreach(var other in others)
                {
                    F.Set(manager,"currentWeaponStation",other);
                    Check(!MenuFlightSafety.StationFire(other,carrier),"A KAR non-payload station inherited the cargo trigger.");
                }
                MenuFlightSafety.AllowFire(false,false);
                Check(MenuFlightSafety.StationFire(others[0],carrier),"KAR normal controls were not restored after release.");
                Record("PASS: KAR native non-payload stations could not inherit the held cargo trigger.");
            }
            finally
            {
                F.Set(manager,"currentWeaponStation",before);
                AccessTools.Property(typeof(Player),"Aircraft").SetValue(player,null,null);
                MenuFlightSafety.AllowFire(false,false);
            }
        }

        private static void CheckMenu(AircraftDefinition definition)
        {
            var native = F.Get<GameObject>(GameplayUI.i, "aircraftSelectionMenu");
            var parent = new GameObject("Inactive KAR loadout fixture");
            parent.SetActive(false);
            parent.transform.SetParent(F.Get<Canvas>(GameplayUI.i, "menuCanvas").transform, false);
            try
            {
                var selector = UnityEngine.Object.Instantiate(native, parent.transform, false).GetComponentInChildren<LoadoutSelector>(true);
                F.Set(selector, "aircraft", definition.unitPrefab.GetComponent<Aircraft>());
                AccessTools.Method(typeof(LoadoutSelector), "ShowHardpoints").Invoke(selector, null);
                var panel = selector.GetComponent<InfantryCargoPanel>();
                Check(panel != null, "KAR hangar lacked an Infantry Cargo button.");
                var view = F.Get<NativeCargoView>(panel, "view");
                var rows = F.Get<List<WeaponSelector>>(selector, "weaponSelectors");
                var turret = rows.First(row => KarTransport.IsRoleSelector(definition.unitPrefab.GetComponent<Aircraft>(), F.Get<HardpointSet>(row, "hardpointSet")));
                turret.SetValue(F.Get<HardpointSet>(turret, "hardpointSet").weaponOptions.First(m => m != null && m.name.Contains("ifv")));
                panel.SyncLoadedManifest();
                view.Entry.onClick.Invoke();
                Check(view.Root.activeSelf && view.FieldPage == null && view.ChuteButtons.All(button => button == null),
                    "KAR cargo showed aircraft-only equipment pages.");
                int rifle = Array.FindIndex(Catalog.Specs, spec => spec.Key == "RIFLE_SQUAD");
                int standard = Array.FindIndex(Catalog.Specs, spec => spec.Key == "STANDARD_SQUAD");
                Check(!view.PlusButtons[standard].interactable && view.PlusButtons[rifle].interactable, "IFV menu did not enforce 6 seats.");
                view.PlusButtons[rifle].onClick.Invoke();
                view.BackButton.onClick.Invoke();
                Check(rows.Count(row => row.GetValue() == Catalog.MountFor(rifle, false)) == 1,
                    "Closing Infantry Cargo did not save the selected rifle squad.");
                Record("PASS: KAR native hangar opens Infantry Cargo, enforces IFV capacity, and commits the selected squad.");
            }
            finally { UnityEngine.Object.Destroy(parent); }
        }
    }
}
