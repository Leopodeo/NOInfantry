
using System;
using System.IO;
using System.Linq;
using BepInEx.Bootstrap;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MissionModChecker {
public sealed partial class Checker {
    GameObject nativeOverlay, nativeSheet;
    ScrollRect nativeScroll;
    TMP_FontAsset editorFont;
    TMP_Text nativeStatus;
    bool nativeRebuild;
    static readonly Color32 Sheet=new Color32(19,27,34,255), Row=new Color32(32,44,54,255),
        Ink=new Color32(239,245,248,255), Muted=new Color32(171,193,204,255),
        Accent=new Color32(112,222,199,255), DarkInk=new Color32(15,35,34,255),
        ErrorInk=new Color32(255,199,142,255);
    static RectTransform Rect(string label,Transform parent,params Type[] extra){
        var go=new GameObject(label,new[]{typeof(RectTransform)}.Concat(extra).ToArray());
        var r=(RectTransform)go.transform;
        if(parent!=null)r.SetParent(parent,false);
        return r;
    }
    static void Fill(RectTransform r,float l=0,float b=0,float right=0,float top=0){
        r.anchorMin=Vector2.zero;r.anchorMax=Vector2.one;r.offsetMin=new Vector2(l,b);r.offsetMax=new Vector2(-right,-top);
    }
    static void Height(RectTransform r,float h,float flex=0){
        var e=r.gameObject.AddComponent<LayoutElement>();e.minHeight=h;e.preferredHeight=h;e.flexibleHeight=flex;
    }
    static VerticalLayoutGroup Stack(RectTransform r,int spacing,int padding){
        var v=r.gameObject.AddComponent<VerticalLayoutGroup>();
        v.spacing=spacing;v.padding=new RectOffset(padding,padding,padding,padding);
        v.childControlWidth=v.childControlHeight=true;v.childForceExpandWidth=true;v.childForceExpandHeight=false;
        return v;
    }
    static RectTransform Line(Transform parent,int height){
        var r=Rect("Actions",parent);
        Height(r,height);
        var h=r.gameObject.AddComponent<HorizontalLayoutGroup>();
        h.spacing=8;h.childControlWidth=h.childControlHeight=true;
        h.childForceExpandWidth=h.childForceExpandHeight=false;
        return r;
    }
    static void Spring(Transform parent){
        Rect("Flexible space",parent).gameObject.AddComponent<LayoutElement>().flexibleWidth=1;
    }
    TMP_Text Label(Transform root,string value,float size,Color32 color,bool bold=false,int height=0){
        var r=Rect("Label",root,typeof(TextMeshProUGUI));
        if(height>0)Height(r,height);
        var t=r.GetComponent<TextMeshProUGUI>();t.text=value;t.color=color;t.fontSize=size;
        if(editorFont!=null)t.font=editorFont;
        t.fontStyle=bold?FontStyles.Bold:FontStyles.Normal;t.alignment=TextAlignmentOptions.MidlineLeft;
        t.richText=false;t.raycastTarget=false;t.textWrappingMode=TextWrappingModes.Normal;
        return t;
    }
    Button ActionButton(Transform parent,string label,int width,Action run,bool primary=false,bool enabled=true,bool player=false){
        var r=Rect(label,parent,typeof(Image),typeof(Button),typeof(LayoutElement));
        var le=r.GetComponent<LayoutElement>();le.minWidth=le.preferredWidth=width;le.minHeight=le.preferredHeight=34;
        var im=r.GetComponent<Image>();im.color=Color.white;
        var bt=r.GetComponent<Button>();bt.targetGraphic=im;bt.interactable=enabled;
        var cs=bt.colors;cs.normalColor=primary?Accent:Row;cs.highlightedColor=primary?new Color32(151,239,221,255):new Color32(48,66,79,255);
        cs.selectedColor=cs.highlightedColor;cs.pressedColor=new Color32(87,130,142,255);cs.disabledColor=new Color32(42,52,61,255);bt.colors=cs;
        var t=Label(r,label,15,primary&&enabled?DarkInk:Ink,true);t.alignment=TextAlignmentOptions.Center;Fill(t.rectTransform,8,2,8,2);
        var template=player?(primary?nativeConfirm:nativeBack ?? nativeConfirm):editorControl;
        if(template!=null){
            CopyButton(bt,template);
            var source=template.GetComponentInChildren<TMP_Text>(true);
            if(source!=null){t.font=source.font;t.fontSharedMaterial=source.fontSharedMaterial;t.color=source.color;t.fontStyle=source.fontStyle;}
        }
        bt.onClick.AddListener(()=>{if(visible&&author!=player)run();});
        return bt;
    }
    void InputField(Transform parent,string caption,string value,int limit,Action<string> changed,int height=35){
        if(!String.IsNullOrEmpty(caption))Label(parent,caption,14,Muted,false,20);
        var r=Rect(caption,parent,typeof(Image),typeof(TMP_InputField));Height(r,height);
        var im=r.GetComponent<Image>();im.color=new Color32(12,21,28,255);
        var vp=Rect("Text viewport",r,typeof(RectMask2D));Fill(vp,10,3,10,3);
        var txt=Label(vp,"",15,Ink);Fill(txt.rectTransform);
        txt.textWrappingMode=TextWrappingModes.NoWrap;
        var f=r.GetComponent<TMP_InputField>();
        f.targetGraphic=im;f.textViewport=vp;f.textComponent=txt;f.characterLimit=limit;
        f.lineType=TMP_InputField.LineType.SingleLine;f.text=value??"";
        f.onValueChanged.AddListener(v=>changed(v));
    }
    void QueueNative(){nativeRebuild=true;}
    void DestroyNative(){
        if(nativeOverlay==null)return;
        nativeOverlay.SetActive(false);Destroy(nativeOverlay);nativeOverlay=null;
        nativeSheet=null;nativeScroll=null;nativeStatus=null;playerProgress=null;playerReady=false;
    }
    void UpdateNative(){
        if(!visible){DestroyNative();return;}
        if(!author){UpdatePlayer();return;}
        if(GameManager.gameState!=GameState.Editor){visible=false;DestroyNative();return;}
        if(nativeOverlay==null||nativeSheet==null||nativeRebuild) {
            nativeRebuild=false;BuildNativeAuthor();
        }
    }
    void EnsureShield(){
        if(nativeOverlay!=null)return;
        if(EventSystem.current!=null)EventSystem.current.SetSelectedGameObject(null);
        var r=Rect("AMMDD modal input layer",transform,typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));
        nativeOverlay=r.gameObject;
        var cv=r.GetComponent<Canvas>();cv.renderMode=RenderMode.ScreenSpaceOverlay;cv.sortingOrder=32000;
        var scaler=r.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution=new Vector2(1440,900);scaler.matchWidthOrHeight=.5f;
        var original=author?(editorControl==null?null:editorControl.GetComponentInParent<CanvasScaler>()):pickerScaler;
        if(original!=null){
            scaler.uiScaleMode=original.uiScaleMode;scaler.screenMatchMode=original.screenMatchMode;
            scaler.referenceResolution=original.referenceResolution;scaler.matchWidthOrHeight=original.matchWidthOrHeight;
            scaler.referencePixelsPerUnit=original.referencePixelsPerUnit;scaler.scaleFactor=original.scaleFactor;
            scaler.physicalUnit=original.physicalUnit;scaler.fallbackScreenDPI=original.fallbackScreenDPI;scaler.defaultSpriteDPI=original.defaultSpriteDPI;
        }
        var backdrop=Rect("Click shield",r,typeof(Image));Fill(backdrop);
        backdrop.GetComponent<Image>().color=new Color(0,0,0,.64f);
    }
    void BuildNativeAuthor(){
        float position=nativeScroll==null?1:nativeScroll.verticalNormalizedPosition;
        DestroyNative();EnsureShield();
        var box=Rect("Required mods",nativeOverlay.transform,typeof(Image));
        nativeSheet=box.gameObject;
        box.anchorMin=new Vector2(.19f,.11f);box.anchorMax=new Vector2(.81f,.89f);
        box.offsetMin=box.offsetMax=Vector2.zero;
        box.GetComponent<Image>().color=Sheet;
        Stack(box,8,20);
        Label(box,"MISSION SETTINGS   /   AMMDD",13,Accent,true,19);
        Label(box,"Required mods",30,Ink,true,39);
        Label(box,title??"Mission",16,Muted,false,25);
        var top=Line(box,36);
        ActionButton(top,"Requirements  "+draft.Rows.Count,146,()=>{catalogTab=false;expanded=null;QueueNative();},!catalogTab,editorPath!=null);
        ActionButton(top,"Browse mods",120,()=>{catalogTab=true;expanded=null;QueueNative();},catalogTab,editorPath!=null);
        Spring(top);
        ActionButton(top,"+ Add manually",130,()=>{AddRow(new Requirement());QueueNative();},false,editorPath!=null);
        ActionButton(top,"+ Audio pack",130,()=>{AddRow(new Requirement{audioPack="",sha256=""});QueueNative();},false,editorPath!=null);
        var area=Rect("Requirements scroll",box,typeof(Image),typeof(ScrollRect));
        Height(area,75,1);area.GetComponent<Image>().color=new Color32(16,23,29,255);
        var viewport=Rect("Viewport",area,typeof(RectMask2D));Fill(viewport,4,0,4,0);
        var body=Rect("Content",viewport);
        body.anchorMin=new Vector2(0,1);body.anchorMax=new Vector2(1,1);body.pivot=new Vector2(.5f,1);
        body.anchoredPosition=Vector2.zero;body.sizeDelta=Vector2.zero;
        Stack(body,6,8);body.gameObject.AddComponent<ContentSizeFitter>().verticalFit=ContentSizeFitter.FitMode.PreferredSize;
        nativeScroll=area.GetComponent<ScrollRect>();nativeScroll.viewport=viewport;nativeScroll.content=body;
        nativeScroll.horizontal=false;nativeScroll.movementType=ScrollRect.MovementType.Clamped;nativeScroll.scrollSensitivity=30;
        if(editorPath==null)Label(body,"Save a local copy of this mission before adding mods.",17,Ink,false,40);
        else if(unsavedDialog){
            Label(body,"Discard unsaved changes?",22,Ink,true,36);
            Label(body,"The saved requirements will stay as they are.",16,Muted,false,28);
            var actions=Line(body,38);
            ActionButton(actions,"Keep editing",120,()=>{unsavedDialog=false;QueueNative();},true);
            ActionButton(actions,"Discard changes",150,()=>{visible=false;DestroyNative();});
        } else if(catalogTab)DrawNativeCatalog(body);
        else if(draft.Rows.Count==0)Label(body,"No mods listed. Browse installed mods or add one by plugin ID.",17,Ink,false,38);
        else foreach(var row in draft.Rows.ToArray())DrawNativeRow(body,row);
        nativeStatus=Label(box,notice??(draft.Dirty?"Unsaved changes":"Changes apply when you save the list."),14,Muted,false,35);
        if(notice!=null&&notice.StartsWith("Not saved:"))nativeStatus.color=ErrorInk;
        var footer=Line(box,36);
        ActionButton(footer,"Close",84,CloseNative);
        Spring(footer);
        ActionButton(footer,"Save requirements",160,()=>{expanded=null;Save();QueueNative();},true,editorPath!=null&&!unsavedDialog);
        Canvas.ForceUpdateCanvases();nativeScroll.verticalNormalizedPosition=position;
    }
    void CloseNative(){
        if(draft.Dirty){unsavedDialog=true;QueueNative();return;}
        visible=false;DestroyNative();
    }
    void DrawNativeRow(Transform parent,Requirement row){
        var card=Rect("Requirement",parent,typeof(Image));card.GetComponent<Image>().color=Row;Stack(card,5,9);
        var heading=Line(card,36);
        var titleText=Label(heading,String.IsNullOrWhiteSpace(row.name)?"New requirement":row.name,18,Ink,true);
        titleText.gameObject.AddComponent<LayoutElement>().flexibleWidth=1;
        ActionButton(heading,expanded==row?"Done":"Edit",70,()=>{expanded=expanded==row?null:row;QueueNative();});
        Label(card,(row.id??"BepInEx plugin ID not set")+(String.IsNullOrWhiteSpace(row.minVersion)?"":"   ·   "+row.minVersion+" or newer"),14,Muted,false,22);
        if(expanded!=row)return;
        var issue=Label(card,draft.Error(row)??"",14,ErrorInk,false,22);
        Action refresh=()=>{issue.text=draft.Error(row)??"";if(nativeStatus!=null)nativeStatus.text="Unsaved changes";};
        InputField(card,"Display name",row.name,80,v=>{row.name=v;titleText.text=String.IsNullOrWhiteSpace(v)?"New requirement":v;refresh();});
        InputField(card,row.IsAudio?"Unique dependency ID":"BepInEx plugin ID",row.id,128,v=>{row.id=v;refresh();});
        if(row.IsAudio){
            InputField(card,"Packs folder name",row.audioPack,150,v=>{row.audioPack=v;refresh();});
            InputField(card,"Direct GitHub ZIP URL",row.url,350,v=>{row.url=v;refresh();});
            InputField(card,"ZIP SHA-256",row.sha256,64,v=>{row.sha256=v;refresh();});
        }else{
            InputField(card,"Minimum version (optional)",row.minVersion,32,v=>{row.minVersion=v;refresh();});
            InputField(card,"Download page or archive (optional)",row.url,350,v=>{row.url=v;refresh();});
            InputField(card,"NOMM package ID (optional)",row.nommId,128,v=>{row.nommId=v;refresh();});
        }
        var actions=Line(card,36);Spring(actions);
        ActionButton(actions,"Remove",92,()=>{draft.Rows.Remove(row);expanded=null;QueueNative();});
    }
    void DrawNativeCatalog(Transform body){
        string current=search??"";
        var row=Line(body,36);
        var inputHost=Rect("Search",row);inputHost.gameObject.AddComponent<LayoutElement>().flexibleWidth=1;
        Stack(inputHost,0,0);
        InputField(inputHost,"",current,100,v=>search=v);
        ActionButton(row,"Search",82,QueueNative);
        ActionButton(row,"Reload NOMM",128,()=>{RefreshCatalog(true);QueueNative();});
        Label(body,"INSTALLED PLUGINS",13,Accent,true,22);
        foreach(var p in Chainloader.PluginInfos.Values.Where(p=>p.Instance!=null&&p.Metadata.GUID!=Guid&&Matches(current,p.Metadata.Name,p.Metadata.GUID)).OrderBy(p=>p.Metadata.Name).Take(20))
            NativeCatalogEntry(body,new Requirement{id=p.Metadata.GUID,name=p.Metadata.Name,minVersion=p.Metadata.Version.ToString()});
        Label(body,"NOMM CATALOG",13,Accent,true,22);
        if(nomm==null||current.Trim().Length<2)Label(body,nomm==null?"Run NOMM once, then reload the catalog.":"Enter at least two characters and click Search.",15,Muted,false,32);
        else foreach(var p in nomm.Packages.Where(p=>Matches(current,p.Name,p.Id)).OrderBy(p=>p.Name).Take(20))
            NativeCatalogEntry(body,new Requirement{id=p.Id,name=p.Name,nommId=p.Id});
    }
    void NativeCatalogEntry(Transform body,Requirement item){
        var r=Line(body,37);
        var t=Label(r,item.name+"  ·  "+item.id,15,Ink);t.gameObject.AddComponent<LayoutElement>().flexibleWidth=1;
        bool added=draft.Has(item.id);
        ActionButton(r,added?"Added":"Add",80,()=>{AddRow(item);QueueNative();},false,!added&&draft.Rows.Count<Manifest.Limit);
    }
}
}
