using System;
using System.Collections;
using System.IO;
using System.Linq;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UButton=UnityEngine.UI.Button;
using UText=UnityEngine.UI.Text;

namespace NOInfantry.Squads
{
    internal sealed class BattleSpaceMenu : MonoBehaviour
    {
        internal ConfigEntry<bool> activation,show;
        internal bool live;
        internal bool Pending=>activation.Value!=live;
        internal MainMenu menu;
        UButton button;
        TMPro.TMP_Text title;
        BattleSpaceOffer offer;
        bool first=true,failed;
        internal static void Attach(Plugin owner)
        {
            if(Application.isBatchMode||GameManager.IsHeadless||Environment.GetEnvironmentVariable("NO_INFANTRY_SELFTEST")=="1"||
                Environment.GetCommandLineArgs().Any(a=>a=="-agentic"||a.StartsWith("--infantry-",StringComparison.Ordinal)))return;
            if(File.Exists(Path.Combine(Path.GetDirectoryName(owner.Info.Location),"selftest.flag")))return;
            if(!Chainloader.PluginInfos.TryGetValue("leo.vcs.infantry",out var info)||!info.Instance)return;
            var plugin=info.Instance;
            var entry=plugin.GetType().GetProperty("BattleSpaceActivation")?.GetValue(plugin) as ConfigEntry<bool>;
            if(entry==null)return; // Older, standalone add-on
            var pref=owner.Config.Bind("Interface","ShowBattleSpaceOffer",true,
                new ConfigDescription("Show the BattleSpace gallery at startup when inactive.",
                null,new ConfigurationManagerAttributes{DispName="Show BattleSpace at startup"}));
            var host=owner.gameObject.AddComponent<BattleSpaceMenu>();
            host.show=pref;host.activation=entry;
            host.live=plugin.GetType().GetProperty("BattleSpaceReady")?.GetValue(plugin) is true;
            host.failed=entry.Value&&!host.live;
            entry.SettingChanged+=host.Changed;
        }
        void Changed(object sender,EventArgs e){Refresh();}
        void OnDestroy()
        {
            if(activation!=null)activation.SettingChanged-=Changed;
            if(button)Destroy(button.gameObject);
        }
        IEnumerator Start()
        {
            var wait=new WaitForSecondsRealtime(.4f);
            while(true)
            {
                yield return wait;
                if(MissionManager.IsRunning||GameManager.IsHeadless||MainMenu.State!=MainMenu.LoadingState.Loaded||!EventSystem.current)continue;
                if(button&&!first)continue;
                if(!menu)menu=FindAnyObjectByType<MainMenu>();
                if(!menu||!BattleSpaceOffer.Ready(menu))continue;
                if(!button)
                {
                    try{MakeButton(F.Get<UButton>(menu,"missionsButton"));}
                    catch(Exception ex){Plugin.Log.LogError("BattleSpace menu: "+ex);yield break;}
                }
                if(first){first=false;if(!live&&!activation.Value&&show.Value)Open(true);}
            }
        }
        void MakeButton(UButton original)
        {
            var panel=(RectTransform)original.transform.parent;
            var clone=Instantiate(original,panel,false);
            clone.name="BattleSpaceActivation";
            // The copied theme handlers apply the stock tint in Start, after
            // Refresh. Keep the donor's font and sprites on this clone only.
            foreach(var style in clone.GetComponentsInChildren<NuclearOption.UIStyleSystem.StyleApplierBase>(true))
                style.enabled=false;
            clone.onClick=new UButton.ButtonClickedEvent();
            clone.onClick.AddListener(()=>Open(false));
            var rect=(RectTransform)clone.transform;
            rect.SetSiblingIndex(original.transform.GetSiblingIndex());
            rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,32);
            var sizing=clone.GetComponent<LayoutElement>()??clone.gameObject.AddComponent<LayoutElement>();
            sizing.minHeight=sizing.preferredHeight=32;sizing.flexibleHeight=0;
            var group=panel.GetComponent<VerticalLayoutGroup>();
            if(group)
            {
                // Keep the original bottom edge and all six full-sized buttons.
                float used=group.padding.vertical+32;
                int gaps=0;
                foreach(RectTransform row in panel)
                {
                    if(row==rect||!row.gameObject.activeSelf)continue;
                    used+=group.childControlHeight?LayoutUtility.GetPreferredHeight(row):row.rect.height;
                    gaps++;
                }
                if(gaps>0)group.spacing=Mathf.Clamp((panel.rect.height-used)/gaps,1f,group.spacing);
            }
            button=clone;
            title=clone.GetComponentInChildren<TMPro.TMP_Text>(true);
            if(title)
            {
                title.enableAutoSizing=true;title.fontSizeMin=11;title.fontSizeMax=18;
                title.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,30);
                title.alignment=TMPro.TextAlignmentOptions.Center;
                title.textWrappingMode=TMPro.TextWrappingModes.NoWrap;
            }
            Refresh();
            LayoutRebuilder.ForceRebuildLayoutImmediate(panel);
        }
        internal void Refresh()
        {
            if(!button)return;
            string state=failed&&activation.Value?"ERROR":Pending?(activation.Value?"ON*":"OFF*"):live?"ON":"OFF";
            string text="BATTLESPACE  /  "+state;
            // Only style the add-on's clone. Never recolour the stock menu.
            if(button.targetGraphic is Image bg&&bg.transform.IsChildOf(button.transform))
            {
                bg.color=Color.white;
                button.transition=Selectable.Transition.ColorTint;
                FlightStyle.Tint(button,live?FlightStyle.Active:FlightStyle.Key);
            }
            Color tone=failed&&activation.Value?FlightStyle.Signal:live||Pending?FlightStyle.Accent:FlightStyle.Ink;
            if(title){title.text=text;title.color=tone;}
            else if(button.GetComponentInChildren<UText>(true) is UText label){label.text=text;label.color=tone;}
        }
        void Open(bool startup)
        {
            if(offer||!menu||MissionManager.IsRunning||!BattleSpaceOffer.Ready(menu))return;
            offer=gameObject.AddComponent<BattleSpaceOffer>();
            offer.Init(this,startup,failed&&activation.Value);
        }
    }

    internal sealed class BattleSpaceOffer : MonoBehaviour
    {
        static readonly string[] Names={"INFANTRY","MULTIPLAYER","ARMOR","ARTILLERY","AIRBORNE","TRANSPORT","MOTORBIKES"};
        static readonly string[] Topics={"FIRST PERSON","MULTIPLAYER   /   MULTICREW","VEHICLE COMMAND","GUN CREW","AIRBORNE INSERTION","MECHANIZED INFANTRY","MOBILE SQUADS"};
        static readonly string[] Titles={"Take the lead on foot","Share the same vehicle","Lead a tank platoon","Work the gun","Jump with your squad","Ride into the fight","Ride with your team"};
        static readonly string[] Copy={
            "Switch between surviving soldiers, use their equipment and call the squad to you. Send them back to their route with one key.",
            "Drive or fly while a friend commands the infantry aboard. Split a tank crew between driver, gunner and commander. The gunner has turret priority.",
            "Take a crew seat, use the gunner’s display and lead up to three other AI vehicles. Choose a formation and adjust spacing on the move.",
            "Step up to the 120 mm cannon. Move the round into position, close the breech and fire with help from the crew.",
            "Mark a drop zone for the AI pilot. Steer your parachute toward the landing site or let the squad guide you in.",
            "Call for a pickup, climb aboard and ride with your team. Walk out through the ramp while the rest of the squad follows.",
            "Mount your bike, turn the ignition and take the road with your squad. Dismount to fight on foot and return to your bike when it’s time to move."
        };
        static readonly Color Accent=FlightStyle.Accent,White=FlightStyle.Ink,Grey=FlightStyle.Muted,
            Ink=FlightStyle.WithAlpha(FlightStyle.Panel,1),Slate=FlightStyle.Row,Key=FlightStyle.Key,Line=FlightStyle.Rule;
        readonly Texture2D[] images=new Texture2D[BattleSpaceClock.Count];
        readonly UButton[] thumbs=new UButton[BattleSpaceClock.Count];
        readonly Image[] selection=new Image[BattleSpaceClock.Count];
        readonly BattleSpaceClock clock=new BattleSpaceClock();
        ConfigEntry<bool> show;
        BattleSpaceMenu host;
        CanvasGroup panel;
        bool originalInteraction,createdGroup,startup,failed;
        Font font;
        MainMenu menu;
        GameObject canvas,previous;
        RectTransform card,modal,large;
        RawImage main,enlarged;
        UText topicLabel,heading,description,counter,notice,details;
        UButton preference,later,decline,accept;
        int lastSecond=-1;
        bool shown;
        enum Page{Gallery,Photo,Error,Done}
        Page page;
        static double Now=>Time.realtimeSinceStartupAsDouble;
        internal static void Attach(Plugin owner)=>BattleSpaceMenu.Attach(owner);
        internal void Init(BattleSpaceMenu parent,bool auto,bool error)
        {
            host=parent;menu=host.menu;show=host.show;startup=auto;failed=error;
        }
        IEnumerator Start()
        {
            if(!host||!menu){Destroy(this);yield break;}
            for(int i=0;i<images.Length;i++)
            {
                if(!menu||MissionManager.IsRunning){Destroy(this);yield break;}
                try{Load(i);}
                catch(Exception e){Fail(e);yield break;}
                yield return null;
            }
            // The game can briefly put its own overlay up while the gallery textures decode.
            while(startup&&menu&&!MissionManager.IsRunning&&(!Ready(menu)||!EventSystem.current))
                yield return new WaitForSecondsRealtime(.35f);
            if(!menu||!Ready(menu)||!EventSystem.current||MissionManager.IsRunning){Destroy(this);yield break;}
            try{
                Build();
                var root=F.Get<UButton>(menu,"missionsButton").transform.parent;
                panel=root.GetComponent<CanvasGroup>();
                if(!panel){panel=root.gameObject.AddComponent<CanvasGroup>();createdGroup=true;}
                originalInteraction=panel.interactable;panel.interactable=false;
                previous=EventSystem.current.currentSelectedGameObject;
                EventSystem.current.SetSelectedGameObject(null);
                clock.Begin(Now);shown=true;Slide();Delay();
            }catch(Exception e){Fail(e);}
        }
        internal static bool Ready(MainMenu menu)
        {
            var entry=F.Get<UButton>(menu,"missionsButton");
            var cover=F.Get<GameObject>(menu,"firstLoadOverlay");
            var layer=F.Get<Transform>(menu,"overlayMenuLayer");
            return menu.isActiveAndEnabled&&entry&&entry.isActiveAndEnabled&&entry.IsInteractable()&&
              (!cover||!cover.activeInHierarchy)&&(!layer||layer.childCount==0);
        }
        void Load(int i)
        {
            using var stream=typeof(BattleSpaceOffer).Assembly.GetManifestResourceStream("BattleSpace."+Names[i]+".jpg");
            using var reader=new BinaryReader(stream);
            var tex=images[i]=new Texture2D(2,2,TextureFormat.RGB24,false){wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
            if(!tex.LoadImage(reader.ReadBytes((int)stream.Length),true))throw new InvalidDataException(Names[i]);
        }
        static RectTransform Box(Transform parent,string label,float x,float y,float w,float h)
        {
            var r=(RectTransform)new GameObject(label,typeof(RectTransform)).transform;
            r.SetParent(parent,false);r.anchorMin=r.anchorMax=r.pivot=new Vector2(0,1);
            r.anchoredPosition=new Vector2(x,-y);r.sizeDelta=new Vector2(w,h);return r;
        }
        static Image Panel(Transform parent,string name,float x,float y,float w,float h,Color c)
        {
            var g=Box(parent,name,x,y,w,h).gameObject.AddComponent<Image>();g.color=c;g.raycastTarget=false;return g;
        }
        UText Label(Transform tr,string title,float x,float y,float w,float h,int size,Color c,bool bold=false,TextAnchor anchor=TextAnchor.MiddleLeft)
        {
            var v=Box(tr,"Label",x,y,w,h).gameObject.AddComponent<UText>();
            v.font=font;v.fontSize=size;v.fontStyle=bold?FontStyle.Bold:FontStyle.Normal;v.alignment=anchor;
            v.color=c;v.raycastTarget=false;v.text=title;v.supportRichText=false;
            v.resizeTextForBestFit=true;v.resizeTextMinSize=Math.Max(11,size-4);v.resizeTextMaxSize=size;return v;
        }
        static UButton Bind(Image g,Action action)
        {
            g.raycastTarget=true;
            var btn=g.gameObject.AddComponent<UButton>();btn.targetGraphic=g;
            Color normal=g.color;
            g.color=Color.white;
            FlightStyle.Tint(btn,normal);
            btn.onClick.AddListener(()=>action());return btn;
        }
        UButton Button(Transform tr,string text,float x,float y,float w,float h,Action action,bool primary=false)
        {
            var bg=Panel(tr,text,x,y,w,h,primary?Accent:Key);
            Label(bg.transform,text,3,0,w-6,h,17,primary?Ink:White,true,TextAnchor.MiddleCenter);
            return Bind(bg,action);
        }
        static UText Caption(UButton b)=>b.GetComponentInChildren<UText>(true);
        static RawImage Photo(Transform tr,Texture tex,float x,float y,float w,float h)
        {
            var g=Box(tr,"Screenshot",x,y,w,h).gameObject.AddComponent<RawImage>();
            g.texture=tex;g.raycastTarget=false;return g;
        }
        void Build()
        {
            font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if(!font)throw new InvalidOperationException("Menu font unavailable");
            canvas=new GameObject("NOInfantry: BattleSpace",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));
            var ca=canvas.GetComponent<Canvas>();ca.renderMode=RenderMode.ScreenSpaceOverlay;ca.sortingOrder=32760;
            var scaler=canvas.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution=new Vector2(1280,850);scaler.screenMatchMode=CanvasScaler.ScreenMatchMode.Expand;
            var veil=canvas.AddComponent<Image>();veil.color=FlightStyle.WithAlpha(Ink,.87f);veil.raycastTarget=true;
            card=Panel(canvas.transform,"Offer",0,0,1200,792,Ink).rectTransform;
            card.anchorMin=card.anchorMax=card.pivot=Vector2.one*.5f;card.anchoredPosition=Vector2.zero;
            Panel(card,"Accent",0,0,1200,2,failed?FlightStyle.Signal:Accent);
            Label(card,"NOINFANTRY    /    OPTIONAL EXPANSION",26,13,800,24,14,Accent,true);
            Label(card,failed?"BattleSpace could not start. Check the BepInEx log.":host.Pending?"Change saved. Restart Nuclear Option to apply it.":host.live?"NOInfantry: BattleSpace is active":"Activate NOInfantry: BattleSpace?",25,37,1155,43,31,failed?FlightStyle.Signal:White,true);
            Panel(card,"Video frame",0,91,1200,468,Slate);
            main=Photo(card,null,0,91,832,468);main.raycastTarget=true;
            var enlarge=main.gameObject.AddComponent<UButton>();enlarge.targetGraphic=main;enlarge.transition=Selectable.Transition.None;
            enlarge.onClick.AddListener(()=>{enlarged.texture=main.texture;PageTo(Page.Photo);});
            topicLabel=Label(card,"",858,113,320,26,15,Accent,true);
            heading=Label(card,"",858,148,316,72,29,White,true,TextAnchor.UpperLeft);
            description=Label(card,"",858,225,314,113,19,Grey,false,TextAnchor.UpperLeft);
            Panel(card,"Rule",858,346,312,1,Line);
            Label(card,"Take control of a soldier or vehicle in your current battle. Give orders from the tactical map and return to your aircraft whenever you’re ready.",858,361,316,127,17,Grey,false,TextAnchor.UpperLeft);
            counter=Label(card,"",858,497,150,40,17,Accent,true);
            Button(card,"<",1066,496,48,41,()=>Next(-1));Button(card,">",1124,496,48,41,()=>Next(1));
            for(int i=0;i<Names.Length;i++)
            {
                int index=i;
                var cell=Panel(card,Names[i],24+166*i,579,156,130,Key);
                selection[i]=Panel(cell.transform,"Selected",0,0,156,2,Accent);
                Photo(cell.transform,images[i],2,7,152,86);
                Label(cell.transform,Names[i],8,98,140,27,14,White,true);
                thumbs[i]=Bind(cell,()=>Select(index));
            }
            Panel(card,"Footer line",0,726,1200,1,Line);
            preference=Button(card,"[   ]   Don’t ask again",24,739,219,41,Toggle);
            later=Button(card,"Not now",772,739,156,41,Close);
            preference.gameObject.SetActive(startup);
            Label(card,host.Pending?"Current session   /   "+(host.live?"Active":"Inactive"):"Included with NOInfantry. Changes apply on restart.",260,739,500,41,16,Grey);
            Button(card,host.Pending?"Undo change":host.live?"Deactivate":"Activate",940,739,236,41,Apply,true);
            large=Panel(canvas.transform,"Full screenshot",0,0,1248,774,Ink).rectTransform;
            Center(large);enlarged=Photo(large,null,0,0,1248,702);
            Button(large,"<",18,717,60,41,()=>Next(-1));Button(large,">",90,717,60,41,()=>Next(1));
            Button(large,"Back",1048,717,178,41,Back);
            modal=Panel(canvas.transform,"Confirmation",0,0,650,330,Slate).rectTransform;Center(modal);
            Panel(modal,"Rule",0,0,650,2,Accent);Label(modal,"NOINFANTRY: BATTLESPACE",26,17,598,26,15,Accent,true);
            notice=Label(modal,"",26,50,598,46,26,White,true);
            details=Label(modal,"",26,108,598,138,18,Grey,false,TextAnchor.UpperLeft);
            decline=Button(modal,"Back",26,260,184,44,Back);
            accept=Button(modal,"Continue",362,260,262,44,Back,true);
            PageTo(Page.Gallery);
        }
        static void Center(RectTransform r)
        {
            r.anchorMin=r.anchorMax=r.pivot=Vector2.one*.5f;r.anchoredPosition=Vector2.zero;
        }
        void Toggle()
        {
            show.Value=!show.Value;
            Caption(preference).text=show.Value?"[   ]   Don’t ask again":"[ X ]   Don’t ask again";
            Caption(preference).color=show.Value?White:Accent;
        }
        void Slide()
        {
            int s=clock.Slide;
            main.texture=enlarged.texture=images[s];topicLabel.text="0"+(s+1)+"   /   "+Topics[s];
            heading.text=Titles[s];description.text=Copy[s];counter.text="0"+(s+1)+"   /   07";
            for(int i=0;i<Names.Length;i++)
            {
                selection[i].enabled=i==s;
                FlightStyle.Tint(thumbs[i],i==s?FlightStyle.Active:Key);
                Caption(thumbs[i]).color=i==s?Accent:White;
            }
        }
        void Select(int i){clock.Select(i,Now);Slide();}
        void Next(int n)=>Select(clock.Slide+n);
        void Delay()
        {
            int left=startup?clock.Remaining(Now):0;
            if(lastSecond==left)return;
            lastSecond=left;
            later.interactable=left==0;
            var label=Caption(later);label.color=left==0?White:Grey;
            label.text=left==0?(startup?"Not now":"Close"):"Not now  ("+left+"s)";
        }
        void PageTo(Page target)
        {
            page=target;
            card.gameObject.SetActive(page==Page.Gallery);
            modal.gameObject.SetActive(page!=Page.Gallery&&page!=Page.Photo);
            large.gameObject.SetActive(page==Page.Photo);
            if(EventSystem.current)EventSystem.current.SetSelectedGameObject(null);
        }
        void Apply()
        {
            if(page!=Page.Gallery)return;
            var entry=host.activation;
            bool prior=entry.Value;
            try
            {
                entry.Value=!prior;
                entry.ConfigFile.Save();
                if(!entry.Value&&host.live)show.Value=false;
                host.Refresh();
                notice.color=White;
                notice.text=host.Pending?"Restart Nuclear Option":"Change cancelled";
                details.text=host.Pending?(entry.Value?
                    "BattleSpace will be active the next time you start the game. Your current session will continue with standard NOInfantry.":
                    "BattleSpace stays active for this session. The next launch will use standard NOInfantry.")+
                    "\n\nYou can undo this above Singleplayer before restarting.":
                    (host.live?"BattleSpace will stay active.":"BattleSpace will stay off. You can activate it above Singleplayer.");
                decline.gameObject.SetActive(false);
                PageTo(Page.Done);
            }
            catch(Exception e)
            {
                try{entry.Value=prior;}catch{}
                Plugin.Log.LogError("BattleSpace settings: "+e);
                notice.color=FlightStyle.Signal;
                notice.text="Could not save your choice";
                details.text="Check write access to BepInEx/config, then try again.";
                accept.gameObject.SetActive(false);decline.gameObject.SetActive(true);PageTo(Page.Error);
            }
        }
        void Back()
        {
            if(page==Page.Done){Destroy(this);return;}
            accept.gameObject.SetActive(true);PageTo(Page.Gallery);Select(clock.Slide);Delay();
        }
        void Close(){if(page==Page.Gallery&&(!startup||clock.Remaining(Now)==0))Destroy(this);}
        void Update()
        {
            if(!shown)return;
            if(!menu||!menu.isActiveAndEnabled||MissionManager.IsRunning||GameManager.IsHeadless){Destroy(this);return;}
            try{
                if(Input.GetKeyDown(KeyCode.Escape))
                {
                    if(page==Page.Gallery)Close();else Back();
                    return;
                }
                if(page!=Page.Photo&&page!=Page.Gallery)return;
                Delay();
                if(Input.GetKeyDown(KeyCode.LeftArrow))Next(-1);
                else if(Input.GetKeyDown(KeyCode.RightArrow))Next(1);
                else if(page==Page.Gallery&&clock.Tick(Now))Slide();
            }catch(Exception e){Fail(e);}
        }
        void Fail(Exception e){Plugin.Log.LogWarning("BattleSpace offer closed: "+e);Destroy(this);}
        void OnDestroy()
        {
            if(panel){panel.interactable=originalInteraction;if(createdGroup)Destroy(panel);}
            if(canvas){canvas.SetActive(false);Destroy(canvas);}
            if(shown&&previous&&previous.activeInHierarchy&&EventSystem.current&&menu&&!MissionManager.IsRunning)
                EventSystem.current.SetSelectedGameObject(previous);
            foreach(var t in images)if(t)Destroy(t);
        }
    }
}
