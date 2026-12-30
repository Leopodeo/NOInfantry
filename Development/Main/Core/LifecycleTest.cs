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
    // Invoked only with selftest.flag or NO_INFANTRY_SELFTEST=1, plus --infantry-lifecycle-test in a disposable game copy.
    internal static class LifecycleTest
    {
        private static void Check(bool value,string message){if(!value)throw new Exception(message);}
        private static void Record(string text)
        {File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"squad-lifecycle.txt"),text+"\n");Plugin.Log.LogInfo("LIFECYCLE "+text);}
        private static bool SkipPreferenceWrite(){return false;}
        private static bool SkipPreviewInTest(){return false;}
        private static bool RifleStations(GroundVehicle unit)
        {
            if(!unit||unit.weaponStations.Count!=7)return false;
            var stations=new HashSet<WeaponStation>();
            var weapons=new HashSet<Weapon>();
            foreach(WeaponStation station in unit.weaponStations)
            {
                if(station==null||!stations.Add(station)||station.Weapons.Count==0)return false;
                foreach(Weapon weapon in station.Weapons)
                    if(!weapon||weapon.attachedUnit!=unit||!weapons.Add(weapon))return false;
            }
            return weapons.Count==7;
        }
        internal static async void Begin(MainMenu menu,Harmony harmony)
        {
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"squad-lifecycle.txt"),"Starting isolated offline native-host integration test.\n");
            try
            {
                foreach(string name in new[]{"SetInt","SetFloat","SetString","Save"})
                    harmony.Patch(AccessTools.Method(typeof(PlayerPrefs),name),prefix:new HarmonyMethod(typeof(LifecycleTest),nameof(SkipPreferenceWrite)));
                if(Environment.GetCommandLineArgs().Contains("--infantry-fields060")){FieldAccessChecks060.Run();Record("PASS: cached field semantic compatibility and Mono microbenchmark.");Application.Quit(0);return;}
                GameManager.IsHeadless=SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null;
                PlayerSettings.FirstInit(F.Get<GraphicsHelperSO>(menu,"graphicsSettings"));
                if(Environment.GetCommandLineArgs().Any(a=>a=="--infantry-field075"||a=="--infantry-field076"))
                {
                    QualitySettings.globalTextureMipmapLimit=2;
                    var discord=AccessTools.TypeByName("NuclearOption.Social.DiscordManager");
                    if(discord!=null)
                        harmony.Patch(AccessTools.Method(discord,"Awake"),prefix:new HarmonyMethod(typeof(LifecycleTest),nameof(SkipPreferenceWrite)));
                }
                await CatalogTest.LoadNativeAssets();
                if(Environment.GetCommandLineArgs().Contains("--infantry-mercator-audit"))
                {
                    MercatorChecks.Audit();
                    Record("PASS: native Mercator cargo and ramp inspected.");
                    Application.Quit(0);return;
                }
                bool customParaAmmo=Environment.GetCommandLineArgs().Contains("--infantry-para-ammo027");
                if(Environment.GetCommandLineArgs().Contains("--infantry-ground-transport-audit")){GroundTransportAudit.Record();Record("PASS: native ground vehicle catalogue inspected.");Application.Quit(0);return;}
                Record("Native assets preloaded.");
                if(Environment.GetCommandLineArgs().Contains("--infantry-perf060"))
                {
                    var api=AccessTools.TypeByName("Blueprinter.Api");var state=api==null?null:AccessTools.Property(api,"CurrentState");
                    float deadline=Time.realtimeSinceStartup+60;
                    while(state!=null&&state.GetValue(null,null).ToString()!="Ready"&&Time.realtimeSinceStartup<deadline)await UniTask.Yield();
                    Check(state==null||state.GetValue(null,null).ToString()=="Ready","Blueprinter did not complete startup before mission benchmark");
                    Record("Blueprinter startup ready; actual mission starts afterward.");
                }
                var net=NetworkManagerNuclearOption.i;
                if(Environment.GetCommandLineArgs().Contains("--infantry-editor-lz"))
                {await AircraftLZChecks.Run(net);Record("PASS: native transport editor selection, tactical map, mode dropdown, save round trip and clear.");Application.Quit(0);return;}
                if(Environment.GetCommandLineArgs().Any(a=>a=="--infantry-air-delivery"||a=="--infantry-ai-aircraft"||a=="--infantry-ground-transport"||a=="--infantry-command-map036"||a=="--infantry-map037"||a=="--infantry-map038"||a=="--infantry-combat038"||a=="--infantry-roadmap042"||a=="--infantry-primrose043"||a=="--infantry-workflow044"||a=="--infantry-combat045"||a=="--infantry-top045"||a=="--infantry-sar048"||a=="--infantry-mortar049"||a=="--infantry-workflow050"||a=="--infantry-motor057"||a=="--infantry-motor058"||a=="--infantry-board061"||a=="--infantry-support062"||a=="--infantry-workflow072"||a=="--infantry-indirect072"||a=="--infantry-field076"||a=="--infantry-field075"||a=="--infantry-field074"||a=="--infantry-field073"||a=="--infantry-field071"||a=="--infantry-cargo070"||a=="--infantry-airframe069"||a=="--infantry-indirect068"||a=="--infantry-artillery068"||a=="--infantry-fob065"||a=="--infantry-engineer064"||a=="--infantry-cannon063"||a=="--infantry-perf059"||a=="--infantry-perf060"||a=="--infantry-balance051"||a=="--infantry-balance051-legacy"||a=="--infantry-defaults052"||a=="--infantry-upgrade-defaults052"||a=="--infantry-adopted-defaults052")){await CommandMapChecks036.Run(net);Record("PASS: mission fixture "+string.Join(" ",Environment.GetCommandLineArgs().Where(a=>a.StartsWith("--infantry-")&&a!="--infantry-lifecycle-test"&&a!="--infantry-faction095")));Application.Quit(0);return;}
                // The default preview aircraft falls onto the test surface in this offline scene.
                harmony.Patch(AccessTools.Method(typeof(EncyclopediaBrowser),"Update"),
                    prefix:new HarmonyMethod(typeof(LifecycleTest),nameof(SkipPreviewInTest)));
                await net.StartHostAsync(new HostOptions(SocketType.Offline,GameState.Encyclopedia,"Encyclopedia"));
                await UniTask.Delay(400);
                Check(net.Server.Active&&Spawner.i!=null,"Offline host or Spawner did not start.");
                Record("Offline host and native scene Spawner ready."); if(Environment.GetCommandLineArgs().Contains("--infantry-ibis-viewport-only")){await IbisViewportDiagnostic.Run();Application.Quit(0);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-combat035")){await CombatReliabilityChecks035.Run();Record("PASS: native sniper infantry casualty and combat profiles.");Application.Quit(0);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-haho028")){await HahoApproachChecks028.Run();Record("PASS: HAHO navigation, touchdown spacing and canopy rig.");Application.Quit(0);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-aa029")){await AirDefenseChecks029.Run();Record("PASS: PARA_AA crew-served 23 mm cannon, deployment gate and aircraft lead.");Application.Quit(0);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-aa030")){await AirDefenseChecks030.Run();Record("PASS: 0.6.30 AA focus pack: cannon resupply, spread fire and aircraft preference.");Application.Quit(0);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-roof238")){await RoofSupportChecks.Run();Record("PASS: building-roof walkable-surface probe.");Application.Quit(0);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-roofrope238")){await RoofRopeChecks.Run();Record("PASS: real Ibis anchored ropes on a solid building roof.");Application.Quit(0);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-para021")){await ParaChecks021.Run();await AirDropChecks.Run();Record("PASS: HALO/HAHO native flight and ten-member native cargo drop.");Application.Quit(0);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-hold201")){await HoldChecks201.Run();Record("PASS: existing F6/F7 HOLD buttons stop manual and objective movement.");Application.Quit(0);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-idle020")){await IdleChecks020.Run();Record("PASS: 103-squad idle budget and wake fixture.");Application.Quit(0);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-repairs019")){await RepairsChecks019.Run();Record("PASS: reported stability repairs.");Application.Quit(0);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-feedback018")){await FeedbackChecks018.Doors();Record("PASS: balanced six-squad native deployment.");Application.Quit(0);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-multicsar018")){await FeedbackChecks018.Rescue();Record("PASS: multiple pilots and explicit map escort.");Application.Quit(0);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-drift017")){await DriftChecks017.Run();Record("PASS: sustained root/member ownership fixture.");Application.Quit(0);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-mortar017")){await MortarChecks017.Run();Record("PASS: native mortar manual/supply/range fixture.");Application.Quit(0);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-mixedcargo015")){await MixedCargoChecks015.Run();Record("PASS: mixed native cargo fixture.");Application.Quit(0);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-terrain015")){await TerrainChecks015.Run();Record("PASS: terrain recovery suite.");Application.Quit(0);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-recovery-audit")){await RecoveryAudit015.Run();Record("PASS: native recovery audit.");Application.Quit(0);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-multidoor-test")){await MultiDoorChecks.Run();Record("PASS: physical multiple-door handling.");Application.Quit(0);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-stability-062")){await StabilityChecks.Run();Record("PASS: stability and ground-surveillance native checks.");Application.Quit(0);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-spectator063")){await SpectatorChecks.Run();Record("PASS: native spectator camera and statistics.");Application.Quit(0);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-csar-test")){await CSARChecks.Run();Record("PASS: native CSAR boarding and safe return.");Application.Quit(0);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-combat-revision-test")){await CombatRevisionChecks.Run();Record("PASS: combat revision fixture.");Application.Quit(0);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-weapons-revision-test")){await WeaponsRevisionChecks.Run();Record("PASS: Weapons revision.");Application.Quit(0);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-moving027")){await MovingCombatChecks027.Run(false);Record("PASS: moving native RPG and AT-145 fire.");Application.Quit(0);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-engage027")){await MovingCombatChecks027.Run(true);Record("PASS: optional vehicle engagement and native order ownership.");Application.Quit(0);return;}
                if(customParaAmmo){ParatrooperKitChecks025.CheckConfiguredAmmo();Record("PASS: custom paratrooper capacities and exact inventory.");Application.Quit(0);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-parakit025")){await ParatrooperKitChecks025.Run();Record("PASS: paratrooper grenade and demolition kit.");Application.Quit(0);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-chimera-test")){await ChimeraChecks.Run();Record("PASS: Chimera inspection.");Application.Quit(0);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-rope-physics-test"))
                {await RopePhysicsChecks.Run();Record("PASS: physical rope fixture.");Application.Quit(0);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-insertion-recovery-test")||Environment.GetCommandLineArgs().Contains("--infantry-rope-recovery-test"))
                {await InsertionChecks.Run();Record("PASS: rebuilt insertion integration suite.");Application.Quit(0);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-recovery-test"))
                {await RecoveryChecks.Run();Record("PASS: recovery integration suite.");Application.Quit(0);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-cargo-notices"))
                {await RecoveryChecks.CargoRetry();Record("PASS: cargo notices and native retry.");Application.Quit(0);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-mercator-ground"))
                {await MercatorChecks.Ground();Record("PASS: Mercator rear-ramp unloading and pickup.");Application.Quit(0);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-rhib-shore"))
                {await RhibLandingChecks.Run();Record("PASS: an unordered RHIB placed its squad on the bank after eight seconds within six metres.");Application.Quit(0);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-cargo-style-test"))
                {await CargoStyleChecks.Run();Record("PASS: native cargo menu component/action fixture.");Application.Quit(0);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-navigation-upgrade-test"))
                {await NavigationUpgradeChecks.Run();await NavigationChecks.Run();await RoadNavigationChecks.Run();Record("PASS: route geometry, obstacle recovery, command ownership and native road routing.");Application.Quit(0);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-transport-overhaul-test"))
                {await TransportOverhaulChecks.Run();Record("PASS: cabin continuity, parallel pickup and expanded native cargo fixture.");Application.Quit(0);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-short-at-test"))
                {await AssaultChecks.Run();Record("PASS: short-range secondary native rocket fixture.");Application.Quit(0);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-dismount-clearance-test"))
                {await DismountChecks.Run();Record("PASS: departure/clearance and guard-casualty suite.");Application.Quit(0);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-water022"))
                {await WaterDropChecks022.Run();Record("PASS: native, F6 and F7 water release and marked-LZ HALO default.");Application.Quit(0);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-light022"))
                {await LightRpgChecks022.Run();Record("PASS: light RPG targeting and both visual weapon switches.");Application.Quit(0);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-deck-crew")){await DeckCrewChecks.Run();Record("PASS: native flight-deck crew visuals.");Application.Quit(0);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-jump924")){await JumpMotionChecks.Run();Record("PASS: staged aircraft exits and canopy extension.");Application.Quit(0);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-aim023"))
                {await AimChecks023.Run();Record("PASS: native fire and loaded weapon pose alignment.");Application.Quit(0);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-animation-test"))
                {await AnimationChecks.Run();Record("PASS: loaded native recoil/death animation fixture.");Application.Quit(0);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-firstpatch-core-suite"))
                {await NavigationChecks.Run();await MilestoneChecks.RuntimeChecks();Record("PASS: objective ownership and committed/late unload suite.");Application.Quit(0);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-firstpatch-combat-suite"))
                {await CombatChecks.Run();await AssaultChecks.Run();await NavigationChecks.Run();Record("PASS: current weapon, assault and navigation suite.");Application.Quit(0);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-assault-test"))
                {await AssaultChecks.Run();Record("PASS: native assault explosive attack fixture.");Application.Quit(0);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-pickup-test"))
                {await PickupChecks.Run();Record("PASS: physical pickup and native cargo selector fixture.");Application.Quit(0);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-transition-test"))
                {await TransitionChecks.Run();Record("PASS: handoff diagnostic capture; corrective acceptance is separate.");Application.Quit(0);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-road-test")||Environment.GetCommandLineArgs().Contains("--infantry-local-path-test"))
                {await RoadNavigationChecks.Run();Record("PASS: native road navigation fixture.");Application.Quit(0);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-combat-test"))
                {await CombatChecks.Run();Record("PASS: native infantry weapon damage fixture.");Application.Quit(0);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-navigation-test"))
                {await NavigationChecks.Run();Record("PASS: native navigation ownership fixture.");Application.Quit(0);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-airdrop-test"))
                {await AirDropChecks.Run();Record("PASS: individual airdrop fixture.");Application.Quit(0);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-milestone-only"))
                {await MilestoneChecks.RuntimeChecks();Record("PASS: focused v0.4 deployment fixture.");Application.Quit(0);return;}
                await RepairChecks.Run();
                await MilestoneChecks.RuntimeChecks();
                var squadUnit=Spawner.i.SpawnVehicle(Catalog.Definitions[0].unitPrefab,new Vector3(0,2,0).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,"Integration squad",1,true,null);
                await UniTask.Delay(150);
                var squad=squadUnit.GetComponent<Squad>();
                ParachuteKit.Equip(squad);
                Check(squad.Initialized&&squad.Members.Length==6&&squadUnit.damageables.Count>=7,"Native squad initialization did not register every soldier.");
                Check(RifleStations(squad.Vehicle),"Rifle squad should have six primary stations and one secondary launcher station.");
                Check(squad.AliveCount==6,"Spawned squad started with casualties.");
                Record("Native network-managed squad spawned: six soldiers, seven damageables, six primary stations and one secondary launcher station.");
                uint identity=squadUnit.persistentID.Id;
                squad.Members[2].Part.TakeDamage(1000,0,1,0,0,PersistentID.None);
                Check(squad.AliveCount==5&&!squadUnit.disabled&&!squad.Members[2].Hitbox.enabled,"An individual casualty killed the whole squad or retained its hitbox.");
                Check(!squad.CanFire(squad.Members[2].Weapon)&&squad.CanFire(squad.Members[0].Weapon),"Casualty did not remove only the dead soldier's weapon.");
                var gun=(Gun)squad.Members[0].Weapon;F.Set(gun,"bulletsLoaded",17);F.Set(gun,"magazines",3);
                Record("Native damage produced one casualty; remaining squad and weapons survived.");
                var carrierDef=Encyclopedia.i.aircraft.First(a=>a.unitName.Contains("Tarantula"));
                var manager=carrierDef.unitPrefab.GetComponent<Aircraft>().weaponManager;
                var loadout=new Loadout();bool assigned=false;
                foreach(var set in manager.hardpointSets)
                {
                    WeaponMount selection=null;
                    if(!assigned&&set.weaponOptions.Contains(Catalog.CargoMounts[0])){selection=Catalog.MountFor(0,true);assigned=true;}
                    loadout.WeaponSlots().Add(selection);
                    if(selection!=null)Record("Selected cargo set "+set.name+" with "+set.hardpoints.Count+" hardpoints.");
                }
                var carrier=Spawner.i.SpawnAircraft(null,carrierDef.unitPrefab,loadout,0,default(LiveryKey),new Vector3(6,35,0).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,null,"Integration transport",1,1);
                await UniTask.Delay(200);
                // The encyclopedia intentionally skips aircraft weapon initialization.
                // Initialize its native manager explicitly for this offline integration harness.
                foreach(var set in carrier.weaponManager.hardpointSets.Where(s=>s.weaponOptions.Contains(Catalog.CargoMounts[0])))
                    foreach(var hp in set.hardpoints)Record("Hardpoint "+set.name+": transform="+(hp.transform==null?"NULL":hp.transform.name)+", part="+(hp.part==null?"NULL":hp.part.name)+", detached="+(hp.part!=null&&hp.part.IsDetached())+", child="+(hp.transform!=null&&hp.transform.IsChildOf(carrier.transform)));
                Record("Cargo template="+Catalog.MountFor(0,true).prefab.name+", component="+(Catalog.MountFor(0,true).prefab.GetComponent<MountedUnit>()!=null)+", manager child="+carrier.weaponManager.transform.IsChildOf(carrier.transform));
                try{carrier.weaponManager.InitializeWeaponManager();}
                catch(NullReferenceException)
                {
                    // OrganizeWeaponStations ends by refreshing CombatHUD. This scene has no HUD;
                    // accept that specific missing UI only AFTER real cargo has been mounted.
                    Record("Cargo diagnostic: supplied="+string.Join(",",loadout.WeaponSlots().Select(m=>m==null?"none":m.jsonKey).ToArray())+"; actual="+string.Join(",",carrier.loadout.WeaponSlots().Select(m=>m==null?"none":m.jsonKey).ToArray()));
                    Record("Mounted cargo objects="+carrier.GetComponentsInChildren<MountedUnit>(true).Length+"; "+string.Join(";",carrier.GetComponentsInChildren<MountedUnit>(true).Select(c=>(c.definition==null?"NULL":c.definition.jsonKey)+",ammo="+c.ammo+",fired="+F.Get<bool>(c,"fired")).ToArray()));
                    foreach(var set in carrier.weaponManager.hardpointSets.Where(s=>s.weaponOptions.Contains(Catalog.CargoMounts[0])))foreach(var hp in set.hardpoints)
                    {var spawned=F.Get<GameObject>(hp,"spawnedPrefab");Record("Post mount "+set.name+" = "+(spawned==null?"NULL":spawned.name+", cargo="+spawned.GetComponentsInChildren<MountedUnit>(true).Length));}
                    if(CombatHUD.i!=null||Transport.Fresh(carrier).Length==0)throw;
                    Record("Native cargo mounted; encyclopedia-only missing CombatHUD refresh excluded.");
                }
                await UniTask.Delay(200);
                Check(carrier!=null&&carrier.IsServer&&Transport.Fresh(carrier).Length>0,"Native carrier loadout did not mount squad cargo.");
                Record("Native Tarantula spawned with fresh infantry cargo loadout.");
                // Encyclopedia assigns IDs but deliberately excludes unit registry entries.
                // Supply those entries so transport lookup can run without loading a real mission.
                UnitRegistry.persistentUnitLookup[squadUnit.persistentID]=new PersistentUnit(squadUnit,squadUnit.persistentID);
                UnitRegistry.persistentUnitLookup[carrier.persistentID]=new PersistentUnit(carrier,carrier.persistentID);
                squad.RememberHold();squad.SetMode(SquadMode.Carried,carrier.persistentID.Id,Transport.SeatsUsed(carrier));
                Unit lookup;Record("Board state="+squad.Mode+", alive="+squad.AliveCount+", squadID="+squadUnit.persistentID.Id+"/"+identity+", kinematic="+squadUnit.rb.isKinematic+", carrierID="+carrier.persistentID.Id+", carrier disabled="+carrier.disabled+", lookup="+carrier.persistentID.TryGetUnit(out lookup));
                Check(squad.Mode==SquadMode.Carried&&squad.AliveCount==5&&squadUnit.persistentID.Id==identity&&squadUnit.rb.isKinematic,"Boarding did not preserve the original surviving squad.");
                Check(Transport.Carried(carrier).Contains(squad),"Transport manifest does not contain survivors.");
                Check(F.Get<int>(gun,"bulletsLoaded")==17&&F.Get<int>(gun,"magazines")==3,"Boarding replenished ammunition.");
                Record("Boarding retained identity, five survivors and partial ammunition.");
                // This legacy fallback fixture places a carrier above the surface, not landed.
                // Animated landed deployment has its own correctly positioned fixture above.
                bool animated=Plugin.AnimatedDismount.Value;Plugin.AnimatedDismount.Value=false;
                try{squad.Deploy(carrier,false,0);}finally{Plugin.AnimatedDismount.Value=animated;}
                Check(squad.Mode==SquadMode.Ground&&!squadUnit.enabled&&squadUnit.rb.isKinematic&&squad.AliveCount==5,"Ground redeployment failed.");
                Check(squadUnit.persistentID.Id==identity&&F.Get<int>(gun,"bulletsLoaded")==17,"Ground redeployment changed identity or ammunition.");
                Record("Ground redeployment retained survivors and restored controlled infantry ground movement.");
                squad.SetMode(SquadMode.Carried,carrier.persistentID.Id,0);RepairChecks.MoveAircraft(carrier,Vector3.up*25);
                // Keep an explicit compatibility check for the optional legacy group
                // chute; shared individual/paired drops have their own fixture.
                bool individual=Plugin.IndividualAirdrop.Value;Plugin.IndividualAirdrop.Value=false;
                try{squad.Deploy(carrier,true,0);}finally{Plugin.IndividualAirdrop.Value=individual;}
                Check(squad.Mode==SquadMode.Airborne&&!squadUnit.enabled&&squad.Members[0].Model.Chute.activeSelf,"Airborne redeployment did not suspend navigation and deploy parachutes.");
                Check(squadUnit.persistentID.Id==identity&&squad.AliveCount==5&&F.Get<int>(gun,"bulletsLoaded")==17,"Airdrop restored casualties or ammunition.");
                Record("Airdrop retained the same surviving squad and deployed parachute models.");
                var freshCargo=Transport.Fresh(carrier)[0];
                var freshStation=F.Get<WeaponStation>(freshCargo,"weaponStation");
                var previousSquads=Squad.Live.Select(s=>s.Vehicle.persistentID.Id).ToArray();
                freshCargo.Fire(carrier,null,carrier.rb.velocity,freshStation,default(GlobalPosition));
                await UniTask.WaitUntil(()=>Squad.Live.Any(s=>!previousSquads.Contains(s.Vehicle.persistentID.Id))).Timeout(TimeSpan.FromSeconds(15));
                Check(Transport.Fresh(carrier).Length==0,"Deploying fresh cargo did not consume the native loadout.");
                Record("Native MountedUnit.Fire spawned an initialized infantry squad and consumed its cargo loadout.");
                await UniTask.WaitUntil(()=>squad.Mode==SquadMode.Ground||squad.Vehicle.disabled).Timeout(TimeSpan.FromSeconds(25));
                Check(!squad.Vehicle.disabled&&squad.Mode==SquadMode.Ground&&squad.DugIn&&!squad.Members[0].Model.Chute.activeSelf,"Parachute landing failed to restore dug-in ground controller.");
                Record("Recovered squad physically descended under parachutes and landed dug in.");
                var timer=System.Diagnostics.Stopwatch.StartNew();int soldiers=0;
                for(int i=0;i<50;i++)
                {
                    var u=Spawner.i.SpawnVehicle(Catalog.Definitions[0].unitPrefab,new Vector3(60+(i%10)*8,2,(i/10)*8).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,"Scale squad "+i,1,true,null);
                    Check(u.GetComponent<Squad>().Initialized,"Scale test failed to initialize a squad.");soldiers+=u.GetComponent<Squad>().AliveCount;
                }
                timer.Stop();Check(soldiers==300,"Scale test did not create 300 individual soldiers.");
                Record("300-soldier native spawn check: 50 squad units constructed in "+timer.ElapsedMilliseconds+" ms. This is a spawn check, not a gameplay FPS benchmark.");
                await UniTask.Delay(250);
                Record("PASS: offline native-host spawning, weapon initialization, individual damage, cargo loadout, survivor pickup state, ground deployment, airdrop state and 300-soldier construction.");
                Application.Quit(0);
            }
            catch(Exception ex){Record("FAIL: "+ex);Application.Quit(3);}
        }
    }
}
