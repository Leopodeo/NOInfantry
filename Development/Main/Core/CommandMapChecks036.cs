using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace NOInfantry.Squads
{
    internal static class CommandMapChecks036
    {
        private static void Check(bool ok,string text){if(!ok)throw new Exception(text);}
        private static void Record(string text){File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"map036.txt"),text+"\n");Plugin.Log.LogInfo("MAP036 "+text);}
        private static async UniTask CheckK92(Mission mission)
        {
            var saved=mission.aircraft.FirstOrDefault(a=>AircraftLandingZones.Get(a)?.Mode==EditorInsertion.Haho);
            Check(saved!=null,"The mission has no authored HAHO Ibis.");
            var lz=AircraftLandingZones.Get(saved).Point;
            bool noted=false;
            float until=Time.realtimeSinceStartup+145f;
            while(Time.realtimeSinceStartup<until)
            {
                if(saved.Unit is Aircraft aircraft)
                {
                    var pilot=aircraft.pilots.FirstOrDefault(p=>p!=null);
                    if(pilot!=null&&F.Get<PilotBaseState>(pilot,"currentState") is InfantryTransportPilotState state&&state.DropPlan.Valid&&!noted)
                    {
                        noted=true;
                        Record($"K92 planned exit {ParaFlight.Horizontal(state.DropPlan.Drop-lz).magnitude:F0} m out, height {state.DropPlan.Height:F0} m.");
                    }
                    var first=Squad.Live.FirstOrDefault(team=>team.CarrierId==aircraft.persistentID.Id&&
                        team.Flight!=null&&team.Flight.Members.Any(m=>m.Phase==FlightPhase.Falling||m.Phase==FlightPhase.Chute));
                    if(first!=null)
                    {
                        float offset=ParaFlight.Horizontal(aircraft.GlobalPosition()-lz).magnitude;
                        float altitude=(aircraft.GlobalPosition()-lz).y;
                        Check(offset>1000f&&altitude>300f,
                            $"Free-flying K92 Ibis dropped too close: horizontal {offset:F0} m, altitude {altitude:F0} m.");
                        Record($"PASS: free-flying K92 Ibis released a live jumper {offset:F0} m from the LZ, at {altitude:F0} m above it.");
                        return;
                    }
                }
                await UniTask.Delay(100,ignoreTimeScale:true);
            }
            throw new InvalidOperationException("The saved K92 Ibis never released a jumper.");
        }
        private static bool Skip()=>false;
        private static void KeepFixtureRunning(ref float __0){if(__0<=0f)__0=1f;}
        private static FactionHQ HQ(string name)
        {var go=new GameObject(name);go.SetActive(false);go.AddComponent<Mirage.NetworkIdentity>();var h=go.AddComponent<FactionHQ>();h.enabled=false;var supply=go.AddComponent<RearmMissionController>();supply.enabled=false;F.Set(h,"RearmMissionController",supply);go.SetActive(true);return h;}
        private static void Register(Unit unit)=>UnitRegistry.persistentUnitLookup[unit.persistentID]=new PersistentUnit(unit,unit.persistentID);
        private static Squad Spawn(int index,Vector3 position,FactionHQ hq)
        {
            var unit=Spawner.i.SpawnVehicle(Catalog.Definitions[index].unitPrefab,position.ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,"Command map fixture",1,true,null);
            unit.HQ.Value=hq;Register(unit);var s=unit.GetComponent<Squad>();s.Initialize();NavigationPolicy.Hold(s);return s;
        }
        private static async UniTask F7BoardingFixture(Player player,FactionHQ own,float y)
        {
            var def=Encyclopedia.i.aircraft.First(a=>a.unitName.Contains("Ibis"));
            var loadout=new Loadout();foreach(var set in def.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets)loadout.WeaponSlots().Add(null);
            var a=Spawner.i.SpawnAircraft(null,def.unitPrefab,loadout,1,default(LiveryKey),new Vector3(0,y+2.5f,0).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,null,"F7 boarding fixture",1,1);
            a.HQ.Value=own;TransportOverhaulChecks.Register(a);DoorRouting.Set(a,DoorOperation.Pickup,1);
            AccessTools.Property(typeof(Player),"Aircraft").SetValue(player,a,null);
            await UniTask.Delay(200);TransportOverhaulChecks.Landed(a);
            Check(Transport.GroundSafe(a),"Fixture Ibis is not ready for ground boarding");
            var first=Spawn(6,new Vector3(-15,y+.2f,-32),own);var second=Spawn(6,new Vector3(18,y+.2f,-32),own);
            var distant=Spawn(6,new Vector3(0,y+.2f,-420),own);
            var outsideOwner=Spawn(6,new Vector3(40,y+.2f,-30),own);outsideOwner.CommandOwner=player.SteamID+1;
            var id=first.Vehicle.persistentID.Id;var aid=a.persistentID.Id;
            Check(MapOrderReceipt.Apply(player,MapOrderReceipt.BoardAircraft(1,aid+999,new[]{id})).Accepted==0,"Foreign airframe order accepted");
            Check(MapOrderReceipt.Apply(player,MapOrderReceipt.BoardAircraft(2,aid,new[]{outsideOwner.Vehicle.persistentID.Id})).Accepted==0,"Other owner accepted");
            Check(MapOrderReceipt.Apply(player,MapOrderReceipt.BoardAircraft(3,aid,new[]{distant.Vehicle.persistentID.Id})).Accepted==1,"Remote F7 boarding order rejected");
            Check(distant.F7PickupAircraft==a&&distant.HasDestination&&distant.Mode==SquadMode.Ground,"Distant squad did not receive normal walking approach");
            NavigationPolicy.Hold(distant);AircraftBoardingOrder.Tick(distant);
            Check(distant.F7PickupAircraft==null,"Manual hold failed to cancel remote boarding");
            var invalid=MapOrderReceipt.BoardAircraft(4,aid,new[]{id});Check(MapOrderReceipt.Apply(player,invalid.Take(invalid.Length-1).ToArray()).Accepted==0,"Truncated packet accepted");
            Record("PASS: wrong aircraft, other owner, malformed order rejected; remote order accepted and manual Hold cancelled.");
            var f7go=new GameObject("F7 boarding fixture");var f7=f7go.AddComponent<SquadCommandUI>();f7.enabled=false;
            AccessTools.Method(typeof(SquadCommandUI),"Build").Invoke(f7,null);AccessTools.Method(typeof(SquadCommandUI),"Refresh").Invoke(f7,null);
            F.Get<GameObject>(f7,"canvas").SetActive(true);Canvas.ForceUpdateCanvases();
            var map=F.Get<CommandMapView>(f7,"commandMap");map.Fit();map.Center=Vector2.zero;map.Zoom=128;map.Refresh(own);Canvas.ForceUpdateCanvases();
            var click=Pointer(map,CommandMapView.Position(first.Vehicle),PointerEventData.InputButton.Left);map.OnPointerDown(click);map.OnPointerClick(click);
            var selected=F.Get<HashSet<uint>>(f7,"selected");Check(selected.SetEquals(new[]{id}),"F7 left click did not select only the intended squad");
            var before=first.Members[0].Part.transform.position;
            var board=Pointer(map,CommandMapView.Position(a),PointerEventData.InputButton.Right);map.OnPointerDown(board);map.OnPointerClick(board);
            Check(first.Mode==SquadMode.Boarding&&first.CarrierId==aid,"F7 right-click did not start physical boarding: "+F.Get<string>(f7,"mapOrderFeedback"));
            Check(second.Mode==SquadMode.Ground&&distant.Mode==SquadMode.Ground&&outsideOwner.Mode==SquadMode.Ground,"Unselected or unauthorized squad picked up");
            Check(Transport.SeatsUsed(a)==first.AliveCount,"Incorrect seat reservation");
            Check(MapOrderReceipt.Apply(player,MapOrderReceipt.BoardAircraft(5,aid,new[]{id})).Accepted==0,"Duplicate boarding accepted");
            Record("PASS: real F7 pointer callbacks selected one team, right-clicked own aircraft, received host order, reserved seats only for selected team; repeated order rejected.");
            float start=Time.time;bool moved=false,inside=false;
            while(first.Mode==SquadMode.Boarding&&Time.time-start<85f){TransportOverhaulChecks.Landed(a);moved|=Vector3.Distance(before,first.Members[0].Part.transform.position)>1f;inside|=first.Boarding?.Phases.Any(p=>p>=2)==true;await UniTask.Yield();}
            Check(first.Mode==SquadMode.Carried&&first.CarrierId==aid&&moved&&inside,"Selected squad failed to physically walk in: "+first.Mode+" moved="+moved+" inside="+inside);
            Check(first.Vehicle.persistentID.Id==id&&second.Mode==SquadMode.Ground&&Transport.Carried(a).Contains(first),"Squad identity, unselected state, or cargo registry changed");
            Record("PASS: selected original squad physically walked through the entrance and reached Carried; nearby unselected squad stayed outside.");
        }
        private static PointerEventData Pointer(CommandMapView map,GlobalPosition point,PointerEventData.InputButton button)
        {
            Vector2 local=map.Project(point);var screen=RectTransformUtility.WorldToScreenPoint(null,map.Viewport.TransformPoint(new Vector3(local.x,local.y,0)));
            return new PointerEventData(EventSystem.current){position=screen,pressPosition=screen,button=button};
        }
        internal static async UniTask Run(NetworkManagerNuclearOption net)
        {
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"map036.txt"),"Real native world, independent command-map component/input callbacks; ordinary mouse/remote acceptance separate.\n");
            var path=Environment.GetEnvironmentVariable("NOINF_MAP_FIXTURE_JSON");
            Check(!string.IsNullOrEmpty(path)&&File.Exists(path),"Missing owned empty mission input");
            bool cityFix=Environment.GetCommandLineArgs().Contains("--infantry-city044");
            bool maris=cityFix||Environment.GetCommandLineArgs().Contains("--infantry-maris037");
            bool k92=Environment.GetCommandLineArgs().Contains("--infantry-k92039");
            bool observeAir=Environment.GetCommandLineArgs().Contains("--infantry-air-delivery");
            bool reprisal=observeAir||Environment.GetCommandLineArgs().Contains("--infantry-reprisal413");
            var json=File.ReadAllText(path);
            if(Environment.GetCommandLineArgs().Contains("--infantry-alley"))
            {
                var test=Newtonsoft.Json.Linq.JObject.Parse(json);
                test["MapKey"]["Path"]="Terrain_naval";
                json=test.ToString();
            }
            if(maris)
            {
                var world=Newtonsoft.Json.Linq.JObject.Parse(json);
                world["MapKey"]["Path"]="Terrain1";
                world["airbases"]=new Newtonsoft.Json.Linq.JArray();
                json=world.ToString();
            }
            MissionGroup.Init();
            bool passengerProbe=Environment.GetCommandLineArgs().Any(arg=>arg=="--infantry-passenger-perf0910"||arg=="--infantry-passenger-bake0910"||arg=="--infantry-passenger-readout0911");
            var key=new MissionKey("Infantry Map UI Fixture",MissionGroup.User);bool foundNative=false;
            if(passengerProbe)
            {
                var group=MissionGroup.GetGroup("Free Flight");
                if(group!=null){
                    var freeKey=new MissionKey("Free Flight - Inverno Highlands",group);
                    if(group.TryGetJson(freeKey,out var nativeJson)&&!string.IsNullOrEmpty(nativeJson)){
                        key=freeKey;json=nativeJson;foundNative=true;
                        Record("Using native Free Flight - Inverno Highlands mission.");
                    }
                }
                if(!foundNative){
                    var details=NuclearOption.SceneLoading.MapLoader.i.Maps.First(m=>m.MapName.IndexOf("Inverno",StringComparison.OrdinalIgnoreCase)>=0);
                    var world=Newtonsoft.Json.Linq.JObject.Parse(json);
                    world["MapKey"]["Path"]=details.JsonKey.Path;world["MapKey"]["Type"]=details.JsonKey.Type.ToString();
                    json=world.ToString();
                    Record("Using native Inverno map key "+details.JsonKey);
                }
            }
            if(Environment.GetCommandLineArgs().Contains("--infantry-city-routes")&&
                Environment.GetCommandLineArgs().Contains("--infantry-quiet-routes"))
            {
                // Isolate travel from unrelated Population mission kills.
                // Keep native streets, scenery, buildings and collision intact.
                var streets=Newtonsoft.Json.Linq.JObject.Parse(json);
                foreach(var k in new[]{"aircraft","vehicles","ships","missiles","objectives","outcomes"})
                    streets[k]=new Newtonsoft.Json.Linq.JArray();
                json=streets.ToString();
                Record("Unopposed travel fixture. Population mobile units and mission events removed before native load.");
            }
            var args=new object[]{key,json,null,null};
            Check((bool)AccessTools.Method(typeof(MissionSaveLoad),"TryReadJson").Invoke(null,args),"Native map mission did not parse");var mission=(Mission)args[2];
            AccessTools.Method(typeof(Mission),"SetupNewMission").Invoke(mission,new object[]{mission});
            var patch=new Harmony("NOInfantry.Map036Fixture");
            if(Environment.GetCommandLineArgs().Contains("--infantry-msv")||maris||reprisal||Environment.GetCommandLineArgs().Any(a=>a=="--infantry-street032"||a=="--infantry-impact033"||a=="--infantry-ui080"||a=="--infantry-sidebar038")||Environment.GetCommandLineArgs().Any(arg=>arg=="--infantry-battle413"||arg=="--infantry-cruise072"||arg=="--infantry-approach094"||arg=="--infantry-swarm071"||arg=="--infantry-nearimpacts714"||arg=="--infantry-urban-reactions"||arg=="--infantry-stability714"||arg=="--infantry-defense073"||arg=="--infantry-airborne074"||arg=="--infantry-grasshopper043"||arg=="--infantry-release038"||arg=="--infantry-fight734"||arg=="--infantry-combat075"||arg=="--infantry-grenade716"||arg=="--infantry-urban716"||arg=="--infantry-hmg715"||arg=="--infantry-ai-aircraft"||arg=="--infantry-ground-transport"||arg=="--infantry-groundair077"||arg=="--infantry-mortar049"||arg=="--infantry-fob065"))
                patch.Patch(AccessTools.PropertySetter(typeof(TimeScaleManager),"Scale"),
                    prefix:new HarmonyMethod(typeof(CommandMapChecks036),nameof(KeepFixtureRunning)));
            var presence=AccessTools.Method(AccessTools.TypeByName("NuclearOption.Social.RichPresenceManager"),"SetMission");
            if(presence!=null)patch.Patch(presence,prefix:new HarmonyMethod(typeof(CommandMapChecks036),nameof(Skip)));
            patch.Patch(AccessTools.Method(typeof(Player),"HQChanged"),prefix:new HarmonyMethod(typeof(CommandMapChecks036),nameof(Skip)));
            try
            {
                // Match SinglePlayerMenu. OnStartServer waits for map settings,
                // then starts the mission. Calling StartMission here as well can
                // register the same airfield, objective and mobile units twice.
                MissionManager.SetMission(mission,false);
                await net.StartHostAsync(new HostOptions(SocketType.Offline,GameState.SinglePlayer,mission.MapKey));
                float startLimit=Time.realtimeSinceStartup+30f;
                while(!MissionManager.IsRunning&&Time.realtimeSinceStartup<startLimit)
                    await UniTask.Yield();
                Check(MissionManager.IsRunning&&MissionManager.CurrentMission==mission,
                    "The native host did not start the selected test mission.");
                await UniTask.Delay(600);
                if(Environment.GetCommandLineArgs().Contains("--infantry-passenger-readout0911")){await PassengerReadoutProbe0911.Run(mission);return;}
                if(passengerProbe){await PassengerPerfProbe0910.Run(mission,Environment.GetCommandLineArgs().Contains("--infantry-passenger-bake0910"));return;}
                if(k92){await CheckK92(mission);return;}
                if(observeAir&&Environment.GetCommandLineArgs().Contains("--infantry-reprisal413"))
                {
                    // Observe the same unaltered host mission from both sides of
                    // the transport system. Neither observer controls the pilots.
                    await UniTask.WhenAll(GroundTransport.ObserveReprisal(mission),AIAircraftChecks.ObserveAuthored(mission));
                    return;
                }
                if(observeAir){await AIAircraftChecks.ObserveAuthored(mission);return;}
                if(reprisal){await GroundTransport.ObserveReprisal(mission);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-hold201")){await HoldChecks201.Run();return;}
                Player player;Check(GameManager.GetLocalPlayer<Player>(out player)&&player!=null,"No native local player");
                // These native checks need actual server HQs, including mission statistics.
                // Combat actors publish tracking updates. A detached mock HQ cannot
                // send them on the private native server.
                bool realRescue=Environment.GetCommandLineArgs().Contains("--infantry-fight734")||Environment.GetCommandLineArgs().Contains("--infantry-base-crew")||Environment.GetCommandLineArgs().Contains("--infantry-door-gunners")||Environment.GetCommandLineArgs().Contains("--infantry-msv")||maris||Environment.GetCommandLineArgs().Contains("--infantry-airborne074")||Environment.GetCommandLineArgs().Any(a=>a=="--infantry-impact033"||a=="--infantry-ui080"||a=="--infantry-sidebar038"||a=="--infantry-hmg715")||Environment.GetCommandLineArgs().Any(a=>a=="--infantry-urban716"||a=="--infantry-urban-reactions"||a=="--infantry-cover041"||a=="--infantry-lookout040"||a=="--infantry-street032"||a=="--infantry-house032"||a=="--infantry-walkers030")||Environment.GetCommandLineArgs().Any(a=>a=="--infantry-sar048"||a=="--infantry-mortar049"||a=="--infantry-workflow050"||a=="--infantry-motor057"||a=="--infantry-motor058"||a=="--infantry-board061"||a=="--infantry-support062"||a=="--infantry-workflow072"||a=="--infantry-indirect072"||a=="--infantry-field076"||a=="--infantry-field075"||a=="--infantry-field074"||a=="--infantry-field073"||a=="--infantry-field071"||a=="--infantry-cargo070"||a=="--infantry-airframe069"||a=="--infantry-indirect068"||a=="--infantry-artillery068"||a=="--infantry-fob065"||a=="--infantry-engineer064"||a=="--infantry-cannon063"||a=="--infantry-perf059"||a=="--infantry-perf060"||a=="--infantry-ground-transport"||a=="--infantry-balance051"||a=="--infantry-balance051-legacy"||a=="--infantry-defaults052"||a=="--infantry-upgrade-defaults052"||a=="--infantry-adopted-defaults052");
                var nativeHQs=realRescue?UnityEngine.Object.FindObjectsOfType<FactionHQ>().Where(h=>h.IsServer).ToArray():new FactionHQ[0];
                Check(!realRescue||nativeHQs.Length>=2,"SAR reward test needs two genuine server-owned mission HQs");
                var own=realRescue?nativeHQs[0]:HQ("Map fixture friendly");var other=realRescue?nativeHQs[1]:HQ("Map fixture other");AccessTools.Property(typeof(Player),"HQ").SetValue(player,own,null);
                if(Environment.GetCommandLineArgs().Contains("--infantry-perf059")){await PerformanceProbe059.Run(own);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-perf060")){await PerformanceProbe060.Run(mission);return;}
                float y=Environment.GetCommandLineArgs().Contains("--infantry-top-low")?600f:6000f;
                var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);floor.layer=PhysicsLayers.Statics;floor.transform.position=new Vector3(0,y-.25f,0);floor.transform.localScale=new Vector3(1800,.5f,1800);Physics.SyncTransforms();
                if(Environment.GetCommandLineArgs().Contains("--infantry-msv"))
                {await DroneLauncherChecks.Run(own,other,y,floor);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-f7board098")){await F7BoardingFixture(player,own,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-base-crew")||
                    Environment.GetCommandLineArgs().Contains("--infantry-urban-reactions")||
                    Environment.GetCommandLineArgs().Contains("--infantry-motion031")||
                    Environment.GetCommandLineArgs().Contains("--infantry-stills031"))
                {
                    ModelAssets.Init();
                    var deck=new Material(ModelAssets.Material.shader);
                    if(deck.HasProperty("_BaseColor"))deck.SetColor("_BaseColor",new Color(.44f,.448f,.46f));
                    if(deck.HasProperty("_Smoothness"))deck.SetFloat("_Smoothness",.13f);
                    floor.GetComponent<Renderer>().sharedMaterial=deck;
                }
                if(Environment.GetCommandLineArgs().Contains("--infantry-presentation031"))
                {
                    ModelAssets.Init();
                    floor.GetComponent<Renderer>().enabled=false;
                    await PresentationChecks031.Run(own,y);
                    if(Environment.GetCommandLineArgs().Contains("--infantry-ibis-body718"))await IbisBodyChecks718.Run(own,y);
                    return;
                }
                if(Environment.GetCommandLineArgs().Any(arg=>arg=="--infantry-mercator-turnaround"||arg=="--infantry-mercator-guns"))
                {await MercatorChecks.Ground(own,y);return;}
                if(cityFix){await CityCombatChecks044.Run(own,other,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-airfield030"))
                {await AircraftWalkerChecks.Run(own,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-column030"))
                {await GroundTransport.TestQueueBraking(own,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-return030"))
                {await GroundTransport.TestReturningWalkers(own,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-urban-reactions"))
                {
                    var issues=new System.Collections.Generic.List<Exception>();
                    try{await NearImpactChecks714.Run(own,other,y);}
                    catch(Exception ex){issues.Add(ex);Record("Impact checks failed "+ex);}
                    try{await SoldierCoverChecks.Run(own,other,y);}
                    catch(Exception ex){issues.Add(ex);Record("Cover checks failed "+ex);}
                    try{await LookoutChecks.Run(own,other,y);}
                    catch(Exception ex){issues.Add(ex);Record("Lookout checks failed "+ex);}
                    try{await SoldierCoverChecks.SharedBlock(own,other,y);}
                    catch(Exception ex){issues.Add(ex);Record("Shared cover checks failed "+ex);}
                    if(issues.Count>0)throw new AggregateException(issues);
                    return;
                }
                if(Environment.GetCommandLineArgs().Contains("--infantry-city-routes"))
                {floor.SetActive(false);await WalkerMissionChecks.Neighborhood(own);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-urban716"))
                {await UrbanShelterChecks716.Run(own,other);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-house032"))
                {await BuildingAccessChecks032.Run(own);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-alley"))
                {await WalkerMissionChecks.Alleys(own,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-street032"))
                {await StreetChecks032.Run(own,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-door-gunners"))
                {await CabinDefenseChecks.Run(own,other,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-base-crew"))
                {
                    await AirfieldCrew.AuditCustom(own,y);
                    floor.SetActive(false);
                    await UniTask.Delay(1900);
                    using(var sw=new StreamWriter(Path.Combine(BepInEx.Paths.GameRootPath,"ground-crew-validation.txt")))
                    {
                        int sites=0,people=0,unstaffed=0;bool refueled=false;
                        foreach(var saved in MissionManager.CurrentMission.airbases)
                        {
                            var field=saved?.Airbase;
                            if(!field||field.disabled||field.AttachedAirbase)continue;
                            var crews=field.GetComponent<AirfieldCrew>()??field.gameObject.AddComponent<AirfieldCrew>();
                            int n=crews.Audit(field,sw,out var missing);
                            unstaffed+=missing;
                            if(n>0)sites++;
                            if(!refueled&&field.CurrentHQ)refueled=crews.AuditRefuel(sw);
                            people+=n;
                            sw.Flush();
                        }
                        Check(unstaffed==0,$"{unstaffed} aircraft starts lacked a full service pair");
                        Check(refueled,"No Ibis could be serviced");
                        Check(people>0&&sites>=2,"No airfield detail");
                        sw.WriteLine($"PASS {sites} airbases {people} crew");
                    }
                    return;
                }
                if(Environment.GetCommandLineArgs().Contains("--infantry-walkers030"))
                {floor.SetActive(false);await WalkerMissionChecks.Run(own,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-battle413"))
                {await GroundTransport.TestCombatDismount(own,other,y);return;}
                if(maris){await MarisShelterChecks.Run(own,other,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-cover041"))
                {await SoldierCoverChecks.Run(own,other,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-lookout040"))
                {await LookoutChecks.Run(own,other,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-release038"))
                {await AIAircraftChecks.CheckReleasePlan(own,other,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-ai-warning088"))
                {await AIAircraftChecks.CheckInterruptedAssignments(own,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-ai-aircraft"))
                {await AIAircraftChecks.Run(y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-fight734"))
                {
                    // This test uses a Unity primitive. Use a shader available in the
                    // player so its surface is visible in the posture capture.
                    ModelAssets.Init();
                    var groundMaterial=new Material(ModelAssets.Material.shader);
                    if(groundMaterial.HasProperty("_BaseColor"))groundMaterial.SetColor("_BaseColor",new Color(.25f,.289f,.29f));
                    if(groundMaterial.HasProperty("_Smoothness"))groundMaterial.SetFloat("_Smoothness",.07f);
                    floor.GetComponent<Renderer>().sharedMaterial=groundMaterial;
                    await CombatManeuverChecks.Run(own,other,y);
                    return;
                }
                if(Environment.GetCommandLineArgs().Contains("--infantry-ground-transport"))
                {
                    // Render the inspection floor with the same supported shader as the vehicles.
                    ModelAssets.Init();
                    var surface=floor.GetComponent<Renderer>();
                    surface.sharedMaterial=ModelAssets.Material;
                    var paint=new MaterialPropertyBlock();
                    paint.SetTexture("_BaseMap",Texture2D.whiteTexture);
                    paint.SetTexture("_MainTex",Texture2D.whiteTexture);
                    paint.SetColor("_BaseColor",new Color(.25f,.265f,.25f));
                    surface.SetPropertyBlock(paint);
                    await GroundTransportChecks.Run(player,own,other,y);
                    return;
                }
                if(Environment.GetCommandLineArgs().Contains("--infantry-kar047"))
                {await KarTransportChecks.Run(player,own,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-context048"))
                {await TransportContextChecks.Run(player,own,other,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-cargo070"))
                {await CargoEmptyChecks070.Run(player,own,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-groundair077"))
                {await GroundAircraftChecks077.Run(own,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-orders079"))
                {await CommandOrders079.Run(own,other,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-nearimpacts714"))
                {await NearImpactChecks714.Run(own,other,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-stability714"))
                {await DroneStabilityChecks714.Run(player,own,other,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-ibis-body718"))
                {floor.GetComponent<Renderer>().enabled=false;await IbisBodyChecks718.Run(own,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-ibis-calibrate718"))
                {floor.GetComponent<Renderer>().enabled=false;IbisBodyCalibration718.Run(y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-art097")){floor.GetComponent<Renderer>().enabled=false;await ArtFinishChecks097.Run(y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-faction095")){floor.GetComponent<Renderer>().enabled=false;await FactionVisualChecks095.Run(y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-ibis-visual717"))
                {floor.GetComponent<Renderer>().enabled=false;await IbisVisualChecks717.Run(own,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-grenade716"))
                {await GrenadePresentationChecks716.Run(own,other,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-impact033"))
                {await HmgPresentationChecks715.Run(own,other,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-hmg715"))
                {await HmgPresentationChecks715.Run(own,other,y);await InfantryCombatChecks075.Run(own,other,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-pallet711"))
                {await DronePalletChecks711.Run(own,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-indirect072")){floor.transform.localScale=new Vector3(12000,.5f,12000);Physics.SyncTransforms();}
                if(Environment.GetCommandLineArgs().Contains("--infantry-field073")){var material=new Material(ModelAssets.Material);material.mainTexture=Texture2D.whiteTexture;if(material.HasProperty("_BaseMap"))material.SetTexture("_BaseMap",Texture2D.whiteTexture);material.color=new Color(.3f,.34f,.3f);if(material.HasProperty("_BaseColor"))material.SetColor("_BaseColor",material.color);floor.GetComponent<Renderer>().sharedMaterial=material;}
                if(Environment.GetCommandLineArgs().Any(a=>a=="--infantry-balance051"||a=="--infantry-balance051-legacy")){await BalanceChecks051.Run(player,own,y);return;}
                if(Environment.GetCommandLineArgs().Any(a=>a.Contains("defaults052"))){await DefaultsChecks052.Run(player,own,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-workflow072")){await WorkflowChecks072.Run(player,own,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-indirect072")){await IndirectChecks072.Run(player,own,other,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-models089"))
                {await SupportModelCheck089.Run(own,y,floor.GetComponent<Renderer>());return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-models088"))
                {await EquipmentChecks088.Run(own,y,floor.GetComponent<Renderer>());return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-credit095"))
                {await DroneCreditChecks095.Run(player,own,other,y);return;}
                if(Environment.GetCommandLineArgs().Any(arg=>arg=="--infantry-contacts096"||arg=="--infantry-swarm071"))
                {await DroneContactChecks096.Run(player,own,other,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-combat075"))
                {await InfantryCombatChecks075.Run(own,other,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-grasshopper043"))
                {
                    EquipmentChecks088.StyleFloor(floor.GetComponent<Renderer>());
                    await SupplyGlideChecks.Run(player,own,other,y);
                    return;
                }
                if(Environment.GetCommandLineArgs().Contains("--infantry-airborne074"))
                {await AirbornePlannerChecks074.Run(player,own,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-defense073"))
                {await DroneDefenseChecks073.Run(own,other,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-cruise072"))
                {await DroneCruiseChecks072.Run(own,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-cricket099"))
                {await CricketLaunchChecks099.Run(player,own,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-approach094"))
                {
                    floor.transform.localScale=new Vector3(6600,.5f,6600);
                    Physics.SyncTransforms();
                    await DroneApproachChecks094.Run(own,other,y);
                    return;
                }
                if(Environment.GetCommandLineArgs().Contains("--infantry-strike091")){await StrikeAndDefaultsChecks091.Run(own,other,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-drone090")){await NativeDroneChecks090.Run(player,own,other,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-ui080")){await UIUpgradeChecks080.Run(player,own,other,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-pallet093"))
                {
                    await DroneChecks079.CheckInternalLaunch(player,own,y,"QuadVTOL1",ReconDroneRack.PalletMount,CargoBayOccupancy.Bays.Front);
                    await DroneChecks079.CheckInternalLaunch(player,own,y,"QuadVTOL1",ReconDroneRack.PalletMount,CargoBayOccupancy.Bays.Rear);
                    if(Encyclopedia.i.aircraft.Any(d=>d.jsonKey=="Aryx_CargoPlane1"))
                        await DroneChecks079.CheckInternalLaunch(player,own,y,"Aryx_CargoPlane1",ReconDroneRack.PalletMount);
                    return;
                }
                if(Environment.GetCommandLineArgs().Contains("--infantry-front092"))
                {
                    await DroneChecks079.CheckInternalLaunch(player,own,y,"QuadVTOL1",ReconDroneRack.PalletMount,CargoBayOccupancy.Bays.Front);
                    await DroneChecks079.CheckInternalLaunch(player,own,y,"QuadVTOL1",ReconDroneRack.PalletMount,CargoBayOccupancy.Bays.Rear);
                    return;
                }
                if(Environment.GetCommandLineArgs().Contains("--infantry-drone087pallet"))
                {await DroneChecks079.CheckInternalLaunch(player,own,y,"QuadVTOL1",ReconDroneRack.PalletMount,CargoBayOccupancy.Bays.Rear);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-drone087audit"))
                {
                    var lines=Encyclopedia.i.aircraft.Where(d=>d?.unitPrefab!=null).SelectMany(d=>
                        d.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets.Select(set=>
                        $"{d.jsonKey} | {d.unitName} | {set.name} | {set.hardpoints?.Count} pts/{set.hardpoints?.Sum(h=>h.bayDoors?.Length??0)} doors | "+
                        string.Join(", ",set.weaponOptions.Where(m=>m?.info!=null).Take(14).Select(m=>m.jsonKey+":"+m.info.weaponName))));
                    var missiles=Encyclopedia.i.missiles.Where(d=>d?.unitPrefab!=null).Select(d=>
                        d.jsonKey+" | "+d.unitName+" | "+d.unitPrefab.GetComponent<Missile>()?.GetWeaponInfo()?.weaponName+" | "+d.unitPrefab.GetComponent<Missile>()?.GetYield());
                    System.IO.File.WriteAllLines(System.IO.Path.Combine(BepInEx.Paths.GameRootPath,"drone087audit.txt"),lines.Concat(missiles));
                    return;
                }
                if(Environment.GetCommandLineArgs().Contains("--infantry-drone079")){await DroneChecks079.Run(player,own,other,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-stabo078")){await StaboChecks078.Run(player,own,other,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-field076")){await FieldChecks076.Run(player,own,other,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-field075")){await FieldChecks075.Run(player,own,other,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-field074")){await FieldChecks074.Run(player,own,other,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-field073")){await FieldExpansionChecks073.Run(player,own,other,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-field071")){await FieldChecks071.Run(player,own,other,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-airframe069")){await AirframeChecks069.Run(own,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-indirect068")){await IndirectChecks068.Run(player,own,other,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-artillery068")){await ArtilleryChecks068.Run(own,other,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-fob065")){await FobPlacementChecks065.Run(player,own);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-engineer064")){await EngineerTransportChecks064.Run(own,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-cannon063")){await CannonShellChecks063.Run(player,own,other,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-support062")){await SupportChecks062.Run(player,own,other,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-board061")){await BoardingChecks061.Run(own,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-motor058")){await MotorbikeChecks058.Run(y,own);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-motor057")){await MotorbikeChecks057.Run(player,own,other,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-workflow050")){await WorkflowChecks050.Run(player,own,other,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-mortar049")){await MortarContactChecks049.Run(own,other,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-sar048")){await SARChecks048.Run(player,own,other,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-top045")){await TopAttackChecks045.Run(own,other,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-combat045")){await CombatChecks045.Run(player,own,other,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-primrose043")){await PrimroseChecks043.Run(player,own,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-roadmap042")){await RoadmapChecks042.Run(own,other,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-combat038")){await FeatureChecks038.Run(null,null,player,own,other,y);return;}
                var first=Spawn(6,new Vector3(-70,y+.2f,-40),own);var second=Spawn(6,new Vector3(70,y+.2f,30),own);
                var hidden=Spawn(6,new Vector3(280,y+.2f,0),other);
                await UniTask.Delay(200);
                var f7go=new GameObject("Command map036 fixture");var f7=f7go.AddComponent<SquadCommandUI>();f7.enabled=false;
                AccessTools.Method(typeof(SquadCommandUI),"Build").Invoke(f7,null);AccessTools.Method(typeof(SquadCommandUI),"Refresh").Invoke(f7,null);
                var canvas=F.Get<GameObject>(f7,"canvas");canvas.SetActive(true);Canvas.ForceUpdateCanvases();
                var map=F.Get<CommandMapView>(f7,"commandMap");map.Fit();
                Check(map.HasTerrain,"Native terrain sprite did not load in the real game world");
                Check(map.InfantryMarkers==2,"Friendly map did not show both squads or revealed hidden infantry");
                var point=new GlobalPosition(100,y,140);var roundtrip=map.Unproject(map.Project(point));
                Check(Mathf.Abs(point.x-roundtrip.x)<.02f&&Mathf.Abs(point.z-roundtrip.z)<.02f,"Map world coordinates do not round-trip");
                var nativeImage=F.Get<GameObject>(DynamicMap.i,"mapImage").GetComponent<Image>();var originalColor=nativeImage.color;var originalMaterial=nativeImage.material;
                var nativeSelection=F.Get<List<MapIcon>>(DynamicMap.i,"selectedIcons").ToArray();
                var click=Pointer(map,CommandMapView.Position(first.Vehicle),PointerEventData.InputButton.Left);map.OnPointerDown(click);map.OnPointerClick(click);
                var selected=F.Get<HashSet<uint>>(f7,"selected");Check(selected.SetEquals(new[]{first.Vehicle.persistentID.Id}),"Map click did not independently select the first squad");
                map.Select(second.Vehicle.persistentID.Id,true);Check(selected.Count==2,"Map additive selection failed");
                var move=Pointer(map,new GlobalPosition(0,y,230),PointerEventData.InputButton.Right);map.OnPointerDown(move);map.OnPointerClick(move);await UniTask.Delay(150);
                Check(first.ManualDestination&&second.ManualDestination&&!first.AutonomousObjectives&&!second.AutonomousObjectives,"Map move bypassed native manual-order ownership");
                Check(Vector3.Distance(first.Destination.ToLocalPosition(),second.Destination.ToLocalPosition())>20f,"Multi-squad move assigned the same formation location");
                Check(nativeSelection.SequenceEqual(F.Get<List<MapIcon>>(DynamicMap.i,"selectedIcons")),"Independent selection changed native map/target selection");
                Check(nativeImage.color==originalColor&&nativeImage.material==originalMaterial,"Command map changed the native map material/color");
                Record("PASS native terrain sprite, coordinate conversion, hidden-contact filtering, independent multi-selection, separated native move orders and unchanged native selection/material.");
                NavigationPolicy.Hold(first);NavigationPolicy.Hold(second);

                var definition=Encyclopedia.i.aircraft.First(d=>d.unitName.Contains("Ibis"));var loadout=new Loadout();bool mounted=false;
                foreach(var set in definition.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets)
                {var mount=!mounted&&set.weaponOptions.Contains(Catalog.CargoMounts[10])?Catalog.CargoMounts[10]:null;loadout.WeaponSlots().Add(mount);mounted|=mount!=null;}
                Check(mounted,"No fresh airborne cargo mount");
                var carrier=Spawner.i.SpawnAircraft(null,definition.unitPrefab,loadout,1,default(LiveryKey),new Vector3(0,y+2000,0).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,null,"Map LZ transport",1,1);
                carrier.HQ.Value=own;Register(carrier);await UniTask.Delay(150);
                try{carrier.weaponManager.InitializeWeaponManager();}catch(NullReferenceException ex){if(!ex.StackTrace.Contains("OrganizeWeaponStations"))throw;}
                var rampBodies=Dismount.RampDoors(carrier).OfType<CargoRamp>().Select(r=>F.Get<AeroPart>(r,"rampPart").rb).ToArray();
                foreach(var part in carrier.GetAllParts().Where(p=>p!=null&&p.rb!=null))part.rb.isKinematic=!rampBodies.Contains(part.rb);
                AccessTools.Property(typeof(Player),"Aircraft").SetValue(player,carrier,null);
                var one=Spawn(10,carrier.transform.position,own);one.SetMode(SquadMode.Carried,carrier.persistentID.Id,10);
                var two=Spawn(10,carrier.transform.position,own);two.SetMode(SquadMode.Carried,carrier.persistentID.Id,20);
                var lzOne=new Vector3(-260,y+.04f,180).ToGlobalPosition();var lzTwo=new Vector3(250,y+.04f,-180).ToGlobalPosition();
                TeamLandingZones.Request(one,carrier,lzOne);TeamLandingZones.Request(two,carrier,lzTwo);
                Check(ParachutePlan.For(carrier).Mode==1&&!ParachutePlan.For(carrier).HasLZ,"Team LZ did not select HALO or replaced the aircraft-wide LZ");
                Check(TeamLandingZones.Has(one)&&TeamLandingZones.Has(two)&&Vector3.Distance(TeamLandingZones.For(one,carrier).LZ.ToLocalPosition(),TeamLandingZones.For(two,carrier).LZ.ToLocalPosition())>400,"Distinct squad LZs were overwritten");
                ParachutePlan.Set(carrier,1,false,default(GlobalPosition));Check(TeamLandingZones.For(one,carrier).Mode==1,"Explicit HALO mode override was lost");ParachutePlan.Set(carrier,2,false,default(GlobalPosition));
                one.Deploy(carrier,true,0);var captured=one.Flight.LZ;
                ParachutePlan.Set(carrier,1,false,default(GlobalPosition));Check(one.Flight.JumpMode==2&&one.Flight.LZ==captured,"In-flight deployment did not keep its copied plan");
                ParachutePlan.Set(carrier,2,false,default(GlobalPosition));
                var fresh=Transport.Fresh(carrier).Single();TeamLandingZones.Request(fresh,carrier,lzTwo);
                var existing=Squad.Live.ToArray();
                // No cockpit was spawned in this fixture; native local-only ramp messages require it.
                AccessTools.Property(typeof(Player),"Aircraft").SetValue(player,null,null);
                try{fresh.Fire(carrier,null,Vector3.zero,F.Get<WeaponStation>(fresh,"weaponStation"),default(GlobalPosition));}
                finally{AccessTools.Property(typeof(Player),"Aircraft").SetValue(player,carrier,null);}
                await UniTask.Delay(200);
                var deployed=Squad.Live.FirstOrDefault(s=>s!=null&&!existing.Contains(s)&&s.CarrierId==carrier.persistentID.Id);
                Check(deployed!=null&&deployed.Flight!=null&&deployed.Flight.HasLZ&&deployed.Flight.JumpMode==1&&Vector3.Distance(deployed.Flight.LZ.ToLocalPosition(),lzTwo.ToLocalPosition())<1f,"Native fresh cargo lost its individual LZ during activation");
                Record("PASS two recovered teams keep separate LZs; HALO auto-select, explicit mode override, immutable released plan and native fresh cargo LZ transfer.");
                if(Environment.GetCommandLineArgs().Any(a=>a=="--infantry-map037"||a=="--infantry-map038"))await CommandMapChecks037.Run(f7,map,player,own,other,first,one,y);
                if(Environment.GetCommandLineArgs().Contains("--infantry-workflow044")){await WorkflowChecks044.Run(f7,map,player,own,other,carrier,first,one,two,y);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-map038"))await CommandMapChecks038.Run(f7,map,player,own,first,y);
                if(Environment.GetCommandLineArgs().Contains("--infantry-map038"))await FeatureChecks038.Run(f7,map,player,own,other,y);
                AccessTools.Method(typeof(SquadCommandUI),"Refresh").Invoke(f7,null);Canvas.ForceUpdateCanvases();map.Fit();
                await CargoStyleChecks.Capture(canvas.GetComponent<Canvas>(),"f7-command-map036.png");
                map.Center=Vector2.zero;map.ChangeZoom(1f/map.Zoom);
                await CargoStyleChecks.Capture(canvas.GetComponent<Canvas>(),"f7-command-map036-overview.png");
                AccessTools.Method(typeof(SquadCommandUI),"Close").Invoke(f7,null);Check(selected.Count==0&&F.Get<HashSet<int>>(f7,"freshSelected").Count==0,"Closing map retained selection");
                FrameHitchCapture.Start(.6f);await UniTask.Delay(900);
                Check(!FrameHitchCapture.Active&&FrameHitchCapture.LastPath!=null&&File.Exists(FrameHitchCapture.LastPath),"Bounded frame trace did not finish/save");
                Check(File.ReadAllText(FrameHitchCapture.LastPath).Contains("maintenance_ms"),"Frame trace columns missing");
                Record("PASS native command-map screenshot, cleared selection on close and bounded CSV frame capture. Ordinary player and remote acceptance remain separate.");
            }
            finally{patch.UnpatchSelf();}
        }
    }
}

