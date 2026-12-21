using System;
using System.Linq;
using BepInEx;
using BepInEx.Bootstrap;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MissionModChecker {
public sealed partial class Checker {
    Button nativeConfirm, nativeBack, editorControl;
    TMP_Text pickerBody, pickerTitle, playerProgress;
    Image pickerSurface;
    string playerRenderKey;
    CanvasScaler pickerScaler;
    bool playerReady, details;
    static T NativeField<T>(object instance,string name) where T:UnityEngine.Object {
        return instance==null?null:AccessTools.Field(instance.GetType(),name)?.GetValue(instance) as T;
    }
    void CapturePicker(MissionPicker p){
        pickerScaler=p==null?null:p.GetComponentInParent<CanvasScaler>();
        nativeConfirm=NativeField<Button>(p,"confirmButton");
        nativeBack=NativeField<Button>(p,"closeFailed");
        pickerBody=NativeField<TMP_Text>(p,"missionDescription");
        pickerTitle=NativeField<TMP_Text>(p,"confirmText");
        var overlay=NativeField<GameObject>(p,"failedOverlay");
        pickerSurface=overlay==null?null:overlay.GetComponent<Image>();
    }
    static void CopyImage(Image dst, Image src){
        if(src==null)return;
        dst.sprite=src.overrideSprite;
        dst.color=src.color;
        dst.type=src.type;
        dst.fillCenter=src.fillCenter;
        dst.pixelsPerUnitMultiplier=src.pixelsPerUnitMultiplier;
        dst.material=src.material;
    }
    static void CopyButton(Button dst,Button src){
        if(src==null)return;
        CopyImage(dst.targetGraphic as Image,src.targetGraphic as Image);
        // Keep native disabled/selected/hover states, but do not inherit game callbacks or navigation.
        dst.colors=src.colors;
        if(src.transition==Selectable.Transition.SpriteSwap)dst.spriteState=src.spriteState;
        dst.transition=src.transition==Selectable.Transition.Animation?Selectable.Transition.ColorTint:src.transition;
    }
    TMP_Text PickerLabel(Transform r,string text,int height,bool heading=false){
        var style=heading?pickerTitle:pickerBody;
        var t=Label(r,text,heading?24:16,Ink,heading,height);
        if(style!=null){
            t.font=style.font;t.fontSharedMaterial=style.fontSharedMaterial;t.color=style.color;
            if(!heading)t.fontStyle=style.fontStyle;
        }
        t.overflowMode=TextOverflowModes.Ellipsis;
        return t;
    }
    Button PickerAction(Transform r,string text,int width,Action run,bool primary=false,bool enabled=true){
        return ActionButton(r,text,width,run,primary,enabled,true);
    }
    void UpdatePlayer(){
        var key=String.Join("|",new[]{title,problem,installing.ToString(),installStep.ToString(),details.ToString(),nommDetails.ToString(),confirmPack.ToString(),failedDownload,Screen.width.ToString(),Screen.height.ToString()});
        if(!playerReady||playerRenderKey!=key){
            playerRenderKey=key;BuildPlayer();
        }
        if(playerProgress!=null){
            string current=notice??"";
            if(installing && !reviewReady && downloadCount>0 && installStep==0 && failedDownload==null){
                current+="\nPackage "+downloadIndex+" of "+downloadCount;
                if(downloadFraction>=0)current+="  /  "+Mathf.RoundToInt(downloadFraction*100)+"%";
            }
            playerProgress.text=current;
        }
    }
    void BuildPlayer(){
        float position=nativeScroll==null?1:nativeScroll.verticalNormalizedPosition;
        DestroyNative();EnsureShield();
        playerReady=true;
        var box=Rect("Mission requirements",nativeOverlay.transform,typeof(Image));
        nativeSheet=box.gameObject;
        box.anchorMin=new Vector2(.5f,.5f);box.anchorMax=box.anchorMin;
        Canvas.ForceUpdateCanvases();
        var space=((RectTransform)nativeOverlay.transform).rect;
        box.sizeDelta=new Vector2(Mathf.Min(640,space.width>0?space.width-32:640),Mathf.Min(610,space.height>0?space.height-32:610));
        var surface=box.GetComponent<Image>();surface.color=Sheet;
        // The base game's failure panel supplies the native surface when available.
        if(pickerSurface!=null&&pickerSurface.color.a>.15f)CopyImage(surface,pickerSurface);
        Stack(box,8,18);
        PickerLabel(box,"Required mods",38,true);
        PickerLabel(box,title??"Mission",26);
        var plan=InstallPlan();
        if(problem!=null)PickerLabel(box,problem,44).color=ErrorInk;
        else PickerLabel(box,installing?"Get mods  /  Restart game  /  Start mission":
            plan!=null?"Review downloadable packages before installing.":"Install or update the listed mods before continuing.",38);

        var area=Rect("Dependency list",box,typeof(Image),typeof(ScrollRect));
        Height(area,75,1);area.GetComponent<Image>().color=new Color32(0,0,0,48);
        var vp=Rect("Viewport",area,typeof(RectMask2D));Fill(vp,4,0,4,0);
        var body=Rect("Content",vp);
        body.anchorMin=new Vector2(0,1);body.anchorMax=new Vector2(1,1);body.pivot=new Vector2(.5f,1);
        body.anchoredPosition=Vector2.zero;body.sizeDelta=Vector2.zero;
        Stack(body,5,8);body.gameObject.AddComponent<ContentSizeFitter>().verticalFit=ContentSizeFitter.FitMode.PreferredSize;
        nativeScroll=area.GetComponent<ScrollRect>();nativeScroll.viewport=vp;nativeScroll.content=body;
        nativeScroll.horizontal=false;nativeScroll.movementType=ScrollRect.MovementType.Clamped;nativeScroll.scrollSensitivity=30;

        foreach(var m in missing??Enumerable.Empty<Requirement>()){
            PluginInfo p;
            bool loaded=Chainloader.PluginInfos.TryGetValue(m.id,out p)&&p.Instance!=null;
            var card=Rect("Requirement",body);Stack(card,1,6);
            bool failed=String.Equals(failedDownload,m.id,StringComparison.OrdinalIgnoreCase);
            bool staged=verifiedDownloads.Contains(m.id);
            var row=Line(card,35);
            var name=PickerLabel(row,m.name,32,true);name.fontSize=18;
            name.gameObject.AddComponent<LayoutElement>().flexibleWidth=1;
            var badge=PickerLabel(row,failed?"Download failed":staged?"Ready":m.IsAudio?"Verify audio":loaded?"Update needed":"Missing",30);
            badge.gameObject.AddComponent<LayoutElement>().preferredWidth=125;
            if(failed||!staged)badge.color=ErrorInk;
            if(failed)PickerAction(row,"Retry",85,()=>retryDownload=true,true);
            PickerLabel(card,m.IsAudio?"Mission audio pack":(String.IsNullOrEmpty(m.minVersion)?"Required":("Requires "+m.minVersion+" or newer"))+
                (loaded?"  /  Installed "+p.Metadata.Version:""),26);
            if((details||reviewReady)&&inspected.TryGetValue(m.id,out string info)){
                PickerLabel(card,info,76);
                PickerAction(card,"Copy package details",171,()=>GUIUtility.systemCopyBuffer=info);
            }
            if((details||reviewReady||!installing)&&manual.TryGetValue(m.id,out string reason))PickerLabel(card,reason,42).color=ErrorInk;
            if(failed)PickerAction(card,"Skip download",140,()=>skipDownload=true);
            if(details&&!installing){
                var actions=Line(card,36);
                var source=SourceFor(m);
                var url=Manifest.ApprovedUrl(source)?source:null;
                if(url!=null)PickerAction(actions,"Open download page",185,()=>Application.OpenURL(url));
                var pkg=nomm?.Find(m);
                if(pkg!=null)PickerAction(actions,"Copy NOMM ID",145,()=>{GUIUtility.systemCopyBuffer=pkg.Id;notice="Copied "+pkg.Id;});
                if(url==null&&pkg==null)PickerLabel(card,"No download source. Ask the mission author.",27);
            }
        }
        if(details&&!installing&&missing!=null&&missing.Count>0){
            var line=Line(body,38);
            PickerAction(line,"Open NOMM",125,OpenNomm);
            PickerAction(line,"Reload catalog",135,()=>{RefreshCatalog(true);playerReady=false;});
            if(nomm!=null&&allRequirements!=null&&allRequirements.All(m=>!m.IsAudio&&nomm.Candidate(m)!=null)){
                PickerAction(line,confirmPack?"Save modpack":"Export modpack",143,()=>{if(confirmPack)ExportPack();else confirmPack=true;});
                if(confirmPack)PickerLabel(body,"Importing a modpack can change your current loadout.",28).color=ErrorInk;
            }
        }
        playerProgress=PickerLabel(box,"",48);
        if(failedDownload!=null)playerProgress.color=ErrorInk;
        var bottom=Line(box,38);
        PickerAction(bottom,"Back",94,()=>{ if(installing)cancelInstall=true;else ClosePanel(); },false,!installing||failedDownload!=null||reviewReady);
        Spring(bottom);
        if(!installing&&missing!=null&&missing.Count>0)PickerAction(bottom,details?"Hide options":"Manual options",145,()=>details=!details);
        if(plan!=null&&!installing)PickerAction(bottom,editorAudioRepair?"Verify audio":"Review downloads",155,StartInstall,true);
        if(reviewReady)PickerAction(bottom,plan!=null&&plan.All(m=>m.IsAudio)?"Apply audio":manual.Count==0?"Install & Play":"Install ready mods",165,()=>approveInstall=true,true);
        Canvas.ForceUpdateCanvases();nativeScroll.verticalNormalizedPosition=position;
    }
}
}

