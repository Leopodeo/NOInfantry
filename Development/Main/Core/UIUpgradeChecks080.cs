using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace NOInfantry.Squads
{
    internal static class UIUpgradeChecks080
    {
        private static string Report=>Path.Combine(BepInEx.Paths.GameRootPath,"ui080.txt");
        private static void Check(bool result,string message)
        {
            if(!result)throw new InvalidOperationException("UI080: "+message);
        }
        private static void Note(string message)
        {
            File.AppendAllText(Report,message+"\n");
            Plugin.Log.LogInfo("UI080 "+message);
        }
        private static Button Find(Transform pane,string title) =>
            pane.GetComponentsInChildren<Button>(true).FirstOrDefault(b=>b.gameObject.activeInHierarchy&&b.GetComponentInChildren<TMP_Text>(true)?.text==title)
            ??pane.GetComponentsInChildren<Button>(true).First(b=>b.name==title||b.GetComponentInChildren<TMP_Text>(true)?.text==title);

        private static async UniTask Capture(Canvas canvas,string file)
        {
            var mode=canvas.renderMode;var camera=canvas.worldCamera;float distance=canvas.planeDistance;
            try{await CargoStyleChecks.Capture(canvas,file,Screen.width,Screen.height);}
            finally{canvas.renderMode=mode;canvas.worldCamera=camera;canvas.planeDistance=distance;}
        }

        private static void CaptureNative(VirtualMFD mfd,DynamicMap map,string filename="ui080-native.png")
        {
            var first=mfd.GetComponentInParent<Canvas>().rootCanvas;
            var second=F.Get<Canvas>(map,"maximizedMapCanvas").rootCanvas;
            var canvases=new[]{first,second}.Distinct().ToArray();
            var setup=canvases.Select(c=>(Canvas:c,Mode:c.renderMode,Camera:c.worldCamera,Plane:c.planeDistance)).ToArray();
            var go=new GameObject("Native map review camera");
            var camera=go.AddComponent<Camera>();
            camera.enabled=false;
            camera.clearFlags=CameraClearFlags.SolidColor;
            camera.backgroundColor=new Color(.06f,.08f,.1f);
            camera.cullingMask=1<<5;
            int width=Screen.width,height=Screen.height;
            var screen=new RenderTexture(width,height,24);
            var photo=new Texture2D(width,height,TextureFormat.RGB24,false);
            var previous=RenderTexture.active;
            try
            {
                camera.targetTexture=screen;
                foreach(var canvas in canvases)
                {
                    foreach(var node in canvas.GetComponentsInChildren<Transform>(true))node.gameObject.layer=5;
                    canvas.renderMode=RenderMode.ScreenSpaceCamera;
                    canvas.worldCamera=camera;
                    canvas.planeDistance=canvas==first?1f:1.1f;
                }
                Canvas.ForceUpdateCanvases();
                camera.Render();
                RenderTexture.active=screen;
                photo.ReadPixels(new Rect(0,0,width,height),0,0);
                photo.Apply();
                File.WriteAllBytes(Path.Combine(BepInEx.Paths.GameRootPath,filename),photo.EncodeToPNG());
            }
            finally
            {
                foreach(var prior in setup)
                {
                    prior.Canvas.renderMode=prior.Mode;
                    prior.Canvas.worldCamera=prior.Camera;
                    prior.Canvas.planeDistance=prior.Plane;
                }
                camera.targetTexture=null;
                RenderTexture.active=previous;
                screen.Release();
                UnityEngine.Object.Destroy(screen);
                UnityEngine.Object.Destroy(photo);
                UnityEngine.Object.Destroy(go);
            }
        }

        internal static async UniTask Run(Player player,FactionHQ own,FactionHQ enemy,float y)
        {
            File.WriteAllText(Report,"Actual virtual MFD and command map fixture\n");
            if(Environment.GetCommandLineArgs().Contains("--infantry-ui081wide"))
            {
                Screen.SetResolution(1920,1080,FullScreenMode.Windowed);
                float end=Time.realtimeSinceStartup+3;
                while(Screen.width!=1920&&Time.realtimeSinceStartup<end)await UniTask.Yield();
                Note("Requested 1920 x 1080, engine reported "+Screen.width+" x "+Screen.height+".");
            }
            var map=DynamicMap.i;
            // WaitShowJoinMenu calls SetFaction asynchronously, clearing the native icon lookup.
            // Issue orders only after that initial faction handoff, as in a joined mission.
            float readyUntil=Time.realtimeSinceStartup+12;
            while((F.Get<FactionHQ>(map,"HQ")!=own||!DynamicMap.mapMaximized)&&Time.realtimeSinceStartup<readyUntil)
                await UniTask.Yield();
            Check(F.Get<FactionHQ>(map,"HQ")==own,"Native faction has not finished loading");

            var terrain=F.Get<GameObject>(map,"mapImage").GetComponent<Image>();
            Color color=terrain.color;
            var material=terrain.material;
            map.Maximize();
            await UniTask.Delay(150);
            var mfd=Resources.FindObjectsOfTypeAll<VirtualMFD>()
                .FirstOrDefault(m=>m.gameObject.scene.IsValid()&&m.gameObject.activeInHierarchy);
            Check(mfd!=null&&DynamicMap.mapMaximized,"native map did not maximize");
            var screens=F.Get<List<MFDScreen>>(mfd,"rightScreens");
            var buttons=F.Get<List<Button>>(mfd,"rightButtons");
            int index=screens.FindIndex(s=>s!=null&&s.shortName=="INF");
            Check(index==3&&screens.Count==buttons.Count,"INF did not use the spare slot on the right");
            Check(screens.Take(3).Select(s=>s.shortName).SequenceEqual(new[]{"PALA","TGT","MIS"})&&
                F.Get<List<MFDScreen>>(mfd,"leftScreens").Take(3).Select(s=>s.shortName).SequenceEqual(new[]{"BDF","MAP","HUD"}),
                "existing MFD screens were displaced");

            var rifle=IndirectChecks068.Spawn(6,new Vector3(-30,y+.1f,45),own);
            var artillery=IndirectChecks068.Spawn(12,new Vector3(70,y+.1f,40),own);
            var outsider=IndirectChecks068.Spawn(2,new Vector3(250,y+.1f,20),enemy);
            await UniTask.Yield();
            foreach(var s in new[]{rifle,artillery,outsider})map.AddIcon(s.Vehicle.persistentID);
            map.SelectIcon(rifle.Vehicle);
            Check(NativeInfantryPage.Selection(map).SequenceEqual(new[]{rifle}),"native icon selection unavailable");
            NavigationPolicy.SetSquad(rifle,true);rifle.HoldFire=false;
            buttons[index].onClick.Invoke();
            var page=F.Get<GameObject>(screens[index],"displayPanel");
            if(!page.activeInHierarchy)
                throw new InvalidOperationException("INF native button did not open the page. Persistent listeners="+buttons[index].onClick.GetPersistentEventCount());
            Check(page.GetComponent<RectTransform>().rect.width>220f,"native page has no measurable space");
            var helper=page.GetComponent<NativeInfantryPage>();
            var feedback=F.Get<TMP_Text>(helper,"feedback");
            await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
            var frame=(RectTransform)mfd.GetComponentInParent<Canvas>().rootCanvas.transform;
            var corners=new Vector3[4];
            page.GetComponent<RectTransform>().GetWorldCorners(corners);
            Check(frame.rect.Contains(frame.InverseTransformPoint(corners[0]))&&frame.rect.Contains(frame.InverseTransformPoint(corners[2])),
                "native command panel clipped its canvas");
            if(Environment.GetCommandLineArgs().Contains("--infantry-ui081wide"))
                Check(Screen.width==1920&&Screen.height==1080,"fixture did not enter the requested wide display mode");
            Note("Native page fits "+Screen.width+" x "+Screen.height+".");
            Find(page.transform,"HOLD POSITION").onClick.Invoke();
            Check(!rifle.AutonomousObjectives&&rifle.DugIn&&feedback.text.StartsWith("APPLIED"),"native HOLD did not apply and acknowledge");
            var packet=MapOrderReceipt.Ground(201,15,new[]{rifle.Vehicle.persistentID.Id,outsider.Vehicle.persistentID.Id});
            var commandResult=MapOrderReceipt.Apply(player,packet);
            Check(commandResult.Status==MapOrderReceipt.State.Partial&&commandResult.Accepted==1&&commandResult.Requested==2,
                "host did not reject the hostile unit in a batched order");
            Check(MapOrderReceipt.Decode(MapOrderReceipt.Snapshot(commandResult),out var mirrored)&&mirrored.Id==201&&
                mirrored.Status==MapOrderReceipt.State.Partial,"receipt codec lost the request or partial outcome");
            Check(MapOrderReceipt.Apply(player,packet.Take(packet.Length-1).ToArray()).Status==MapOrderReceipt.State.Rejected,
                "truncated command passed validation");
            NativeInfantryPage.AcceptReceipt(mirrored);
            Check(feedback.text.StartsWith("APPLIED"),"an unrelated receipt replaced the current command feedback");
            rifle.HoldFire=false;
            Find(page.transform,"FOLLOW OBJECTIVES").onClick.Invoke();
            Check(rifle.AutonomousObjectives,"native objective order was not applied");
            Find(page.transform,"HOLD FIRE").onClick.Invoke();
            Check(rifle.HoldFire&&NativeInfantryPage.Selection(map).Contains(rifle),"native fire toggle lost selection");
            Find(page.transform,"WEAPONS FREE").onClick.Invoke();
            Check(!rifle.HoldFire,"native weapons-free toggle failed");
            Check(terrain.color==color&&terrain.material==material,"INF page changed native map image styling");
            var movePoint=new Vector3(-250,y,165).ToGlobalPosition();
            Find(page.transform,"MOVE TO").onClick.Invoke();
            Check(helper.Commit(movePoint,Vector2.zero)&&MapRoutes.Count(rifle)==1&&feedback.text.StartsWith("APPLIED"),
                "native Move To did not produce a host-confirmed route");
            Find(page.transform,"ADD WAYPOINT").onClick.Invoke();
            Check(helper.Commit(new Vector3(-385,y,180).ToGlobalPosition(),Vector2.zero)&&MapRoutes.Count(rifle)==2&&
                feedback.text.StartsWith("APPLIED"),"native Add Waypoint did not append to the active route");
            Check(NativeInfantryPage.QueueMapWaypoint(map,new Vector3(-430,y,195).ToGlobalPosition(),new Vector2(-1,-1))&&
                MapRoutes.Count(rifle)==3,"native Shift-click path did not append to the same route queue");
            var mixed=MapOrderReceipt.Route(301,new[]{rifle,outsider},movePoint,false);
            Check(MapOrderReceipt.Apply(player,mixed).Status==MapOrderReceipt.State.Partial&&MapRoutes.Count(outsider)==0,
                "route receipt accepted a squad from another faction");
            Check(MapOrderReceipt.Apply(player,mixed.Take(mixed.Length-1).ToArray()).Status==MapOrderReceipt.State.Rejected,
                "truncated route receipt changed squad movement");
            NavigationPolicy.Hold(rifle);
            if(!NativeInfantryPage.Selection(map).Contains(rifle))map.SelectIcon(rifle.Vehicle);
            AccessTools.Method(typeof(NativeInfantryPage),"Refresh").Invoke(page.GetComponent<NativeInfantryPage>(),null);
            CaptureNative(mfd,map);
            Note("PASS existing side buttons, real INF OnClick, native selection, halt/objectives and reversible fire orders.");

            map.UnselectAll();
            map.SelectIcon(artillery.Vehicle);
            NavigationPolicy.Hold(artillery);
            AccessTools.Method(typeof(NativeInfantryPage),"Refresh").Invoke(helper,null);
            Check(F.Get<Button>(helper,"fireMode").IsActive()&&F.Get<Button>(helper,"point").IsActive(),"Fire mission controls missing from Orders.");
            Find(page.transform,"MARK FIRE MISSION").onClick.Invoke();
            var at=new Vector3(300,y,470).ToGlobalPosition();
            Check(helper.Commit(at,new Vector2(-1,-1))&&feedback.text.StartsWith("APPLIED")&&IndirectFire.Visible(own).Any(m=>m.Crews.Contains(artillery.Vehicle.persistentID.Id)),
                "INF fire command did not produce a native-map point mission");
            Note("PASS selected native artillery dispatched through the existing fire mission service.");

            Find(page.transform,"Roster").onClick.Invoke();
            await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
            CaptureNative(mfd,map,"ui080-inf-roster.png");
            map.UnselectAll();
            page.GetComponentInChildren<TMP_InputField>(true).text="#"+artillery.Vehicle.persistentID.Id;
            var rosterRows=F.Get<List<Button>>(helper,"rosterRows");
            Check(rosterRows.Count(b=>b.gameObject.activeInHierarchy)==1,"The native roster did not filter by unit ID.");
            rosterRows.First(b=>b.gameObject.activeInHierarchy).onClick.Invoke();
            Check(NativeInfantryPage.Selection(map).SequenceEqual(new[]{artillery})&&!SquadCommandUI.IsOpen,
                "The INF roster did not select the artillery on the native map.");
            NativeInfantryRosterChecks.Run(helper,map,rifle,artillery);
            Find(page.transform,"Support").onClick.Invoke();
            await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
            CaptureNative(mfd,map,"ui080-inf-support.png");
            Check(IndirectMapInput.Selection(map).Contains(artillery.Vehicle)&&F.Get<Button>(helper,"fireMode").IsActive(),"Switching tabs lost the selected mortar");
            bool automatic=artillery.MortarAutomatic;
            F.Get<Button>(helper,"fireMode").onClick.Invoke();
            Check(automatic!=artillery.MortarAutomatic,"INF support controls did not change mortar mode. "+feedback.text);
            map.UnselectAll();
            AccessTools.Method(typeof(NativeInfantryPage),"Refresh").Invoke(helper,null);
            var allMode=F.Get<Button>(helper,"allMortars");
            Check(allMode.IsActive(),"No selection should expose explicit all-mortar action on Support");
            allMode.onClick.Invoke();
            Check(artillery.MortarAutomatic==automatic,"All-team mode did not toggle without a selection");
            Find(page.transform,"Orders").onClick.Invoke();

            var definition=Encyclopedia.i.aircraft.First(d=>Transport.IsIbis(d));
            var template=definition.unitPrefab.GetComponent<Aircraft>();
            var loadout=LoadoutWeaponSlots.Create(template.weaponManager.hardpointSets.Select(_=>(WeaponMount)null).ToList());
            var carrier=Spawner.i.SpawnAircraft(null,definition.unitPrefab,loadout,1,default(LiveryKey),
                new Vector3(330,y+220,330).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,null,"UI test Ibis",1,1);
            carrier.HQ.Value=own;
            TransportOverhaulChecks.Register(carrier);
            var property=AccessTools.Property(typeof(Player),"Aircraft");
            property.SetValue(player,carrier,null);
            map.UnselectAll();
            AccessTools.Method(typeof(NativeInfantryPage),"Refresh").Invoke(helper,null);
            var mark=Find(page.transform,"MARK LANDING ZONE");
            Check(mark.gameObject.activeInHierarchy,"airborne shortcuts did not appear with local carrier");
            mark.onClick.Invoke();
            Check(helper.Commit(new Vector3(120,y,350).ToGlobalPosition(),new Vector2(-1,-1))&&
                ParachutePlan.For(carrier).HasLZ&&ParachutePlan.For(carrier).Mode==2,
                "native INF LZ did not update the existing HAHO plan");
            var priorZone=CommandLandingZones.Active;
            mark.onClick.Invoke();
            Check(helper.Commit(new GlobalPosition(float.NaN,0,0),new Vector2(-1,-1))&&
                feedback.text.StartsWith("REJECTED")&&CommandLandingZones.Active==priorZone,
                "invalid LZ did not show rejection or replaced the valid plan");
            var para=IndirectChecks068.Spawn(10,new Vector3(328,y+.1f,340),own);
            para.SetMode(SquadMode.Carried,carrier.persistentID.Id,0);
            F.Set(carrier,"radarAlt",220f);
            Find(page.transform,"Aircraft").onClick.Invoke();
            helper.CheckNativeFlightPages(carrier);
            await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
            CaptureNative(mfd,map,"ui080-inf-aircraft.png");
            Find(page.transform,"Cargo and airdrop plan").onClick.Invoke();
            Find(page.transform,"Select all aboard").onClick.Invoke();
            await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
            CaptureNative(mfd,map,"ui080-inf-manifest.png");
            var individual=new Vector3(200,y,360).ToGlobalPosition();
            Find(page.transform,"Assign selected squads a landing zone").onClick.Invoke();
            Check(helper.Commit(individual,new Vector2(-1,-1))&&TeamLandingZones.TryGet(para,out var assigned)&&
                Vector3.Distance(assigned.ToLocalPosition(),individual.ToLocalPosition())<1f,
                "INF did not assign a per-squad drop point.");
            Find(page.transform,"Use aircraft LZ for selected squads").onClick.Invoke();
            Check(!TeamLandingZones.TryGet(para,out _),"INF did not restore the aircraft landing zone for selected cargo.");
            Find(page.transform,"Deploy selected · Parachute").onClick.Invoke();
            Check(para.Flight!=null&&para.Flight.JumpMode==2&&para.Flight.HasLZ&&
                Vector3.Distance(para.Flight.LZ.ToLocalPosition(),priorZone.Point.ToLocalPosition())<1,
                "INF selected airdrop did not release the recovered squad with the aircraft LZ.");
            Check(DynamicMap.mapMaximized&&!SquadCommandUI.IsOpen&&!TransportUI.IsOpen,
                "Native INF actions opened a legacy menu.");
            Note("PASS INF-only roster selection, mortar mode, per-squad LZ assignment, and selected airdrop.");

            property.SetValue(player,null,null);
            var holder=new GameObject("UI 080 F7 fixture");
            var f7=holder.AddComponent<SquadCommandUI>();
            f7.enabled=false;
            map.SelectIcon(rifle.Vehicle);
            Find(page.transform,"OPEN F7 COMMAND MAP").onClick.Invoke();
            Check(!DynamicMap.mapMaximized&&!page.activeInHierarchy&&SquadCommandUI.IsOpen,"INF-to-F7 transition left both maps or neither active");
            var canvas=F.Get<GameObject>(f7,"canvas");
            var commandMap=F.Get<CommandMapView>(f7,"commandMap");
            var selected=F.Get<HashSet<uint>>(f7,"selected");
            Check(selected.SetEquals(new[]{rifle.Vehicle.persistentID.Id}),"handoff did not preserve chosen squad");
            var inspector=F.Get<TMP_Text>(f7,"inspectorTitle");
            Check(inspector.text.Contains("Infantry Squad"),"inspector did not show the selected squad");
            Canvas.ForceUpdateCanvases();
            var workspace=F.Get<RectTransform>(f7,"workspace");
            var rootRect=(RectTransform)canvas.transform;
            workspace.GetWorldCorners(corners);
            Check(rootRect.rect.Contains(rootRect.InverseTransformPoint(corners[0]))&&
                rootRect.rect.Contains(rootRect.InverseTransformPoint(corners[2])),"F7 workspace extended outside its canvas");
            var destination=commandMap.Viewport.TransformPoint(commandMap.Project(movePoint));
            commandMap.OnPointerClick(new PointerEventData(EventSystem.current)
                {button=PointerEventData.InputButton.Right,position=RectTransformUtility.WorldToScreenPoint(null,destination)});
            Check(MapRoutes.Count(rifle)==1&&F.Get<TMP_Text>(f7,"mapReceipt").text.Contains("Move ordered"),
                "F7 direct move did not receive a host acknowledgment");
            NavigationPolicy.Hold(rifle);
            var rifleId=rifle.Vehicle.persistentID.Id;
            var artilleryId=artillery.Vehicle.persistentID.Id;
            var artilleryRow=NativeInfantryRosterChecks.AvailableRow(f7,artillery.Vehicle,artillery.Spec.Name);
            Check(artilleryRow.gameObject.activeInHierarchy,"Artillery roster entry is hidden.");
            artilleryRow.onClick.Invoke();
            Check(selected.SetEquals(new[]{artilleryId}),"Plain roster click did not replace selection.");
            Check(!F.Get<TMP_Text>(f7,"mapReceipt").text.Contains("Move ordered"),
                "A receipt for the previous unit remained in the new selection.");
            commandMap.Select(rifleId,true);
            Check(selected.SetEquals(new[]{artilleryId,rifleId}),"Ctrl selection did not add a unit.");
            commandMap.Select(rifleId,true);
            Check(selected.SetEquals(new[]{artilleryId}),"Ctrl selection did not remove the same unit.");

            F.Get<Button>(f7,"mapFire").onClick.Invoke();
            Check(F.Get<Button>(f7,"cancelTool").gameObject.activeInHierarchy,"The active map tool has no shared cancel button.");
            var input=new PointerEventData(EventSystem.current){button=PointerEventData.InputButton.Left,
                position=RectTransformUtility.WorldToScreenPoint(null,destination),
                pressPosition=RectTransformUtility.WorldToScreenPoint(null,destination)+new Vector2(-120,-80)};
            commandMap.OnBeginDrag(input);commandMap.OnDrag(input);commandMap.OnEndDrag(input);
            Check(selected.SetEquals(new[]{artilleryId}),"Dragging while a map tool was armed changed selection.");
            var missionsBeforeCancel=IndirectFire.Visible(own).Select(m=>m.Id).ToArray();
            int routeBeforeCancel=MapRoutes.Count(artillery);
            input.button=PointerEventData.InputButton.Right;
            commandMap.OnPointerDown(input);commandMap.OnPointerClick(input);
            Check(F.Get<SquadCommandUI.MapTool>(f7,"mapTool")==SquadCommandUI.MapTool.None&&
                selected.SetEquals(new[]{artilleryId})&&MapRoutes.Count(artillery)==routeBeforeCancel&&
                IndirectFire.Visible(own).Select(m=>m.Id).SequenceEqual(missionsBeforeCancel),
                "Right-click cancelled a tool and also issued an order or changed selection.");
            var beforeList=commandMap.Center;
            F.Get<Button>(f7,"listButton").onClick.Invoke();
            Check(!commandMap.gameObject.activeInHierarchy&&F.Get<TMP_InputField>(f7,"rosterSearch").gameObject.activeInHierarchy&&
                F.Get<TMP_Text>(f7,"mapReceipt").gameObject.activeInHierarchy,"List view lost search or command feedback.");
            F.Get<Button>(f7,"listButton").onClick.Invoke();
            Check(commandMap.Center==beforeList&&selected.SetEquals(new[]{artilleryId}),"Returning to the map changed selection or position.");
            Note("PASS shared roster selection, Ctrl toggle, modal drag safety, right-click cancellation, and retained selection and map view.");
            var before=commandMap.Viewport.rect;
            var refresh=AccessTools.Method(typeof(SquadCommandUI),"Refresh");
            selected.Clear();
            selected.Add(artillery.Vehicle.persistentID.Id);
            refresh.Invoke(f7,null);
            Canvas.ForceUpdateCanvases();
            Check(commandMap.Viewport.rect.size==before.size,"changing commands caused map viewport resize");
            var scale=F.Get<TMP_Text>(commandMap,"scaleText");
            string prior=scale.text;
            commandMap.ChangeZoom(.125f);
            Check(prior!=scale.text,"map distance scale did not update on zoom");
            F.Get<Button>(f7,"showEquipment").onClick.Invoke();
            var rows=F.Get<RectTransform>(f7,"rows");
            Check(!rows.GetComponentsInChildren<Button>(false).Any(b=>b.GetComponentInChildren<TMP_Text>(true).text.Contains("Infantry Squad")),
                "equipment filter leaked infantry roster entries");
            Check(((IDictionary)F.Get<object>(commandMap,"markers")).Contains(rifle.Vehicle.persistentID.Id),
                "roster filter changed map visibility");
            F.Get<Button>(f7,"showInfantry").onClick.Invoke();
            var bulk=F.Get<Button>(f7,"selectAvailable");
            Check(bulk.gameObject.activeInHierarchy,"No bulk selection in a multi-squad roster.");
            bulk.onClick.Invoke();
            Check(selected.Contains(rifleId)&&selected.Contains(artilleryId)&&!selected.Contains(outsider.Vehicle.persistentID.Id),
                "Selecting the infantry roster omitted friendlies or included an enemy.");
            F.Get<Button>(f7,"showAll").onClick.Invoke();
            var search=F.Get<TMP_InputField>(f7,"rosterSearch");
            search.text="#"+artillery.Vehicle.persistentID.Id;
            Check(rows.GetComponentsInChildren<Button>(false).Length==1&&
                !rows.GetComponentsInChildren<Button>(false).Any(b=>b.GetComponentInChildren<TMP_Text>(true).text.Contains("Infantry Squad")),
                "search did not narrow the roster by ID");
            Check(((IDictionary)F.Get<object>(commandMap,"markers")).Contains(rifle.Vehicle.persistentID.Id),
                "search removed a unit from the map");
            F.Get<Button>(f7,"listButton").onClick.Invoke();
            Check(!commandMap.gameObject.activeInHierarchy&&!bulk.gameObject.activeInHierarchy,
                "List view leaked the command map or a bulk action with one match.");
            search.onSubmit.Invoke(search.text);
            Check(commandMap.gameObject.activeInHierarchy&&selected.SetEquals(new[]{artilleryId}),
                "Submitting a single roster result did not select and locate the matching unit.");
            F.Get<Button>(f7,"resetSearch").onClick.Invoke();
            Check(search.text==""&&selected.SetEquals(new[]{artilleryId})&&rows.GetComponentsInChildren<Button>(false).Length>=2,
                "Clearing search changed the selection or failed to restore the roster.");
            Note("PASS direct filters, select shown, exact ID lookup, Enter to locate, clear search and receipt reset.");
            var controls=F.Get<Dictionary<byte,Button>>(f7,"controls");
            Check(controls[8].gameObject.activeInHierarchy,"artillery contact picker unavailable");
            controls[8].onClick.Invoke();
            Check(!commandMap.gameObject.activeInHierarchy&&F.Get<Button>(f7,"pickerBack").gameObject.activeInHierarchy,
                "contact picker left command map or lost back action");
            F.Get<Button>(f7,"pickerBack").onClick.Invoke();
            Check(commandMap.gameObject.activeInHierarchy&&selected.Contains(artillery.Vehicle.persistentID.Id),
                "contact picker did not return to the retained selection");
            commandMap.Fit();
            await Capture(canvas.GetComponent<Canvas>(),"ui080-f7.png");
            Find(canvas.transform,"NATIVE MAP").onClick.Invoke();
            Check(!SquadCommandUI.IsOpen&&DynamicMap.mapMaximized&&NativeInfantryPage.Selection(map).SequenceEqual(new[]{artillery}),
                "F7 return to native map lost the selected unit");
            Note("PASS native Move To and Add Waypoint with host confirmation, F7 click-to-move and responsive viewport, roster ID search, contact-picker return and two-way selection handoff.");
            if(!page.activeInHierarchy)buttons[index].onClick.Invoke();
            helper.CheckStationStart();
            var site=new Vector3(-125,y+.1f,70);
            // The indirect-fire fixture deliberately empties every secondary, including supplies.
            // Use an ordinary native engineer spawn so the panel sees real construction inventory.
            var type=Array.FindIndex(Catalog.Specs,s=>SupportTeams.Engineer(s));
            var vehicle=Spawner.i.SpawnVehicle(Catalog.Definitions[type].unitPrefab,site.ToGlobalPosition(),Quaternion.identity,Vector3.zero,own,"Builder",1,true,null);
            vehicle.HQ.Value=own;
            UnitRegistry.persistentUnitLookup[vehicle.persistentID]=new PersistentUnit(vehicle,vehicle.persistentID);
            var engineer=vehicle.GetComponent<Squad>();engineer.Initialize();NavigationPolicy.Hold(engineer);engineer.HoldFire=true;
            var gun=FieldEmplacements.Spawn(1,own,site+Vector3.right*20,Quaternion.identity);
            var how=FieldEmplacements.Spawn(3,own,site+Vector3.right*40,Quaternion.identity);
            await UniTask.Delay(250);
            var lookup=F.Get<Dictionary<Unit,UnitMapIcon>>(map,"iconLookup");
            foreach(var unit in new Unit[]{engineer.Vehicle,gun.Vehicle,how.Vehicle})if(!lookup.ContainsKey(unit))map.AddIcon(unit.persistentID);
            helper.CheckStation(map,gun,false);
            helper.CheckStation(map,how,true);
            await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
            CaptureNative(mfd,map,"ui080-inf-howitzer.png");
            helper.CheckProjects(map,engineer);
            await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
            CaptureNative(mfd,map,"ui080-inf-projects.png");
            helper.CheckPlacementTool();
            Note("PASS native direct gun and howitzer controls, engineer selection, nine construction recipes, placement and cancel.");
        }
    }
}

