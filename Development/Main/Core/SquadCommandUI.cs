using System;
using System.Collections.Generic;
using System.Linq;
using NuclearOption.Networking;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
namespace NOInfantry.Squads
{
    internal sealed partial class SquadCommandUI:MonoBehaviour
    {
        private static SquadCommandUI instance;
        private GameObject canvas;
        private RectTransform rows;
        private NativeCargoView factory;
        private TMP_Text status;
        private readonly HashSet<uint> selected=new HashSet<uint>();
        private float refresh;private int rowUsed;private readonly List<Button> rowPool=new List<Button>();
        private readonly System.Collections.Generic.Dictionary<byte,Button> controls=new System.Collections.Generic.Dictionary<byte,Button>();
        private readonly HashSet<int> freshSelected=new HashSet<int>();
        // A pilot's weapon lock is not the unit selected on the tactical map.
        // Keep a separate, explicit manual mortar designation from the F7 contact picker.
        private bool choosingMortarTarget;
        private bool choosingDemolitionTarget;
        private Button demolitionButton;
        private Button deploymentOptions;
        private bool showDeploymentOptions;
        private uint chosenMortarTarget;
        private int targetPage;
        private ScrollRect listScroll;
        private const int TargetPageSize=40;
        private const CursorFlags cursor=(CursorFlags)(1<<21);
        private void Awake(){instance=this;}
        internal static void Toggle(){if(instance!=null)instance.Show();}
        internal static void OpenFromNativeMap(IEnumerable<uint> ids)
        {
            if(instance==null||!MissionManager.IsRunning)return;
            if(!IsOpen)instance.Show();
            if(!IsOpen)return;
            instance.selected.Clear();instance.freshSelected.Clear();instance.selected.UnionWith(ids);
            instance.mapMode=true;instance.planningDrop=false;instance.Refresh();instance.commandMap.Fit();
            instance.mapFramed=true;
        }
        internal static void CloseMenu(){if(instance!=null)instance.Close();}
        private void Close()
        {
            MenuFlightSafety.ArmFireRelease();
            ClearMapTools();planningDrop=false;choosingMortarTarget=choosingDemolitionTarget=false;targetPage=0;
            pendingMapOrder=0;mapOrderFeedback=null;mapOrderFailed=false;
            selected.Clear();freshSelected.Clear();showDeploymentOptions=false;
            if(canvas!=null&&canvas.activeSelf)
            {
                rosterFilter=0;
                rosterQuery="";
                if(rosterSearch!=null)rosterSearch.SetTextWithoutNotify("");
                if(aboardScroll!=null&&listScroll!=null)ScrollRosterHome();
                canvas.SetActive(false);
            }
            CursorManager.SetFlag(cursor,false);
        }
        private void OnDestroy(){Close();if(canvas!=null)Destroy(canvas);if(instance==this)instance=null;}
        private void Update()
        {
            if(!MissionManager.IsRunning){Close();chosenMortarTarget=0;NativeInfantryPage.LastFireTarget=0;targetPage=0;mapFramed=false;return;}
            if(!InfantryCargoPanel.IsOpen&&!NuclearOption.MissionEditorScripts.InputFieldChecker.InsideInputField&&
                !NativeInfantryPage.TextEntryFocused&&
                (rosterSearch==null||!rosterSearch.isFocused))
            {
                if(Plugin.MortarFireShortcut!=null&&Plugin.MortarFireShortcut.Value.IsDown())FireMission();
                if(Input.GetKeyDown(Plugin.CommandMapKey.Value))Show();
            }
            if(canvas==null||!canvas.activeSelf)return;
            if(Input.GetKeyDown(KeyCode.Escape))
            {
                if(rosterSearch!=null&&rosterSearch.isFocused)rosterSearch.DeactivateInputField();
                else if(CancelMapTool())Refresh();
                else if(choosingMortarTarget||choosingDemolitionTarget)
                {choosingMortarTarget=choosingDemolitionTarget=false;Refresh();}
                else if(planningDrop)ToggleDropPlanner();
                else Close();
                return;
            }
            if(pendingMapOrder!=0&&Time.unscaledTime>=mapOrderDeadline)
            {
                pendingMapOrder=0;SetMapFeedback("No host confirmation. Check the unit’s state before retrying.",true);
                refresh=0;
            }
            if(Time.unscaledTime>=refresh){refresh=Time.unscaledTime+.6f;Refresh();}
            if(mapMode&&commandMap!=null&&Time.unscaledTime>=nextMapMotion){nextMapMotion=Time.unscaledTime+.1f;commandMap.UpdatePositions();}
        }
        private void Show()
        {
            if(!MissionManager.IsRunning)return;
            TransportUI.CloseMenu();
            if(canvas==null)
            {
                try{Build();}
                catch(Exception e){Plugin.Log.LogError("F7 construction failed: "+e);if(canvas!=null)Destroy(canvas);canvas=null;CursorManager.SetFlag(cursor,false);TransportUI.Notice("F7 could not open; error saved in LogOutput.log.");return;}
            }
            else if(canvas.activeSelf){Close();return;}
            seenNotice=TransportUI.NoticeRevision;
            canvas.SetActive(true);CursorManager.SetFlag(cursor,true);Refresh();
            // Network readiness must never prevent the first local layout.
            try{MapRoutes.RequestSnapshot();}catch(Exception e){Plugin.Log.LogWarning("F7 route snapshot unavailable: "+e);}
            if(commandMap!=null&&mapMode&&!mapFramed)
            {Canvas.ForceUpdateCanvases();commandMap.Fit();mapFramed=true;}
        }
        private void Build()
        {
            // A persistent controller can outlive a scene-owned canvas. Never
            // reuse rows/buttons from the previous mission's destroyed view.
            rowPool.Clear();aboardPool.Clear();controls.Clear();rowUsed=aboardUsed=0;
            selected.Clear();freshSelected.Clear();mapTool=MapTool.None;mapFramed=false;
            var button=NativeTransportView.Donor();
            factory=new NativeCargoView{template=button,textTemplate=button.GetComponentInChildren<TMP_Text>(true)};
            canvas=new GameObject("Infantry squad orders",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));
            var c=canvas.GetComponent<Canvas>();c.renderMode=RenderMode.ScreenSpaceOverlay;c.sortingOrder=90;
            var scaler=canvas.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1920,1080);scaler.matchWidthOrHeight=.5f;
            var panel=NativeCargoView.Rect("Infantry command workspace",canvas.transform);panel.anchorMin=panel.anchorMax=new Vector2(.5f,.5f);panel.sizeDelta=new Vector2(1400,960);
            workspace=panel;FitWorkspace();
            Surface(panel,PanelTone);
            var title=Ink(panel,"Infantry Command",31,InkTone);NativeCargoView.Place(title.rectTransform,24,-12,-650,-54);
            var line=NativeCargoView.Rect("Header divider",panel);NativeCargoView.Place(line,24,-91,-24,-92);Surface(line,LineTone).raycastTarget=false;
            string[] labels={"HOLD POSITION","FOLLOW OBJECTIVES","FIRE MODE","CHOOSE FIRE TARGET","WALK OUT","AIRDROP","FAST ROPE","SPECIAL FORCES RESCUE","SELECT ALL ABOARD","HOLD FIRE","JUMP MODE","RESCUE HANDOVER","DEPLOY SELECTED"};
            byte[] actions={0,1,6,8,3,4,5,9,14,15,17,18,20};
            for(int i=0;i<labels.Length;i++)
            {
                byte action=actions[i];
                controls[action]=factory.Button(panel,labels[i],()=>{if(action==6)ToggleMortars();else Command(action);});
            }
            deploymentOptions=factory.Button(panel,"DEPLOYMENT OPTIONS",()=>{
                showDeploymentOptions=!showDeploymentOptions;
                Refresh();
            });
            status=Ink(panel,"",16,MutedTone);NativeCargoView.Place(status.rectTransform,24,-56,-24,-88);
            var area=NativeCargoView.Rect("Squad list",panel);listArea=area;NativeCargoView.Place(area,1040,-185,-24,-850);var viewport=NativeCargoView.Rect("Viewport",area);NativeCargoView.Stretch(viewport);viewport.gameObject.AddComponent<Image>().color=Color.clear;viewport.gameObject.AddComponent<RectMask2D>();
            rows=NativeCargoView.Rect("Rows",viewport);rows.anchorMin=new Vector2(0,1);rows.anchorMax=Vector2.one;rows.pivot=new Vector2(.5f,1);
            listScroll=area.gameObject.AddComponent<ScrollRect>();listScroll.viewport=viewport;listScroll.content=rows;listScroll.horizontal=false;listScroll.movementType=ScrollRect.MovementType.Clamped;listScroll.scrollSensitivity=30;
            var close=factory.Button(panel,"CLOSE  F7 / ESC",Close);
            ButtonTheme(close);NativeCargoView.Bottom((RectTransform)close.transform,24,16,180,40);
            demolitionButton=factory.Button(panel,"PLANT CHARGE",()=>{
                ClearMapTools();choosingDemolitionTarget=true;choosingMortarTarget=false;targetPage=0;
                Refresh();listScroll.verticalNormalizedPosition=1f;
            });
            NativeCargoView.Bottom((RectTransform)demolitionButton.transform,1196,16,180,40);
            demolitionButton.gameObject.SetActive(false);
            BuildCommandMap(panel);BuildEngineeringControls(panel);BuildFieldControls(panel);BuildDock(panel);BuildWorkspaceToolbar(panel);
            foreach(var control in controls.Values)control.gameObject.SetActive(false);
            LayoutDock();
        }
        private Button Row(string label,Action click)
        {
            Button b;
            if(rowUsed<rowPool.Count)
            {
                b=rowPool[rowUsed];
                b.onClick.RemoveAllListeners();
                b.onClick.AddListener(()=>click());
            }
            else
            {
                b=factory.Button(rows,label,click);
                rowPool.Add(b);
            }
            rowUsed++;
            b.interactable=true;
            // The contact picker and roster share pooled rows.
            if(choosingMortarTarget||choosingDemolitionTarget)
            {
                var text=b.GetComponentInChildren<TMP_Text>(true);
                text.fontSize=16;
                text.margin=new Vector4(10,0,10,0);
                text.alignment=TextAlignmentOptions.Center;
                text.richText=false;
                text.enableWordWrapping=true;
                text.maxVisibleLines=2;
                text.text=label;
                var mark=b.transform.Find("Roster symbol");
                var rail=b.transform.Find("Selection rail");
                if(mark!=null)mark.gameObject.SetActive(false);
                if(rail!=null)rail.gameObject.SetActive(false);
                ButtonTheme(b);
            }
            if(!b.gameObject.activeSelf)b.gameObject.SetActive(true);
            return b;
        }
        internal static string NavigationStatus(Squad squad)
        {
            string pressure=squad.Combat.UnderFire?"  ·  Under fire":"";
            if(squad.Mode==SquadMode.Ground)
            {
                if(squad.Spec.Key==FieldSpotter.Key&&squad.TryGetComponent<FieldSpotter>(out var observer)&&observer.Count>0)
                    return "Designating "+observer.Count+(observer.Count==1?" target":" targets")+pressure;
                var shelter=UrbanShelter.Description(squad);
                if(shelter!=null)return shelter+pressure;
                if(squad.Combat.FlankMask!=0)return squad.Combat.Returning?"Regrouping":"Flanking";
                if(squad.Combat.WalkingToCover||squad.Combat.CoverFeet!=null||squad.Combat.CoverOffset.sqrMagnitude>.01f)
                    return "Taking cover"+pressure;
                if(squad.ManualDestination&&(squad.Combat.PausedAdvance||squad.Combat.ProneMask!=0))
                    return "Map order paused"+pressure;
                if(squad.ThreatDetour.Active)return "Avoiding strong opposition"+pressure;
                bool moving=squad.Server?squad.HasDestination:squad.RemoteHasDestination;
                if(moving)return (squad.ManualDestination?"Moving (map order)":"Moving")+(MapRoutes.Count(squad)>1?" | "+MapRoutes.Count(squad)+" waypoints":"")+pressure;
                if(squad.ManualDestination)return "Map order blocked"+pressure;
            }
            return (squad.EditorHold?"Editor hold":squad.AutonomousObjectives?"Objectives":"Hold")+pressure;
        }

        private float nextRefreshError;
        private void Refresh(){rowUsed=0;try{RefreshCore();}catch(Exception e){if(Time.unscaledTime>=nextRefreshError){nextRefreshError=Time.unscaledTime+10;Plugin.Log.LogError("F7 refresh failed: "+e);}if(status!=null)status.text="Command view refresh failed; details saved in BepInEx LogOutput.log. Close and reopen F7.";}finally{for(int i=rowUsed;i<rowPool.Count;i++)if(rowPool[i]!=null&&rowPool[i].gameObject.activeSelf)rowPool[i].gameObject.SetActive(false);if(mapReceipt!=null)UpdateOrderFeedback();}}
        private void RefreshCore()
        {
            Player player;GameManager.GetLocalPlayer<Player>(out player);
            FitWorkspace();
            var hq=player==null?null:player.HQ;
            if(hq==null){choosingDemolitionTarget=choosingMortarTarget=false;}
            Aircraft aircraft;GameManager.GetLocalAircraft(out aircraft);
            // The station lookup enumerates detached physics parts. Snapshot
            // once per UI refresh, and read it again at actual order time.
            var manifest=aircraft!=null&&Transport.Supported(aircraft.definition)
                ?Transport.Fresh(aircraft):Array.Empty<MountedUnit>();
            ReadDropPlan(aircraft,manifest);
            LayoutMap(false);
            if(choosingDemolitionTarget){LayoutMap(true);RefreshDemolitionTargets(player);return;}
            if(choosingMortarTarget){LayoutMap(true);RefreshMortarTargets(player);return;}
            var squads=Squad.Live.Where(s=>s!=null&&s.Vehicle!=null&&s.Spec!=null&&!s.Vehicle.disabled&&s.AliveCount>0&&(hq==null||s.Vehicle.HQ.Value==hq)).OrderBy(s=>s.Vehicle.persistentID.Id).ToArray();
            var emplacements=FriendlyFields(hq).OrderBy(f=>f.Vehicle.persistentID.Id).ToArray();
            var drones=ReconDrones.For(hq).OrderBy(d=>d.Id).ToArray();
            selected.RemoveWhere(id=>!squads.Any(s=>s.Vehicle.persistentID.Id==id)&&!emplacements.Any(f=>f.Vehicle.persistentID.Id==id)&&!drones.Any(d=>d.Id==id)&&!IsSelectedCarrier(id,hq));
            RenderRoster(hq,squads,aircraft,emplacements,drones,manifest);
            freshSelected.RemoveWhere(id=>!manifest.Any(c=>c.GetInstanceID()==id));
            SyncInspectorSelection();
            if(planningDrop)LayoutDropPlanner(mapMode);
            demolitionButton.interactable=hq!=null;
            var chosen=squads.Where(s=>selected.Contains(s.Vehicle.persistentID.Id)).ToArray();
            demolitionButton.gameObject.SetActive(chosen.Length==1&&freshSelected.Count==0&&Demolition.Capable(chosen[0]));
            var mortar=MortarTeams(hq,selected,freshSelected.Count>0);
            bool ground=chosen.Any(s=>s.Mode==SquadMode.Ground);
            int aboardCount=chosen.Count(s=>s.Mode==SquadMode.Carried&&aircraft!=null&&s.CarrierId==aircraft.persistentID.Id)+freshSelected.Count;
            bool aboard=aboardCount>0;
            // Offer only methods fitted to this aircraft and selection. Leave
            // temporary speed, altitude and hover checks to the live validators.
            bool walkOut=aboard&&!PrimroseCompatibility.Is(aircraft.definition);
            bool airborne=aboard&&!KarTransport.Is(aircraft.definition);
            bool canJump=airborne&&(chosen.Any(s=>s.Mode==SquadMode.Carried&&s.CarrierId==aircraft.persistentID.Id&&ParachuteKit.Available(s))||
                manifest.Any(c=>freshSelected.Contains(c.GetInstanceID())&&ParachuteKit.Available(c)));
            bool canRope=airborne&&walkOut&&TransportPolicy.FastRopeEnabled&&!DoorRouting.RearRampOnly(aircraft.definition)&&
                (chosen.Any(s=>s.Mode==SquadMode.Carried&&s.CarrierId==aircraft.persistentID.Id&&!Motorbikes.Is(s.Spec))||
                manifest.Any(c=>freshSelected.Contains(c.GetInstanceID())&&!Motorbikes.Is(c.definition.unitPrefab.GetComponent<Squad>()?.Spec)));
            if(!aboard)showDeploymentOptions=false;
            PlaceAction(deploymentOptions,aboard&&!advancedMode,true);
            deploymentOptions.GetComponentInChildren<TMP_Text>(true).text=showDeploymentOptions?"HIDE DEPLOYMENT OPTIONS":"DEPLOYMENT OPTIONS";
            var chosenFields=emplacements.Where(f=>selected.Contains(f.Vehicle.persistentID.Id)).ToArray();
            var groundFields=SelectedGroundFields(hq);
            var howitzers=groundFields.Where(f=>f.Kind==3).ToArray();
            bool indirect=mortar.Length>0||howitzers.Length>0;
            foreach(var pair in controls)
            {
                bool show=pair.Key switch
                {
                    0=>ground||groundFields.Any(f=>f.Mobility!=null),
                    1=>ground,
                    6=>indirect,
                    8=>indirect&&(!mapMode||advancedMode),
                    9 or 18=>chosen.Any(SFRescue.Capable),
                    3=>walkOut&&(advancedMode||showDeploymentOptions),
                    4=>canJump&&(advancedMode||showDeploymentOptions),
                    5=>canRope&&(advancedMode||showDeploymentOptions),
                    17=>canJump&&(advancedMode||showDeploymentOptions)&&dropEntries.Any(Chosen),
                    14=>false, // Replaced by the on-board list header. Keep the existing action ID.
                    15=>chosen.Length+groundFields.Length>0,
                    _=>aboard
                };
                PlaceAction(pair.Value,show,hq!=null);
            }
            LayoutEngineeringControls(hq);
            LayoutFieldControls(aircraft,hq);
            var rescueTeams=chosen.Where(SFRescue.Capable).ToArray();
            if(rescueTeams.Length>0)
            {
                controls[9].GetComponentInChildren<TMP_Text>(true).text="RESCUE: "+(rescueTeams.All(s=>s.AutoRescue)?"ACTIVE":rescueTeams.All(s=>!s.AutoRescue)?"NORMAL TROOPS":"MIXED")+" / TOGGLE";
                controls[18].GetComponentInChildren<TMP_Text>(true).text="HANDOVER: "+(rescueTeams.All(s=>s.FieldRescueCredit)?"IN FIELD":rescueTeams.All(s=>!s.FieldRescueCredit)?"AT BASE":"MIXED")+" / TOGGLE";
            }
            controls[20].GetComponentInChildren<TMP_Text>(true).text="DEPLOY SELECTED ("+aboardCount+")";
            controls[15].GetComponentInChildren<TMP_Text>(true).text=chosen.All(s=>s.HoldFire)&&groundFields.All(f=>f.HoldFire)?"WEAPONS FREE":"HOLD FIRE";
            controls[17].GetComponentInChildren<TMP_Text>(true).text="JUMP MODE: "+ParachutePlan.Name(aircraft==null?(byte)0:ParachutePlan.For(aircraft).Mode);
            var selectedDrones=drones.Where(d=>selected.Contains(d.Id)).ToArray();
            PlaceAction(cancelDroneStrike,selectedDrones.Any(drone=>drone.StrikeTargetId!=0),true);
            pointerFaction=hq;
            pointerIndirect=hq!=null&&SelectedIndirectUnits(hq,false).Length>0;
            pointerDrones=selectedDrones.Length>0;
            UpdateWorkspaceToolbar(hq,selectedDrones.Length,aircraft!=null&&Transport.Supported(aircraft.definition));
            LayoutDroneControls(selectedDrones);
            LayoutGroundTransportControls(hq);
            LayoutDock();
            controls[8].GetComponentInChildren<TMP_Text>(true).text="CHOOSE FIRE TARGET";
            if(indirect)
            {
                bool allAuto=mortar.All(s=>s.MortarAutomatic)&&howitzers.All(f=>f.AutomaticFire);
                bool allManual=mortar.All(s=>!s.MortarAutomatic)&&howitzers.All(f=>!f.AutomaticFire);
                controls[6].GetComponentInChildren<TMP_Text>(true).text=
                    (selected.Count+freshSelected.Count==0?"ALL MORTARS: ":"FIRE MODE: ")+(allAuto?"AUTO":allManual?"MANUAL":"MIXED");
            }
            Unit designated=ValidMortarTarget(hq,chosenMortarTarget);
            status.text=(hq==null?"Spectator":squads.Length+" squads  ·  "+emplacements.Length+" emplacements  ·  "+drones.Length+" drones")+
                (CommandLandingZones.Active!=null?"     Active landing zone  "+CommandLandingZones.Active.Name:"")+
                (designated!=null?"     Fire target  "+designated.unitName:"");
            Inspect(hq,chosen,chosenFields,selectedDrones,aircraft,manifest);
            RefreshCommandMap(hq,squads,manifest);
        }
        internal static Squad[] MortarTeams(FactionHQ hq,HashSet<uint> selection,bool freshSelection)
        {
            bool all=selection.Count==0&&!freshSelection;
            return Squad.Live.Where(s=>s!=null&&!s.Vehicle.disabled&&s.AliveCount>0&&s.Vehicle.HQ.Value==hq&&(all||selection.Contains(s.Vehicle.persistentID.Id))&&s.Members.Any(m=>m.Role==Role.Mortar&&m.Part.hitPoints>0)).ToArray();
        }
        internal static byte MortarAction(Squad[] teams){return (byte)(teams.Any(s=>!s.MortarAutomatic)?7:6);}
        private void ToggleMortars()
        {
            Player player;if(!GameManager.GetLocalPlayer<Player>(out player)||player.HQ==null)return;
            var mortars=MortarTeams(player.HQ,selected,freshSelected.Count>0);
            var howitzers=SelectedGroundFields(player.HQ).Where(f=>f.Kind==3).ToArray();
            byte action=howitzers.Any(f=>!f.AutomaticFire)?(byte)7:MortarAction(mortars);
            foreach(var squad in mortars.Where(s=>!IndirectFire.Eligible(s)))
                SquadNet.RequestSquad(squad.Vehicle.persistentID.Id,action,0);
            SubmitUnitOrder(action,mortars.Where(IndirectFire.Eligible).Select(s=>(Unit)s.Vehicle).Concat(howitzers.Select(f=>f.Vehicle)).ToArray());
            refresh=0;
        }
        // The aircraft's weapon lock is optional. Clicking a ground unit on the
        // tactical map does NOT necessarily update Pilot.GetPrimaryTarget().
        private uint CurrentAircraftTarget()
        {
            Aircraft a;if(!GameManager.GetLocalAircraft(out a)||a==null)return 0;
            var pilots=F.Get<Pilot[]>(a,"pilots");
            if(pilots!=null)foreach(var pilot in pilots)
                if(pilot!=null)
                {
                    var target=pilot.GetPrimaryTarget();
                    if(target!=null&&!(target is Aircraft)&&!(target is Missile))return target.persistentID.Id;
                }
            return 0;
        }
        private static bool ValidGroundContact(FactionHQ hq,Unit target)
        {
            return IndirectFire.IsTarget(hq,target);
        }
        private static Unit ValidMortarTarget(FactionHQ hq,uint id)
        {
            if(id==0)return null;
            Unit target;
            new PersistentID{Id=id}.TryGetUnit(out target);
            return ValidGroundContact(hq,target)?target:null;
        }
        private void OpenMortarTargetPicker()
        {
            if(canvas==null)Build();
            ClearMapTools();choosingMortarTarget=true;choosingDemolitionTarget=false;targetPage=0;
            canvas.SetActive(true);CursorManager.SetFlag(cursor,true);
            Refresh();
            if(listScroll!=null)listScroll.verticalNormalizedPosition=1f;
        }
        private void RefreshMortarTargets(Player player)
        {
            demolitionButton.gameObject.SetActive(false);
            // The ordinary squad selection is preserved while browsing contacts.
            foreach(var item in controls.Values)item.gameObject.SetActive(false);
            var units=SelectedIndirectUnits(player.HQ,true);
            int row=0;
            Action<string,Action> add=(label,click)=>
            {
                var button=Row(label,click);
                NativeCargoView.Place((RectTransform)button.transform,0,-row*49,0,-row*49-43);
                row++;
            };
            if(units.Length==0)
            {
                status.text="Select a mortar team or a howitzer.";
                rows.sizeDelta=new Vector2(0,0);return;
            }
            var contacts=NativeContacts.For(player.HQ)
                .Where(u=>ValidGroundContact(player.HQ,u))
                .OrderBy(u=>units.Min(unit=>(u.transform.position-unit.transform.position).sqrMagnitude))
                .ThenBy(u=>u.persistentID.Id).ToArray();
            // Native tracking knowledge is required on BOTH client and server.
            int pages=Math.Max(1,(contacts.Length+TargetPageSize-1)/TargetPageSize);
            targetPage=Mathf.Clamp(targetPage,0,pages-1);
            if(chosenMortarTarget!=0)
            {
                Unit previous=ValidMortarTarget(player.HQ,chosenMortarTarget);
                if(previous!=null)add("CLEAR SAVED TARGET (current: "+previous.unitName+" #"+previous.persistentID.Id+")",()=>{chosenMortarTarget=0;Refresh();});
            }
            if(targetPage>0)add("PREVIOUS TARGETS (page "+targetPage+" / "+pages+")",()=>{targetPage--;Refresh();if(listScroll!=null)listScroll.verticalNormalizedPosition=1f;});
            foreach(var target in contacts.Skip(targetPage*TargetPageSize).Take(TargetPageSize))
            {
                var candidate=target;float km=Mathf.Sqrt(units.Min(unit=>(candidate.transform.position-unit.transform.position).sqrMagnitude))/1000f;
                int eligible=units.Count(unit=>IndirectFire.Problem(unit,candidate.transform.position.ToGlobalPosition(),candidate)==null);
                string name=string.IsNullOrEmpty(candidate.unitName)?candidate.GetType().Name:candidate.unitName;
                add((eligible>0?"FIRE: ":"OUT OF RANGE / NO ARC: ")+name+" #"+candidate.persistentID.Id+"  ("+km.ToString("0.0")+" km; "+eligible+"/"+units.Length+" eligible)",()=>
                {
                    chosenMortarTarget=candidate.persistentID.Id;
                    choosingMortarTarget=false;
                    FireMission(chosenMortarTarget);
                    Refresh();
                });
            }
            if(targetPage<pages-1)add("NEXT TARGETS (page "+(targetPage+2)+" / "+pages+")",()=>{targetPage++;Refresh();if(listScroll!=null)listScroll.verticalNormalizedPosition=1f;});
            rows.sizeDelta=new Vector2(0,row*49);
            status.text=contacts.Length==0
                ?"No reported hostile ground contacts. Your faction must detect an enemy before a mortar fire mission can be assigned."
                :"Choose a reported ground contact. Only IN-RANGE targets can fire ("+contacts.Length+" contacts, page "+(targetPage+1)+"/"+pages+").";
        }
        private void RefreshDemolitionTargets(Player player)
        {
            demolitionButton.gameObject.SetActive(false);
            foreach(var item in controls.Values)item.gameObject.SetActive(false);
            var squad=Squad.Live.FirstOrDefault(s=>s!=null&&!s.Vehicle.disabled&&s.Vehicle.HQ.Value==player.HQ&&
                selected.Contains(s.Vehicle.persistentID.Id)&&Demolition.Capable(s));
            if(squad==null)
            {
                status.text="Select one deployed squad with demolition charges.";
                rows.sizeDelta=Vector2.zero;return;
            }
            var targets=NativeContacts.For(player.HQ).OfType<Building>()
                .Where(b=>NativeContacts.KnownEnemy(player.HQ,b))
                .OrderBy(b=>(b.transform.position-squad.transform.position).sqrMagnitude)
                .ThenBy(b=>b.persistentID.Id).ToArray();
            int pages=Math.Max(1,(targets.Length+TargetPageSize-1)/TargetPageSize);
            targetPage=Mathf.Clamp(targetPage,0,pages-1);
            int row=0;
            void Add(string label,Action callback)
            {
                var entry=Row(label,callback);
                NativeCargoView.Place((RectTransform)entry.transform,0,-row*49,0,-row*49-43);
                row++;
            }
            void TurnPage(int offset)
            {targetPage+=offset;Refresh();listScroll.verticalNormalizedPosition=1f;}
            if(targetPage>0)Add("PREVIOUS BUILDINGS",()=>TurnPage(-1));
            foreach(var building in targets.Skip(targetPage*TargetPageSize).Take(TargetPageSize))
            {
                var id=building.persistentID.Id;
                float meters=Vector3.Distance(building.transform.position,squad.transform.position);
                Add(building.unitName+"  |  "+meters.ToString("0")+" m",()=>{
                    SquadNet.RequestSquad(squad.Vehicle.persistentID.Id,10,id);
                    choosingDemolitionTarget=false;Refresh();
                });
            }
            if(targetPage+1<pages)Add("NEXT BUILDINGS",()=>TurnPage(1));
            rows.sizeDelta=new Vector2(0,row*49);
            status.text=targets.Length==0?"No reported hostile buildings.":
                "Choose a building. The squad approaches, plants one charge and withdraws.";
        }
        private void FireMission(uint preferredTarget=0)
        {
            Player player;if(!GameManager.GetLocalPlayer<Player>(out player)||player==null||player.HQ==null)return;
            var units=IsOpen?SelectedIndirectUnits(player.HQ,true):IndirectMapInput.Selection(DynamicMap.i);
            if(!IsOpen&&units.Length==0)
                units=MortarTeams(player.HQ,new HashSet<uint>(),false)
                    .Where(s=>SquadOwnership.CanCommand(s,player)&&IndirectFire.Eligible(s)).Select(s=>(Unit)s.Vehicle).ToArray();
            if(units.Length==0){TransportUI.Notice("Select a mortar team or a howitzer.");return;}
            Unit target=ValidMortarTarget(player.HQ,preferredTarget);
            if(target==null)target=ValidMortarTarget(player.HQ,IsOpen?chosenMortarTarget:NativeInfantryPage.LastFireTarget);
            if(target==null)target=ValidMortarTarget(player.HQ,CurrentAircraftTarget());
            if(target==null)
            {
                if(IsOpen)OpenMortarTargetPicker();
                else if(!NativeInfantryPage.OpenFirePicker(units))TransportUI.Notice("Open the tactical map, then use INF to mark a fire mission.");
                return;
            }
            if(IsOpen)SubmitFire(units,target.transform.position.ToGlobalPosition(),target.persistentID.Id);
            else if(!NativeInfantryPage.RequestMapFire(units,target.GlobalPosition(),target.persistentID.Id,false))
                IndirectFire.RequestUnits(units,target.GlobalPosition(),target.persistentID.Id,false);
            refresh=0;
        }
        private void Command(byte action)
        {
            if(action==9||action==18)
            {
                var teams=Squad.Live.Where(s=>s!=null&&selected.Contains(s.Vehicle.persistentID.Id)&&SFRescue.Capable(s)).ToArray();
                bool enable=action==9?teams.Any(s=>!s.AutoRescue):teams.Any(s=>!s.FieldRescueCredit);
                byte order=action==18?(enable?(byte)18:(byte)19):(byte)9;
                foreach(var team in teams)SquadNet.RequestSquad(team.Vehicle.persistentID.Id,order,action==9?(enable?1u:2u):0u);
                Refresh();return;
            }
            if(action==17)
            {
                Aircraft carrier;if(GameManager.GetLocalAircraft(out carrier)&&carrier!=null&&Transport.Supported(carrier.definition))
                {var plan=ParachutePlan.For(carrier);ParachutePlan.Request(carrier,(byte)((plan.Mode+1)%3),plan.HasLZ,plan.LZ);}
                Refresh();return;
            }
            if(action==0||action==1||action==15)
            {
                if(!GameManager.GetLocalPlayer<Player>(out var player)||player?.HQ==null)return;
                var teams=Squad.Live.Where(s=>s!=null&&!s.Vehicle.disabled&&s.Vehicle.HQ.Value==player.HQ&&selected.Contains(s.Vehicle.persistentID.Id)).ToArray();
                var fields=SelectedGroundFields(player.HQ).Where(f=>action!=1&&(action!=0||f.Mobility!=null)).ToArray();
                byte order=action==15&&teams.All(s=>s.HoldFire)&&fields.All(f=>f.HoldFire)?(byte)16:action;
                if(action==15)foreach(var s in teams.Where(s=>s.Mode!=SquadMode.Ground))
                    SquadNet.RequestSquad(s.Vehicle.persistentID.Id,order,0);
                SubmitUnitOrder(order,teams.Where(s=>s.Mode==SquadMode.Ground).Select(s=>(Unit)s.Vehicle).Concat(fields.Select(f=>f.Vehicle)).ToArray());
                Refresh();return;
            }
            if(action==12||action==13||action==14){AirbornePlanningAction(action);Refresh();return;}
            if(action==8)
            {
                if(choosingMortarTarget||choosingDemolitionTarget)
                {choosingMortarTarget=choosingDemolitionTarget=false;Refresh();}
                else OpenMortarTargetPicker();
                return;
            }
            // Mixed map selections include carriers, drones and emplacements.
            // Only dispatch deployment orders to passengers of this aircraft.
            if(action!=3&&action!=4&&action!=5&&action!=20)return;
            if(!GameManager.GetLocalAircraft(out var a)||a==null||!Transport.Supported(a.definition))return;
            var carried=Transport.Carried(a).Where(s=>selected.Contains(s.Vehicle.persistentID.Id)).ToArray();
            var fresh=Transport.Fresh(a).Where(c=>freshSelected.Contains(c.GetInstanceID())).ToArray();
            int requested=carried.Length+fresh.Length;
            if(requested==0)
            {
                SetMapFeedback("Select a squad on board this aircraft.",true);
                Refresh();
                return;
            }
            uint target=CurrentAircraftTarget();
            if(action==4||action==20)CommandLandingZones.ForRelease(a);
            SetMapFeedback("Deployment requested for "+requested+(requested==1?" squad.":" squads."));
            foreach(var team in carried)SquadNet.RequestSquad(team.Vehicle.persistentID.Id,action,target);
            foreach(var cargo in fresh)SquadNet.RequestFresh(a,cargo,action==20?Insertion.Auto:(Insertion)(action-3));
            Refresh();
        }
    }
}
