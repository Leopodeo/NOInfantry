using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOInfantry.Squads
{
    internal sealed partial class SquadCommandUI
    {
        private static readonly Color PanelTone=new Color(.025f,.051f,.065f,1f);
        private static readonly Color PaneTone=new Color(.033f,.074f,.085f,1f);
        private static readonly Color LineTone=new Color(.11f,.23f,.27f,1f);
        private static readonly Color InkTone=new Color(.84f,.92f,.93f,1f);
        private static readonly Color MutedTone=new Color(.63f,.75f,.79f,1f);
        private static readonly Color AccentTone=new Color(.47f,.92f,.83f,1f);

        private sealed class ActionSection
        {
            internal TMP_Text Header;
            internal Button[] Buttons;
        }

        private RectTransform commandDock,dockContent,dockViewport;
        private ScrollRect dockScroll;
        private ActionSection[] sections;
        private TMP_Text inspectorTitle,inspectorDetail,dockEmpty;
        private Button pickerBack,droneAltitudeDown,droneAltitudeUp,droneSpeedDown,droneSpeedUp,droneMode;
        private Button groundUnload,groundAuto;
        private RectTransform rosterBacking;
        private int rosterFilter;
        private bool hasOnboard;
        private TMP_Text emptyRoster;

        private Image Surface(RectTransform rect,Color color)
        {
            var image=rect.gameObject.AddComponent<Image>();
            image.color=color;
            return image;
        }

        private TMP_Text Ink(Transform parent,string value,float size,Color color)
        {
            var label=factory.Text(parent,value,size);
            // Use the game's font atlas, with independent panel typography.
            label.color=color;
            return label;
        }

        private static void ButtonTheme(Button b,bool selected=false)
        {
            if(b.targetGraphic is Image image)
            {
                image.sprite=null;
                image.color=Color.white;
            }
            var colors=b.colors;
            colors.normalColor=selected?new Color(.105f,.32f,.33f,1f):new Color(.075f,.145f,.172f,1f);
            colors.highlightedColor=selected?new Color(.14f,.39f,.39f,1f):new Color(.12f,.245f,.276f,1f);
            colors.pressedColor=new Color(.16f,.37f,.40f,1f);
            colors.selectedColor=colors.normalColor;
            colors.disabledColor=new Color(.055f,.12f,.14f,.65f);
            colors.colorMultiplier=1;
            // Let Selectable preserve hover/pressed state across live refreshes.
            colors.fadeDuration=.065f;
            b.colors=colors;
            var label=b.GetComponentInChildren<TMP_Text>(true);
            if(label!=null)label.color=InkTone;
        }

        private void BuildDock(RectTransform panel)
        {
            rosterBacking=NativeCargoView.Rect("Friendly roster surface",panel);
            NativeCargoView.Place(rosterBacking,1012,-100,-24,-470);
            Surface(rosterBacking,PaneTone).raycastTarget=false;
            rosterBacking.SetAsFirstSibling();
            var dock=NativeCargoView.Rect("Contextual order inspector",panel);
            commandDock=dock;
            NativeCargoView.Place(dock,1012,-482,-24,-851);
            Surface(dock,PaneTone).raycastTarget=false;

            inspectorTitle=Ink(dock,"Orders",20,AccentTone);
            NativeCargoView.Place(inspectorTitle.rectTransform,14,-10,-14,-38);
            inspectorDetail=Ink(dock,"",15,InkTone);
            NativeCargoView.Place(inspectorDetail.rectTransform,14,-42,-14,-105);
            var stripe=NativeCargoView.Rect("Inspector separator",dock);
            NativeCargoView.Place(stripe,14,-108,-14,-109);
            Surface(stripe,LineTone).raycastTarget=false;

            var dockArea=NativeCargoView.Rect("Command groups",dock);
            NativeCargoView.Stretch(dockArea);
            dockArea.offsetMin=new Vector2(14,13);
            dockArea.offsetMax=new Vector2(-14,-118);
            dockViewport=NativeCargoView.Rect("Command groups viewport",dockArea);
            NativeCargoView.Stretch(dockViewport);
            dockViewport.offsetMax=new Vector2(-14,0);
            Surface(dockViewport,Color.clear);
            dockViewport.gameObject.AddComponent<RectMask2D>();
            dockContent=NativeCargoView.Rect("Command groups content",dockViewport);
            dockContent.anchorMin=new Vector2(0,1);
            dockContent.anchorMax=Vector2.one;
            dockContent.pivot=new Vector2(.5f,1);
            dockScroll=dockArea.gameObject.AddComponent<ScrollRect>();
            dockScroll.viewport=dockViewport;
            dockScroll.content=dockContent;
            dockScroll.horizontal=false;
            dockScroll.movementType=ScrollRect.MovementType.Clamped;
            dockScroll.scrollSensitivity=35;
            Scrollbar(dockArea,dockScroll);

            dockEmpty=Ink(dockContent,"",15,MutedTone);
            NativeCargoView.Place(dockEmpty.rectTransform,0,-8,-4,-64);

            ActionSection Group(string title,params Button[] buttons)
            {
                var label=Ink(dockContent,title,14,AccentTone);
                foreach(var button in buttons)
                {
                    button.transform.SetParent(dockContent,false);
                    ButtonTheme(button);
                    var text=button.GetComponentInChildren<TMP_Text>(true);
                    text.fontSize=15;
                    text.enableAutoSizing=true;
                    text.fontSizeMin=12;
                    text.fontSizeMax=15;
                    text.margin=new Vector4(4,0,4,0);
                }
                return new ActionSection{Header=label,Buttons=buttons};
            }
            cancelDroneStrike=factory.Button(panel,"CANCEL STRIKE",CancelDroneStrike);
            droneAltitudeDown=factory.Button(panel,"ALTITUDE -",()=>AdjustDrone(0,-1));
            droneAltitudeUp=factory.Button(panel,"ALTITUDE +",()=>AdjustDrone(0,1));
            droneSpeedDown=factory.Button(panel,"SPEED -",()=>AdjustDrone(1,-1));
            droneSpeedUp=factory.Button(panel,"SPEED +",()=>AdjustDrone(1,1));
            droneMode=factory.Button(panel,"ATTACK MODE",()=>AdjustDrone(2,1));
            groundUnload=factory.Button(panel,"DISMOUNT INFANTRY",()=>GroundCarrierOrder(MapOrderReceipt.DismountTransport));
            groundAuto=factory.Button(panel,"AUTO DISMOUNT",ToggleGroundCarrierAuto);
            sections=new[]{
                Group("Aircraft cargo",controls[20],deploymentOptions,fieldUnload),
                Group("Manual deployment",controls[3],controls[4],controls[5],controls[17]),
                Group("Movement & engagement",controls[0],controls[1],controls[15]),
                Group("Ground transport",groundUnload,groundAuto),
                Group("Indirect fire",controls[6],controls[8],clearFireMissions),
                Group("Recon drone",cancelDroneStrike),
                Group("Flight settings",droneAltitudeDown,droneAltitudeUp,droneSpeedDown,droneSpeedUp,droneMode),
                Group("Specialist orders",controls[9],controls[18],buildFob,crewWeapon,leaveWeapons,demolitionButton)
            };
            pickerBack=factory.Button(panel,"BACK TO COMMAND MAP",()=>{
                choosingMortarTarget=choosingDemolitionTarget=false;
                Refresh();
            });
            ButtonTheme(pickerBack);
            NativeCargoView.Place((RectTransform)pickerBack.transform,24,-101,-1080,-141);
            pickerBack.gameObject.SetActive(false);
        }

        private void AdjustDrone(byte setting,int step)
        {
            if(!GameManager.GetLocalPlayer<NuclearOption.Networking.Player>(out var player)||player?.HQ==null)return;
            var drones=ReconDrones.For(player.HQ).Where(drone=>selected.Contains(drone.Id)).ToArray();
            DroneFlightSelection.Apply(player.HQ,drones,setting,step);
            Refresh();
        }

        private void LayoutDroneControls(DroneFlight[] drones)
        {
            bool show=drones.Length>0;
            var group=new DroneFlightSelection(drones);
            PlaceAction(droneAltitudeDown,show,show&&group.CanAdjust(0,-1));
            PlaceAction(droneAltitudeUp,show,show&&group.CanAdjust(0,1));
            PlaceAction(droneSpeedDown,show,show&&group.CanAdjust(1,-1));
            PlaceAction(droneSpeedUp,show,show&&group.CanAdjust(1,1));
            PlaceAction(droneMode,show,show);
            if(!show)return;
            droneAltitudeDown.GetComponentInChildren<TMP_Text>(true).text="ALT -";
            droneAltitudeUp.GetComponentInChildren<TMP_Text>(true).text=group.HeightLabel+" +";
            droneSpeedDown.GetComponentInChildren<TMP_Text>(true).text="SPEED -";
            droneSpeedUp.GetComponentInChildren<TMP_Text>(true).text=group.SpeedLabel+" +";
            droneMode.GetComponentInChildren<TMP_Text>(true).text="MODE: "+group.ModeLabel;
        }

        private void LayoutDock()
        {
            if(sections==null)return;
            float y=0;
            const float gap=8;
            const float height=36;
            foreach(var section in sections)
            {
                int visible=0;
                foreach(var b in section.Buttons)if(b.gameObject.activeSelf)visible++;
                section.Header.gameObject.SetActive(visible>0);
                if(visible==0)continue;
                NativeCargoView.Place(section.Header.rectTransform,0,-y,0,-y-21);
                y+=25;
                float column=Mathf.Max(126,(dockViewport.rect.width-gap)*.5f);
                int index=0;
                foreach(var b in section.Buttons)
                {
                    if(!b.gameObject.activeSelf)continue;
                    float top=y+index/2*(height+gap);
                    if(index==visible-1&&index%2==0)
                        NativeCargoView.Place((RectTransform)b.transform,0,-top,0,-top-height);
                    else
                        NativeCargoView.Place((RectTransform)b.transform,index%2==0?0:column+gap,-top,index%2==0?-column-gap:0,-top-height);
                    index++;
                }
                y+=Mathf.Ceil(visible/2f)*(height+gap)+7;
            }
            bool empty=y==0;
            dockEmpty.gameObject.SetActive(empty);
            dockContent.sizeDelta=new Vector2(0,empty?80f:y);
        }

        private void Inspect(FactionHQ hq,Squad[] chosen,FieldWeapon[] fields,DroneFlight[] drones,Aircraft aircraft,MountedUnit[] manifest)
        {
            var carriers=SelectedGroundCarriers(hq);
            int count=chosen.Length+fields.Length+drones.Length+freshSelected.Count+carriers.Length;
            if(count==0)
            {
                inspectorTitle.text="Orders";
                inspectorDetail.text=hq==null?"Choose a faction to issue orders.":"Select a unit on the map or in the roster.";
                dockEmpty.text="Search by name or #ID. Press Enter to locate a single match.";
            }
            else if(freshSelected.Count==1&&count==1&&aircraft!=null)
            {
                var cargo=manifest.FirstOrDefault(c=>freshSelected.Contains(c.GetInstanceID()));
                inspectorTitle.text=cargo!=null?cargo.info.weaponName:"Aircraft cargo";
                inspectorDetail.text="On board";
                if(cargo!=null&&TeamLandingZones.TryGet(cargo,out var destination))
                    inspectorDetail.text+="   /   Assigned to "+CommandLandingZones.NameFor(destination);
                dockEmpty.text="Use the aircraft controls to deploy this squad.";
            }
            else if(chosen.Length==1&&count==1)
            {
                var squad=chosen[0];
                inspectorTitle.text=squad.Spec.Name+"  #"+squad.Vehicle.persistentID.Id;
                inspectorDetail.text=squad.AliveCount+" / "+squad.Members.Length+" soldiers  ·  "+(squad.Mode==SquadMode.Ground?NavigationStatus(squad):ModeName(squad))+
                    "\n"+(squad.HoldFire?"Hold fire":"Weapons free");
                if(squad.Mode==SquadMode.Ground&&squad.Spec.HasMortar)inspectorDetail.text+="\n"+MortarFireControl.Status(squad);
                else if(SFRescue.Capable(squad))inspectorDetail.text+="  ·  "+(squad.AutoRescue?"Rescue active":"Normal orders");
                dockEmpty.text="No orders are available in this deployment state.";
            }
            else if(carriers.Length==1&&count==1)
            {
                var carrier=carriers[0];
                inspectorTitle.text=carrier.unitName;
                inspectorDetail.text=GroundTransport.Status(carrier,true);
                dockEmpty.text="Select an infantry squad and right-click this carrier to board.";
            }
            else if(fields.Length==1&&count==1)
            {
                var field=fields[0];
                inspectorTitle.text=field.Vehicle.unitName;
                inspectorDetail.text=field.Status+"  ·  "+field.AssignedCrew+" assigned\n"+field.EngagementStatus+
                    (field.Kind==3?"  ·  "+field.Gun.GetAmmoTotal()+" shells":"");
                if(field.Kind==3&&field.Vehicle.IsServer)
                    inspectorDetail.text+="\n"+field.GetComponent<FieldHowitzer>().FireStatus;
                dockEmpty.text="Right-click to reposition a wheeled emplacement.";
            }
            else if(drones.Length==1&&count==1)
            {
                var drone=drones[0];
                inspectorTitle.text=drone.Label;
                inspectorDetail.text=drone.State+"  ·  "+drone.EnduranceLabel+" remaining\n"+drone.HealthLabel+
                    "  ·  "+Mathf.RoundToInt(drone.Speed*3.6f)+" km/h";
                if(drone.StrikeTargetId!=0)
                {
                    var target=DroneStrike.ReportedTarget(hq,drone.StrikeTargetId);
                    if(target!=null)inspectorDetail.text+="\nTarget  "+target.unitName;
                }
                dockEmpty.text="Right-click to strike or patrol. Shift + right-click sets a fly-by waypoint.";
            }
            else
            {
                inspectorTitle.text=count+" units selected";
                var totals=new List<string>();
                if(chosen.Length>0)totals.Add(chosen.Sum(s=>s.AliveCount)+" soldiers");
                if(freshSelected.Count>0)totals.Add(freshSelected.Count+" cargo squads");
                if(carriers.Length>0)totals.Add(carriers.Length+" transports");
                if(fields.Length>0)totals.Add(fields.Length+" emplacements");
                if(drones.Length>0)totals.Add(drones.Length+" drones");
                inspectorDetail.text=string.Join("  ·  ",totals);
                dockEmpty.text="Right-click to give eligible units a destination.";
            }
            if(aircraft!=null&&freshSelected.Count>0&&CommandLandingZones.Active!=null)
                inspectorDetail.text+="\nAircraft default  "+CommandLandingZones.Active.Name;
        }

        private static string ModeName(Squad squad)
        {
            switch(squad.Mode)
            {
                case SquadMode.Carried:return GroundTransport.Carrier(squad.CarrierId) is GroundVehicle carrier?
                    "Aboard "+carrier.unitName:"On board";
                case SquadMode.Boarding:return "Boarding";
                case SquadMode.Paradropping:return squad.Flight?.RopeMode==true?"Fast roping":"Airborne";
                case SquadMode.ExternalLift:return "STABO";
                case SquadMode.Deploying:return "Unloading";
                case SquadMode.Airborne:return "Airborne";
                case SquadMode.Ejected:return "Ejected";
                default:return "Deployed";
            }
        }

        private bool ShowGround => rosterFilter!=2;
        private bool ShowSupport => rosterFilter!=1;

        private void Card(Button button,Sprite icon,string title,string info,bool selected)
        {
            ButtonTheme(button,selected);
            var rect=(RectTransform)button.transform;
            var rail=button.transform.Find("Selection rail") as RectTransform;
            if(rail==null)
            {
                rail=NativeCargoView.Rect("Selection rail",rect);
                rail.anchorMin=Vector2.zero;
                rail.anchorMax=Vector2.up;
                rail.pivot=new Vector2(0,.5f);
                rail.sizeDelta=new Vector2(4,0);
                rail.anchoredPosition=Vector2.zero;
                Surface(rail,AccentTone).raycastTarget=false;
            }
            rail.gameObject.SetActive(selected);
            var glyph=button.transform.Find("Roster symbol") as RectTransform;
            if(glyph==null)
            {
                glyph=NativeCargoView.Rect("Roster symbol",rect);
                glyph.anchorMin=glyph.anchorMax=new Vector2(0,.5f);
                glyph.anchoredPosition=new Vector2(24,0);
                glyph.sizeDelta=new Vector2(24,24);
                glyph.gameObject.AddComponent<Image>().raycastTarget=false;
            }
            var image=glyph.GetComponent<Image>();
            image.sprite=icon;
            image.color=selected?AccentTone:MutedTone;
            image.preserveAspect=true;
            glyph.gameObject.SetActive(icon!=null);
            var label=button.GetComponentInChildren<TMP_Text>(true);
            label.alignment=TextAlignmentOptions.MidlineLeft;
            label.margin=new Vector4(icon!=null?45:13,0,7,0);
            label.fontSize=17;
            label.enableWordWrapping=false;
            label.maxVisibleLines=2;
            label.richText=true;
            label.text=title+"\n<size=14><color=#aac6ce>"+info+"</color></size>";
        }
    }
}
