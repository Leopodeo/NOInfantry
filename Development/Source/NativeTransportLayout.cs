using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOInfantry.Squads
{
    internal sealed partial class NativeTransportView
    {
        private const float PanelWidth=832,ContentWidth=PanelWidth-48-21;
        private const string Handling="QUICK ACTIONS",Deployment="DEPLOYMENT",Air="AIRDROP PLAN",Doors="DOORS",Passengers="MANIFEST";
        private static readonly string[] DoorNames={"GROUND","AIRDROP","ROPE","PICKUP"};

        private sealed class LayoutRow
        {
            internal string Group;
            internal bool Low;
            internal float Height;
            internal RectTransform[] Controls;
            internal readonly List<RectTransform> Visible=new List<RectTransform>();
        }
        private readonly List<LayoutRow> layoutRows=new List<LayoutRow>();
        private readonly Dictionary<string,RectTransform> layoutHeaders=new Dictionary<string,RectTransform>();
        private RectTransform actionContent,actionArea;
        private TMP_Text title;
        private Button modeButton,exportButton,traceButton,dropPilotButton,squadOrders,closeButton;
        private Button automatic,pickup,ground,drop,readyButton,clearLZ,openDoor,closeDoor,sideDoors;
        private bool hasAircraft=true,ropeAvailable=true,ropesAttached,rescuedPilots,fieldCargo,staboAvailable;
        // Defaults let the native donor screen preview all controls before a flight is bound.
        private bool haveGround=true,havePickup=true,haveJump=true,haveRope=true,havePlan=true;
        private bool canChooseDoors=true,rampAccess=true,sideAccess=true,marked=true,hasManifest=true;
        private int layoutKey=-1;
        private float manifestHeight=72,lastHeight=-1;
        private bool Low=>Plugin.F6LowUI==null||Plugin.F6LowUI.Value;

        private void Row(string group,bool low,float height,params RectTransform[] controls)
        {layoutRows.Add(new LayoutRow{Group=group,Low=low,Height=height,Controls=controls});}

        private static void Caption(Button button,string label)
        {
            var text=button.GetComponentInChildren<TMP_Text>(true);
            if(text.text!=label)text.text=label;
        }

        private bool Available(GameObject control)
        {
            if(control==Tempo.transform.parent.gameObject)return haveGround||havePickup||haveJump;
            if(control==RopeStow.gameObject)return ropesAttached;
            if(control==dropPilotButton.gameObject)return rescuedPilots;
            if(control==FieldUnload.gameObject)return fieldCargo;
            if(control==StaboButton.gameObject)return staboAvailable;
            if(control==ground.gameObject||control==HotDrop.gameObject)return haveGround;
            if(control==drop.gameObject||control==AirdropFormation.gameObject)return haveJump;
            if(control==Rope.gameObject)return haveRope&&ropeAvailable;
            if(control==automatic.gameObject)return haveGround||haveJump||haveRope&&ropeAvailable;
            if(control==readyButton.gameObject)return haveGround&&haveRope;
            // [Pickup] already delegates to STABO off the ground. Keep one
            // operation on screen but still allow pre-setting the pickup doors.
            if(control==pickup.gameObject)return havePickup&&!staboAvailable;
            if(control==openDoor.gameObject||control==closeDoor.gameObject)return rampAccess;
            if(control==sideDoors.gameObject)return sideAccess;
            if(control==Survivors.gameObject)return hasManifest;
            if(control==JumpMode.gameObject||control==LZ.gameObject)return havePlan;
            if(control==clearLZ.gameObject)return marked;
            for(int i=0;i<DoorChoices.Length;i++)
                if(control==DoorChoices[i].gameObject)
                    return canChooseDoors&&(i==0?haveGround:i==1?haveJump:i==2?ropeAvailable&&haveRope:havePickup);
            return true;
        }

        private void Reflow()
        {
            bool low=Low;
            int key=(low?1:0)|(hasAircraft?2:0)|(ropeAvailable?4:0)|(ropesAttached?8:0)|
                (rescuedPilots?16:0)|(fieldCargo?32:0)|(staboAvailable?64:0)|(haveGround?128:0)|
                (havePickup?256:0)|(haveJump?512:0)|(haveRope?1024:0)|(havePlan?2048:0)|
                (canChooseDoors?4096:0)|(rampAccess?8192:0)|(sideAccess?16384:0)|(marked?32768:0)|
                (hasManifest?65536:0)|(FrameHitchCapture.Active?131072:0);
            if(layoutKey==key&&lastHeight==manifestHeight)return;
            bool reset=layoutKey<0||((key^layoutKey)&3)!=0;
            layoutKey=key;lastHeight=manifestHeight;
            Caption(modeButton,low?"ADVANCED":"COMPACT");
            Caption(squadOrders,"SQUAD ORDERS  ["+Plugin.CommandMapKey.Value+"]");
            title.text=hasAircraft?"INFANTRY  /  TRANSPORT":"INFANTRY  /  GROUND ORDERS";
            AircraftControls.SetActive(hasAircraft);

            float top=0;
            string previous=null;
            foreach(var header in layoutHeaders.Values)header.gameObject.SetActive(false);
            foreach(var row in layoutRows)
            {
                row.Visible.Clear();
                foreach(var control in row.Controls)
                {
                    bool show=(!low||row.Low)&&Available(control.gameObject);
                    if(control.gameObject.activeSelf!=show)control.gameObject.SetActive(show);
                    if(show)row.Visible.Add(control);
                }
                if(row.Visible.Count==0)continue;
                if(previous!=row.Group)
                {
                    if(previous!=null)top+=7;
                    var header=layoutHeaders[row.Group];
                    header.gameObject.SetActive(true);
                    NativeCargoView.Place(header,0,-top,0,-top-31);
                    top+=32;previous=row.Group;
                }
                float height=row.Group==Passengers?manifestHeight:row.Height;
                float cell=(ContentWidth-10f*(row.Visible.Count-1))/row.Visible.Count;
                for(int i=0;i<row.Visible.Count;i++)
                {
                    float left=i*(cell+10f);
                    NativeCargoView.Place(row.Visible[i],left,-top,-(ContentWidth-left-cell),-top-height);
                }
                top+=height+7;
            }
            // Fixed header, order feedback and footer. Only aircraft-specific content scrolls.
            const float headerHeight=103,footer=168;
            float body=hasAircraft?Mathf.Clamp(top+4,105,690):0;
            var panel=(RectTransform)Root.transform;
            panel.sizeDelta=new Vector2(PanelWidth,headerHeight+body+footer);
            NativeCargoView.Place(actionArea,24,-headerHeight,-24,-headerHeight-body);
            actionContent.sizeDelta=new Vector2(0,top);
            float offset=reset?0:Mathf.Clamp(actionContent.anchoredPosition.y,0,Mathf.Max(0,top-body));
            if(reset)actionArea.GetComponent<ScrollRect>().StopMovement();
            actionContent.anchoredPosition=new Vector2(0,offset);

            NativeCargoView.Bottom(Message.rectTransform,24,112,PanelWidth-48,51);
            NativeCargoView.Bottom(Policy.rectTransform,24,64,PanelWidth-328,45);
            NativeCargoView.Bottom((RectTransform)Navigation.transform,PanelWidth-290,66,266,40);
            exportButton.gameObject.SetActive(!low);
            traceButton.gameObject.SetActive(!low||FrameHitchCapture.Active);
            NativeCargoView.Bottom((RectTransform)closeButton.transform,24,15,168,39);
            NativeCargoView.Bottom((RectTransform)squadOrders.transform,202,15,
                low?(FrameHitchCapture.Active?446:606):268,39);
            NativeCargoView.Bottom((RectTransform)exportButton.transform,480,15,166,39);
            NativeCargoView.Bottom((RectTransform)traceButton.transform,656,15,152,39);
        }

        internal void SetPassengerContext(bool attachedRopes,bool hasRescuedPilots,bool hasFieldCargo=false,bool stabo=false)
        {
            ropesAttached=attachedRopes;rescuedPilots=hasRescuedPilots;fieldCargo=hasFieldCargo;staboAvailable=stabo;
            Reflow();
        }
    }
}
