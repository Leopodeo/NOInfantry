using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOInfantry.Squads
{
    internal static partial class SquadHandoff
    {
        const string AskLabel="REQUEST CONTROL", CancelLabel="CANCEL REQUEST";
        const string Explanation="Approval gives you command. You choose when to join.";

        // Inspect one map icon without adding somebody else's team to the order selection.
        internal static Squad NativeTarget()
        {
            if(!DynamicMap.mapMaximized||!DynamicMap.i||NativeInfantryPage.HasActiveTool)return null;
            var icons=F.Get<List<MapIcon>>(DynamicMap.i,"selectedIcons");
            if(icons==null||icons.Count!=1||icons[0] is not UnitMapIcon icon||!icon||!icon.unit)return null;
            var team=icon.unit.GetComponent<Squad>();
            return CanShowRequest(team)?team:null;
        }
        internal static bool CanShowRequest(Squad team)=>team&&team.Mode==SquadMode.Ground&&(Waiting(team)||CanAsk(team));
        internal static Squad Selected()
        {
            if(!MissionManager.IsRunning||TransportUI.IsOpen||InfantryCargoPanel.IsOpen||
                NativeInfantryPage.TextEntryFocused||NuclearOption.MissionEditorScripts.InputFieldChecker.InsideInputField)return null;
            var team=SquadCommandUI.IsOpen?SquadCommandUI.HandoffTarget:NativeTarget();
            return team&&team.Mode==SquadMode.Ground&&CanAsk(team)?team:null;
        }
        internal static string ActionTitle(bool pending)=>pending?CancelLabel:AskLabel;
        internal static string ActionHelp(bool pending)=>pending?"Waiting for the commander to respond.":Explanation;
        internal static void Act(Squad displayed,bool cancelling)
        {
            // A nearby refresh can change selection or complete a pending transfer between press and release.
            var target=SquadCommandUI.IsOpen?SquadCommandUI.HandoffTarget:NativeTarget();
            if(!displayed||target!=displayed||Waiting(target)!=cancelling)return;
            if(cancelling)Cancel();
            else if(CanAsk(target))Request(target);
        }

        static string privateNotice;
        static float noticeUntil;
        static HandoffCard card;
        static int heldButton=-1,releaseFrame=-1;
        internal static void ShowNotice(string message)
        {
            privateNotice=message;
            noticeUntil=Time.unscaledTime+5f;
        }
        internal static void ClearUI()
        {
            if(card!=null&&card.Canvas)Object.Destroy(card.Canvas);
            card=null;privateNotice=null;noticeUntil=0;
            heldButton=releaseFrame=-1;
        }
        static bool MapPointer=>!TransportUI.IsOpen&&!InfantryCargoPanel.IsOpen&&
            Cursor.lockState!=CursorLockMode.Locked&&
            (SquadCommandUI.IsOpen?SquadCommandUI.HandoffPointer:
                DynamicMap.mapMaximized&&CursorManager.GetFlags()==CursorFlags.Map);
        static bool Hit(Vector2 screen)=>card!=null&&card.Surface&&card.Surface.isActiveAndEnabled&&
            card.Surface.raycastTarget&&RectTransformUtility.RectangleContainsScreenPoint(card.Surface.rectTransform,screen);
        internal static bool Covers(Vector2 screen)=>Hit(screen)||releaseFrame==Time.frameCount||
            heldButton>=0&&(Input.GetMouseButton(heldButton)||Input.GetMouseButtonUp(heldButton));
        // Consume a gesture only when it began on the card. In particular a pan
        // begun on terrain must still deliver its release to the native map.
        internal static bool CaptureMapPress()
        {
            if(heldButton>=0)
            {
                if(Input.GetMouseButton(heldButton))return true;
                if(Input.GetMouseButtonUp(heldButton))releaseFrame=Time.frameCount;
                heldButton=-1;
            }
            if(releaseFrame==Time.frameCount)return true;
            if(!Hit(Input.mousePosition))return false;
            for(int i=0;i<3;i++)
                if(Input.GetMouseButtonDown(i)){heldButton=i;return true;}
            return Input.mouseScrollDelta.y!=0;
        }
        internal static void Draw()
        {
            if(Event.current.type!=EventType.Repaint)return;
            if(!MissionManager.IsRunning||GameManager.IsHeadless){ClearUI();return;}
            if(Time.unscaledTime>=noticeUntil)privateNotice=null;
            bool incoming=Incoming!=0;
            // Keep the map usable when the INF desk is closed. F7 and INF provide their own native rows.
            var target=!incoming&&!SquadCommandUI.IsOpen&&DynamicMap.mapMaximized&&!NativeInfantryPage.ShowingHandoff&&
                MapPointer?NativeTarget():null;
            if(!incoming&&!target&&string.IsNullOrEmpty(privateNotice))
            {
                if(card!=null&&card.Canvas&&card.Canvas.activeSelf)card.Canvas.SetActive(false);
                return;
            }
            if(card==null||!card.Canvas)card=new HandoffCard();
            card.Display(target,incoming&&MapPointer);
        }

        // A scene-owned canvas receives hits only on the active card. The flight hint
        // and private feedback have no raycast targets and never request a cursor.
        sealed class HandoffCard
        {
            internal readonly GameObject Canvas;
            internal readonly Image Surface;
            readonly TMP_Text header,timer,body,hint,notice;
            readonly Button primary,decline;
            readonly TMP_Text primaryLabel;
            readonly RectTransform toast;
            uint token;
            Squad subject;
            bool cancelling,awaitRelease,answered;
            int seconds=-1;
            internal HandoffCard()
            {
                var donor=NativeTransportView.Donor();
                var factory=new NativeCargoView{template=donor,textTemplate=donor.GetComponentInChildren<TMP_Text>(true)};
                Canvas=new GameObject("Squad command requests",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));
                var layer=Canvas.GetComponent<Canvas>();layer.renderMode=RenderMode.ScreenSpaceOverlay;layer.sortingOrder=96;
                var fit=Canvas.GetComponent<CanvasScaler>();fit.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
                fit.referenceResolution=new Vector2(1600,900);fit.matchWidthOrHeight=.5f;
                Image Panel(string name)
                {
                    var r=NativeCargoView.Rect(name,Canvas.transform);
                    r.anchorMin=r.anchorMax=r.pivot=new Vector2(.5f,1);
                    var image=r.gameObject.AddComponent<Image>();image.color=FlightStyle.Panel;image.raycastTarget=false;
                    var rail=NativeCargoView.Rect("Accent",r);NativeCargoView.Stretch(rail);
                    rail.anchorMax=new Vector2(0,1);rail.sizeDelta=new Vector2(3,0);
                    var line=rail.gameObject.AddComponent<Image>();line.color=FlightStyle.Accent;line.raycastTarget=false;
                    return image;
                }
                Surface=Panel("Squad permission");
                var panel=Surface.rectTransform;
                TMP_Text Label(RectTransform parent,float size,Color color,int top,int height)
                {
                    var t=factory.Text(parent,"",size);t.richText=false;t.color=color;t.alignment=TextAlignmentOptions.MidlineLeft;
                    NativeCargoView.Place(t.rectTransform,16,-top,-16,-top-height);
                    return t;
                }
                header=Label(panel,14,FlightStyle.Accent,7,21);
                timer=Label(panel,14,FlightStyle.Muted,7,21);timer.alignment=TextAlignmentOptions.MidlineRight;
                body=Label(panel,17,FlightStyle.Ink,29,39);body.enableAutoSizing=true;body.fontSizeMin=13;body.fontSizeMax=17;
                hint=Label(panel,14,FlightStyle.Muted,69,21);
                Button Key(string label,bool accept)
                {
                    var b=factory.Button(panel,label,()=>Click(accept));b.image.color=Color.white;
                    FlightStyle.Tint(b,accept?FlightStyle.Active:FlightStyle.Key);
                    var text=b.GetComponentInChildren<TMP_Text>(true);
                    text.fontSize=15;text.color=accept?FlightStyle.Accent:FlightStyle.Ink;
                    return b;
                }
                primary=Key("GIVE CONTROL",true);primaryLabel=primary.GetComponentInChildren<TMP_Text>(true);
                decline=Key("DECLINE",false);
                NativeCargoView.Bottom((RectTransform)decline.transform,239,11,205,34);
                toast=Panel("Private response").rectTransform;toast.sizeDelta=new Vector2(460,53);
                notice=Label(toast,16,FlightStyle.Ink,5,43);notice.enableAutoSizing=true;notice.fontSizeMin=12;notice.fontSizeMax=16;
            }
            void Click(bool accept)
            {
                if(awaitRelease||!MapPointer||Incoming!=token)return;
                if(token!=0)
                {
                    if(answered||SecondsLeft<=0)return;
                    answered=true;primary.interactable=decline.interactable=false;
                    Respond(accept);
                }
                else if(accept)Act(subject,cancelling);
            }
            internal void Display(Squad target,bool reply)
            {
                if(!Canvas.activeSelf)Canvas.SetActive(true);
                bool incoming=Incoming!=0,visible=incoming||target,buttons=reply||target;
                bool pending=target&&Waiting(target);
                bool pilotPanel=TransportUI.IsOpen||InfantryCargoPanel.IsOpen;
                float half=((RectTransform)Canvas.transform).rect.width*.5f;
                float scale=pilotPanel?Mathf.Clamp((half-375)/460f,.65f,.92f):1f;
                float x=pilotPanel?half-230*scale-12:0;
                float y=SquadCommandUI.IsOpen?186:!string.IsNullOrEmpty(TransportUI.RecentNotice)?162:DynamicMap.mapMaximized?74:36;
                float height=buttons?142:99;
                Surface.gameObject.SetActive(visible);
                if(visible)
                {
                    if(token!=Incoming||subject!=target||pending!=cancelling||Surface.raycastTarget!=buttons)
                    {
                        token=Incoming;subject=target;cancelling=pending;seconds=-1;
                        awaitRelease=Input.GetMouseButton(0);
                        answered=false;primary.interactable=decline.interactable=true;
                        header.text=incoming?"SQUAD COMMAND REQUEST":"TEAMMATE'S SQUAD";
                        body.text=incoming?Applicant+" requests command of "+TeamName+".":target.Spec.Name;
                        hint.text=incoming?(reply?"Giving control lets them lead and issue orders.":"Open the map to give control or decline."):ActionHelp(pending);
                        primaryLabel.text=incoming?"GIVE CONTROL":ActionTitle(pending);
                        primary.gameObject.SetActive(buttons);decline.gameObject.SetActive(reply);
                        NativeCargoView.Bottom((RectTransform)primary.transform,16,11,reply?214:428,34);
                        Surface.raycastTarget=buttons;
                        Surface.rectTransform.sizeDelta=new Vector2(460,height);
                        timer.text="";
                    }
                    if(awaitRelease&&!Input.GetMouseButton(0))awaitRelease=false;
                    if(incoming&&seconds!=Mathf.CeilToInt(SecondsLeft))
                    {
                        seconds=Mathf.Max(0,Mathf.CeilToInt(SecondsLeft));
                        timer.text=seconds+" s";timer.color=seconds<=5?FlightStyle.Signal:FlightStyle.Muted;
                    }
                    Surface.rectTransform.localScale=Vector3.one*scale;
                    Surface.rectTransform.anchoredPosition=new Vector2(x,-y);
                }
                bool show=!string.IsNullOrEmpty(privateNotice);
                toast.gameObject.SetActive(show);
                if(show)
                {
                    notice.text=privateNotice;
                    toast.localScale=Vector3.one*scale;
                    toast.anchoredPosition=new Vector2(x,-y-(visible?height*scale+6:0));
                }
            }
        }
    }

    internal sealed partial class SquadCommandUI
    {
        Button requestControl;
        Squad handoffSubject;
        bool handoffPending;
        internal static bool HandoffPointer=>(CursorManager.GetFlags()&cursor)!=0;
        internal static Squad HandoffTarget
        {
            get
            {
                var ui=instance;
                if(!IsOpen||ui.planningDrop||ui.choosingMortarTarget||ui.choosingDemolitionTarget||
                    ui.mapTool!=MapTool.None||ui.selected.Count!=1||ui.freshSelected.Count!=0)return null;
                var team=ui.handoffSubject;
                return team&&team.Vehicle&&ui.selected.Contains(team.Vehicle.persistentID.Id)?team:null;
            }
        }
        bool InspectHandoff(Squad team)
        {
            handoffSubject=mapTool==MapTool.None&&SquadHandoff.CanShowRequest(team)?team:null;
            if(requestControl)requestControl.gameObject.SetActive(handoffSubject!=null);
            if(dockScroll.gameObject.activeSelf!=(handoffSubject==null))dockScroll.gameObject.SetActive(handoffSubject==null);
            if(!handoffSubject)return false;
            if(!requestControl)
            {
                requestControl=factory.Button(commandDock,"REQUEST CONTROL",()=>{
                    SquadHandoff.Act(handoffSubject,handoffPending);refresh=0;
                });
                NativeCargoView.Place((RectTransform)requestControl.transform,14,-122,-14,-162);
                ButtonTheme(requestControl,true);
            }
            handoffPending=SquadHandoff.Waiting(team);
            requestControl.GetComponentInChildren<TMP_Text>(true).text=SquadHandoff.ActionTitle(handoffPending);
            inspectorTitle.text=team.Spec.Name;
            inspectorDetail.text="A teammate commands this squad.\n"+SquadHandoff.ActionHelp(handoffPending);
            return true;
        }
    }

    internal sealed partial class NativeInfantryPage
    {
        Button requestControl;
        Squad handoffSubject;
        bool handoffPending;
        internal static bool ShowingHandoff=>Visible&&current.requestControl&&current.requestControl.gameObject.activeInHierarchy;
        void RefreshHandoff(ref string help)
        {
            handoffSubject=page==Page.Orders&&!choosingProject?SquadHandoff.NativeTarget():null;
            if(requestControl)Show(requestControl,handoffSubject!=null);
            if(!handoffSubject)return;
            if(!requestControl)
            {
                requestControl=support.Button("REQUEST CONTROL",()=>{
                    SquadHandoff.Act(handoffSubject,handoffPending);nextRefresh=0;
                });
                requestControl.transform.SetAsFirstSibling();Skin(requestControl,true);
            }
            handoffPending=SquadHandoff.Waiting(handoffSubject);
            Text(requestControl,SquadHandoff.ActionTitle(handoffPending));
            selectionHint.gameObject.SetActive(false);
            summary.text=handoffSubject.Spec.Name+"\nA teammate commands this squad.";
            help=SquadHandoff.ActionHelp(handoffPending);
        }
    }
}
