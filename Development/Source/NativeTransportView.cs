using System;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOInfantry.Squads
{
    // Fixed header/footer + scrolling aircraft section. Every row has a
    // non-overlapping slot; long survivor lists cannot cover the action buttons.
    internal sealed partial class NativeTransportView
    {
        internal GameObject CanvasObject,Root,AircraftControls,FreshControls,Toast;
        internal TMP_Text Policy,Status,Survivors,Message,ToastText,TempoText;
        internal Slider Tempo;internal readonly Button[] DoorChoices=new Button[4];
        internal Button FieldUnload, StaboButton;
        internal Button Navigation,AirdropFormation,HotDrop,Rope,RopeStow,JumpMode,LZ;
        internal static Button Donor()
        {
            var native=GameplayUI.i==null?null:F.Get<GameObject>(GameplayUI.i,"aircraftSelectionMenu");
            if(native==null)native=GameAssets.i.settingsMenu;
            var buttons=native.GetComponentsInChildren<Button>(true)
                .Where(b=>b.GetComponentInChildren<TMP_Text>(true)!=null).ToArray();
            var button=buttons.FirstOrDefault(b=>b.GetComponentInChildren<TMP_Text>(true)
                .text.IndexOf("save",StringComparison.OrdinalIgnoreCase)>=0)??buttons.FirstOrDefault();
            if(button==null)button=GameAssets.i.settingsMenu.GetComponentsInChildren<Button>(true)
                .FirstOrDefault(b=>b.GetComponentInChildren<TMP_Text>(true)!=null);
            if(button==null)throw new InvalidOperationException("No game menu button is available.");
            return button;
        }
        internal static NativeTransportView Build(Transform owner,Action navigation,Action<int> request,Action close)
        {
            var button=Donor();
            var sourceText=button.GetComponentInChildren<TMP_Text>(true);
            var surface=NativeCargoView.Surface(button.transform);
            var factory=new NativeCargoView{template=button,textTemplate=sourceText};
            var view=new NativeTransportView();
            view.CanvasObject=new GameObject("Infantry command canvas",typeof(RectTransform),
                typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));
            view.CanvasObject.transform.SetParent(owner,false);
            var canvas=view.CanvasObject.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=75;
            var scaler=view.CanvasObject.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution=new Vector2(1920,1080);scaler.screenMatchMode=CanvasScaler.ScreenMatchMode.Expand;
            view.Root=new GameObject("Infantry commands",typeof(RectTransform),typeof(Image));
            view.Root.transform.SetParent(canvas.transform,false);
            var panel=(RectTransform)view.Root.transform;
            panel.anchorMin=panel.anchorMax=new Vector2(.5f,.5f);
            panel.pivot=new Vector2(.5f,.5f);panel.sizeDelta=new Vector2(PanelWidth,920);
            var background=view.Root.GetComponent<Image>();
            background.color=surface==null?new Color(.07f,.10f,.13f,.98f):surface.color;
            if(surface!=null)
            {background.sprite=surface.sprite;background.type=surface.type;
                NativeCargoView.CopyStyle<NuclearOption.UIStyleSystem.ImageStyleApplier>(surface,view.Root);}
            var backdrop=NativeCargoView.Rect("Readable dark command background",panel);NativeCargoView.Stretch(backdrop);backdrop.gameObject.AddComponent<Image>().color=new Color(.025f,.04f,.035f,.97f);backdrop.SetAsFirstSibling();
            RectTransform R(Component component)=>(RectTransform)component.transform;
            // Keep the native menu sprites, font and colour states. Labels can shrink
            // slightly to accommodate a player's own longer key combinations.
            Button Key(Transform parent,string label,Action action)
            {
                var control=factory.Button(parent,label,action);
                control.image.color=Color.white;
                NativeCargoView.Tint(control,new Color32(23,42,46,255));
                var caption=control.GetComponentInChildren<TMP_Text>(true);
                caption.enableAutoSizing=true;caption.fontSizeMin=14;caption.fontSizeMax=17;
                caption.margin=new Vector4(6,1,6,1);
                return control;
            }
            TMP_Text Label(Transform parent,string label,float size)
            {
                var result=factory.Text(parent,label,size);
                result.alignment=TextAlignmentOptions.MidlineLeft;
                return result;
            }
            view.title=Label(panel,"INFANTRY  /  TRANSPORT",22);
            NativeCargoView.Place(view.title.rectTransform,24,-14,-245,-53);
            view.modeButton=Key(panel,"ADVANCED",()=>{Plugin.F6LowUI.Value=!Plugin.F6LowUI.Value;view.Reflow();});
            NativeCargoView.Place(R(view.modeButton),PanelWidth-230,-14,-24,-53);
            view.title.color=new Color32(111,255,194,255);
            view.Status=Label(panel,"",18);
            NativeCargoView.Place(view.Status.rectTransform,24,-59,-24,-88);
            view.Policy=Label(panel,"",16);
            view.Navigation=Key(panel,"HOLD ALL SQUADS",navigation);
            view.Message=Label(panel,"",17);view.Message.enableAutoSizing=true;
            view.Message.fontSizeMin=14;view.Message.fontSizeMax=17;
            view.Message.richText=false;
            view.squadOrders=Key(panel,"SQUAD ORDERS",SquadCommandUI.Toggle);
            view.exportButton=Key(panel,"EXPORT LOG",()=>{
                var path=InfantryDiagnostics.Export();
                TransportUI.Notice(path.StartsWith("EXPORT FAILED")?path:"Debug report saved: "+path);
            });
            view.traceButton=Key(panel,"TRACE 30S",()=>FrameHitchCapture.Start());
            view.closeButton=Key(panel,"CLOSE (ESC)",close);
            NativeCargoView.Tint(view.squadOrders,new Color32(26,68,71,255));
            view.Policy.color=new Color32(182,208,210,255);
            // The action section has its own viewport. Use constant-height
            // content so Unity's dynamic TMP sizing never reflows over buttons.
            var scrollArea=NativeCargoView.Rect("Aircraft action scroll",panel);
            NativeCargoView.Place(scrollArea,24,-242,-24,-765);
            var viewport=NativeCargoView.Rect("Clipped action viewport",scrollArea);
            NativeCargoView.Stretch(viewport);viewport.offsetMax=new Vector2(-21,0);
            viewport.gameObject.AddComponent<Image>().color=Color.clear;
            viewport.gameObject.AddComponent<RectMask2D>();
            view.AircraftControls=scrollArea.gameObject;
            var content=NativeCargoView.Rect("Aircraft action content",viewport);
            view.actionContent=content;view.actionArea=scrollArea;
            content.anchorMin=new Vector2(0,1);content.anchorMax=new Vector2(1,1);
            content.pivot=new Vector2(.5f,1);content.anchoredPosition=Vector2.zero;
            content.sizeDelta=new Vector2(0,1060);
            var scroll=scrollArea.gameObject.AddComponent<ScrollRect>();
            scroll.viewport=viewport;scroll.content=content;scroll.horizontal=false;
            scroll.vertical=true;scroll.movementType=ScrollRect.MovementType.Clamped;scroll.scrollSensitivity=55f;
            var track=NativeCargoView.Rect("Aircraft controls scrollbar",scrollArea);
            track.anchorMin=new Vector2(1,0);track.anchorMax=Vector2.one;
            track.offsetMin=new Vector2(-14,0);track.offsetMax=Vector2.zero;
            track.gameObject.AddComponent<Image>().color=new Color(.05f,.08f,.10f,.85f);
            var grip=NativeCargoView.Rect("Scroll handle",track);NativeCargoView.Stretch(grip);
            var gripImage=grip.gameObject.AddComponent<Image>();gripImage.color=sourceText.color;
            var bar=track.gameObject.AddComponent<Scrollbar>();bar.direction=Scrollbar.Direction.BottomToTop;
            bar.handleRect=grip;bar.targetGraphic=gripImage;bar.value=1;
            scroll.verticalScrollbar=bar;scroll.verticalScrollbarVisibility=ScrollRect.ScrollbarVisibility.AutoHide;

            view.FreshControls=content.gameObject;
            Button ActionKey(string label,int action)=>Key(content,label,()=>request(action));
            void Header(string label)
            {
                var t=Label(content,label,16);
                t.fontStyle|=FontStyles.Bold;t.color=new Color32(111,255,194,255);
                view.layoutHeaders[label]=t.rectTransform;
                var rule=NativeCargoView.Rect("Section divider",t.transform);
                NativeCargoView.Place(rule,0,0,0,-1);
                var line=rule.gameObject.AddComponent<Image>();line.raycastTarget=false;
                line.color=new Color(t.color.r,t.color.g,t.color.b,.23f);
            }
            Header(Handling);Header(Deployment);Header(Air);Header(Doors);Header(Passengers);
            view.automatic=ActionKey("AUTO DEPLOY",37);
            view.pickup=ActionKey("PICK UP",0);
            view.StaboButton=ActionKey("STABO EXTRACT",Stabo.Action);
            foreach(var primary in new[]{view.automatic,view.pickup,view.StaboButton})
                NativeCargoView.Tint(primary,new Color32(16,87,68,255));
            view.FieldUnload=ActionKey("UNLOAD EMPLACEMENTS",FieldCabin.UnloadAction);
            view.dropPilotButton=ActionKey("RETURN PILOTS AT BASE",21);
            view.ground=ActionKey("GROUND UNLOAD",14);
            view.drop=ActionKey("AIRDROP",15);
            view.Rope=ActionKey("FAST ROPE",16);
            view.HotDrop=ActionKey("HOT DROP OFF",17);
            view.readyButton=ActionKey("READY TROOPS",20);
            view.RopeStow=ActionKey("RELEASE ROPES",18);
            view.JumpMode=ActionKey("JUMP  /  STANDARD",34);
            view.LZ=ActionKey("MARK LZ ON MAP",35);
            view.clearLZ=ActionKey("CLEAR LZ",36);
            view.AirdropFormation=ActionKey("DOUBLE FILE",10);
            view.openDoor=ActionKey("OPEN RAMP",7);
            view.closeDoor=ActionKey("CLOSE RAMP",11);
            view.sideDoors=ActionKey("OPEN SIDE DOORS",19);
            for(int op=0;op<4;op++)view.DoorChoices[op]=ActionKey(DoorNames[op]+"  /  ALL",30+op);
            var tempoGroup=NativeCargoView.Rect("Handling speed",content);
            view.TempoText=Label(tempoGroup,"DEPLOY + PICKUP SPEED",16);
            NativeCargoView.Place(view.TempoText.rectTransform,0,0,-360,-40);
            view.Tempo=NativeTempoSlider.Build(tempoGroup);
            // Unity stretches horizontal slider handles vertically. A positive
            // height delta would extend the grip into the adjacent button row.
            view.Tempo.handleRect.sizeDelta=new Vector2(view.Tempo.handleRect.sizeDelta.x,0);
            NativeCargoView.Place(R(view.Tempo),ContentWidth-354,-3,0,-39);
            // The manifest flows in the main scroll area. No nested wheel trap.
            view.Survivors=Label(content,"",17);
            view.Survivors.alignment=TextAlignmentOptions.TopLeft;
            view.Survivors.richText=false;
            view.Survivors.overflowMode=TextOverflowModes.Overflow;
            view.Row(Handling,true,43,R(view.automatic),R(view.pickup),R(view.StaboButton));
            view.Row(Handling,true,39,R(view.dropPilotButton),R(view.FieldUnload),R(view.RopeStow));
            view.Row(Deployment,true,39,R(view.ground),R(view.Rope),R(view.drop));
            view.Row(Deployment,false,39,R(view.readyButton),R(view.HotDrop));
            view.Row(Deployment,false,40,tempoGroup);
            view.Row(Air,true,39,R(view.JumpMode),R(view.LZ),R(view.clearLZ));
            view.Row(Air,false,39,R(view.AirdropFormation));
            view.Row(Doors,true,39,R(view.DoorChoices[0]),R(view.DoorChoices[1]));
            view.Row(Doors,true,39,R(view.DoorChoices[2]),R(view.DoorChoices[3]));
            view.Row(Doors,false,39,R(view.openDoor),R(view.closeDoor),R(view.sideDoors));
            view.Row(Passengers,false,55,view.Survivors.rectTransform);

            view.Toast=new GameObject("Infantry notification",typeof(RectTransform),typeof(Image));
            view.Toast.transform.SetParent(canvas.transform,false);
            // Keep notices above F7(order90) without raising the entire F6 menu.
            var noticeCanvas=view.Toast.AddComponent<Canvas>();noticeCanvas.overrideSorting=true;noticeCanvas.sortingOrder=100;
            var noticeGroup=view.Toast.AddComponent<CanvasGroup>();noticeGroup.blocksRaycasts=false;noticeGroup.interactable=false;
            var toast=(RectTransform)view.Toast.transform;
            toast.anchorMin=toast.anchorMax=new Vector2(.5f,1);toast.pivot=new Vector2(.5f,1);
            toast.anchoredPosition=new Vector2(0,-72);toast.sizeDelta=new Vector2(850,88);
            view.Toast.GetComponent<Image>().color=background.color;view.Toast.GetComponent<Image>().raycastTarget=false;
            view.ToastText=factory.Text(toast,"",17);
            NativeCargoView.Stretch(view.ToastText.rectTransform);
            view.ToastText.margin=new Vector4(15,10,15,10);view.ToastText.raycastTarget=false;
            view.Reflow();view.Root.SetActive(false);view.Toast.SetActive(false);
            return view;
        }
        internal void SetAircraftControls(bool supported)
        {
            hasAircraft=supported;Reflow();
        }
        internal void SetRopeControls(bool available)
        {
            ropeAvailable=available;Reflow();
        }
        internal void Destroy(){if(CanvasObject!=null)UnityEngine.Object.Destroy(CanvasObject);}
    }
}
