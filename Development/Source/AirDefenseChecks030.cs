using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Exact-DLL fixture for the 0.6.30 AA focus pack: cannon resupply, spread-fire
    // reservations for limited/AA weapons, and the AA-prefers-aircraft rule.
    // Controlled offline host only; ordinary missions and remote play are separate.
    internal static class AirDefenseChecks030
    {
        private static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        private static void Record(string text)
        {File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"aa030.txt"),text+"\n");Plugin.Log.LogInfo("AA030 "+text);}
        private static void Near(float actual,float expected,float tolerance,string message)
        {Check(Mathf.Abs(actual-expected)<=tolerance,message+": expected "+expected+", actual "+actual);}
        private static Member InRole(Squad squad,Role role){return squad.Members.First(m=>m.Role==role);}
        private static bool SkipHQVisuals(){return false;}
        private static FactionHQ HQ(string name,bool logistics)
        {
            var go=new GameObject(name);go.SetActive(false);go.AddComponent<Mirage.NetworkIdentity>();
            var h=go.AddComponent<FactionHQ>();h.enabled=false;
            if(logistics){var controller=go.AddComponent<RearmMissionController>();controller.enabled=false;F.Set(h,"RearmMissionController",controller);}
            go.SetActive(true);return h;
        }
        private static void Report(FactionHQ hq,Unit unit)
        {
            var report=new TrackingInfo(unit);
            report.UpdateInfo(unit.transform.position.ToGlobalPosition());
            report.lastSpottedTime=Time.timeSinceLevelLoad;
            hq.trackingDatabase[unit.persistentID]=report;
            NativeContacts.Reset();
        }

        internal static async UniTask Run()
        {
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"aa030.txt"),
                "0.6.30 AA focus pack: cannon resupply, spread-fire reservations and aircraft preference; controlled offline host.\n");
            if(MissionManager.i==null)
            {
                var clock=new GameObject("AA030 command clock");clock.SetActive(false);clock.AddComponent<Mirage.NetworkIdentity>();
                clock.AddComponent<MissionManager>().enabled=false;clock.SetActive(true);
            }
            Player player;Check(GameManager.GetLocalPlayer<Player>(out player)&&player!=null,"Missing native local player");
            var hqPatch=new Harmony("NOInfantry.AA030Fixture");
            hqPatch.Patch(AccessTools.Method(typeof(Player),"HQChanged"),prefix:new HarmonyMethod(typeof(AirDefenseChecks030),nameof(SkipHQVisuals)));
            var own=HQ("AA030 friendly HQ",true);var enemy=HQ("AA030 enemy HQ",false);
            AccessTools.Property(typeof(Player),"HQ").SetValue(player,own,null);
            var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);floor.name="AA030 floor";
            for(int layer=0;layer<32;layer++)if((PhysicsLayers.StaticsMask&(1<<layer))!=0){floor.layer=layer;break;}
            float y=Mathf.Max(0,Datum.LocalSeaY)+10;
            floor.transform.position=new Vector3(0,y-.5f,0);floor.transform.localScale=new Vector3(600,1,600);Physics.SyncTransforms();

            var paraAADef=Catalog.Definitions.First(d=>d.jsonKey.EndsWith("PARA_AA",StringComparison.Ordinal));

            // --- Cannon resupply through the native logistics truck ---
            var squad=Spawner.i.SpawnVehicle(paraAADef.unitPrefab,new Vector3(0,y+.2f,0).ToGlobalPosition(),Quaternion.identity,Vector3.zero,own,"AA030 cannon resupply squad",1,true,null).GetComponent<Squad>();
            await UniTask.Delay(250);
            Check(squad!=null&&squad.Initialized&&squad.AliveCount==5,"PARA_AA squad did not initialize for resupply.");
            squad.SafeDropUntil=0;GroundMovement.Snap(squad);MemberNavigation.Reset(squad);NavigationPolicy.SetSquad(squad,false);
            var cannon=InRole(squad,Role.MachineGun);var gun=(Gun)cannon.Weapon;
            Check(gun!=null&&gun.Rearmable,"The 23 mm cannon is not flagged for native rearm.");
            int full=gun.GetFullAmmo();Check(full==200,"23mm cannon full inventory is not 200 rounds");
            F.Set(gun,"bulletsLoaded",0);F.Set(gun,"magazines",0);gun.ammo=0;
            var station=F.Get<WeaponStation[]>(cannon.Turret,"weaponStations")[0];
            station.AssessAmmo();station.AccountAmmo();
            var supplyDef=Encyclopedia.i.vehicles.First(d=>!Catalog.Is(d)&&d.unitPrefab!=null&&d.unitPrefab.GetComponentInChildren<Rearmer>(true)!=null);
            var supply=Spawner.i.SpawnVehicle(supplyDef.unitPrefab,new Vector3(140,y+.2f,0).ToGlobalPosition(),Quaternion.identity,Vector3.zero,own,"AA030 native supply",1,true,null);
            supply.enabled=false;supply.rb.isKinematic=true;
            var rearmer=supply.GetComponentInChildren<Rearmer>(true);rearmer.enabled=false;rearmer.SetCapacity(10000);
            float capacity=F.Get<float>(rearmer,"Capacity");
            var fillArgs=new object[]{squad.Vehicle,0};
            bool filled=(bool)AccessTools.Method(typeof(Rearmer),"ProcessRearmRequest").Invoke(rearmer,fillArgs);
            await UniTask.Delay(900);
            Check(filled&&gun.GetAmmoTotal()==full,"Native Rearmer did not refill the 23 mm cannon to its exact capacity: "+gun.GetAmmoTotal()+"/"+full);
            float used=capacity-F.Get<float>(rearmer,"Capacity");
            Check(used+0.01f>=full*gun.info.massPerRound,"Native supply did not pay the cannon round mass: used "+used+" kg, expected ~"+(full*gun.info.massPerRound)+" kg");
            int after=gun.GetAmmoTotal();
            await UniTask.Delay(1000);
            Check(gun.GetAmmoTotal()==after,"The cannon gained rounds without further native supply.");
            Record("Resupply: empty 23 mm cannon refilled to "+after+" rounds ("+full+" requested) through the native Rearmer; "+used.ToString("0.0")+" kg paid; no idle replenishment.");

            // --- Spread-fire reservations for limited/AA weapons ---
            var squadB=Spawner.i.SpawnVehicle(paraAADef.unitPrefab,new Vector3(260,y+.2f,0).ToGlobalPosition(),Quaternion.identity,Vector3.zero,own,"AA030 second cannon squad",1,true,null).GetComponent<Squad>();
            await UniTask.Delay(250);
            squadB.SafeDropUntil=0;GroundMovement.Snap(squadB);MemberNavigation.Reset(squadB);NavigationPolicy.SetSquad(squadB,false);
            var cannonB=InRole(squadB,Role.MachineGun);var gunB=(Gun)cannonB.Weapon;

            var vehicleDef=Encyclopedia.i.vehicles.First(d=>!Catalog.Is(d)&&d.unitPrefab!=null&&d.unitPrefab.GetComponent<Aircraft>()==null&&d.unitPrefab.GetComponent<Squad>()==null);
            var truck=Spawner.i.SpawnVehicle(vehicleDef.unitPrefab,new Vector3(0,y+.2f,240).ToGlobalPosition(),Quaternion.identity,Vector3.zero,enemy,"AA030 hostile vehicle",1,true,null);
            truck.HQ.Value=enemy;
            var airDefinition=Encyclopedia.i.aircraft.FirstOrDefault(a=>a.unitName.IndexOf("Chicane",StringComparison.OrdinalIgnoreCase)>=0)??Encyclopedia.i.aircraft[0];
            var template=airDefinition.unitPrefab.GetComponent<Aircraft>();
            var loadout=new Loadout();
            foreach(var set in template.weaponManager.hardpointSets)loadout.WeaponSlots().Add(null);
            var aircraft=Spawner.i.SpawnAircraft(null,airDefinition.unitPrefab,loadout,0,default(LiveryKey),
                new Vector3(120,y+240,180).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,null,"AA030 hostile aircraft",1,1);
            aircraft.HQ.Value=enemy;
            await UniTask.Delay(200);
            Check(truck!=null&&aircraft!=null&&aircraft.rb!=null,"Hostile fixtures did not spawn.");
            Report(own,truck);Report(own,aircraft);
            Check(NativeContacts.For(own).Contains(truck)&&NativeContacts.For(own).Contains(aircraft),"Faction contact tracking did not expose both hostiles.");

            Check(TargetReservations.Limited(cannon)&&TargetReservations.Limited(cannonB),"The AA cannon operators are not classified as limited.");
            Check(TargetReservations.Limited(InRole(squad,Role.Manpads)),"The MANPADS operator is not classified as limited.");
            Check(!TargetReservations.Limited(InRole(squad,Role.Rifle)),"A rifleman is wrongly classified as limited.");
            Check(!TargetReservations.Limited(InRole(squad,Role.Recon)),"A spotter is wrongly classified as limited.");

            F.Set(cannon.Turret,"target",truck);F.Set(cannonB.Turret,"target",truck);
            Check(squad.CanFire(gun),"The first cannon squad could not engage the vehicle.");
            Check(!squadB.CanFire(gunB),"The second cannon squad dumped into the same vehicle while an aircraft was available.");
            Check(TargetReservations.Authorize(squadB,cannonB,truck)==false,"Reservation authorization did not block the second squad.");
            Record("Spread fire: first squad holds the vehicle, second is denied while a distinct aircraft target exists.");

            F.Set(cannonB.Turret,"target",aircraft);
            Check(squadB.CanFire(gunB),"The second squad could not re-aim onto the aircraft.");
            Record("Spread fire: the denied squad re-aims onto the aircraft and may fire.");

            // With no alternative contact, the second squad may still engage the shared target.
            own.trackingDatabase.Remove(aircraft.persistentID);NativeContacts.Reset();
            F.Set(cannonB.Turret,"target",truck);TargetReservations.Release(truck.persistentID.Id);
            Check(TargetReservations.Authorize(squad,cannon,truck),"First squad could not re-hold the lone target.");
            Check(TargetReservations.Authorize(squadB,cannonB,truck),"Second squad was denied the only remaining target.");
            Record("Spread fire: when no alternative exists, a second squad may still engage the same target.");

            // --- AA-prefers-aircraft rule (AssessTargetPriority) ---
            own.trackingDatabase.Clear();NativeContacts.Reset();
            var args=new object[]{cannon.Turret,truck,1f};
            bool allowed=(bool)AccessTools.Method(typeof(CarriedTargetPatch),"Prefix").Invoke(null,args);
            Check(allowed,"Cannon ground-target veto ran with no aircraft reported.");
            Report(own,aircraft);
            args=new object[]{cannon.Turret,truck,1f};
            bool vetoed=!((bool)AccessTools.Method(typeof(CarriedTargetPatch),"Prefix").Invoke(null,args));
            Check(vetoed&&(float)args[2]==0f,"The cannon did not drop a ground target once an aircraft was reported.");
            args=new object[]{cannon.Turret,aircraft,1f};
            Check((bool)AccessTools.Method(typeof(CarriedTargetPatch),"Prefix").Invoke(null,args),"The cannon was still vetoed for the aircraft itself.");
            Record("Aircraft preference: cannon drops ground candidates while an aircraft is known, and accepts the aircraft.");

            var nearPosition=aircraft.transform.position;
            aircraft.transform.position=squad.transform.position+Vector3.up*200+Vector3.forward*6000;
            Report(own,aircraft);
            args=new object[]{cannon.Turret,truck,1f};
            Check((bool)AccessTools.Method(typeof(CarriedTargetPatch),"Prefix").Invoke(null,args),"Distant aircraft still suppressed ground engagement");
            aircraft.transform.position=nearPosition;Report(own,aircraft);
            Record("PASS aircraft preference ends outside cannon range plus 500m.");
            var secondAir=Spawner.i.SpawnAircraft(null,airDefinition.unitPrefab,loadout,0,default(LiveryKey),
                new Vector3(420,y+240,300).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,null,"MANPADS alternate",1,1);
            secondAir.HQ.Value=enemy;Report(own,secondAir);
            var pairSquad=Spawner.i.SpawnVehicle(Catalog.Definitions[3].unitPrefab,new Vector3(-120,y+.2f,0).ToGlobalPosition(),Quaternion.identity,Vector3.zero,own,"Paired MANPADS",1,true,null).GetComponent<Squad>();
            await UniTask.Delay(150);pairSquad.Vehicle.HQ.Value=own;
            Check(pairSquad.Members.Length==2&&pairSquad.Members.All(m=>m.Role==Role.Manpads&&m.Secondary is MissileLauncher),"Dedicated team lacks both native MANPADS launchers");
            TargetReservations.Reset();
            Check(TargetReservations.Authorize(pairSquad,pairSquad.Members[0],aircraft),"First MANPADS denied target");
            Check(!TargetReservations.Authorize(pairSquad,pairSquad.Members[1],aircraft),"Two operators reserved the same aircraft despite an alternative");
            Check(TargetReservations.Authorize(pairSquad,pairSquad.Members[1],secondAir),"Second MANPADS denied alternate aircraft");
            Record("PASS both dedicated MANPADS soldiers carry native launchers and reserve different reported aircraft.");
            var assault=Catalog.Definitions[7].unitPrefab.GetComponent<Squad>();
            var special=Catalog.Definitions[8].unitPrefab.GetComponent<Squad>();
            foreach(var kit in new[]{assault,special})
                Check(kit.Members.Length==8&&kit.Members.Any(m=>m.Role==Role.Grenadier&&m.Secondary is Gun&&m.Secondary.info.blastDamage>0)&&kit.Members.Any(m=>m.Role==Role.Demolition&&m.Secondary is DemolitionWeapon)&&Demolition.Capable(kit),"Shared assault/SF explosive kit missing");
            Record("PASS Assault and Special Forces retain eight people with functional grenade/charge inventory types.");
            TargetReservations.Reset();
            UnityEngine.Object.Destroy(floor);hqPatch.UnpatchSelf();
        }
    }
}
