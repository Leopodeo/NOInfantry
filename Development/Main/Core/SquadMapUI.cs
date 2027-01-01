using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using NuclearOption.Networking;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOInfantry.Squads
{
    internal sealed partial class SquadCommandUI
    {
        private CommandMapView commandMap;
        private RectTransform listArea;
        private bool mapMode=true,advancedMode=true,mapFramed;
        private FactionHQ pointerFaction;
        private bool pointerIndirect,pointerDrones;
        private Button droneStrike,cancelDroneStrike;
        private Button[] zoomButtons;

        private void CancelDroneStrike()
        {
            if(!GameManager.GetLocalPlayer<Player>(out var player)||player?.HQ==null)return;
            if(mapTool==MapTool.DroneStrike)ClearMapTools();
            DroneNetwork.RequestStrike(player.HQ,ReconDrones.For(player.HQ)
                .Where(drone=>selected.Contains(drone.Id)&&drone.StrikeTargetId!=0).Select(drone=>drone.Id),0);
            Refresh();
        }
        private float nextMapMotion;
        private Button zoneButton,advancedButton,listButton,frameSelection,deselectAll,removeZone;
        private TMP_Text mapHelp,sidebarTitle;
        internal static bool IsOpen=>instance!=null&&instance.canvas!=null&&instance.canvas.activeSelf;
        internal static void InvalidateMap(){if(instance!=null)instance.refresh=0;}
        private void BuildCommandMap(RectTransform panel)
        {
            commandMap=CommandMapView.Build(panel,factory);
            NativeCargoView.Place(commandMap.Viewport,24,-150,-402,-816);
            commandMap.Selected=id=>selected.Contains(id);
            commandMap.Recent=RecentDeployments.Contains;
            commandMap.Select=SelectUnit;
            commandMap.SelectArea=(ids,add)=>{if(!add){selected.Clear();freshSelected.Clear();}selected.UnionWith(ids);Refresh();};
            commandMap.Click=MapClick;
            commandMap.CapturePoint=()=>planningDrop||mapTool!=MapTool.None||buildChoices!=null&&buildChoices.activeSelf;
            commandMap.CanChooseLandingZone=()=>mapTool==MapTool.None||mapTool==MapTool.LandingZone;
            commandMap.PreferredOrderTarget=PreferOrderTarget; commandMap.PreferredBoardingTarget=PreferAircraftBoardingTarget;
            mapHelp=Ink(panel,"",15,MutedTone);
            NativeCargoView.Place(mapHelp.rectTransform,24,-823,-402,-853);
            sidebarTitle=factory.Text(panel,"ON BOARD",17);NativeCargoView.Place(sidebarTitle.rectTransform,1040,-155,-24,-182);
            deselectAll=factory.Button(panel,"CLEAR SELECTION",()=>{ClearMapTools();selected.Clear();freshSelected.Clear();Refresh();});NativeCargoView.Bottom((RectTransform)deselectAll.transform,220,16,160,40);
            frameSelection=factory.Button(panel,"FRAME SELECTED",FrameMapSelection);NativeCargoView.Bottom((RectTransform)frameSelection.transform,390,16,150,40);
            var minus=factory.Button(panel,"-",()=>commandMap.ChangeZoom(1f/1.5f));NativeCargoView.Bottom((RectTransform)minus.transform,551,16,34,40);
            var plus=factory.Button(panel,"+",()=>commandMap.ChangeZoom(1.5f));NativeCargoView.Bottom((RectTransform)plus.transform,592,16,34,40);
            zoomButtons=new[]{minus,plus};
            advancedButton=factory.Button(panel,"ADVANCED",()=>{advancedMode=!advancedMode;Refresh();});NativeCargoView.Bottom((RectTransform)advancedButton.transform,1036,16,164,40);
            listButton=factory.Button(panel,"LIST VIEW",()=>{mapMode=!mapMode;planningDrop=false;ClearMapTools();Refresh();});NativeCargoView.Bottom((RectTransform)listButton.transform,1210,16,166,40);
            removeZone=factory.Button(panel,"REMOVE ACTIVE LZ",()=>{
                var zone=CommandLandingZones.Active;
                if(zone!=null){CommandLandingZones.Remove(zone.Id);SetMapFeedback(zone.Name+" removed.");}
                Refresh();
            });NativeCargoView.Bottom((RectTransform)removeZone.transform,640,16,178,40);
            foreach(var b in new[]{deselectAll,frameSelection,minus,plus,advancedButton,listButton,removeZone})
            {ButtonTheme(b);b.GetComponentInChildren<TMP_Text>(true).fontSize=15;}
            BuildSidebar(panel);
            BuildAirbornePlanner(panel);
        }
        private void FrameMapSelection()
        {
            if(!mapMode)
            {
                mapMode=true;
                ClearMapTools();
                Refresh();
                Canvas.ForceUpdateCanvases();
            }
            commandMap.Fit();
            mapFramed=true;
        }
        private void LayoutMap(bool targetPicker)
        {
            if(commandMap==null)return;
            bool show=mapMode&&!targetPicker;
            commandMap.gameObject.SetActive(show);mapHelp.gameObject.SetActive(show);
            mapToolbar.gameObject.SetActive(show);
            commandDock.gameObject.SetActive(!targetPicker&&!planningDrop);
            NativeCargoView.Place(commandDock,1012,mapMode?-482:-100,-24,-851);
            rosterBacking.gameObject.SetActive(show);
            NativeCargoView.Place(rosterBacking,1012,-100,-24,planningDrop?-863:-470);
            NativeCargoView.Place(commandMap.Viewport,24,-150,-402,-816);
            pickerBack.gameObject.SetActive(targetPicker);
            if(targetPicker){HideEngineeringControls();HideFieldControls();}
            LayoutSidebar(show,targetPicker);
            deselectAll.gameObject.SetActive(!targetPicker&&selected.Count+freshSelected.Count>0);
            frameSelection.gameObject.SetActive(advancedMode&&!targetPicker&&!planningDrop&&(show||selected.Count>0));
            foreach(var button in zoomButtons)button.gameObject.SetActive(show);
            frameSelection.GetComponentInChildren<TMP_Text>(true).text=!show?"FIND ON MAP":selected.Count==0?"FRAME UNITS":"FRAME SELECTED";
            removeZone.gameObject.SetActive(show&&CommandLandingZones.Active!=null);
            listButton.GetComponentInChildren<TMP_Text>(true).text=mapMode?"LIST VIEW":"MAP VIEW";
            listButton.gameObject.SetActive(!targetPicker);
            advancedButton.gameObject.SetActive(!targetPicker&&!planningDrop);
            advancedButton.GetComponentInChildren<TMP_Text>(true).text=advancedMode?"SIMPLE UI":"ADVANCED";
            listArea.gameObject.SetActive(true);
            LayoutDropPlanner(show);
        }
        private void RefreshCommandMap(FactionHQ hq,Squad[] squads,MountedUnit[] manifest)
        {
            if(commandMap==null)return;
            if(mapMode)
            {
                commandMap.Refresh(hq);commandMap.BeginZones();commandMap.BeginRoutes();
                foreach(var s in squads)
                {
                    if(!EmbarkedMapVisibility.Hidden(s)&&selected.Contains(s.Vehicle.persistentID.Id))commandMap.Route(s);
                    GlobalPosition point;
                    if(s.Mode==SquadMode.Carried&&TeamLandingZones.TryGet(s,out point)&&!CommandLandingZones.Contains(point))commandMap.Zone(point,s.Spec.Name,selected.Contains(s.Vehicle.persistentID.Id));
                    else if(s.Mode==SquadMode.Paradropping&&s.Flight!=null&&s.Flight.HasLZ&&
                        s.Flight.Members.Any(m=>m.Phase==FlightPhase.Waiting||m.Phase==FlightPhase.Falling||m.Phase==FlightPhase.Chute||m.Phase==FlightPhase.Roping))
                        {if(!CommandLandingZones.Contains(s.Flight.LZ))commandMap.Zone(s.Flight.LZ,s.Spec.Name,selected.Contains(s.Vehicle.persistentID.Id));}
                }
                foreach(var cargo in manifest)
                    if(TeamLandingZones.TryGet(cargo,out var point)&&!CommandLandingZones.Contains(point))commandMap.Zone(point,cargo.info.weaponName,freshSelected.Contains(cargo.GetInstanceID()));
                foreach(var mission in IndirectFire.Visible(hq))commandMap.Zone(mission.Point,IndirectFire.Label(mission),true,mission.TargetId==0?"FIRE":"QUEUED");
                foreach(var s in squads)if(!IndirectFire.Owns(s)&&MortarOrders.TryPoint(s,out var fire)&&!IndirectFire.Visible(hq).Any(m=>new Vector2(m.Point.x-fire.x,m.Point.z-fire.z).magnitude<20))commandMap.Zone(fire,s.Spec.Name,true,"FIRE");
                foreach(var drone in ReconDrones.For(hq))
                    if(selected.Contains(drone.Id))
                        commandMap.Route(drone.Position,drone.StrikeTargetId!=0?drone.StrikePoint:drone.Waypoint??drone.Patrol,
                            drone.StrikeTargetId!=0?"STRIKE":drone.Waypoint.HasValue?"WAYPOINT":"PATROL",drone.StrikeTargetId!=0);
                commandMap.EndZones();commandMap.EndRoutes();
                commandMap.SavedZones();
            }
            CommandLandingZones.EnsureAircraft();
            mapHelp.text=MapInstructions();
            if(!commandMap.HasTerrain)mapHelp.text+=" Terrain image loading; unit positions remain available.";
            UpdateSwarmPreview();
        }
        internal static bool TryMapGround(GlobalPosition point,out GlobalPosition ground)
        {
            ground=point;var p=point.ToLocalPosition();
            RaycastHit hit;
            if(!Physics.Raycast(new Vector3(p.x,Datum.LocalSeaY+30000,p.z),Vector3.down,out hit,60000,PhysicsLayers.StaticsMask|PhysicsLayers.ShipsMask,QueryTriggerInteraction.Ignore)||hit.point.y<Datum.LocalSeaY-.05f)return false;
            ground=(hit.point+Vector3.up*Plugin.GroundHeight.Value).ToGlobalPosition();return true;
        }
        private void SelectUnit(uint id,bool additive)
        {
            ClearMapTools();
            if(!additive){selected.Clear();freshSelected.Clear();}
            if(!selected.Add(id))selected.Remove(id);
            Refresh();
        }

        private void SelectCargo(int id,bool additive)
        {
            ClearMapTools();
            if(!additive){selected.Clear();freshSelected.Clear();}
            if(!freshSelected.Add(id))freshSelected.Remove(id);
            Refresh();
        }

        private bool PreferOrderTarget(Unit unit)
        {
            if(mapTool==MapTool.Repair)return EngineeringWork.RepairIcon(unit,pointerFaction);
            if(mapTool==MapTool.AssignCrew)return unit.HQ.Value==pointerFaction&&unit.GetComponent<FieldWeapon>()!=null;
            if(mapTool==MapTool.FireMission||mapTool==MapTool.None&&pointerIndirect)return IndirectFire.IsTarget(pointerFaction,unit);
            return (mapTool==MapTool.DroneStrike||mapTool==MapTool.None&&pointerDrones)&&CanStrike(pointerFaction,unit.persistentID.Id);
        }

        private bool CanStrike(FactionHQ faction,uint id)=>
            id!=0&&!(selected.Contains(id)&&ReconDrones.TryGet(id,faction,out _))&&DroneStrike.ReportedTarget(faction,id)!=null;

        private string MapInstructions()
        {
            if(buildChoices.activeSelf)return "Choose what the engineers should build. Right-click or Esc to close.";
            string pick=mapTool switch
            {
                MapTool.FireMission=>"Click a reported enemy to queue fire, or click ground for a point salvo.",
                MapTool.DroneStrike=>"Click an identified unit to assign your drones a strike.",
                MapTool.LandingZone=>planningDrop&&dropEntries.Any(Chosen)?"Click land to save and assign an LZ to the selected teams.":"Click clear land to save a landing zone.",
                MapTool.BuildSite=>"Click a site within 500 m for "+EngineerRecipes.Names[chosenRecipe]+".",
                MapTool.Repair=>EngineeringWork.RepairPrompt,
                MapTool.AssignCrew=>"Click a friendly emplacement with an open crew position.",
                _=>null
            };
            if(pick!=null)return pick+" Right-click or Esc to cancel.";
            if(planningDrop)return "Select teams, then click a saved LZ or add a new one to assign it. Ctrl-click adds teams.";
            if(pointerIndirect)return "Right-click an enemy to queue fire. Middle-click ground for a salvo. Right-click clear ground to move.";
            if(pointerDrones)return "Right-click a unit to strike or ground to patrol. Shift + right-click sets a fly-by waypoint.";
            return selected.Count+freshSelected.Count==0
                ?"Click to select, Ctrl-click to toggle, or drag a box. Right-drag pans and scrolling zooms."
                :"Right-click ground to move or your aircraft to board. Shift + right-click queues waypoints.";
        }

        private void MapClick(GlobalPosition point,int button,uint near)
        {
            if(button==1&&CancelMapTool()){Refresh();return;}
            if(buildChoices.activeSelf)return;
            if(button==0&&mapTool==MapTool.None&&near==0&&!planningDrop&&!CommandMapView.Additive)
            {
                selected.Clear();freshSelected.Clear();Refresh();return;
            }
            if(!GameManager.GetLocalPlayer<Player>(out var player)||player?.HQ==null)
            {
                if(button!=0){SetMapFeedback("Choose a faction before issuing map orders.",true);Refresh();}
                return;
            }
            if(mapTool!=MapTool.None)
            {
                if(button==0||button==2&&mapTool==MapTool.FireMission){PickMapTool(player.HQ,point,near);Refresh();}
                else if(button==2){SetMapFeedback("Finish or cancel the current map tool before assigning a fire mission.",true);Refresh();}
                return;
            }
            if(planningDrop)return;
            if(button==2){FireAtMapPoint(player.HQ,point,near,true);Refresh();return;}
            if(button==1)
            {
                bool waypoint=Input.GetKey(KeyCode.LeftShift)||Input.GetKey(KeyCode.RightShift);
                if(!waypoint&&TryAircraftBoardingOrder(player,near)){Refresh();return;}
                RightClickOrder(player.HQ,point,near,waypoint);
                Refresh();
            }
        }

        private void PickMapTool(FactionHQ faction,GlobalPosition point,uint near)
        {
            switch(mapTool)
            {
                case MapTool.FireMission:
                    FireAtMapPoint(faction,point,near,false);
                    break;
                case MapTool.DroneStrike:
                    if(!CanStrike(faction,near))
                    {SetMapFeedback("Choose an identified unit on the map.",true);return;}
                    NativeDroneOrders.Issue(faction,SelectedDroneIds(faction),point,near,false);
                    break;
                case MapTool.Swarm:
                    DroneNetwork.RequestSwarm(faction,SelectedDroneIds(faction),point,swarmRadius);
                    break;
                case MapTool.LandingZone:
                    var before=CommandLandingZones.Active;
                    var result=CommandLandingZones.Add(point);
                    bool saved=CommandLandingZones.Active!=before;
                    SetMapFeedback(result,!saved);
                    if(!saved)return;
                    // In the airborne planner an explicit team selection already
                    // defines the recipients. No second click on the pin needed.
                    if(planningDrop&&CommandLandingZones.Active!=null&&dropEntries.Any(Chosen))
                        RequestLandingZone(planAircraft,dropEntries.Where(Chosen).ToArray(),CommandLandingZones.Active.Point);
                    break;
                case MapTool.BuildSite:
                case MapTool.AssignCrew:
                case MapTool.Repair:
                    if(!SubmitEngineeringPick(point,near))return;
                    break;
            }
            ClearMapTools();
        }

        private uint[] SelectedDroneIds(FactionHQ faction)=>
            ReconDrones.For(faction).Where(drone=>selected.Contains(drone.Id)).Select(drone=>drone.Id).ToArray();

        private void FireAtMapPoint(FactionHQ faction,GlobalPosition point,uint near,bool allowMarkerCancel)
        {
            var crews=SelectedIndirectUnits(faction,false);
            if(crews.Length==0){SetMapFeedback("Select a deployed mortar team or howitzer first.",true);return;}
            var target=ValidMortarTarget(faction,near);
            var marker=allowMarkerCancel&&target==null?IndirectFire.Visible(faction).FirstOrDefault(m=>
                m.TargetId==0&&crews.Any(u=>m.Crews.Contains(u.persistentID.Id))&&Vector2.Distance(commandMap.Project(m.Point),commandMap.Project(point))<8):null;
            SubmitFire(crews,marker==null?point:marker.Point,target==null?0:near,marker!=null);
        }

        private void RightClickOrder(FactionHQ faction,GlobalPosition point,uint near,bool waypoint)
        {
            var drones=SelectedDroneIds(faction);
            if(!waypoint&&ValidMortarTarget(faction,near)!=null)
            {
                var crews=SelectedIndirectUnits(faction,false);
                if(crews.Length>0)
                {
                    if(drones.Length>0)NativeDroneOrders.Issue(faction,drones,point,near,false);
                    SubmitFire(crews,point,near);
                    return;
                }
            }
            if(drones.Length>0)
            {
                uint target=!waypoint&&CanStrike(faction,near)?near:0;
                NativeDroneOrders.Issue(faction,drones,point,target,waypoint);
                if(target!=0)return;
            }
            var squads=Squad.Live.Where(s=>s!=null&&s.Mode==SquadMode.Ground&&!s.Vehicle.disabled&&
                s.Vehicle.HQ.Value==faction&&selected.Contains(s.Vehicle.persistentID.Id))
                .OrderBy(s=>s.Vehicle.persistentID.Id).ToArray();
            var carrier=GroundTransport.Carrier(near);
            if(!waypoint&&drones.Length==0&&squads.Length>0&&carrier!=null&&carrier.HQ.Value==faction)
            {
                MapOrderReceipt.Send(MapOrderReceipt.BoardTransport(AwaitMapOrder(),near,squads.Select(s=>s.Vehicle.persistentID.Id).ToArray()));
                return;
            }
            var fields=SelectedGroundFields(faction).Where(f=>f.Mobility!=null).ToArray();
            var groundCarriers=SelectedGroundCarriers(faction);
            if(squads.Length+fields.Length+groundCarriers.Length==0)
            {
                if(drones.Length==0)SetMapFeedback("Select a deployed squad, a wheeled emplacement, or a recon drone.",true);
                return;
            }
            if(waypoint&&fields.Length>0&&squads.Length+drones.Length==0)
            {SetMapFeedback("Right-click to reposition emplacements. Shift waypoints are for squads and drones.",true);return;}
            if(!TryMapGround(point,out var ground))
            {SetMapFeedback("Choose a supported land surface to move ground units.",true);return;}
            if(!waypoint)foreach(var vehicle in groundCarriers)vehicle.UnitCommand.SetDestination(ground,true);
            if(!waypoint)foreach(var field in fields)FieldEmplacements.Move(field,ground);
            if(squads.Length>0)SubmitMovement(squads,ground,waypoint);
        }
        internal static void BeginMarkingLZ()
        {
            if(instance==null||!MissionManager.IsRunning)return;
            if(instance.canvas==null)instance.Build();instance.canvas.SetActive(true);instance.mapMode=true;instance.ClearMapTools();instance.mapTool=MapTool.LandingZone;
            instance.choosingMortarTarget=instance.choosingDemolitionTarget=false;CursorManager.SetFlag(cursor,true);instance.Refresh();
        }
    }
    internal static class RecentDeployments
    {
        private static uint carrier;
        private static readonly HashSet<uint> units=new HashSet<uint>();
        internal static bool Contains(uint id)=>units.Contains(id);
        internal static void Reset(){carrier=0;units.Clear();}
        internal static void Record(Squad squad,SquadMode next,uint id)
        {
            if(next!=SquadMode.Deploying&&next!=SquadMode.Paradropping)return;
            Aircraft local;if(!GameManager.GetLocalAircraft(out local)||local==null||local.persistentID.Id!=id)return;
            if(carrier!=id){carrier=id;units.Clear();}units.Add(squad.Vehicle.persistentID.Id);
        }
    }
    [HarmonyPatch(typeof(DynamicMap),"MapControls")]
    internal static class IndependentCommandMapInput
    {private static bool Prefix()=>!SquadCommandUI.IsOpen;}
    [HarmonyPatch(typeof(Unit),"HQChanged")]
    internal static class CommandMapFactionRefresh
    {private static void Postfix()=>SquadCommandUI.InvalidateMap();}
}
