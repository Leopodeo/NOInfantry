using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using NuclearOption.Networking;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace NOInfantry.Squads
{
    internal sealed partial class NativeInfantryPage : MonoBehaviour
    {
        private enum MapTool { None, LandingZone, FireMission, Move, Waypoint, DroneStrike, DronePatrol, SupplyDrop,
            Swarm, BuildSite, AssignCrew, Demolition, SaveZone, SelectZone, AssignZone, MoveField, BoardCarrier, Repair }
        private static NativeInfantryPage current;
        private static bool capturedPress;
        private RectTransform panel;
        private TMP_Text summary, feedback, aircraftPlan;
        private Button hold, objectives, fire, point, plan, tools;
        private Button boardCarrier,move, waypoint, markStrike, markPatrol, markSupply, clearSupply;
        private GameObject squadActions, aircraftActions, droneActions, groundTransportActions, supplyActions;
        private Button groundTransportAuto;
        private Button droneAltitudeDown,droneAltitudeUp,droneSpeedDown,droneSpeedUp,droneMode,droneCancel;
        private TMP_Text droneAltitude,droneSpeed;
        private MapTool tool;
        private string localFeedback;
        private bool noticeFeedback;
        private float nextRefresh;
        private uint pending;
        private float deadline;
        private Aircraft pendingAircraft;
        private CommandLandingZones.Zone expectedZone;
        private MapOrderReceipt.State feedbackState;
        private Vector3 nativePosition;
        private bool layoutPending;
        private Vector2 screenSize;

        private static bool Visible => current != null && current.isActiveAndEnabled && DynamicMap.mapMaximized;
        internal static bool HasActiveTool=>SupplyGlidePicker.Active||Visible&&current.tool!=MapTool.None;

        internal static bool RequestMapFire(Unit[] crews,GlobalPosition point,uint target,bool cancelPoint)
        {
            if(!Visible)return false;
            MapOrderReceipt.Send(MapOrderReceipt.Fire(current.AwaitHost(),IndirectFire.EncodeUnits(crews,point,target,cancelPoint)));
            return true;
        }

        internal static bool QueueMapWaypoint(DynamicMap map,GlobalPosition point,Vector2 screen)=>IssueMapRoute(map,point,screen,true);

        internal static bool IssueMapRoute(DynamicMap map,GlobalPosition point,Vector2 screen,bool append)
        {
            if(!DynamicMap.mapMaximized||SquadCommandUI.IsOpen||HasActiveTool||BlocksScreenPoint(screen)||
                GameManager.gameState==GameState.Editor)return false;
            var squads=Selection(map);
            if(squads.Length==0)return false;
            var faction=squads[0].Vehicle.HQ.Value as FactionHQ;
            var drones=NativeDroneOrders.Selection(map,faction);
            var icons=F.Get<List<MapIcon>>(map,"selectedIcons");
            // Mixed selections with stock units still use the native command handler.
            if(icons.Count!=squads.Length+drones.Length)return false;
            if(Visible)MapOrderReceipt.Send(MapOrderReceipt.Route(current.AwaitHost(),squads,point,append));
            else MapRoutes.Request(squads,point,append);
            if(drones.Length>0)NativeDroneOrders.Issue(faction,drones.Select(drone=>drone.Id).ToArray(),point,0,append);
            return true;
        }

        internal static bool BlocksScreenPoint(Vector2 screen)=>SquadHandoff.Covers(screen)||InsidePage(screen);
        private static bool InsidePage(Vector2 screen)
        {
            if(!Visible)return false;
            var canvas=current.panel.GetComponentInParent<Canvas>();
            var camera=canvas!=null&&canvas.renderMode!=RenderMode.ScreenSpaceOverlay?canvas.worldCamera:null;
            return RectTransformUtility.RectangleContainsScreenPoint(current.panel,screen,camera);
        }

        internal static Squad[] Selection(DynamicMap map)
        {
            if(map==null||!GameManager.GetLocalPlayer<Player>(out var player)||player?.HQ==null)
                return Array.Empty<Squad>();
            var icons=F.Get<List<MapIcon>>(map,"selectedIcons");
            var lookup=F.Get<Dictionary<Unit,UnitMapIcon>>(map,"iconLookup");
            if(icons==null||lookup==null||icons.Count==0)return Array.Empty<Squad>();
            var selected=new List<Squad>(icons.Count);
            foreach(var entry in lookup)
                if(entry.Key!=null&&!entry.Key.disabled&&entry.Key.HQ.Value==player.HQ&&icons.Contains(entry.Value))
                {
                    var squad=entry.Key.GetComponent<Squad>();
                    if(squad!=null&&squad.Initialized&&squad.AliveCount>0&&squad.Mode==SquadMode.Ground&&
                        SquadOwnership.CanCommand(squad,player))selected.Add(squad);
                }
            return selected.ToArray();
        }

        private static void Install(VirtualMFD mfd)
        {
            if(mfd.GetComponentInChildren<NativeInfantryPage>(true)!=null)return;
            foreach(string side in new[]{"right","left"})
            {
                var buttons=F.Get<List<Button>>(mfd,side+"Buttons");
                var screens=F.Get<List<MFDScreen>>(mfd,side+"Screens");
                if(buttons==null||screens==null)continue;
                var donor=screens.FirstOrDefault(s=>s!=null&&s.transform is RectTransform&&
                    F.Get<GameObject>(s,"displayPanel")?.GetComponent<RectTransform>() is RectTransform rect&&rect.rect.height>250f);
                if(donor==null)continue;
                for(int i=0;i<buttons.Count;i++)
                {
                    var button=buttons[i];
                    if(button==null||(i<screens.Count&&screens[i]!=null))continue;
                    var label=button.GetComponentInChildren<TMP_Text>(true);
                    var highlight=button.GetComponentsInChildren<Image>(true).FirstOrDefault(img=>img.name=="Highlight");
                    if(label is not TextMeshProUGUI text||highlight==null||
                        !(string.IsNullOrWhiteSpace(text.text)||text.text=="-"))continue;

                    // Add a real native screen to an empty slot. Existing native
                    // listeners and screens retain their own behavior.
                    var root=NativeCargoView.Rect("Infantry MFD",donor.transform.parent);
                    root.gameObject.SetActive(false);
                    CopyRect((RectTransform)donor.transform,root);
                    var display=NativeCargoView.Rect("Infantry display",root);
                    var donorDisplay=F.Get<GameObject>(donor,"displayPanel").GetComponent<RectTransform>();
                    CopyRect(donorDisplay,display);
                    display.anchorMin=display.anchorMax=new Vector2(side=="right"?1f:0f,.5f);
                    display.pivot=new Vector2(side=="right"?1f:0f,.5f);
                    display.sizeDelta=new Vector2(404,736);
                    var surface=display.gameObject.AddComponent<Image>();
                    surface.color=FlightStyle.Panel;
                    var page=display.gameObject.AddComponent<NativeInfantryPage>();
                    page.panel=display;
                    page.Build(new NativeCargoView{template=button,textTemplate=text});
                    display.gameObject.SetActive(false);
                    var screen=root.gameObject.AddComponent<MFDScreen>();
                    F.Set(screen,"displayPanel",display.gameObject);
                    F.Set(screen,"label",text);
                    F.Set(screen,"highlight",highlight);
                    F.Set(screen,"aircraftOnly",false);
                    while(screens.Count<=i)screens.Add(null);
                    screens[i]=screen;
                    screen.Setup(mfd,"INF");
                    installedPage=page;
                    page.openButton=button;
                    button.enabled=true;
                    button.interactable=true;
                    root.gameObject.SetActive(true);
                    return;
                }
            }
        }

        private static void CopyRect(RectTransform from,RectTransform to)
        {
            to.anchorMin=from.anchorMin;to.anchorMax=from.anchorMax;
            to.pivot=from.pivot;to.sizeDelta=from.sizeDelta;to.anchoredPosition=from.anchoredPosition;
        }

        private void Build(NativeCargoView factory)
        {
            TMP_Text Label(Transform parent,string title,int size,int top,int height)
            {
                var label=factory.Text(parent,title,size);
                label.color=FlightStyle.Ink;
                NativeCargoView.Place(label.rectTransform,14,-top,-14,-top-height);
                return label;
            }
            Button Row(Transform parent,string title,int top,Action click)
            {
                var button=factory.Button(parent,title,click);
                Skin(button);
                NativeCargoView.Place((RectTransform)button.transform,14,-top,-14,-top-35);
                return button;
            }
            Button Half(Transform parent,string title,int top,bool right,Action click)
            {
                var button=Row(parent,title,top,click);
                var rect=(RectTransform)button.transform;
                rect.anchorMin=new Vector2(right?.5f:0,1);
                rect.anchorMax=new Vector2(right?1:.5f,1);
                rect.offsetMin=new Vector2(right?4:14,-top-35);
                rect.offsetMax=new Vector2(right?-14:-4,-top);
                return button;
            }
            deskTitle=Label(panel,"INFANTRY ORDERS",20,6,30);var title=deskTitle;
            title.color=FlightStyle.Accent;
            summary=Label(panel,"",16,79,51);summary.enableAutoSizing=true;summary.fontSizeMin=13;summary.fontSizeMax=16;
            squadActions=NativeCargoView.Rect("Selected infantry orders",panel).gameObject;
            NativeCargoView.Stretch((RectTransform)squadActions.transform);
            move=Half(squadActions.transform,"MOVE TO",110,false,()=>Begin(MapTool.Move));
            waypoint=Half(squadActions.transform,"ADD WAYPOINT",110,true,()=>Begin(MapTool.Waypoint));
            hold=Half(squadActions.transform,"HOLD POSITION",152,false,()=>Order(0));
            objectives=Half(squadActions.transform,"FOLLOW OBJECTIVES",152,true,()=>Order(1));
            fire=Half(squadActions.transform,"HOLD FIRE",194,false,()=>Order(15));
            boardCarrier=Half(squadActions.transform,"BOARD APC / IFV",194,true,()=>Begin(MapTool.BoardCarrier));
            point=Row(panel,"MARK FIRE MISSION",278,()=>Begin(MapTool.FireMission));
            aircraftActions=NativeCargoView.Rect("Airborne orders",panel).gameObject;
            NativeCargoView.Stretch((RectTransform)aircraftActions.transform);
            aircraftPlan=Label(aircraftActions.transform,"",15,109,45);
            plan=Row(aircraftActions.transform,"MARK LANDING ZONE",158,()=>Begin(MapTool.LandingZone));
            tools=Row(aircraftActions.transform,"CHANGE JUMP MODE",200,()=>{
                if(GetTransport(out var aircraft))
                {
                    ParachutePlan.Cycle(aircraft);
                    localFeedback=null;
                }
            });
            supplyActions=NativeCargoView.Rect("Supply drop orders",panel).gameObject;
            NativeCargoView.Stretch((RectTransform)supplyActions.transform);
            markSupply=Half(supplyActions.transform,"MARK SUPPLY DROP",249,false,()=>Begin(MapTool.SupplyDrop));
            clearSupply=Half(supplyActions.transform,"CLEAR DROP POINT",249,true,()=>
                MapOrderReceipt.Send(MapOrderReceipt.Supply(AwaitHost(),null)));
            groundTransportActions=NativeCargoView.Rect("Ground transport orders",panel).gameObject;
            NativeCargoView.Stretch((RectTransform)groundTransportActions.transform);
            Row(groundTransportActions.transform,"DISMOUNT INFANTRY",110,()=>GroundTransportOrder(MapOrderReceipt.DismountTransport));
            groundTransportAuto=Row(groundTransportActions.transform,"AUTO DISMOUNT",152,ToggleGroundTransportAuto);
            droneActions=NativeCargoView.Rect("Selected drones flight settings",panel).gameObject;
            var dronePanel=(RectTransform)droneActions.transform;
            NativeCargoView.Stretch(dronePanel);
            Button Step(string name,int row,bool increase,Action click)
            {
                var button=Row(dronePanel,name,row,click);
                var rect=(RectTransform)button.transform;
                rect.anchorMin=rect.anchorMax=new Vector2(increase?1:0,1);
                rect.pivot=new Vector2(increase?1:0,1);
                rect.anchoredPosition=new Vector2(increase?-14:14,-row);
                rect.sizeDelta=new Vector2(44,35);
                return button;
            }
            droneAltitude=Label(dronePanel,"",16,119,35);
            droneSpeed=Label(dronePanel,"",16,161,35);
            droneAltitude.alignment=droneSpeed.alignment=TextAlignmentOptions.Center;
            droneAltitudeDown=Step("-",119,false,()=>AdjustDrones(0,-1));
            droneAltitudeUp=Step("+",119,true,()=>AdjustDrones(0,1));
            droneSpeedDown=Step("-",161,false,()=>AdjustDrones(1,-1));
            droneSpeedUp=Step("+",161,true,()=>AdjustDrones(1,1));
            droneMode=Row(dronePanel,"ATTACK MODE",203,()=>AdjustDrones(2,1));
            droneCancel=Row(dronePanel,"CANCEL STRIKE",245,CancelDroneStrikes);
            markStrike=Half(dronePanel,"MARK STRIKE",287,false,()=>Begin(MapTool.DroneStrike));
            markPatrol=Half(dronePanel,"SET PATROL",287,true,()=>Begin(MapTool.DronePatrol));
            feedback=Label(panel,"",15,0,45);
            var footer=feedback.rectTransform;footer.anchorMin=Vector2.zero;footer.anchorMax=Vector2.right;
            footer.offsetMin=new Vector2(15,48);footer.offsetMax=new Vector2(-14,96);
            feedback.enableAutoSizing=true;feedback.fontSizeMin=12;feedback.fontSizeMax=15;feedback.richText=false;
            
            BuildExtraPages(factory,point.gameObject);
        }

        internal static void SubmitGroundTransport(byte action,uint[] ids,uint carrier=0)
        {
            if(ids.Length==0)return;
            if(ids.Length>128)
            {
                if(Visible)current.SetFeedback(MapOrderReceipt.State.Rejected,"Select up to 128 units per order.");
                else TransportUI.Notice("Select up to 128 units per order.");
                return;
            }
            uint id=MapOrderReceipt.NextId();
            if(Visible)
            {
                current.SetFeedback(MapOrderReceipt.State.Pending,"Waiting for host confirmation...");
                current.pending=id;
                current.deadline=Time.unscaledTime+6f;
            }
            else GroundTransportNotice=id;
            MapOrderReceipt.Send(action==MapOrderReceipt.EmbarkAircraft?MapOrderReceipt.BoardAircraft(id,carrier,ids):
                action==MapOrderReceipt.EmbarkTransport?
                MapOrderReceipt.BoardTransport(id,carrier,ids):MapOrderReceipt.Ground(id,action,ids));
        }

        internal static uint GroundTransportNotice;
        private void GroundTransportOrder(byte action) => SubmitGroundTransport(action,
            GroundTransport.NativeSelection(DynamicMap.i).Select(v=>v.persistentID.Id).ToArray());

        private void ToggleGroundTransportAuto()
        {
            bool enable=GroundTransport.NativeSelection(DynamicMap.i).Any(v=>GroundTransport.Passenger(v)?.GroundAutoDismount==false);
            GroundTransportOrder(enable?MapOrderReceipt.AutoDismountOn:MapOrderReceipt.AutoDismountOff);
        }

        private static bool GetTransport(out Aircraft aircraft) =>
            GameManager.GetLocalAircraft(out aircraft)&&aircraft!=null&&!aircraft.disabled&&Transport.Supported(aircraft.definition);

        private static void OpenF7()
        {
            var map=DynamicMap.i;
            if(map==null)return;
            var ids=Selection(map).Select(s=>s.Vehicle.persistentID.Id)
                .Concat(IndirectMapInput.Selection(map).Select(unit=>unit.persistentID.Id))
                .Concat(SelectedDrones().Select(drone=>drone.Id))
                .Concat(SelectedFields().Select(field=>field.Vehicle.persistentID.Id))
                .Concat(GroundTransport.NativeSelection(map).Select(v=>v.persistentID.Id)).Distinct().ToArray();
            map.Minimize();
            SquadCommandUI.OpenFromNativeMap(ids);
        }

        private static DroneFlight[] SelectedDrones() =>
            GameManager.GetLocalPlayer<Player>(out var player)
                ? NativeDroneOrders.Selection(DynamicMap.i,player?.HQ) : Array.Empty<DroneFlight>();

        private void AdjustDrones(byte control,int direction)
        {
            if(GameManager.GetLocalPlayer<Player>(out var player))
                DroneFlightSelection.Apply(player?.HQ,SelectedDrones(),control,direction);
            Refresh();
        }

        private void CancelDroneStrikes()
        {
            if(GameManager.GetLocalPlayer<Player>(out var player))
                DroneNetwork.RequestStrike(player?.HQ,SelectedDrones().Where(drone=>drone.StrikeTargetId!=0).Select(drone=>drone.Id),0);
            Refresh();
        }

        private void OnEnable()
        {
            current=this;tool=MapTool.None;localFeedback=null;pending=0;pendingAircraft=null;expectedZone=null;
            seenInfNotice=TransportUI.NoticeRevision;
            nextRefresh=0;layoutPending=true;choosingProject=false;contextKnown=false;
            Refresh();
        }

        private void OnDisable()
        {
            tool=MapTool.None;
            if(swarmRing!=null)swarmRing.gameObject.SetActive(false);
            shortcutCrews=null;
            pending=0;pendingAircraft=null;expectedZone=null;
            if(current==this){current=null;capturedPress=false;}
        }

        private void Update()
        {
            if(Input.GetKeyDown(KeyCode.Escape)&&choosingProject)
            {choosingProject=false;ResetScroll();Refresh();return;}
            if(Input.GetKeyDown(KeyCode.Escape)&&tool!=MapTool.None)
            {
                tool=MapTool.None;
                SetFeedback(MapOrderReceipt.State.Cancelled,"Map order cancelled.");
                nextRefresh=0;
            }
            if(pendingAircraft!=null&&expectedZone!=null&&PlanMatches(pendingAircraft,expectedZone))
                SetFeedback(MapOrderReceipt.State.Applied,expectedZone.Name+" is active for the next drop.");
            else if((pending!=0||expectedZone!=null)&&Time.unscaledTime>=deadline)
                SetFeedback(MapOrderReceipt.State.Unconfirmed,"No host confirmation. Check the unit or aircraft state before retrying.");
            if(Time.unscaledTime<nextRefresh)return;
            nextRefresh=Time.unscaledTime+.24f;
            if(seenInfNotice!=TransportUI.NoticeRevision&&pending==0&&expectedZone==null&&tool==MapTool.None&&
                TransportUI.RecentNotice is string notice)
            {
                localFeedback=notice;
                noticeFeedback=true;feedbackUntil=Time.unscaledTime+5;
            }
            seenInfNotice=TransportUI.NoticeRevision;
            Refresh();
        }

        private void Refresh()
        {
            var selected=Selection(DynamicMap.i);
            var transports=GroundTransport.NativeSelection(DynamicMap.i);
            var transported=transports.Select(GroundTransport.Passenger).Where(s=>s?.Mode==SquadMode.Carried).ToArray();
            var drones=SelectedDrones();
            bool droneSelected=drones.Length>0;
            bool squads=selected.Length>0&&!droneSelected;
            var indirectUnits=IndirectMapInput.Selection(DynamicMap.i);
            bool indirect=indirectUnits.Length>0;
            var fields=SelectedFields();
            bool ord=page==Page.Orders&&!choosingProject;
            bool aboard=GetTransport(out var aircraft);
            bool supply=GameManager.GetLocalAircraft(out var supplyAircraft)&&SupplyGlideStore.Carries(supplyAircraft);
            bool showSupply=supply&&!squads&&!droneSelected&&transports.Length==0&&!indirect;
            bool supplyMarked=supply&&SupplyGlideDelivery.TryGetPoint(supplyAircraft,out _);
            supplyActions.SetActive(ord&&showSupply&&fields.Length==0);
            clearSupply.interactable=supplyMarked;
            SetToolLabel(markSupply,MapTool.SupplyDrop,"MARK SUPPLY DROP");
            squadActions.SetActive(ord&&squads);
            point.gameObject.SetActive((page==Page.Orders||page==Page.Support)&&!choosingProject&&indirect&&!droneSelected);
            aircraftActions.SetActive(ord&&!squads&&aboard&&!droneSelected&&transports.Length==0&&fields.Length==0&&!indirect&&!KarTransport.Is(aircraft.definition));
            groundTransportActions.SetActive(ord&&!squads&&!droneSelected&&transported.Length>0);
            groundTransportAuto.GetComponentInChildren<TMP_Text>(true).text=transported.Any(s=>!s.GroundAutoDismount)?
                "ENABLE AUTO DISMOUNT":"DISABLE AUTO DISMOUNT";
            droneActions.SetActive(ord&&droneSelected);
            if(droneSelected)
            {
                int strikes=drones.Count(drone=>drone.StrikeTargetId!=0);
                int navigating=drones.Count(drone=>drone.Waypoint.HasValue);
                summary.text=drones.Length==1?drones[0].Label+"\n"+drones[0].State:
                    $"{drones.Length} recon drones\n{strikes} on strike  ·  {navigating} via waypoint";
                var group=new DroneFlightSelection(drones);
                droneAltitude.text="ALTITUDE  "+group.HeightLabel;
                droneSpeed.text="SPEED  "+group.SpeedLabel;
                droneMode.GetComponentInChildren<TMP_Text>(true).text="ATTACK MODE  "+group.ModeLabel;
                droneAltitudeDown.interactable=group.CanAdjust(0,-1);
                droneAltitudeUp.interactable=group.CanAdjust(0,1);
                droneSpeedDown.interactable=group.CanAdjust(1,-1);
                droneSpeedUp.interactable=group.CanAdjust(1,1);
                droneCancel.interactable=strikes>0;
            }
            else if(squads)
            {
                summary.text=selected.Length==1?selected[0].Spec.Name+"\n"+SquadCommandUI.NavigationStatus(selected[0])+
                    (selected[0].HoldFire?"  ·  Hold fire":"  ·  Weapons free"):
                    selected.Length+" friendly squads\n"+selected.Sum(s=>s.AliveCount)+" soldiers";
                bool held=selected.All(s=>s.HoldFire)&&fields.All(f=>f.HoldFire);
                Text(fire,held?"WEAPONS FREE":"HOLD FIRE");
                if(fields.Length>0)summary.text=selected.Length+" squads + "+fields.Length+" emplacements\nHold and fire orders apply to both.";
                else if(selected.Length==1)summary.text=selected[0].Spec.Name+"   "+selected[0].AliveCount+"/"+selected[0].Members.Length+"\n"+SquadCommandUI.NavigationStatus(selected[0])+(held?"   /   Hold fire":"   /   Weapons free");
            }
            else
            {
                summary.text=transports.Length==1?transports[0].unitName+"\n"+GroundTransport.Status(transports[0],true):
                    transports.Length>1?transports.Length+" ground transports":indirect?"Indirect fire selected":showSupply?
                    (supplyMarked?"Supply drop ready":"Supply glide store aboard"):aboard?"Airborne plan":
                    "Select friendly infantry, artillery or recon drones.";
            }
            if(aboard)
            {
                var jump=ParachutePlan.For(aircraft);
                aircraftPlan.text=ParachutePlan.Name(jump.Mode)+"\n"+(jump.HasLZ?
                    CommandLandingZones.NameFor(jump.LZ)+" set":"No landing zone");
            }
            plan.GetComponentInChildren<TMP_Text>(true).text=tool==MapTool.LandingZone?"CANCEL LANDING ZONE":"MARK LANDING ZONE";
            point.GetComponentInChildren<TMP_Text>(true).text=tool==MapTool.FireMission?"CANCEL FIRE MISSION":"MARK FIRE MISSION";
            SetToolLabel(boardCarrier,MapTool.BoardCarrier,"BOARD APC / IFV");
            SetToolLabel(move,MapTool.Move,"MOVE TO");
            SetToolLabel(waypoint,MapTool.Waypoint,"ADD WAYPOINT");
            SetToolLabel(markStrike,MapTool.DroneStrike,"MARK STRIKE");
            SetToolLabel(markPatrol,MapTool.DronePatrol,"SET PATROL");
            string help=tool switch
            {
                MapTool.LandingZone=>"Click clear land to mark a landing zone.",
                MapTool.FireMission=>"Click a location or a reported ground contact.",
                MapTool.Move=>"Click a destination for the selected squads.",
                MapTool.Waypoint=>"Click the next waypoint for the selected squads.",
                MapTool.DroneStrike=>"Click a unit to assign the selected drones a strike.",
                MapTool.SupplyDrop=>"Click clear land for the supply delivery.",
                MapTool.DronePatrol=>"Click a patrol location for the selected drones.",
                MapTool.Swarm=>$"Click the center of the swarm area ({swarmRadius:F0} m radius).",
                MapTool.BuildSite=>"Place "+EngineerRecipes.Names[recipe]+" within 500 m of the engineers.",
                MapTool.Repair=>EngineeringWork.RepairPrompt,
                MapTool.AssignCrew=>"Click a friendly emplacement.",
                MapTool.BoardCarrier=>"Click a friendly APC or IFV to board.",
                MapTool.Demolition=>"Click a reported hostile building.",
                MapTool.SaveZone=>"Click clear land to save a landing zone.",
                MapTool.SelectZone=>"Click a saved landing-zone marker.",
                MapTool.AssignZone=>"Click clear land or a saved zone for the selected squads.",
                MapTool.MoveField=>"Click a destination for the selected wheeled emplacements.",
                _=>indirect?"Right-click a hostile ground contact to queue fire. Middle-click a point to shell it.":
                    droneSelected?"Right-click to strike or patrol. Shift + right-click sets a fly-by waypoint.":
                    squads?"Right-click to move. Use Add Waypoint to continue a route.":""
            };
            RefreshDesk(selected,fields,indirectUnits,drones.Length,aboard?aircraft:null,transports.Length,ref help);
            RefreshHandoff(ref help);
            if(localFeedback==null||noticeFeedback)
            {
                feedback.color=FlightStyle.Ink;
                feedback.text=localFeedback??(tool==MapTool.None?help:help+" Right-click cancels.");
            }
            else
            {
                feedback.color=feedbackState switch
                {
                    MapOrderReceipt.State.Applied=>FlightStyle.Accent,
                    MapOrderReceipt.State.Rejected=>FlightStyle.Signal,
                    _=>FlightStyle.Muted
                };
                feedback.text=feedbackState.ToString().ToUpperInvariant()+"  ·  "+localFeedback;
            }
        }

        private void SetToolLabel(Button button,MapTool mode,string label) =>
            button.GetComponentInChildren<TMP_Text>(true).text=tool==mode?"CANCEL":label;

        private void LateUpdate()
        {
            RefreshSwarmPreview();
            if(layoutPending)
            {
                layoutPending=false;
                nativePosition=panel.localPosition;
                screenSize=Vector2.zero;
            }
            if(screenSize.x==Screen.width&&screenSize.y==Screen.height)return;
            screenSize=new Vector2(Screen.width,Screen.height);
            panel.localPosition=nativePosition;
            var canvas=panel.GetComponentInParent<Canvas>();
            if(canvas==null||canvas.rootCanvas.transform is not RectTransform frame)return;
            panel.localScale=Vector3.one;
            var corners=new Vector3[4];
            panel.GetWorldCorners(corners);
            var lower=frame.InverseTransformPoint(corners[0]);
            var upper=frame.InverseTransformPoint(corners[2]);
            const float margin=14f;
            float scale=Mathf.Min(1f,(frame.rect.height-2*margin)/Mathf.Max(1f,upper.y-lower.y));
            if(scale<1&&scale>0)
            {
                panel.localScale=new Vector3(scale,scale,1);
                panel.GetWorldCorners(corners);
                lower=frame.InverseTransformPoint(corners[0]);upper=frame.InverseTransformPoint(corners[2]);
            }
            Vector2 delta=new Vector2(
                Mathf.Min(0,frame.rect.xMax-margin-upper.x)+Mathf.Max(0,frame.rect.xMin+margin-lower.x),
                Mathf.Min(0,frame.rect.yMax-margin-upper.y)+Mathf.Max(0,frame.rect.yMin+margin-lower.y));
            panel.position+=frame.TransformVector(delta);
        }

        private void Order(byte action)
        {
            var selected=Selection(DynamicMap.i);
            if(selected.Length==0)
            {
                SetFeedback(MapOrderReceipt.State.Rejected,"Select deployed friendly infantry first.");
                return;
            }
            var fields=SelectedFields();
            if(action==15&&selected.All(s=>s.HoldFire)&&fields.All(f=>f.HoldFire))action=16;
            IEnumerable<Unit> units=selected.Select(s=>(Unit)s.Vehicle);
            if(action==0||action==15||action==16)
                units=units.Concat(fields.Where(f=>action!=0||f.Mobility!=null).Select(f=>(Unit)f.Vehicle));
            OrderUnits(action,units);
        }

        private uint AwaitHost()
        {
            SetFeedback(MapOrderReceipt.State.Pending,"Waiting for the host.");
            deadline=Time.unscaledTime+6;
            pending=MapOrderReceipt.NextId();
            return pending;
        }

        private void SetFeedback(MapOrderReceipt.State state,string text)
        {
            pending=0;pendingAircraft=null;expectedZone=null;
            feedbackState=state;localFeedback=text;noticeFeedback=false;
            feedbackUntil=Time.unscaledTime+(state==MapOrderReceipt.State.Rejected?6f:4f);
            Refresh();
        }

        internal static void AcceptReceipt(MapOrderReceipt.Result receipt)
        {
            if(!Visible||receipt.Id==0||current.pending!=receipt.Id)return;
            current.SetFeedback(receipt.Status,receipt.Text);
        }

        private void Begin(MapTool next)
        {
            choosingProject=false;tool=tool==next?MapTool.None:next;
            shortcutCrews=null;
            pending=0;pendingAircraft=null;expectedZone=null;
            localFeedback=null;
            noticeFeedback=false;
            Refresh();
        }

        private static bool PlanMatches(Aircraft aircraft,CommandLandingZones.Zone zone)
        {
            var plan=ParachutePlan.For(aircraft);
            return plan.Mode==2&&plan.HasLZ&&(plan.LZ.ToLocalPosition()-zone.Point.ToLocalPosition()).sqrMagnitude<.25f;
        }

        internal bool Commit(GlobalPosition at,Vector2 screen)
        {
            var chosen=tool;
            tool=MapTool.None;
            if(CommitExtra(chosen,at,screen))return true;
            if(chosen==MapTool.BoardCarrier)
            {
                if(!GroundTransport.NativeBoardClick(DynamicMap.i,screen))
                    SetFeedback(MapOrderReceipt.State.Rejected,"Choose an available friendly APC or IFV.");
                return true;
            }
            if(chosen==MapTool.Move||chosen==MapTool.Waypoint)
            {
                var squads=Selection(DynamicMap.i);
                if(squads.Length==0||squads.Length>128)
                    SetFeedback(MapOrderReceipt.State.Rejected,"Select between 1 and 128 deployed friendly squads.");
                else MapOrderReceipt.Send(MapOrderReceipt.Route(AwaitHost(),squads,at,chosen==MapTool.Waypoint));
                return true;
            }
            if(chosen==MapTool.DroneStrike||chosen==MapTool.DronePatrol)
            {
                var drones=SelectedDrones();
                if(drones.Length==0||!GameManager.GetLocalPlayer<Player>(out var pilot)||pilot?.HQ==null)
                {
                    SetFeedback(MapOrderReceipt.State.Rejected,"Select friendly recon drones.");
                    return true;
                }
                var ids=drones.Select(d=>d.Id).ToArray();
                if(chosen==MapTool.DroneStrike)
                {
                    uint contact=IndirectMapInput.IconAt(DynamicMap.i,screen,unit=>
                        !ids.Contains(unit.persistentID.Id)&&DroneStrike.ReportedTarget(pilot.HQ,unit.persistentID.Id)!=null);
                    if(contact==0)
                    {
                        SetFeedback(MapOrderReceipt.State.Rejected,"Choose an identified unit on the map.");
                        return true;
                    }
                    DroneNetwork.RequestStrike(pilot.HQ,ids,contact);
                }
                else DroneNetwork.Request(pilot.HQ,ids,at);
                Refresh();
                return true;
            }
            if(chosen==MapTool.SupplyDrop)
            {
                MapOrderReceipt.Send(MapOrderReceipt.Supply(AwaitHost(),at));
                return true;
            }
            if(chosen==MapTool.LandingZone)
            {
                if(!GetTransport(out var aircraft))
                {
                    SetFeedback(MapOrderReceipt.State.Rejected,"A compatible transport is required.");
                    return true;
                }
                var before=CommandLandingZones.Active;
                bool removing=NativeLandingZoneMarkers.Hovered(DynamicMap.i,screen,out _);
                var message=ParachutePlan.NativeMapMark(DynamicMap.i,at,screen);
                var after=CommandLandingZones.Active;
                if(removing)SetFeedback(MapOrderReceipt.State.Applied,message);
                else if(after==before||after==null)SetFeedback(MapOrderReceipt.State.Rejected,message+" Press Mark Landing Zone to retry.");
                else if(PlanMatches(aircraft,after))SetFeedback(MapOrderReceipt.State.Applied,after.Name+" is active for the next drop.");
                else
                {
                    SetFeedback(MapOrderReceipt.State.Pending,"Waiting for the aircraft plan.");
                    pendingAircraft=aircraft;expectedZone=after;deadline=Time.unscaledTime+6;
                }
                return true;
            }
            if(chosen!=MapTool.FireMission)return false;
            var crews=shortcutCrews??IndirectMapInput.Selection(DynamicMap.i);
            shortcutCrews=null;
            if(crews.Length==0)
            {
                SetFeedback(MapOrderReceipt.State.Rejected,"Select an available mortar or howitzer.");
                return true;
            }
            uint enemy=IndirectMapInput.EnemyAt(DynamicMap.i,screen);
            if(enemy!=0)LastFireTarget=enemy;
            uint id=AwaitHost();
            MapOrderReceipt.Send(MapOrderReceipt.Fire(id,IndirectFire.EncodeUnits(crews,at,enemy)));
            return true;
        }

        [HarmonyPatch(typeof(VirtualMFD),nameof(VirtualMFD.SetupButtons))]
        private static class InstallPage
        {
            private static void Postfix(VirtualMFD __instance)
            {
                try { Install(__instance); }
                catch(Exception error) { Plugin.Log.LogWarning("Native INF page unavailable: "+error); }
            }
        }

        [HarmonyPatch(typeof(DynamicMap),"MapControls")]
        private static class UseMap
        {
            [HarmonyPriority(Priority.First)]
            private static bool Prefix(DynamicMap __instance)
            {
                if(Input.GetMouseButtonDown(0))capturedPress=false;
                if(SquadHandoff.CaptureMapPress())return false;
                if(SupplyGlidePicker.Active)
                {
                    if(InsidePage(Input.mousePosition))return false;
                    if(Input.GetMouseButtonDown(1))
                    {
                        SupplyGlidePicker.Cancel();
                        TransportUI.Notice("Grasshopper release cancelled.");
                        return false;
                    }
                    if(Input.GetMouseButtonDown(0)&&__instance.TryGetCursorCoordinates(out var destination))
                    {
                        capturedPress=SupplyGlidePicker.Select(destination);
                        return !capturedPress;
                    }
                    return true;
                }
                if(!Visible)return true;
                if(InsidePage(Input.mousePosition))return false;
                if(current.tool==MapTool.None)return true;
                if(current.tool==MapTool.Swarm&&Input.mouseScrollDelta.y!=0f)
                {
                    current.AdjustSwarm(Input.mouseScrollDelta.y>0f?1:-1);
                    return false;
                }
                if(Input.GetMouseButtonDown(1))
                {
                    current.tool=MapTool.None;
                    current.SetFeedback(MapOrderReceipt.State.Cancelled,"Map order cancelled.");
                    return false;
                }
                if(!Input.GetMouseButtonDown(0)||!__instance.TryGetCursorCoordinates(out var point))return true;
                capturedPress=current.Commit(point,Input.mousePosition);
                return !capturedPress;
            }
        }

        [HarmonyPatch]
        private static class SuppressIconClick
        {
            private static MethodBase TargetMethod()=>typeof(MapIcon).GetMethods(
                BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public)
                .First(m=>m.Name.EndsWith("IPointerClickHandler.OnPointerClick"));
            private static bool Prefix(MapIcon __instance, PointerEventData __0)
            {
                if(__0.button!=PointerEventData.InputButton.Left)return true;
                if(!capturedPress)
                    return !SupplyGlidePicker.Active&&
                        !(__0.clickCount>=2&&__instance is UnitMapIcon icon&&SupplyGlidePicker.Spectate(icon.unit));
                capturedPress=false;
                return false;
            }
        }
    }
}
