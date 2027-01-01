using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using NuclearOption.Networking;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace NOInfantry.Squads
{
    internal static partial class VcsDeployment
    {
        static HangarPage hangar;
        static bool SameHangar(AircraftSelectionMenu m)=>hangar!=null&&hangar.Keeps(m);
        static bool Embedded=>Open&&hangar!=null&&hangar.Active&&AtHangar;
        static void Attach(AircraftSelectionMenu next)
        {
            if(menu==next&&hangar!=null&&hangar.Valid)return;
            if(Open)Close();
            hangar?.Dispose();hangar=null;menu=next;
            if(!next||GameManager.IsHeadless||Application.isBatchMode||!MissionManager.IsRunning)return;
            try{hangar=new HangarPage(next);}
            catch(Exception e){Plugin.Log.LogWarning("NOInfantry: BattleSpace selector tabs unavailable: "+e.Message);}
        }
        // Keep the native instance, aircraft preview, loadout and airbase
        // alive. Only its per-frame menu input and fly action are suspended.
        [HarmonyPrefix,HarmonyPatch(typeof(AircraftSelectionMenu),"Update")]
        static bool AircraftPageOnly(AircraftSelectionMenu __instance)=>__instance!=menu||!Embedded;
        [HarmonyPrefix,HarmonyPatch(typeof(AircraftSelectionMenu),"FlyAircraft")]
        static bool FlightOnly(AircraftSelectionMenu __instance)=>__instance!=menu||!Embedded;
        [HarmonyPrefix,HarmonyPatch(typeof(AircraftSelectionMenu),"ReturnToMap")]
        static void Returning(AircraftSelectionMenu __instance)
        {
            if(__instance==menu&&Embedded)Close();
        }
        [HarmonyPrefix,HarmonyPatch(typeof(AircraftSelectionMenu),"OnDestroy")]
        static void Detach(AircraftSelectionMenu __instance)
        {
            if(__instance!=menu)return;
            if(hangar!=null&&hangar.Active)Close();
            hangar?.Dispose();hangar=null;menu=null;
        }
        static void HangarTick()
        {
            if(hangar==null)return;
            if(!AtHangar&&hangar.Active){Close();return;}
            if(!AtHangar||!hangar.Valid)return;
            if(!GameManager.GetLocalPlayer<Player>(out var p)||!p||!p.HQ){if(hangar.Active)Close();return;}
            hangar.Tick(p);
        }
        sealed class HangarPage
        {
            readonly AircraftSelectionMenu owner;
            readonly RectTransform root,switcher,page,body;
            readonly TextMeshProUGUI[] captions=new TextMeshProUGUI[2];
            readonly Button[] mode=new Button[2];
            readonly TMP_FontAsset face,ownedFace;
            readonly Image tabBar;
            int tone=-1;
            readonly List<(CanvasGroup group,bool added,float opacity,bool input,bool raycast)> hidden=new();
            GameObject previous;
            Apron preview;
            bool prepared,wasVisible;
            public bool Keeps(AircraftSelectionMenu m)=>prepared&&m==owner&&site!=null&&site.Airbase==F.Get<Airbase>(m,"airbase");
            public void ResetDraft()=>prepared=false;
            int revision=int.MinValue;
            public bool Active{get;private set;}
            public bool Valid=>root&&owner&&switcher&&page;
            // The native selector is a TextMeshPro canvas. Resolve the same
            // family as the map, falling back to the game's font if absent.
            static TMP_FontAsset ListAsset()
            {
                try
                {
                    var source=VcsInterface.ListFace;
                    if(source)foreach(string family in source.fontNames)
                    {
                        if(string.IsNullOrWhiteSpace(family))continue;
                        var asset=TMP_FontAsset.CreateFontAsset(family,"Regular",48);
                        if(!asset)continue;
                        asset.hideFlags=HideFlags.HideAndDontSave;
                        return asset;
                    }
                }
                catch(Exception){ }
                return null;
            }
            static Color Ink=>Wash(Glass,1);
            static Color Tile=>Wash(Band,247f/255);
            static Color Lit=>VcsInterface.P.Select;
            static RectTransform Node(Transform parent,string name)
            {
                var obj=new GameObject(name,typeof(RectTransform));obj.layer=parent.gameObject.layer;
                var r=(RectTransform)obj.transform;r.SetParent(parent,false);return r;
            }
            static void Stretch(RectTransform r)
            {
                r.anchorMin=Vector2.zero;r.anchorMax=Vector2.one;r.offsetMin=r.offsetMax=Vector2.zero;
            }
            static RectTransform Locate(Transform parent,string name,float x,float y,float width,float height)
            {
                var r=Node(parent,name);
                r.anchorMin=r.anchorMax=r.pivot=new Vector2(0,1);
                r.anchoredPosition=new Vector2(x,-y);r.sizeDelta=new Vector2(width,height);return r;
            }
            static Image Background(RectTransform r,Color color,bool pointer=false)
            {
                var i=r.gameObject.AddComponent<Image>();i.color=color;i.raycastTarget=pointer;return i;
            }
            static void Tint(Button button,Color normal)
            {
                // A white source image allows the hover colour to remain
                // independent of the normal state. Text stays fully opaque.
                var c=button.colors;
                c.normalColor=c.selectedColor=c.disabledColor=normal;
                c.highlightedColor=Color.Lerp(Glass,Heading,.12f);
                c.pressedColor=Lit;
                c.fadeDuration=0;
                button.colors=c;
            }
            static Button Touch(RectTransform r,Color color,Action action,bool enabled=true)
            {
                var image=Background(r,Color.white,true);
                var b=r.gameObject.AddComponent<Button>();b.targetGraphic=image;
                Tint(b,color);
                b.navigation=new Navigation{mode=Navigation.Mode.None};b.interactable=enabled;
                b.onClick.AddListener(()=>{
                    if(EventSystem.current)EventSystem.current.SetSelectedGameObject(null);
                    if(!GameplayUI.GameIsPaused&&action!=null)action();
                });
                return b;
            }
            TextMeshProUGUI Text(RectTransform parent,string value,float size,Color color,TextAlignmentOptions alignment=TextAlignmentOptions.MidlineLeft,bool strong=false)
            {
                var label=Node(parent,"Label");Stretch(label);
                var t=label.gameObject.AddComponent<TextMeshProUGUI>();
                if(face)t.font=face;
                t.fontSize=size;t.alignment=alignment;t.color=color;t.richText=false;
                t.fontStyle=strong?FontStyles.Bold:FontStyles.Normal;
                t.overflowMode=TextOverflowModes.Truncate;t.textWrappingMode=TextWrappingModes.NoWrap;
                t.raycastTarget=false;t.text=value;return t;
            }
            public HangarPage(AircraftSelectionMenu value)
            {
                owner=value;
                var text=F.Get<TMP_Text>(value,"airbaseName");
                if(!text)text=value.GetComponentInChildren<TMP_Text>(true);
                ownedFace=ListAsset();
                face=ownedFace?ownedFace:text?text.font:null;
                root=Node(owner.transform,"VCS service selector");Stretch(root);
                root.gameObject.AddComponent<LayoutElement>().ignoreLayout=true;
                var layer=root.gameObject.AddComponent<Canvas>();layer.overrideSorting=true;
                var canvas=owner.GetComponentInParent<Canvas>();
                layer.sortingOrder=canvas?canvas.sortingOrder+10:10;
                root.gameObject.AddComponent<GraphicRaycaster>();
                page=Node(root,"Infantry deployment");Stretch(page);
                Background(page,Wash(Glass,12f/255),true);
                body=Node(page,"Formation editor");
                body.anchorMin=body.anchorMax=body.pivot=new Vector2(.5f,.5f);body.sizeDelta=new Vector2(1280,720);
                switcher=Node(root,"Deployment type");
                switcher.anchorMin=switcher.anchorMax=switcher.pivot=new Vector2(0,1);
                switcher.sizeDelta=new Vector2(306,38);
                tabBar=Background(switcher,Ink,true);
                for(int i=0;i<2;i++)
                {
                    bool ground=i==1;
                    var r=Locate(switcher,ground?"NOInfantry: BattleSpace":"VCS Aircraft",2+152*i,2,150,34);
                    mode[i]=Touch(r,Tile,()=>{
                        if(ground==Active||!owner||pending!=0)return;
                        if(ground)
                        {
                            if(!VcsLink.Pending&&enterId==0&&GameManager.GetLocalPlayer<Player>(out var p))Show(p);
                        }
                        else Close();
                    });
                    captions[i]=Text(r,ground?"INFANTRY":"AIRCRAFT",16,Heading,TextAlignmentOptions.Center,true);
                }
                page.gameObject.SetActive(false);
                PaintTabs();Fit();
            }
            void PaintTabs()
            {
                tone=VcsInterface.Tone;
                tabBar.color=Ink;
                for(int i=0;i<2;i++)
                {
                    bool lit=(i==1)==Active;
                    Tint(mode[i],lit?Lit:Tile);captions[i].color=lit?Sea:Heading;
                    mode[i].interactable=!lit;
                }
            }
            void Fit()
            {
                float w=root.rect.width,h=root.rect.height;
                float k=Mathf.Min(w/1280f,h/720f);
                if(k<=0)return;
                switcher.localScale=Vector3.one*k;
                switcher.anchoredPosition=new Vector2(Mathf.Max(8*k,(w-1280*k)*.5f+8*k),-8*k);
                body.localScale=Vector3.one*k;
                body.anchoredPosition=Vector2.zero;
            }
            public void Set(bool value)
            {
                if(value==Active)return;
                Active=value;
                if(value)
                {
                    previous=EventSystem.current?EventSystem.current.currentSelectedGameObject:null;
                    if(EventSystem.current)EventSystem.current.SetSelectedGameObject(null);
                    foreach(Transform c in owner.transform)
                    {
                        if(c==root||!(c is RectTransform))continue;
                        var group=c.GetComponent<CanvasGroup>();bool added=!group;
                        if(!group)group=c.gameObject.AddComponent<CanvasGroup>();
                        hidden.Add((group,added,group.alpha,group.interactable,group.blocksRaycasts));
                        group.alpha=0;group.interactable=false;group.blocksRaycasts=false;
                    }
                    revision=int.MinValue;
                    preview=new Apron(owner);prepared=true;
                }
                else
                {
                    if(preview!=null){preview.Dispose();preview=null;}
                    foreach(var v in hidden)
                    {
                        if(!v.group)continue;
                        v.group.alpha=v.opacity;v.group.interactable=v.input;v.group.blocksRaycasts=v.raycast;
                        if(v.added)UnityEngine.Object.Destroy(v.group);
                    }
                    hidden.Clear();
                    if(previous&&previous.activeInHierarchy&&EventSystem.current)EventSystem.current.SetSelectedGameObject(previous);
                    previous=null;
                }
                if(page)page.gameObject.SetActive(value);
                if(switcher)PaintTabs();
                if(Active&&GameManager.GetLocalPlayer<Player>(out var p))Tick(p);
            }
            public void Dispose()
            {
                Set(false);
                if(root){root.gameObject.SetActive(false);UnityEngine.Object.Destroy(root.gameObject);}
                if(ownedFace)UnityEngine.Object.Destroy(ownedFace);
            }
            public void Tick(Player p)
            {
                Fit();
                if(tone!=VcsInterface.Tone)PaintTabs();
                if(root.gameObject.activeSelf!=CanBuy(p))root.gameObject.SetActive(CanBuy(p));
                if(!Active)return;
                if(!CanBuy(p)||!Available(site,p)||types.Count==0)
                {Close();Vcs.Notify("Airbase or deployment slot unavailable");return;}
                preview?.Update(Choice,p);
                wasVisible=preview!=null&&preview.Visible;
                int k=wasVisible?17:37;
                void Mix(int n){unchecked{k=k*31+n;}}
                Mix(selected);Mix(tab);Mix(first);Mix(carrier);Mix(airChoice?airChoice.GetInstanceID():0);Mix(seat);Mix(points);Mix(p.PlayerRank);
                Mix((int)editor);Mix(editVersion);Mix((int)draft.Layout);Mix(draft.Gap);
                Mix(directive.Set?1:0);Mix((int)directive.Post);Mix(join?1:0);Mix(single?1:0);Mix(status?.GetHashCode()??0);Mix((int)pending);
                Mix(cart.Count);Mix(site.GetHashCode());Mix(VcsPad.Last?1:0);Mix(tone);
                foreach(var e in cart){Mix(e.Team);Mix(e.Seat);Mix(e.Carrier);Mix(e.Type?e.Type.GetInstanceID():0);Mix(e.Solo?1:0);Mix(e.Chutes?1:0);Mix(e.Issued?1:0);}
                if(k==revision)return;
                revision=k;Rebuild(p);
            }
            // The same reusable uGUI rows handle pointer input as the stock
            // selector. Rebuild text only when something about the choice changes.
            sealed class Cell
            {
                internal RectTransform rect;
                internal Button button;
                internal TextMeshProUGUI tag;
                internal Image stamp;
                internal Action click;
            }
            int position;
            readonly List<Cell> cells=new();
            enum Align{Left,Middle,Right}
            Cell Row(string name,float x,float y,float width,float height,string label,Color fg,float heightOfText=16,
                bool bold=false,Align align=Align.Left,Color? background=null,Action click=null,bool enabled=true,Sprite art=null)
            {
                if(position==cells.Count)
                {
                    var item=new Cell();cells.Add(item);
                    var r=item.rect=Locate(body,name,x,y,width,height);
                    item.button=Touch(r,Tile,()=>{if(Active&&pending==0&&Valid)item.click?.Invoke();});
                    item.tag=Text(r,label,heightOfText,fg);
                    item.stamp=Locate(r,"Role",8,5,27,27).gameObject.AddComponent<Image>();
                    item.stamp.preserveAspect=true;item.stamp.raycastTarget=false;
                }
                var e=cells[position++];var rect=e.rect;
                rect.gameObject.SetActive(true);rect.name=name;
                rect.anchoredPosition=new Vector2(x,-y);rect.sizeDelta=new Vector2(width,height);
                e.click=click;
                var image=e.button.image;
                image.enabled=click!=null||background.HasValue;
                image.raycastTarget=click!=null;
                e.button.enabled=click!=null;
                if(click!=null)
                {
                    image.color=Color.white;
                    e.button.interactable=enabled;
                    Tint(e.button,background??Tile);
                }
                else
                {
                    image.canvasRenderer.SetColor(Color.white);
                    image.color=background??Color.clear;
                }
                var t=e.tag;
                t.text=label;t.fontStyle=bold?FontStyles.Bold:FontStyles.Normal;
                t.fontSize=heightOfText;t.color=enabled?fg:Faint;
                t.enableAutoSizing=label?.Length>18;
                t.fontSizeMin=Mathf.Min(12,heightOfText);t.fontSizeMax=heightOfText;
                t.alignment=align==Align.Middle?TextAlignmentOptions.Center:align==Align.Right?TextAlignmentOptions.MidlineRight:TextAlignmentOptions.MidlineLeft;
                t.margin=new Vector4(art?43:background.HasValue&&align!=Align.Middle?9:0,0,art||click!=null&&align==Align.Left?39:background.HasValue&&align!=Align.Middle?8:0,0);
                t.textWrappingMode=name=="Description"?TextWrappingModes.Normal:TextWrappingModes.NoWrap;t.enabled=!string.IsNullOrEmpty(label);
                e.stamp.enabled=art;e.stamp.sprite=art;e.stamp.color=fg;
                return e;
            }
            void Rebuild(Player p)
            {
                position=0;
                void Area(string name,float x,float y,float w,float h,Color c)=>Row(name,x,y,w,h,"",Heading,background:c);
                void Label(string value,float x,float y,float w,float h,Color color,float size=15,bool bold=false,Align align=Align.Left)=>
                    Row("Readout",x,y,w,h,value,color,size,bold,align);
                void ActionKey(string name,string label,float x,float y,float w,float h,Action action,bool lit=false,bool enabled=true)=>
                    Row(name,x,y,w,h,label,lit&&enabled?Sea:Heading,14,true,Align.Middle,lit&&enabled?Lit:Tile,action,enabled);
                if(editor!=Editor.None)
                {
                    const float ox=(1280-EditorWidth)*.5f,oy=(720-EditorHeight)*.5f;
                    Area("Formation planner",ox,oy,EditorWidth,EditorHeight,Wash(Glass,.985f));
                    Area("Edge",ox,oy,3,44,Sea);
                    Area("Divider",ox+16,oy+46,EditorWidth-32,1,Border);
                    Area("Footer",ox+16,oy+411,EditorWidth-32,1,Border);
                    PrepareControls(p);
                    foreach(var control in editControls)
                    {
                        var r=control.Box;
                        if(control.Press==null)Label(control.Text,ox+r.x,oy+r.y,r.width,r.height,control.Ink,control.Size,control.Size>15);
                        else ActionKey("Planner "+position,control.Text,ox+r.x,oy+r.y,r.width,r.height,control.Press,
                            control.Selected,control.Enabled&&pending==0);
                    }
                    for(int i=position;i<cells.Count;i++)cells[i].rect.gameObject.SetActive(false);
                    return;
                }
                var rank=p.PlayerRank;
                var choice=Choice;
                var spec=choice.Armor?null:Catalog.Specs[choice.Team];
                int cost=cart.Sum(z=>z.Cost(rank)),price=choice.Cost(rank);
                var panel=Glass;
                var strip=Wash(Band,238f/255);
                var good=Wash(Lit,249f/255);
                var back=Wash(Band,240f/255);
                string baseName=site.DisplayName??site.UniqueName;
                Area("Airbase",327,8,626,38,strip);
                Label(baseName,338,8,604,38,Heading,17,true,Align.Middle);
                Area("Rank and balance",966,8,306,38,strip);
                Label("RANK  "+rank,977,8,100,38,Heading,14,true);
                Label(points+" / "+Capacity+" DP",1080,8,180,38,Sea,17,true,Align.Right);
                // The center remains open to the same selection camera used for aircraft.
                Area("Available units",8,54,306,463,panel);
                for(int i=0;i<tabs.Length;i++)
                {
                    int n=i;
                    ActionKey("Category "+tabs[i],tabs[i],12+(i%3)*100,58+(i/3)*31,98,29,()=>SetTab(n),tab==i);
                }
                Label("UNIT",18,121,172,26,Faint,13,true);
                Label((selected+1)+" / "+types.Count,190,121,110,26,Sea,13,false,Align.Right);
                for(int i=first;i<Math.Min(types.Count,first+Visible);i++)
                {
                    int n=i;float row=149+(i-first)*40;
                    var option=types[i];
                    bool lit=i==selected;
                    var icon=option.Symbol;
                    string unit=option.RowName;
                    if(!option.Armor&&unit.StartsWith("Infantry ",StringComparison.Ordinal)&&unit.Length>23)unit=unit.Substring(9);
                    Row("Unit "+n,12,row,292,37,unit,lit?Sea:Heading,unit.Length>23?12:14,lit,Align.Left,
                        lit?Lit:Tile,()=>Select(n),true,icon);
                    Label(option.Badge,266,row,32,37,Faint,12,false,Align.Right);
                    if(lit)Area("Highlight",12,row,3,37,Sea);
                }
                if(types.Count>Visible)
                {
                    Area("Scroll",307,149,3,357,Tile);
                    float handle=357f*Visible/types.Count;
                    Area("Window",307,149+(357-handle)*first/(types.Count-Visible),3,handle,Sea);
                }
                Area("Selected type",327,48,626,41,panel);
                ActionKey("Previous team","<",330,50,37,37,()=>Select((selected-1+types.Count)%types.Count));
                ActionKey("Next team",">",913,50,37,37,()=>Select((selected+1)%types.Count));
                Label(choice.Name,373,48,534,41,Heading,19,true,Align.Middle);
                if(!wasVisible)
                {
                    Area("Preview caption",444,238,392,46,panel);
                    Label("AIRBASE   /   "+baseName,454,238,372,46,Heading,16,true,Align.Middle);
                }
                else
                {
                    ActionKey("Look left","<",329,276,36,46,()=>preview?.Rotate(-30));
                    ActionKey("Look right",">",915,276,36,46,()=>preview?.Rotate(30));
                }
                Area("Formation panel",966,54,306,463,panel);
                Label("FORMATION   "+cart.Count+"/"+Limit,977,56,126,32,Heading,14,true);
                ActionKey("Planner","Planner & presets",1110,57,156,30,()=>SetEditor(Editor.Formation));
                Area("Quick picks",378,461,575,50,panel);
                ActionKey("Mechanized","Mechanized",386,469,165,34,()=>QuickDraft(p,false));
                ActionKey("Airborne","Airborne",557,469,148,34,()=>QuickDraft(p,true));
                Label("Quick picks replace the draft",718,469,227,34,Heading,13);
                for(int i=0;i<Limit;i++)
                {
                    int n=i;float y=91+i*73;
                    bool filled=i<cart.Count;
                    Area("Element "+labels[i],971,y,296,69,filled?Tile:Wash(Band,158f/255));
                    Label(labels[i]+(filled?i==0&&join?"  /  YOU":"  /  AI":""),980,y+1,106,20,filled?Sea:Faint,12,true);
                    if(!filled){Label("Available",980,y+24,244,28,Faint,14);continue;}
                    var entry=cart[i];
                    if(entry.Issued)Label("CHUTES ISSUED",1090,y,134,21,Sea,11,true,Align.Middle);
                    else if(entry.CanPack)Row("Chutes "+n,1090,y,134,21,
                        entry.Chutes?"CHUTES  ½ AMMO":"+ CHUTES",entry.Chutes?Sea:Heading,12,true,Align.Middle,
                        entry.Chutes?Lit:Tile,()=>ToggleChutes(n),true);
                    Label(entry.Solo?Catalog.Specs[entry.Index].Name:entry.Name,980,y+19,244,25,Heading,14,true);
                    string role=entry.Armor?entry.Group.Station:entry.Solo?"Solo":entry.Seat==0?"Lead":(entry.Seat+1).ToString("00");
                    Label(RideLabel(entry)+"   /   "+role+"   /   "+entry.Cost(rank)+" DP",980,y+43,278,22,Faint,12);
                    ActionKey("Remove "+n,"X",1228,y+13,33,35,()=>{RemoveAt(n);});
                }
                ActionKey("Join player","JOIN ALPHA",971,387,146,34,()=>join=true,join);
                ActionKey("AI only","AI ONLY",1121,387,146,34,()=>join=false,!join);
                Label(shapeNames[(int)draft.Layout]+"   "+gaps[draft.Gap]+" m",978,425,182,31,Heading,14,true);
                Label(cost+" DP",1100,425,159,31,cost>points?Mark:Sea,18,true,Align.Right);
                ActionKey("Set LZ",directive.Set?"EDIT LZ":"SET LZ",971,462,140,38,PickOrders,directive.Set);
                ActionKey("Orders",DirectiveLabel,1117,462,150,38,CycleDirective,directive.Set);
                // A fixed two-row loadout tray keeps the preview, squad and
                // action buttons in place when changing team size.
                Area("Loadout",0,523,1280,197,Glass);
                Area("Top edge",0,523,1280,2,Border);
                if(spec!=null)
                {
                    if(choice.Position)Label("TRAINED CREW",8,546,165,42,Sea,15,true,Align.Middle);
                    else
                    {
                    ActionKey("Full team","FULL TEAM",8,534,165,32,()=>{if(single)ToggleSolo();},!single);
                    ActionKey("Single soldier","ONE SOLDIER",8,571,165,32,()=>{if(!single)ToggleSolo();},single);
                    }
                    for(int i=0;i<spec.Members.Length;i++)
                    {
                        int n=i;
                        string title=SeatName(spec,i);
                        if(title=="Machine gunner")title="MG gunner";
                        if(title=="Automatic rifle")title="Auto rifle";
                        if(title=="120 mm gunner")title="120 mm";
                        string seatPrefix=(i+1).ToString("00")+"  ";
                        float available=770f/Mathf.Max(6,Mathf.CeilToInt(spec.Members.Length*.5f));
                        int columns=Mathf.Max(6,Mathf.CeilToInt(spec.Members.Length*.5f));
                        Row("Soldier "+n,183+available*(i%columns),534+37*(i/columns),available-4,32,seatPrefix+title,
                            seat==i?Sea:Heading,title.Length>10?11:12,seat==i,Align.Middle,seat==i?Lit:Tile,()=>{seat=n;status=null;if(!Choice.Valid())carrier=0;});
                    }
                    string description=choice.Air?"Squads board at startup. Select the same aircraft for shared seats. Aboard, use Q to choose a destination and insertion method.":choice.Position?"Three trained crew. The gunner and assistants move to the emplacement on deployment. Use the arrows to choose the mount.":
                        single?"One soldier with the selected personal kit.":
                        spec.Key==VcsFpv.WingKey?"Two fixed-wing drones shared by three soldiers. UAS key for goggles, LMB to launch. W power, S glide, N thermal. Bank to turn.":
                        spec.Key==VcsFpv.Key?"Four FPVs shared by three soldiers. UAS key for goggles, LMB to launch, N thermal. Fly into a surface to expend the drone.":
                        spec.Key=="DRONE_TEAM"?"Use the final loadout key marked UAS to open the console. Enter deploys the rail. Guide the flight, steer the gimbal and share the native recon picture.":
                        Motorbikes.Is(spec)?"E mounts or dismounts a stopped bike. Turn the key with R or click the ignition, then ride with WASD. Space brakes.":spec.Description;
                    Row("Description",185,607,766,54,description,Heading,14);
                    Label(choice.Air?"AIR   /   "+choice.Seats+" SEATS   /   "+(choice.Fare==0?"SHARE "+labels[choice.Flight]:"+"+LiftPrice+" DP"):choice.Position?"EMPLACEMENT":"TRANSPORT   /   GROUND + AIR",969,530,294,25,Faint,13,true,Align.Middle);
                    ActionKey("Previous ride","<",966,555,35,34,()=>Transport(-1));
                    Label(CarrierName(p),1005,555,224,34,Heading,16,true,Align.Middle);
                    ActionKey("Next ride",">",1237,555,35,34,()=>Transport(1));
                    string position=single?"SOLO":seat==0?"LEADER":"MEMBER "+(seat+1);
                    Label(position,8,605,165,22,Sea,12,true,Align.Middle);
                    Label(SeatName(spec,seat),8,627,165,30,Heading,14,true,Align.Middle);
                }
                else
                {
                    Label(choice.Group.Station.ToUpperInvariant(),16,536,187,40,Sea,17,true);
                    Label(choice.Group.Task,211,536,710,40,Heading,16);
                    Label(choice.Group.Guide,211,573,710,34,Faint,15);
                    Label(VcsSettings.SeatLabel+"    Change seat       F    Console       Alt    Reach controls",211,611,710,32,Sea,14);
                    Label("CHASSIS",969,530,294,25,Faint,13,true,Align.Middle);
                    ActionKey("Previous chassis","<",966,555,35,34,()=>Transport(-1));
                    Label(choice.Name,1003,555,232,34,Heading,15,true,Align.Middle);
                    ActionKey("Next chassis",">",1237,555,35,34,()=>Transport(1));
                }
                ActionKey("Add element","+    ADD TO FORMATION   /   "+price+" DP",966,601,306,46,Add,true,cart.Count<Limit&&choice.Valid());
                Area("Divider",8,662,1264,1,Border);
                Row("Return to base list",8,671,165,41,"<   BACK",Heading,15,true,Align.Middle,back,()=>owner.ReturnToMap());
                string feedback=DeployHint(p,cost);
                Label(feedback??(VcsPad.Last?"D-pad    Browse     A    Add     Y    Transport     RT    Deploy":"Scroll    Browse      Space    Add      Enter    Deploy      R    "+(choice.Position?"Emplacement":choice.Armor?"Chassis":"Transport")),189,664,768,25,feedback==null?Heading:Mark,14);
                Label(VcsPad.Last?"LT + D-pad    Seat     LT + Y    Solo     B    Aircraft":choice.Armor?"Tab   Category      Arrows   Chassis      Join Alpha to lead the formation":"Tab   Category      Arrows   Seat      Click a role to choose your soldier",189,688,768,25,Faint,13);
                bool allowed=cart.Count!=0&&pending==0&&cost<=points&&Available(site,p);
                Row("Deploy",966,671,306,41,pending==0?"DEPLOY     >":"REQUESTED",Sea,17,true,Align.Middle,allowed?good:Tile,Send,allowed);
                for(int i=position;i<cells.Count;i++)cells[i].rect.gameObject.SetActive(false);
            }
        }
    }
}
