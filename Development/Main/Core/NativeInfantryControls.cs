using System;
using System.Collections.Generic;
using System.Linq;
using NuclearOption.Networking;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace NOInfantry.Squads
{
    internal sealed partial class NativeInfantryPage
    {
        private enum Page { Orders, Support, Aircraft, Roster }
        private static NativeInfantryPage installedPage;
        internal static uint LastFireTarget;
        private Button openButton;
        private Unit[] shortcutCrews;
        private int seenInfNotice;
        private Page page;
        private Button[] tabs;
        private GameObject mainPoint;
        private ListPage support, flight, manifest, roster;
        private bool showManifest;
        private float swarmRadius=DroneSwarm.DefaultRadius;
        private int recipe, rosterPage, rosterFilter;
        private string rosterQuery="";
        private Aircraft manifestCarrier;
        private readonly HashSet<UnityEngine.Object> selectedCargo=new HashSet<UnityEngine.Object>();
        private readonly List<Button> cargoRows=new List<Button>(), rosterRows=new List<Button>();
        private Button rescue, handover, fireMode, clearFire, fieldHold, fieldFire, assignCrew, recallCrew,
            buildProject, repairProject, demolish, swarm, smallerSwarm, largerSwarm, policy, moveFields, fireContacts, demolitionContacts,
            tempo, flightDoors, jumpMode, formation, hotDrop, readyTroops;
        private readonly Button[] doorModes=new Button[4];
        private Button rosterNext, rosterPrev, rosterType, assignZone, clearTeamZone, deployPlan, cargoFire;
        private readonly Dictionary<byte,Button> flightActions=new Dictionary<byte,Button>();
        private readonly List<Button> releaseSelected=new List<Button>();
        private TMP_Text flightStatus, manifestStatus;
        private Button closeContacts, clearFireTarget;
        private Unit[] contactCrews;
        private Squad demolitionCrew;

        private readonly struct CargoEntry
        {
            internal readonly Squad Squad;
            internal readonly MountedUnit Cargo;
            internal CargoEntry(Squad squad,MountedUnit cargo){Squad=squad;Cargo=cargo;}
            internal UnityEngine.Object Key=>Squad!=null?(UnityEngine.Object)Squad:Cargo;
            internal TeamSpec Spec=>Squad!=null?Squad.Spec:Cargo.definition.unitPrefab.GetComponent<Squad>().Spec;
            internal bool Assigned=>Squad!=null?TeamLandingZones.TryGet(Squad,out _):TeamLandingZones.TryGet(Cargo,out _);
            internal string Label
            {
                get
                {
                    GlobalPosition destination;
                    bool assigned=Squad!=null?TeamLandingZones.TryGet(Squad,out destination):TeamLandingZones.TryGet(Cargo,out destination);
                    return (Squad!=null?Squad.Spec.Name+" · "+Squad.AliveCount+" aboard":Cargo.info.weaponName)+
                        (assigned?" · "+CommandLandingZones.NameFor(destination):"");
                }
            }
        }

        private sealed class ListPage
        {
            internal readonly RectTransform Area, Content;
            internal readonly ScrollRect Scroll;
            private readonly NativeCargoView factory;
            internal ListPage(Transform parent,NativeCargoView factory,string name)
            {
                this.factory=factory;
                Area=NativeCargoView.Rect(name,parent);
                NativeCargoView.Stretch(Area);Area.offsetMin=new Vector2(14,101);Area.offsetMax=new Vector2(-14,-134);
                var viewport=NativeCargoView.Rect("Viewport",Area);
                NativeCargoView.Stretch(viewport);
                viewport.offsetMax=new Vector2(-13,0);
                viewport.gameObject.AddComponent<Image>().color=Color.clear;
                viewport.gameObject.AddComponent<RectMask2D>();
                Content=NativeCargoView.Rect("Rows",viewport);
                NativeCargoView.Place(Content,0,0,-6,0);
                Content.pivot=new Vector2(.5f,1);
                var stack=Content.gameObject.AddComponent<VerticalLayoutGroup>();
                stack.spacing=5;stack.childControlHeight=true;stack.childForceExpandHeight=false;
                var fitter=Content.gameObject.AddComponent<ContentSizeFitter>();
                fitter.verticalFit=ContentSizeFitter.FitMode.PreferredSize;
                Scroll=Area.gameObject.AddComponent<ScrollRect>();
                Scroll.viewport=viewport;Scroll.content=Content;Scroll.horizontal=false;
                Scroll.movementType=ScrollRect.MovementType.Clamped;Scroll.scrollSensitivity=30;
                var track=NativeCargoView.Rect("Scroll track",Area);
                track.anchorMin=new Vector2(1,0);track.anchorMax=Vector2.one;
                track.offsetMin=new Vector2(-10,0);track.offsetMax=Vector2.zero;
                var grip=NativeCargoView.Rect("Scroll handle",track);
                NativeCargoView.Stretch(grip);
                var image=grip.gameObject.AddComponent<Image>();image.color=FlightStyle.Line;
                var bar=track.gameObject.AddComponent<Scrollbar>();
                bar.handleRect=grip;bar.targetGraphic=image;bar.direction=Scrollbar.Direction.BottomToTop;
                Scroll.verticalScrollbar=bar;Scroll.verticalScrollbarVisibility=ScrollRect.ScrollbarVisibility.AutoHide;
            }
            private readonly List<HorizontalLayoutGroup> pairs=new List<HorizontalLayoutGroup>();
            internal void Row(params Button[] buttons)
            {
                var cell=NativeCargoView.Rect("Row",Content);
                var group=cell.gameObject.AddComponent<HorizontalLayoutGroup>();group.spacing=6;
                group.childControlHeight=group.childControlWidth=group.childForceExpandWidth=true;
                foreach(var button in buttons)
                {
                    button.transform.SetParent(cell,false);
                    var layout=button.GetComponent<LayoutElement>();
                    layout.minWidth=0;layout.preferredWidth=0;layout.flexibleWidth=1;
                }
                pairs.Add(group);
            }
            internal void SyncRows()
            {
                foreach(var group in pairs)
                {
                    bool any=false;
                    for(int i=0;i<group.transform.childCount;i++)
                        if(group.transform.GetChild(i).gameObject.activeSelf){any=true;break;}
                    if(group.gameObject.activeSelf!=any)group.gameObject.SetActive(any);
                }
            }
            internal Button Button(string label,Action click,float height=35)
            {
                var button=factory.Button(Content,label,click);
                Skin(button);
                button.gameObject.AddComponent<LayoutElement>().preferredHeight=height;
                return button;
            }
            internal TMP_Text Text(string label,float height)
            {
                var text=factory.Text(Content,label,15);
                text.color=Soft; text.alignment=TextAlignmentOptions.MidlineLeft;
                text.gameObject.AddComponent<LayoutElement>().preferredHeight=height;
                return text;
            }
        }

        private void BuildExtraPages(NativeCargoView factory,GameObject firePoint)
        {
            mainPoint=firePoint;
            tabs=new Button[4];
            string[] names={"Orders","Support","Aircraft","Roster"};
            for(int i=0;i<tabs.Length;i++)
            {
                Page next=(Page)i;
                var button=factory.Button(panel,names[i],()=>SwitchPage(next));
                var rect=(RectTransform)button.transform;
                rect.anchorMin=new Vector2(i*.25f,0);rect.anchorMax=new Vector2((i+1)*.25f,0);
                rect.offsetMin=new Vector2(i==0?12:2,13);rect.offsetMax=new Vector2(i==3?-12:-2,49);
                Skin(button);tabs[i]=button;
            }

            BuildOrderDesk(factory);

            BuildFlightPages(factory);

            BuildFriendlyRoster(factory);
            extraFactory=factory;
        }

        private RectTransform cargoRoster;
        private NativeCargoView extraFactory;
        private Button rosterDeselect, rosterFrame, legacyF7;
        private Button AddFlightAction(byte action,string label)
        {
            var button=flight.Button(label,()=>{
                if(GetTransport(out var aircraft))SquadNet.Request(aircraft,action);
            });
            flightActions.Add(action,button);
            return button;
        }
        private void SwitchPage(Page next)
        {
            choosingProject=false;
            if(next==Page.Aircraft)showManifest=false;
            page=next;tool=MapTool.None;shortcutCrews=null;localFeedback=null;
            seenInfNotice=TransportUI.NoticeRevision;
            contactCrews=null;demolitionCrew=null;rosterPage=0;
            Refresh();ResetScroll();
        }
        private void ShowManifest(bool show)
        {
            showManifest=show;
            tool=MapTool.None;
            Refresh();
            (show?manifest:flight).Scroll.verticalNormalizedPosition=1f;
        }
        private static void ChangeTempo(int direction)
        {
            if(NetworkManagerNuclearOption.IsLoaded&&NetworkManagerNuclearOption.i.Server.Active)
                Plugin.DeploymentTempo.Value=Mathf.Clamp(DeploymentTempo.Value+direction*.05f,.5f,2f);
        }
        private static void Text(Button button,string text)=>button.GetComponentInChildren<TMP_Text>(true).text=text;
        private static void Show(Button button,bool available)=>button.gameObject.SetActive(available);
        private static FieldWeapon[] SelectedFields()
        {
            var icons=DynamicMap.i==null?null:F.Get<List<MapIcon>>(DynamicMap.i,"selectedIcons");
            if(icons==null||!GameManager.GetLocalPlayer<Player>(out var player)||player?.HQ==null)return Array.Empty<FieldWeapon>();
            return icons.OfType<UnitMapIcon>().Where(i=>i.unit!=null&&!i.unit.disabled&&i.unit.HQ.Value==player.HQ)
                .Select(i=>i.unit.GetComponent<FieldWeapon>()).Where(f=>f!=null&&FieldCabin.CarrierId(f)==0&&!f.Vehicle.IsSlung()).ToArray();
        }
        private void OrderUnits(byte action,IEnumerable<Unit> units)
        {
            var ids=units.Select(unit=>unit.persistentID.Id).Distinct().ToArray();
            if(ids.Length>128){SetFeedback(MapOrderReceipt.State.Rejected,"Select up to 128 units per order.");return;}
            if(ids.Length>0)MapOrderReceipt.Send(MapOrderReceipt.Ground(AwaitHost(),action,ids));
        }
        private void RescueOrder(bool field)
        {
            var teams=Selection(DynamicMap.i).Where(SFRescue.Capable).ToArray();
            if(teams.Length==0)return;
            bool enable=field?teams.Any(s=>!s.FieldRescueCredit):teams.Any(s=>!s.AutoRescue);
            foreach(var team in teams)
                SquadNet.RequestSquad(team.Vehicle.persistentID.Id,field?(enable?(byte)18:(byte)19):(byte)9,field?0u:enable?1u:2u);
        }
        private void ToggleFireMode()
        {
            var units=IndirectMapInput.Selection(DynamicMap.i);
            bool enable=units.Any(unit=>unit.GetComponent<FieldWeapon>() is FieldWeapon field?!field.AutomaticFire:
                unit.GetComponent<Squad>() is Squad squad&&!squad.MortarAutomatic);
            OrderUnits(enable?(byte)7:(byte)6,units);
        }
        private void RecallOperators()
        {
            foreach(var field in SelectedFields().Where(field=>field.AssignedCrew>0))FieldEmplacements.RequestField(6,field);
            foreach(var squad in Selection(DynamicMap.i).Where(s=>FieldOperators.Count(s)>0))FieldEmplacements.Request(2,squad);
        }
        private void AdjustSwarm(int direction)
        {
            swarmRadius=Mathf.Clamp(swarmRadius*Mathf.Pow(1.22f,direction),DroneSwarm.MinimumRadius,DroneSwarm.MaximumRadius);
            Refresh();
        }

        private static CargoEntry[] CargoEntries(Aircraft aircraft)=>Transport.Carried(aircraft)
            .Select(s=>new CargoEntry(s,null)).Concat(Transport.Fresh(aircraft).Select(c=>new CargoEntry(null,c))).ToArray();

        private void SetRow(List<Button> pool,int index,RectTransform parent,string label,Action action)
        {
            if(index==pool.Count)
            {
                var created=extraFactory.Button(parent,label,()=>{});
                Skin(created);
                created.gameObject.AddComponent<LayoutElement>().preferredHeight=34;
                pool.Add(created);
            }
            var button=pool[index];
            Text(button,label);
            button.onClick.RemoveAllListeners();
            button.onClick.AddListener(()=>action());
            button.gameObject.SetActive(true);
        }
        private static void HideRows(List<Button> rows,int used)
        {
            for(int i=used;i<rows.Count;i++)rows[i].gameObject.SetActive(false);
        }
        private static void FrameZones()=>FramePoints(CommandLandingZones.All.Select(zone=>zone.Point));
        private static void FrameSelection()
        {
            if(DynamicMap.i!=null&&F.Get<List<MapIcon>>(DynamicMap.i,"selectedIcons") is { } icons)
                FramePoints(icons.OfType<UnitMapIcon>().Where(icon=>icon.unit!=null).Select(icon=>icon.unit.GlobalPosition()));
        }
        private static void FramePoints(IEnumerable<GlobalPosition> positions)
        {
            var points=positions.Select(p=>p.ToLocalPosition()).ToArray();
            if(points.Length==0||DynamicMap.i==null)return;
            var bounds=new Bounds(points[0],Vector3.zero);
            foreach(var point in points)bounds.Encapsulate(point);
            var map=DynamicMap.i;
            var frame=F.Get<RectTransform>(map,"mapRectTransform");
            var image=F.Get<GameObject>(map,"mapImage");
            if(frame!=null&&image!=null)
            {
                float factor=F.Get<float>(map,"mapDisplayFactor");
                float scale=frame.InverseTransformVector(image.transform.TransformVector(Vector3.right*factor)).magnitude;
                if(scale>.00001f)
                {
                    float width=Mathf.Max(400f,bounds.size.x)*scale;
                    float height=Mathf.Max(400f,bounds.size.z)*scale;
                    map.SetZoomLevel(Mathf.Clamp(map.GetZoomLevel()*.75f*Mathf.Min(frame.rect.width/width,frame.rect.height/height),1f,40f));
                }
            }
            map.SetMapTarget(bounds.center.ToGlobalPosition());
        }

        private bool CommitExtra(MapTool chosen,GlobalPosition point,Vector2 screen)
        {
            if(CommitFlightZone(chosen,point,screen))return true;
            if(chosen==MapTool.Swarm)
            {
                var drones=SelectedDrones();
                if(drones.Length>=2&&GameManager.GetLocalPlayer<Player>(out var owner)&&owner?.HQ!=null)
                    DroneNetwork.RequestSwarm(owner.HQ,drones.Select(drone=>drone.Id).ToArray(),point,swarmRadius);
                else SetFeedback(MapOrderReceipt.State.Rejected,"Select at least two friendly drones.");
                Refresh();
                return true;
            }
            if(chosen==MapTool.MoveField)
            {
                foreach(var field in SelectedFields().Where(field=>field.Mobility!=null))FieldEmplacements.Move(field,point);
                Refresh();return true;
            }
            if(chosen!=MapTool.BuildSite&&chosen!=MapTool.AssignCrew&&chosen!=MapTool.Demolition&&chosen!=MapTool.Repair)return false;
            var squads=Selection(DynamicMap.i);
            if(squads.Length!=1)
            {SetFeedback(MapOrderReceipt.State.Rejected,"Select one deployed squad.");return true;}
            var squad=squads[0];
            if(chosen==MapTool.Repair)
            {
                uint selected=IndirectMapInput.IconAt(DynamicMap.i,screen,u=>EngineeringWork.RepairIcon(u,squad.Vehicle.NetworkHQ));
                if(!EngineeringWork.PickRepair(squad,point,selected,out var error))
                    SetFeedback(MapOrderReceipt.State.Rejected,error);
            }
            else if(chosen==MapTool.BuildSite)
            {
                if(!SupportTeams.Engineer(squad.Spec)||!EngineerRecipes.Valid(recipe)||SupportTeams.Materials(squad)<EngineerRecipes.Costs[recipe])
                {SetFeedback(MapOrderReceipt.State.Rejected,"Select an engineer team with enough supplies.");return true;}
                FieldEmplacements.Request(3,squad,0,point,(byte)recipe);
            }
            else
            {
                bool demolition=chosen==MapTool.Demolition;
                uint target=IndirectMapInput.IconAt(DynamicMap.i,screen,unit=>demolition?
                    unit is Building&&NativeContacts.KnownEnemy(squad.Vehicle.HQ.Value,unit):
                    unit.HQ.Value==squad.Vehicle.HQ.Value&&unit.GetComponent<FieldWeapon>()!=null);
                if(target==0)SetFeedback(MapOrderReceipt.State.Rejected,demolition?"Choose a reported hostile building.":"Choose a friendly emplacement.");
                else if(demolition)SquadNet.RequestSquad(squad.Vehicle.persistentID.Id,10,target);
                else FieldEmplacements.Request(1,squad,target);
            }
            Refresh();
            return true;
        }

        internal static bool OpenFirePicker(Unit[] crews)
        {
            if(DynamicMap.i==null||!DynamicMap.mapMaximized&&!DynamicMap.AllowedToOpen)return false;
            if(!DynamicMap.mapMaximized)DynamicMap.i.Maximize();
            if(!Visible&&installedPage!=null)installedPage.openButton.onClick.Invoke();
            if(!Visible)return false;
            current.SwitchPage(Page.Orders);
            current.Begin(MapTool.FireMission);
            current.shortcutCrews=crews;
            return true;
        }

        internal static bool TextEntryFocused
        {
            get
            {
                var events=EventSystem.current;
                if(events==null)return false;
                var selection=events.currentSelectedGameObject;
                if(selection==null)return false;
                var input=selection.GetComponent<TMP_InputField>();
                return input!=null&&input.isFocused;
            }
        }
    }
}
