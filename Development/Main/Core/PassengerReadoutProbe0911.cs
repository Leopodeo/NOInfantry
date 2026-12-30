using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;
using TMPro;

namespace NOInfantry.Squads
{
    internal static class PassengerReadoutProbe0911
    {
        static string Report=>Path.Combine(BepInEx.Paths.GameRootPath,"passenger-readout0911.txt");
        static void Note(string message){File.AppendAllText(Report,message+"\n");Plugin.Log.LogInfo("PASSENGER READOUT "+message);}
        static void Check(bool yes,string message){if(!yes)throw new Exception(message);}
        internal static async UniTask Run(Mission mission)
        {
            File.WriteAllText(Report,"Native Inverno runway passenger pickup and HUD readout; stationary unarmed Ibis.\n");
            await UniTask.Delay(8000,ignoreTimeScale:true);
            Check(MissionManager.CurrentMission==mission&&MissionManager.IsRunning,"Native mission unavailable");
            var faction=UnityEngine.Object.FindObjectsOfType<FactionHQ>().FirstOrDefault(h=>h.IsServer&&h.faction!=null&&FactionUniform.Parse(h.faction.factionName)==InfantryFactionLook.BDF);
            Check(faction!=null,"Missing actual friendly HQ");
            Check(GameManager.GetLocalPlayer<Player>(out var player)&&player!=null,"No local player");
            AccessTools.Property(typeof(Player),"HQ").SetValue(player,faction,null);
            var runway=UnityEngine.Object.FindObjectsOfType<Airbase>().Where(a=>a.CurrentHQ==faction&&a.runways!=null).SelectMany(a=>a.runways).Where(r=>r!=null&&r.Start!=null&&r.End!=null&&r.Length>=1000&&r.GetWidth()>=35).OrderByDescending(r=>r.Length).FirstOrDefault();
            Check(runway!=null,"No real runway");
            var center=(runway.Start.position+runway.End.position)*.5f;
            var direction=Vector3.ProjectOnPlane(runway.End.position-runway.Start.position,Vector3.up).normalized;
            Check(Physics.Raycast(center+Vector3.up*100,Vector3.down,out var hit,400,PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore)&&hit.normal.y>.98f,"No real runway surface");
            var point=hit.point;var attitude=Quaternion.LookRotation(direction,Vector3.up);
            var definition=Encyclopedia.i.aircraft.First(d=>d.unitName.Contains("Ibis"));
            if(Environment.GetCommandLineArgs().Contains("--infantry-mixed-custom"))
                MixedLoads(point,attitude,faction);
            var loadout=new Loadout();
            foreach(var set in definition.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets)loadout.WeaponSlots().Add(null);
            if(Environment.GetCommandLineArgs().Contains("--infantry-empty-custom"))
            {
                var sets=definition.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets;
                int idx=Array.FindIndex(sets,s=>!CargoConfiguration.Extra(s)&&s.weaponOptions.Any(m=>m!=null&&m.Cargo));
                loadout.mounts[idx]=new Loadout.Mount(sets[idx].weaponOptions.First(m=>m!=null&&m.Cargo),new CargoLoad(new System.Collections.Generic.List<string>()));
            }
            var a=Spawner.i.SpawnAircraft(player,definition.unitPrefab,loadout,1f,default,(point+Vector3.up*2.5f).ToGlobalPosition(),attitude,Vector3.zero,null,faction,"Stationary Ibis passenger reader",1f,1f);
            a.HQ.Value=faction;TransportOverhaulChecks.Register(a);DoorRouting.Set(a,DoorOperation.Pickup,1);
            if(a.rb!=null){a.rb.isKinematic=true;a.rb.useGravity=false;}
            AccessTools.Property(typeof(Player),"Aircraft").SetValue(player,a,null);
            await UniTask.Delay(500,ignoreTimeScale:true);
            TransportOverhaulChecks.Landed(a);Check(Transport.GroundSafe(a),"Ibis not ground safe");
            var passengerDef=Catalog.Definitions[6];Vector3 near=a.transform.position-a.transform.forward*24f; Note("World origin after spawn: aircraft="+a.transform.position+" pickup="+near);
            Check(Physics.Raycast(near+Vector3.up*50,Vector3.down,out var nearHit,100,PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore),"No pickup ground");
            var u=Spawner.i.SpawnVehicle(passengerDef.unitPrefab,(nearHit.point+Vector3.up*.2f).ToGlobalPosition(),attitude,Vector3.zero,faction,"Passenger pickup fixture",1,true,null);
            u.HQ.Value=faction;UnitRegistry.persistentUnitLookup[u.persistentID]=new PersistentUnit(u,u.persistentID);
            var team=u.GetComponent<Squad>();team.Initialize();NavigationPolicy.Hold(team);
            uint originalId=u.persistentID.Id;int alive=team.AliveCount;
            Note("Native runway "+runway.airbase.name+" faction "+faction.faction.factionName+" squad "+originalId+" alive="+alive);
            void TraceSelector(string phase)
            {
                var current=F.Get<WeaponStation>(a.weaponManager,"currentWeaponStation");
                var shown=CombatHUD.i==null?null:F.Get<WeaponStation>(CombatHUD.i,"currentWeaponStation");
                Note(phase+" current="+current?.Number+" HUD="+shown?.Number+" hud bound="+(CombatHUD.i!=null&&F.Get<Aircraft>(CombatHUD.i,"aircraft")==a)+" stations="+string.Join(",",a.weaponStations.Select(st=>st.Number+"="+st.WeaponInfo?.weaponName+"/"+st.GetAmmoTotal())));
            }
            TraceSelector("Before pickup");
            Check(!a.weaponStations.Any(st=>st.Weapons.Any(w=>w is UnitCargo)),"Unused Custom Cargo created a flight station");
            Check(Embark.Begin(team,a),"Physical pickup did not begin");
            float deadline=Time.realtimeSinceStartup+100f;
            while(team.Mode==SquadMode.Boarding&&Time.realtimeSinceStartup<deadline){TransportOverhaulChecks.Landed(a);await UniTask.Yield();}
            Check(team.Mode==SquadMode.Carried&&team.Vehicle.persistentID.Id==originalId&&team.AliveCount==alive,"Normal pickup incomplete: "+team.Mode);
            await UniTask.Delay(300,ignoreTimeScale:true);
            TraceSelector("After pickup");
            var slot=a.GetComponentsInChildren<RecoveredCargo>(true).Single(c=>c.Squad==team);
            var station=slot.Station;Check(station!=null&&slot.Available&&station.Cargo&&station.GetAmmoTotal()==1,"Passenger selector not registered");
            Check(station.GetNextCargo()==null,"A living passenger must not return to native cargo inventory");
            Check(RecoveredPassengerReadout0911.DisplayDefinition(station)==passengerDef,"Passenger readout definition is not original identity");
            Note("PASS native inventory skips the living passenger. The HUD resolves the squad without a cast.");
            Check(CombatHUD.i!=null&&F.Get<WeaponStation>(CombatHUD.i,"currentWeaponStation")==station,"Pickup did not refresh the active HUD station");
            Check(F.Get<WeaponStation>(a.weaponManager,"currentWeaponStation")==station,"Native passenger station did not become selected");
            var hud=UnityEngine.Object.FindObjectsOfType<WeaponStatus>(true).FirstOrDefault(x=>x!=null&&F.Get<TMP_Text>(x,"nameText")!=null);
            Check(hud!=null,"No real game HUD cargo status available");
            AccessTools.Method(typeof(WeaponStatus),"UpdateDisplay",new[]{typeof(WeaponStation)}).Invoke(hud,new object[]{station});
            var label=F.Get<TMP_Text>(hud,"nameText");
            Check(label.text==passengerDef.unitName,"Actual HUD cargo name incorrect: "+label.text);
            var physicalType=AccessTools.TypeByName("NuclearOption.PhysicalHUD.PhysicalWeaponIndicator");
            var physical=UnityEngine.Object.FindObjectsOfType(physicalType,true).FirstOrDefault(x=>x!=null&&F.Get<TMP_Text>(x,"weaponNameText")!=null);
            if(physical!=null){AccessTools.Method(physicalType,"RefreshStationVisuals").Invoke(physical,new object[]{station});Check(F.Get<TMP_Text>(physical,"weaponNameText").text==passengerDef.unitName,"Cockpit passenger label wrong");Note("PASS native cockpit cargo label");}else Note("Cockpit indicator instance unavailable; only native HUD label verified.");
            Note("PASS actual HUD cargo status: "+label.text+"; one selected passenger cargo, original squad identity preserved");
            // Ground unload via the existing recovered passenger routine; no
            // change to any gameplay or combat logic. Check the readout clears.
            TransportOverhaulChecks.Landed(a);
            SquadNet.RequestRecovered(a,originalId);
            Check(team.Mode!=SquadMode.Carried,"Passenger disembark request did not begin unloading");
            await UniTask.Delay(300,ignoreTimeScale:true);
            Check(RecoveredPassengerReadout0911.DisplayDefinition(station)==null,"Unloaded passenger still appeared in cargo display");
            Check(F.Get<WeaponStation>(CombatHUD.i,"currentWeaponStation")==null,"Spent passenger readout still active");
            Check(F.Get<WeaponStation>(a.weaponManager,"currentWeaponStation")==station,"Empty cargo switched to a weapon");
            Check(team.Vehicle.persistentID.Id==originalId&&team.AliveCount==alive,"Passenger identity or survivors changed on unload");
            Note("PASS unload clears native cargo readout; same passenger identity and count");
            await UniTask.Delay(500,ignoreTimeScale:true);
            Note("PASS COMPLETE");
        }
        static void MixedLoads(Vector3 origin,Quaternion attitude,FactionHQ faction)
        {
            int n=0;
            foreach(var name in new[]{"Ibis","Tarantula","Mercator"})
            {
                var def=Encyclopedia.i.aircraft.First(d=>d.unitName.Contains(name));
                var sets=def.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets;
                int idx=Array.FindIndex(sets,s=>!CargoConfiguration.Extra(s)&&s.weaponOptions.Any(w=>w!=null&&w.Cargo));
                var mount=sets[idx].weaponOptions.First(w=>w!=null&&w.Cargo);
                var load=new Loadout();
                foreach(var set in sets)load.WeaponSlots().Add(null);
                var keys=new System.Collections.Generic.List<string>{name=="Ibis"?"UGV1_SAM":"Truck2-MRAP"};
                if(name=="Mercator")keys.Add("Truck2-MRAP");
                load.mounts[idx]=new Loadout.Mount(mount,new CargoLoad(keys));
                load.WeaponSlots()[Array.FindIndex(sets,CargoConfiguration.Extra)]=Catalog.MountFor(6,false);
                var a=Spawner.i.SpawnAircraft(null,def.unitPrefab,load,1f,default,
                    (origin+Vector3.up*100f+Vector3.right*(++n*95f)).ToGlobalPosition(),attitude,
                    Vector3.zero,null,faction,name+" mixed hold",1f,1f);
                a.HQ.Value=faction;TransportOverhaulChecks.Register(a);
                if(a.rb!=null){a.rb.isKinematic=true;a.rb.useGravity=false;}
                var bays=CargoBayOccupancy.ForLoadout(a);
                int room=CargoBayOccupancy.MaxInfantry(a,bays);
                var containers=a.GetComponentsInChildren<UnitCargo>(true);
                Note($"{name} bays={bays} seats={room} squads={Transport.Fresh(a).Length} containers={containers.Length} doors={CargoBayOccupancy.Doors(a)}");
                Check(containers.Length==1&&containers[0].GetAmmoLoaded()==keys.Count,"Stock cargo lost on "+name);
                Check(Transport.Fresh(a).Length==1&&room>=8,"Lost fresh infantry on "+name);
                Check(CargoBayOccupancy.Doors(a)==(name=="Mercator"?1:6),"Blocked door on "+name);
                var units=containers[0].GetComponentsInChildren<CarriedUnit>(true);
                Check(units.Length==keys.Count,"Vehicle count changed");
                foreach(var v in units)
                {
                    float z=a.transform.InverseTransformPoint(v.transform.position).z;
                    float half=Encyclopedia.Lookup[keys[0]].length*.5f;
                    float clearance=float.PositiveInfinity;
                    for(int i=0;i<room;i++)
                    {
                        float seat=Cabin.For(a).Seat(CargoBayOccupancy.PhysicalSeat(a,i,bays)).z;
                        clearance=Math.Min(clearance,Math.Abs(z-seat)-half);
                    }
                    Note($"{name} vehicle z={z:F2} minimum seat clearance={clearance:F2}");
                    Check(clearance>=.4f,"Vehicle intersects reserved seats on "+name);
                }
                Check(a.weaponStations.Any(st=>st.Weapons.Any(w=>w is UnitCargo)&&st.GetAmmoTotal()>0)&&
                      a.weaponStations.Any(st=>st.Weapons.Any(w=>w is MountedUnit)&&st.GetAmmoTotal()>0),
                      "Native stations missing on "+name);
                Note("PASS "+name+" vehicle(s) and fresh soldiers");
                if(name=="Ibis"&&Environment.GetCommandLineArgs().Contains("--infantry-cargo-order"))
                    EditMixedLoad(a,idx,mount,keys[0]);
                // Applying the menu replaces the preview's weapons. Use the
                // current hardpoint, never the container that was just removed.
                var liveSet=a.weaponManager.hardpointSets[idx];
                var live=liveSet.hardpoints[0].GetSpawnedPrefab().GetComponent<UnitCargo>();
                Check(live!=null&&live.GetAmmoLoaded()==keys.Count,"Stock cargo not restored after edits on "+name);
                AccessTools.Method(typeof(UnitCargo),"RemoveUnitsWithoutDeploy").Invoke(live,new object[]{keys.Count});
                Note($"{name} after release vehicles={live.GetAmmoLoaded()} bays={CargoBayOccupancy.ForLoadout(a)} squads={Transport.Fresh(a).Length}");
                Check(CargoBayOccupancy.ForLoadout(a)==CargoBayOccupancy.Bays.None&&
                    Transport.Fresh(a).Length==1,"Released hold did not restore full seating or lost passengers on "+name);
                Note("PASS "+name+" released native payload restores full seating");
            }
        }
        static void EditMixedLoad(Aircraft a,int idx,WeaponMount mount,string key)
        {
            var host=new GameObject("Inactive mixed loadout test");
            host.SetActive(false);
            try
            {
                host.transform.SetParent(F.Get<Canvas>(GameplayUI.i,"menuCanvas").transform,false);
                var native=F.Get<GameObject>(GameplayUI.i,"aircraftSelectionMenu");
                var menu=UnityEngine.Object.Instantiate(native,host.transform,false).GetComponentInChildren<LoadoutSelector>(true);
                F.Set(menu,"aircraft",a);
                AccessTools.Method(typeof(LoadoutSelector),"ShowHardpoints").Invoke(menu,null);
                var panel=menu.GetComponent<InfantryCargoPanel>();
                var rows=F.Get<System.Collections.Generic.List<WeaponSelector>>(menu,"weaponSelectors");
                foreach(var row in rows)row.SetValue(null);
                var extras=rows.Where(r=>CargoConfiguration.Extra(F.Get<HardpointSet>(r,"hardpointSet"))).ToArray();
                extras[0].SetValue(Catalog.MountFor(6,true));
                extras[1].SetValue(Catalog.MountFor(6,false));
                panel.SyncLoadedManifest();
                Check(F.Get<int[]>(panel,"counts")[6]==2,"Selector failed to start with two squads");
                rows[idx].SetValue(mount);
                Check(rows[idx].TryGetUnitCargo(out var nativeBay)&&nativeBay.GetCargoDefinitions().Count==1,"Selector does not see stock payload");
                panel.SyncAppliedManifest();
                Check(F.Get<int[]>(panel,"counts")[6]==1&&extras[0].GetValue()==Catalog.MountFor(6,true)&&extras[1].GetValue()==null,"Did not keep fitting team and parachutes");
                Check(a.loadout.mounts[idx].CargoLoad.CarriedUnits.Single()==key,"Lost stock vehicle on squad trim");
                Note("PASS menu keeps matching parachute squad when a vehicle replaces the other seats");
                panel.ResetInfantry(false);
                panel.ChangeSquad(6,1,false);panel.CommitChanges();
                Check(a.loadout.mounts[idx].CargoLoad.CarriedUnits.Single()==key&&CargoConfiguration.Seats(a.loadout)==8,"Vehicle-first edits failed");
                using(var writer=Mirage.Serialization.NetworkWriterPool.GetWriter()){
                    LoadoutWriters.WriteLoadout(writer,a.loadout);
                    using(var reader=Mirage.Serialization.NetworkReaderPool.GetReader(writer.ToArraySegment(),null))
                        Check(a.loadout.SameManifest(LoadoutWriters.ReadLoadout(reader)),"Vehicle and infantry request changed in transit");
                }
                Note("PASS menu accepts infantry after vehicle and mixed loadout survives serialization");
            }
            finally{UnityEngine.Object.Destroy(host);}
        }
    }
}
