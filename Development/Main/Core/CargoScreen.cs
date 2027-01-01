using System;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOInfantry.Squads
{
    // Match the native loadout canvas even when the game changes its UI scale.
    internal sealed class CargoFrame : MonoBehaviour
    {
        internal RectTransform Panel;
        internal Action Redraw;
        private void OnEnable(){Resize();}
        private void OnRectTransformDimensionsChange(){Resize();}
        internal void Resize()
        {
            if(Panel==null)return;
            var size=((RectTransform)transform).rect.size;
            if(size.x<1||size.y<1)return;
            float scale=Mathf.Min(1.2f,Mathf.Min(size.x/1136f,size.y/650f));
            Panel.sizeDelta=new Vector2(1100,Mathf.Clamp((size.y-30*scale)/scale,620,855));
            Panel.localScale=new Vector3(scale,scale,1);
            Redraw?.Invoke();
        }
    }

    internal sealed partial class NativeCargoView
    {
        private static readonly Color Ink=FlightStyle.Panel, Row=FlightStyle.Row,
            Tile=FlightStyle.Key, Mint=FlightStyle.Accent, Muted=FlightStyle.Muted, Lit=FlightStyle.Active;
        private const int Loaded=6;
        private readonly Button[] filters=new Button[7];
        private readonly string[] filterText={"INFANTRY","Ground squads","Weapon teams","Support","Recon & rescue","Airborne","Loaded"};
        private RectTransform panel,meter;
        private ScrollRect roster;
        private Button fieldTab;
        internal Button UndoClear;
        private TMP_Text entryText,head,free,empty,tip,fieldInfo;
        private CargoEntryFit entryFit;
        private int activeTab;
        private bool canEdit=true;
        internal bool DropOnly, GroundOnly;
        internal Action OnSectionChanged,Restore;
        private Image[] rows,loadedBars;
        private readonly TMP_Text[] totals=new TMP_Text[7];
        private bool[] addable;
        private int[] grouped,amounts;
        internal Action OnOpen;
        internal bool CanAdd(int i)=>addable[i];

        private static Image Paint(RectTransform rect,Color color,bool click=false)
        {
            var image=rect.gameObject.AddComponent<Image>();image.color=color;image.raycastTarget=click;return image;
        }
        private TMP_Text Caption(Transform parent,string label,float size,Color color)
        {
            var t=Text(parent,label,size);t.color=color;t.alignment=TextAlignmentOptions.Left;
            t.enableWordWrapping=false;return t;
        }
        internal static void Tint(Button b,Color normal)
        {
            FlightStyle.Tint(b,normal);
        }
        private Button Key(Transform parent,string label,Action action,float size=16)
        {
            var b=Button(parent,label,action);b.image.color=Color.white;Tint(b,Tile);
            var t=Label(b);t.fontSize=size;t.color=FlightStyle.Ink;t.enableWordWrapping=false;
            return b;
        }
        private static TMP_Text Label(Button b)=>b.GetComponentInChildren<TMP_Text>(true);
        private static RectTransform Box(Component b)=>(RectTransform)b.transform;
        private static void Fixed(RectTransform t,float x,float y,float width,float height)
        {
            t.anchorMin=t.anchorMax=new Vector2(0,1);t.pivot=new Vector2(0,1);
            t.anchoredPosition=new Vector2(x,-y);t.sizeDelta=new Vector2(width,height);
        }
        private void CreatePicker(Transform host,Canvas canvas,Action<int,int> change,Action close,Action reset,Action<int> toggle,
            Func<int> fieldCount,Action<int> fieldChange,Func<int,int> variant,Action<int,int> setVariant,Func<int,bool> mode,Action<int> swap)
        {
            Action finish=()=>{close();Root.SetActive(false);};
            EntrySlot=Rect("Infantry Cargo layout slot",host);
            Entry=Button(EntrySlot,"INFANTRY CARGO",()=>{
                if(Root.activeSelf){finish();return;}
                activeTab=0;OnOpen?.Invoke();Root.SetActive(true);Root.transform.SetAsLastSibling();Choose(0);
            });
            entryText=Label(Entry);
            entryFit=EntrySlot.gameObject.AddComponent<CargoEntryFit>();
            entryFit.Bind(Entry,entryText,Text(EntrySlot,"Infantry",18),host as RectTransform);
            Root=Rect("Infantry cargo menu",canvas.transform).gameObject;Root.SetActive(false);
            Stretch(Box(Root.transform));Paint(Box(Root.transform),FlightStyle.WithAlpha(Ink,.71f),true);
            panel=Rect("Cargo panel",Root.transform);panel.anchorMin=panel.anchorMax=panel.pivot=new Vector2(.5f,.5f);Paint(panel,Ink,true);
            var frame=Root.AddComponent<CargoFrame>();frame.Panel=panel;frame.Resize();
            var header=Rect("Loadout header",panel);Place(header,0,0,0,-85);Paint(header,Row);
            var rail=Rect("Categories",panel);Stretch(rail);rail.offsetMin=new Vector2(12,82);rail.offsetMax=new Vector2(-875,-92);Paint(rail,Row);
            head=Caption(panel,"INFANTRY CARGO",24,Mint);head.enableAutoSizing=true;head.fontSizeMin=16;head.fontSizeMax=24;Place(head.rectTransform,22,-11,-425,-46);
            Summary=Caption(panel,"Choose a squad to load",16,Muted);Summary.enableAutoSizing=true;Summary.fontSizeMin=12;Summary.fontSizeMax=16;Place(Summary.rectTransform,23,-47,-386,-75);
            free=Caption(panel,"",18,FlightStyle.Ink);Right(free.rectTransform,-405,-12,380,34);free.alignment=TextAlignmentOptions.Right;
            var track=Rect("Seat capacity",panel);Right(track,-388,-55,360,7);Paint(track,Tile);
            meter=Rect("Used",track);Stretch(meter);Paint(meter,Mint);
            var divider=Rect("Divider",panel);Place(divider,22,-84,-22,-85);Paint(divider,FlightStyle.Rule);
            for(int j=0;j<filters.Length;j++)
            {
                int id=j;var b=Key(panel,filterText[id],()=>Choose(id),16);filters[id]=b;
                Fixed(Box(b),22,101+id*47+(id==Loaded?10:0),193,41);
                var l=Label(b);l.alignment=TextAlignmentOptions.MidlineLeft;l.margin=new Vector4(10,0,39,0);
                l.enableAutoSizing=true;l.fontSizeMin=12;l.fontSizeMax=16;
                var number=totals[id]=Caption(b.transform,"",15,Muted);
                number.alignment=TextAlignmentOptions.MidlineRight;Right(number.rectTransform,-36,0,27,41);
            }
            BuildRoster(change,toggle);frame.Redraw=UpdateTrack;
            if(fieldCount!=null&&fieldChange!=null)BuildFieldPage(fieldCount,fieldChange,variant,setVariant,mode,swap);
            Notice=Caption(panel,"",15,FlightStyle.Signal);Bottom(Notice.rectTransform,234,65,840,35);Notice.enableWordWrapping=true;
            tip=Caption(panel,"",15,Muted);Bottom(tip.rectTransform,234,14,645,48);tip.enableWordWrapping=true;
            ResetButton=Key(panel,"RESET INFANTRY",reset);Bottom(Box(ResetButton),22,18,193,42);
            UndoClear=Key(panel,"UNDO RESET",()=>Restore?.Invoke());Bottom(Box(UndoClear),22,18,193,42);UndoClear.gameObject.SetActive(false);
            BackButton=Key(panel,"DONE  [ESC]",finish,17);Bottom(Box(BackButton),897,18,179,42);
            Tint(BackButton,Lit);Label(BackButton).color=Mint;
            Choose(0);
        }

        private void BuildRoster(Action<int,int> change,Action<int> toggle)
        {
            CargoRosterOrder.Refresh();
            var scroll=Rect("Cargo list",panel);Stretch(scroll);scroll.offsetMin=new Vector2(233,101);scroll.offsetMax=new Vector2(-21,-101);
            var viewport=Rect("Viewport",scroll);Stretch(viewport);viewport.offsetMax=new Vector2(-20,0);
            Paint(viewport,Color.clear,true);viewport.gameObject.AddComponent<RectMask2D>();
            var content=Rect("Rows",viewport);content.anchorMin=Vector2.up;content.anchorMax=Vector2.one;content.pivot=new Vector2(.5f,1);content.sizeDelta=Vector2.zero;
            roster=scroll.gameObject.AddComponent<ScrollRect>();roster.viewport=viewport;roster.content=content;roster.horizontal=false;
            roster.movementType=ScrollRect.MovementType.Clamped;roster.scrollSensitivity=47;roster.inertia=false;
            var bar=Rect("Scroll",scroll);bar.anchorMin=Vector2.right;bar.anchorMax=Vector2.one;bar.offsetMin=new Vector2(-12,0);bar.offsetMax=Vector2.zero;Paint(bar,Tile,true);
            var slider=Rect("Handle area",bar);Stretch(slider);var handle=Rect("Grip",slider);Stretch(handle);
            var grip=Paint(handle,Muted,true);var sb=bar.gameObject.AddComponent<Scrollbar>();sb.targetGraphic=grip;sb.handleRect=handle;
            sb.direction=Scrollbar.Direction.BottomToTop;sb.navigation=new Navigation{mode=Navigation.Mode.None};roster.verticalScrollbar=sb;
            empty=Caption(viewport,"",18,Muted);Stretch(empty.rectTransform);empty.alignment=TextAlignmentOptions.Center;empty.enableWordWrapping=true;
            int n=Catalog.Specs.Length;
            Quantities=new TMP_Text[n];PlusButtons=new Button[n];MinusButtons=new Button[n];ChuteButtons=new Button[n];
            rows=new Image[n];loadedBars=new Image[n];grouped=new int[n];amounts=new int[n];addable=new bool[n];
            foreach(int i in CargoRosterOrder.Indices)
            {
                grouped[i]=CargoRosterOrder.Category(i);addable[i]=true;
                var spec=Catalog.Specs[i];var row=Rect(spec.Name,content);rows[i]=Paint(row,Row);
                var strip=Rect("On board",row);Fixed(strip,0,0,3,85);loadedBars[i]=Paint(strip,Mint);loadedBars[i].enabled=false;
                var icon=Rect("Squad icon",row);Fixed(icon,10,9,38,38);
                var art=Paint(icon,Color.white);art.sprite=ModelAssets.IconFor(i);art.preserveAspect=true;art.enabled=art.sprite!=null;
                var title=Caption(row,spec.Name,19,FlightStyle.Ink);title.enableAutoSizing=true;title.fontSizeMin=14;title.fontSizeMax=19;Place(title.rectTransform,58,-4,-327,-31);
                var details=CombatBalance.Summary(i).Replace(" | Ground deployment","").Replace(" | HOLD by default"," | HOLD");
                int newline=details.IndexOf('\n');int seats=Motorbikes.Spaces(spec);
                string seatsLabel=seats==spec.Members.Length?seats+" seats":spec.Members.Length+" riders / "+seats+" spaces";
                var stats=Caption(row,seatsLabel+"   |   "+(newline<0?details:details.Substring(0,newline)),15,Mint);
                Place(stats.rectTransform,58,-30,-325,-52);
                var description=Caption(row,newline<0?"":details.Substring(newline+1),14,Muted);
                Place(description.rectTransform,58,-51,-12,-81);description.enableWordWrapping=true;
                int id=i;
                Action<int> adjust=delta=>{float y=Box(rows[id]).anchoredPosition.y;change(id,delta);KeepAnchor(id,y);};
                var minus=MinusButtons[i]=Key(row,"-",()=>adjust(-1),24);Right(Box(minus),-149,-8,44,40);
                var q=Quantities[i]=Caption(row,"0",20,Mint);q.alignment=TextAlignmentOptions.Center;Right(q.rectTransform,-103,-8,47,40);
                var plus=PlusButtons[i]=Key(row,"+",()=>adjust(1),24);Right(Box(plus),-54,-8,44,40);
                if(toggle!=null&&!ParachutePlan.Capable(spec)&&!Motorbikes.Is(spec)&&!SupportTeams.GroundOnly(spec))
                {
                    var c=ChuteButtons[i]=Key(row,"CHUTES",()=>toggle(id),15);Right(Box(c),-307,-8,145,40);
                    c.gameObject.SetActive(false);
                }
            }
        }
        private void BuildFieldPage(Func<int> count,Action<int> change,Func<int,int> variant,Action<int,int> setVariant,Func<int,bool> mode,Action<int> swap)
        {
            fieldTab=Key(panel,"EMPLACEMENTS",()=>Choose(-1));Fixed(Box(fieldTab),22,453,193,41);
            var field=Rect("Emplacements page",panel);FieldPage=field.gameObject;Stretch(field);
            field.offsetMin=new Vector2(233,101);field.offsetMax=new Vector2(-21,-101);
            fieldInfo=Caption(field,"",17,Mint);Place(fieldInfo.rectTransform,0,0,-8,-36);
            int kinds=variant==null?1:FieldVariants.CargoRows;
            var numbers=new TMP_Text[kinds];
            FieldPluses=new Button[kinds];FieldMinuses=new Button[kinds];FieldModes=new Button[kinds];
            Func<int,int> get=k=>variant==null?count():variant(k);
            for(int i=0;i<kinds;i++)
            {
                int k=i;
                Action<int> set=n=>{
                    if(!canEdit)return;
                    if(setVariant==null)change(n);else setVariant(k,n);
                    RefreshFields();
                };
                int kind=FieldVariants.CargoKind(k);
                // Five rows still need to fit above the notice at the minimum 620 px panel height.
                int step=kinds>4?75:83;
                var row=Rect(FieldVariants.Name(kind),field);float y=-41-i*step;Place(row,0,y,0,y-step+7);Paint(row,Row);
                string ammo=k==0?"200 rounds":k==1?"3,000 APHE rounds":k==2?"4 missiles":k==3?"36 guided shells":FieldVariants.ExtensionAmmo;
                var name=Caption(row,FieldVariants.Name(kind),19,FlightStyle.Ink);Place(name.rectTransform,18,-6,-366,-38);
                var stats=Caption(row,FieldWeapon.CrewRequirement(kind)+(FieldWeapon.CrewRequirement(kind)==1?" operator":" operators")+"   |   "+ammo+"   |   Free",15,Muted);Place(stats.rectTransform,18,-37,-362,-67);
                if(mode!=null&&swap!=null)
                {
                    FieldModes[k]=Key(row,"SLING LOAD",()=>{if(canEdit)swap(k);RefreshFields();});
                    Right(Box(FieldModes[k]),-356,-17,189,42);
                }
                FieldMinuses[k]=Key(row,"-",()=>set(Mathf.Max(0,get(k)-1)),24);Right(Box(FieldMinuses[k]),-149,-17,44,42);
                numbers[k]=Caption(row,"0",20,Mint);numbers[k].alignment=TextAlignmentOptions.Center;Right(numbers[k].rectTransform,-103,-17,47,42);
                FieldPluses[k]=Key(row,"+",()=>{if(FieldPluses[k].interactable)set(get(k)+1);},24);Right(Box(FieldPluses[k]),-54,-17,44,42);
            }
            FieldQuantity=numbers[0];FieldPlus=FieldPluses[0];FieldMinus=FieldMinuses[0];
            RefreshFields=()=>{
                int total=0;for(int k=0;k<kinds;k++)total+=get(k);
                fieldInfo.text="EMPLACEMENTS    "+total+" / 4";
                for(int k=0;k<kinds;k++)
                {
                    int q=get(k);numbers[k].text=q.ToString();
                    SetEnabled(FieldPluses[k],canEdit&&total<4);SetEnabled(FieldMinuses[k],canEdit&&q>0);
                    FieldMinuses[k].gameObject.SetActive(q>0&&canEdit);
                    FieldPluses[k].gameObject.SetActive(total<4&&canEdit);
                    if(FieldModes[k]==null)continue;
                    SetEnabled(FieldModes[k],canEdit);bool onboard=mode(k);Label(FieldModes[k]).text=onboard?"INTERNAL CARRY":"SLING LOAD";
                    Tint(FieldModes[k],onboard?Lit:Tile);
                }
            };
            RefreshFields();FieldPage.SetActive(false);
        }

        private void UpdateTrack()
        {
            if(roster==null||roster.content==null||roster.viewport==null||roster.verticalScrollbar==null)return;
            roster.verticalScrollbar.gameObject.SetActive(roster.content.sizeDelta.y>roster.viewport.rect.height+1);
        }
        private void KeepAnchor(int index,float oldY)
        {
            if(!rows[index].gameObject.activeSelf||!Root.activeInHierarchy)return;
            float max=Mathf.Max(0,roster.content.sizeDelta.y-roster.viewport.rect.height);
            float next=roster.content.anchoredPosition.y+oldY-Box(rows[index]).anchoredPosition.y;
            roster.content.anchoredPosition=new Vector2(0,Mathf.Clamp(next,0,max));
        }
        private void Choose(int tab)
        {
            if(activeTab!=tab&&((activeTab<0)!=(tab<0)))OnSectionChanged?.Invoke();
            activeTab=tab;roster.gameObject.SetActive(tab>=0);
            if(FieldPage!=null)
            {
                FieldPage.SetActive(tab<0);
                if(tab<0)RefreshFields();
                Tint(fieldTab,tab<0?Lit:Tile);
            }
            roster.StopMovement();roster.content.anchoredPosition=Vector2.zero;
            UpdateHint();
            Filter();
        }
        private void UpdateHint()
        {
            tip.text=!canEdit?"Read only while passengers or equipment are on board.":activeTab<0?"Sling Load places the gun by the pad. Click the mode for Internal Carry. Unload from the ramp while landed.":
                DropOnly?"Air release only. Standard squads automatically carry parachutes and half ammunition. Changes save on close.":
                GroundOnly?"Ground transport only. Shift-click + to fill or - to clear a type. Changes save on close.":
                "Shift-click + to fill, - to clear a type, or CHUTES to toggle all.\nChanges save on close.";
        }
        private void Filter()
        {
            int[] visible=new int[filters.Length];
            float y=0;
            foreach(int id in CargoRosterOrder.Indices)
            {
                bool loaded=amounts[id]>0;
                bool eligible=loaded||addable[id];
                if(eligible){visible[0]++;visible[grouped[id]]++;}
                if(loaded)visible[Loaded]+=amounts[id];
                bool show=eligible&&(activeTab==0||grouped[id]==activeTab||activeTab==Loaded&&loaded);
                var row=rows[id];row.gameObject.SetActive(show);
                if(!show)continue;
                Place(Box(row),0,-y,0,-y-85);y+=91;
            }
            for(int i=0;i<filters.Length;i++)
            {
                var b=filters[i];bool active=i==activeTab;
                Tint(b,active?Lit:Tile);var t=Label(b);
                t.color=active?Mint:visible[i]>0||i==0?FlightStyle.Ink:Muted;
                t.text=i==0?"All squads":filterText[i];
                totals[i].text=visible[i].ToString();
                totals[i].color=active?Mint:Muted;
            }
            roster.content.sizeDelta=new Vector2(0,Mathf.Max(0,y-6));
            UpdateTrack();
            empty.gameObject.SetActive(y==0);
            if(y==0)empty.text=activeTab==Loaded?"No squads loaded. Choose All squads to add one.":
                activeTab==0?"No squads fit the available space. Check the aircraft loadout.":"No squads fit in this category. Choose All squads or review Loaded.";
        }
        internal void ShowSquad(int id,int count,int chutes,bool available,bool editable)
        {
            if(rows[id]==null)return;
            amounts[id]=count;addable[id]=available;
            loadedBars[id].enabled=count>0;
            rows[id].color=count>0?Color.Lerp(Row,Lit,.40f):Row;
            Quantities[id].text=count>0?count.ToString():"";
            var minus=MinusButtons[id];var plus=PlusButtons[id];
            minus.gameObject.SetActive(count>0&&editable);plus.gameObject.SetActive(available);
            SetEnabled(minus,count>0&&editable);SetEnabled(plus,available);
            var c=ChuteButtons[id];if(c==null)return;
            bool show=count>0&&editable&&!DropOnly;c.gameObject.SetActive(show);SetEnabled(c,show);
            Label(c).text="CHUTES "+chutes+"/"+count;Tint(c,chutes>0?Lit:Tile);
        }
        internal void ShowTotals(string aircraft,int spaces,int capacity,int people,int squads,int slots,bool editable,bool undo=false)
        {
            canEdit=editable;UpdateHint();
            head.text="INFANTRY CARGO   /   "+aircraft;
            Summary.text=squads+" squads    "+people+" personnel    "+spaces+" / "+capacity+" spaces";
            double cost=0;
            for(int i=0;i<amounts.Length&&i<Catalog.Definitions.Count;i++)
                if(amounts[i]>0)cost+=amounts[i]*(double)Catalog.Definitions[i].value;
            if(cost>0)Summary.text+="     $"+(cost*1000000).ToString("N0",System.Globalization.CultureInfo.InvariantCulture);
            free.color=capacity<spaces?FlightStyle.Signal:FlightStyle.Ink;
            free.text=capacity==spaces?"FULL":capacity<spaces?"OVER CAPACITY":squads>=slots?"SQUAD LIMIT":(capacity-spaces)+" SPACES FREE";
            entryFit.SetCount(spaces,capacity);
            meter.anchorMax=new Vector2(capacity>0?Mathf.Clamp01((float)spaces/capacity):0,1);
            ResetButton.gameObject.SetActive(editable&&squads>0);
            UndoClear.gameObject.SetActive(editable&&squads==0&&undo);
            RefreshFields?.Invoke();Filter();
        }
    }
}
