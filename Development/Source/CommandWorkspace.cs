using System;
using System.Collections.Generic;
using System.Linq;
using NuclearOption.Networking;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOInfantry.Squads
{
    internal sealed partial class SquadCommandUI
    {
        internal enum MapTool { None, FireMission, DroneStrike, Swarm, LandingZone, BuildSite, AssignCrew }
        private MapTool mapTool;
        private RectTransform workspace, mapToolbar;
        private Button mapFire, swarmArea, cancelTool;
        private float swarmRadius=DroneSwarm.DefaultRadius;
        private TMP_Text mapReceipt;
        private int seenNotice;
        private uint pendingMapOrder;
        private float mapOrderDeadline;
        private string mapOrderFeedback;
        private bool mapOrderFailed;
        private float feedbackUntil;
        private readonly HashSet<uint> inspectedUnits=new HashSet<uint>();
        private readonly HashSet<int> inspectedCargo=new HashSet<int>();

        private void SyncInspectorSelection()
        {
            if(inspectedUnits.SetEquals(selected)&&inspectedCargo.SetEquals(freshSelected))return;
            inspectedUnits.Clear();
            inspectedUnits.UnionWith(selected);
            inspectedCargo.Clear();
            inspectedCargo.UnionWith(freshSelected);
            dockScroll.StopMovement();
            dockContent.anchoredPosition=Vector2.zero;
            if(pendingMapOrder==0)
            {
                // A receipt for an earlier selection is misleading in a different inspector.
                mapOrderFeedback=null;
                mapOrderFailed=false;
            }
        }

        private void FitWorkspace()
        {
            if(workspace==null)return;
            var screen=((RectTransform)canvas.transform).rect;
            if(screen.width<=0||screen.height<=0)return;
            float scale=Mathf.Min(1.17f,Mathf.Min((screen.width-25f)/1400f,(screen.height-25f)/960f));
            workspace.localScale=Vector3.one*Mathf.Max(.15f,scale);
        }

        private void BuildWorkspaceToolbar(RectTransform panel)
        {
            mapToolbar=NativeCargoView.Rect("Map orders",panel);
            NativeCargoView.Place(mapToolbar,24,-100,-402,-144);
            Surface(mapToolbar,PaneTone).raycastTarget=false;
            Button ActionButton(string title,float width,Action action)
            {
                var button=factory.Button(mapToolbar,title,action);
                NativeCargoView.Bottom((RectTransform)button.transform,0,5,width,34);
                ButtonTheme(button);
                button.GetComponentInChildren<TMP_Text>(true).fontSize=16;
                return button;
            }
            mapFire=ActionButton("FIRE MISSION",148,()=>ArmMapTool(MapTool.FireMission));
            droneStrike=ActionButton("PICK STRIKE TARGET",179,()=>ArmMapTool(MapTool.DroneStrike));
            swarmArea=ActionButton("SWARM AREA",144,()=>ArmMapTool(MapTool.Swarm));
            zoneButton=ActionButton("ADD LANDING ZONE",183,()=>ArmMapTool(MapTool.LandingZone));
            cancelTool=ActionButton("CANCEL TOOL",128,()=>{CancelMapTool();Refresh();});
            commandMap.ResizeSwarm=delta=>{
                swarmRadius=Mathf.Clamp(swarmRadius*Mathf.Pow(1.22f,delta),DroneSwarm.MinimumRadius,DroneSwarm.MaximumRadius);
                UpdateSwarmPreview();
            };
            var feedback=NativeCargoView.Rect("Command feedback",panel);
            NativeCargoView.Place(feedback,24,-862,-24,-904);
            Surface(feedback,PaneTone).raycastTarget=false;
            mapReceipt=Ink(feedback,"",15,AccentTone);
            NativeCargoView.Place(mapReceipt.rectTransform,10,-4,-10,-39);
            var back=factory.Button(panel,"NATIVE MAP",ReturnToNativeMap);
            ButtonTheme(back);
            NativeCargoView.Place((RectTransform)back.transform,976,-18,-260,-56);
        }

        private void ReturnToNativeMap()
        {
            var map=DynamicMap.i;
            if(map==null)return;
            var ids=selected.ToArray();
            Close();
            map.Maximize();
            map.UnselectAll();
            if(!GameManager.GetLocalPlayer<Player>(out var player)||player?.HQ==null)return;
            foreach(var id in ids)
                if(new PersistentID{Id=id}.TryGetUnit(out var unit)&&unit!=null&&!unit.disabled&&unit.HQ.Value==player.HQ)
                    map.SelectIcon(unit);
        }

        private void ArmMapTool(MapTool next)
        {
            bool cancel=mapTool==next;
            ClearMapTools();
            if(!cancel){mapMode=true;mapTool=next;}
            Refresh();
        }

        private void ClearMapTools()
        {
            mapTool=MapTool.None;
            if(commandMap!=null)commandMap.SwarmPreview(0);
            if(buildChoices!=null)buildChoices.SetActive(false);
        }

        private bool CancelMapTool()
        {
            if(mapTool==MapTool.None&&(buildChoices==null||!buildChoices.activeSelf))return false;
            ClearMapTools();
            return true;
        }

        private void UpdateSwarmPreview()
        {
            bool swarm=mapTool==MapTool.Swarm;
            commandMap.SwarmPreview(swarm?swarmRadius:0);
            if(swarm)mapHelp.text=$"Scroll to resize the {swarmRadius:0} m swarm area. Click to order the strike. Right-click to cancel.";
        }

        private void UpdateWorkspaceToolbar(FactionHQ faction,int drones,bool canPlan)
        {
            bool canFire=faction!=null&&SelectedIndirectUnits(faction,false).Length>0;
            bool canMark=faction!=null&&(canPlan||planningDrop||advancedMode);
            if(mapTool==MapTool.FireMission&&!canFire||mapTool==MapTool.DroneStrike&&drones==0||
                mapTool==MapTool.Swarm&&drones<2||mapTool==MapTool.LandingZone&&!canMark)ClearMapTools();
            mapFire.gameObject.SetActive(canFire&&!planningDrop);
            droneStrike.gameObject.SetActive(drones>0&&!planningDrop);
            swarmArea.gameObject.SetActive(drones>=2&&!planningDrop);
            zoneButton.gameObject.SetActive(canMark);
            cancelTool.gameObject.SetActive(mapTool!=MapTool.None||buildChoices.activeSelf);
            ButtonTheme(swarmArea,mapTool==MapTool.Swarm);
            ButtonTheme(mapFire,mapTool==MapTool.FireMission);
            ButtonTheme(droneStrike,mapTool==MapTool.DroneStrike);
            ButtonTheme(zoneButton,mapTool==MapTool.LandingZone);
            ButtonTheme(cancelTool,true);
            float x=8;
            foreach(var button in new[]{mapFire,droneStrike,swarmArea,zoneButton,cancelTool})
            {
                if(!button.gameObject.activeSelf)continue;
                var rect=(RectTransform)button.transform;
                float width=rect.sizeDelta.x;
                NativeCargoView.Bottom(rect,x,5,width,34);
                x+=width+8;
            }
            mapToolbar.gameObject.SetActive(mapMode&&x>8);
        }

        private void UpdateOrderFeedback()
        {
            if(mapOrderFeedback!=null&&pendingMapOrder==0&&Time.unscaledTime>=feedbackUntil)
            {
                mapOrderFeedback=null;
                mapOrderFailed=false;
            }
            var notice=TransportUI.RecentNotice;
            if(seenNotice!=TransportUI.NoticeRevision&&notice!=null&&pendingMapOrder==0)
                SetMapFeedback(notice);
            int count=selected.Count+freshSelected.Count;
            mapReceipt.text=mapOrderFeedback??(count==0?"No units selected":count==1?"1 unit selected":count+" units selected");
            mapReceipt.color=mapOrderFailed?new Color(1f,.66f,.57f,1f):mapOrderFeedback==null?MutedTone:AccentTone;
        }

        private void SetMapFeedback(string message,bool failed=false)
        {
            seenNotice=TransportUI.NoticeRevision;
            mapOrderFeedback=message;
            mapOrderFailed=failed;
            feedbackUntil=Time.unscaledTime+(failed?9f:6f);
        }

        private void SubmitMovement(Squad[] squads,GlobalPosition point,bool append)
        {
            if(squads.Length==0||squads.Length>128)
            {
                SetMapFeedback("Select between 1 and 128 deployed friendly squads.",true);
                return;
            }
            MapOrderReceipt.Send(MapOrderReceipt.Route(AwaitMapOrder(),squads,point,append));
        }

        private void SubmitFire(Unit[] crews,GlobalPosition point,uint target,bool cancelPoint=false)
        {
            MapOrderReceipt.Send(MapOrderReceipt.Fire(AwaitMapOrder(),IndirectFire.EncodeUnits(crews,point,target,cancelPoint)));
        }

        private void SubmitUnitOrder(byte action,Unit[] units)
        {
            if(units.Length==0)return;
            if(units.Length>128)
            {
                SetMapFeedback("Select at most 128 units. Use the roster filters to narrow the selection.",true);
                return;
            }
            MapOrderReceipt.Send(MapOrderReceipt.Ground(AwaitMapOrder(),action,units.Select(unit=>unit.persistentID.Id).ToArray()));
        }

        private uint AwaitMapOrder()
        {
            pendingMapOrder=MapOrderReceipt.NextId();
            SetMapFeedback("Waiting for host confirmation…");
            mapOrderDeadline=Time.unscaledTime+6f;
            return pendingMapOrder;
        }

        internal static void AcceptOrderReceipt(MapOrderReceipt.Result receipt)
        {
            if(!IsOpen||instance.pendingMapOrder==0||instance.pendingMapOrder!=receipt.Id)return;
            instance.pendingMapOrder=0;
            instance.SetMapFeedback(receipt.Text,receipt.Status!=MapOrderReceipt.State.Applied);
            instance.refresh=0;
        }
    }
}
