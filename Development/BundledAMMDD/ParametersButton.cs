using System;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MissionModChecker {
public sealed partial class Checker {
    const string ButtonObjectName="Mission Mod Checker - Required Mods";
    static bool buttonWarning;

    // OpenParameters reparents and rebuilds the native scroller. Add the row before that rebuild.
    static void BeforeParameters(object __instance) {
        try {
            var owner=__instance.GetType();
            var tab=AccessTools.Field(owner,"parametersTab")?.GetValue(__instance) as Component;
            if(tab==null)return;
            var summary=AccessTools.Field(tab.GetType(),"summaryInput")?.GetValue(tab) as TMP_InputField;
            Transform target=null;
            for(var p=summary==null?tab.transform:summary.transform.parent;p!=null;p=p.parent) {
                if(p.GetComponent<VerticalLayoutGroup>()!=null)target=p;
                if(p==tab.transform)break;
            }
            if(target==null) {
                var native=AccessTools.Field(tab.GetType(),"setCameraFromCurrentButton")?.GetValue(tab) as Button;
                for(var p=native==null?tab.transform:native.transform.parent;p!=null;p=p.parent) {
                    if(p.GetComponent<LayoutGroup>()!=null){target=p;break;}
                    if(p==tab.transform)break;
                }
            }
            if(target==null) {
                if(!buttonWarning){buttonWarning=true;Instance.Logger.LogWarning("No Mission Parameters layout for the Required Mods button. Use F8.");}
                return;
            }
            var nativeButton=NativeField<Button>(tab,"setCameraFromCurrentButton");
            Instance.editorControl=nativeButton;
            if(target.Find(ButtonObjectName)!=null)return;
            var go=new GameObject(ButtonObjectName,typeof(RectTransform),typeof(Image),typeof(Button),typeof(LayoutElement));
            go.transform.SetParent(target,false);
                        if(summary!=null && summary.transform.IsChildOf(target)){
                var anchor=summary.transform;
                while(anchor.parent!=target)anchor=anchor.parent;
                go.transform.SetSiblingIndex(anchor.GetSiblingIndex()+1);
            }
            var goRect=(RectTransform)go.transform;
            goRect.sizeDelta=new Vector2(285,36);
            var layout=go.GetComponent<LayoutElement>();
            layout.layoutPriority=1000;layout.minHeight=36;layout.preferredHeight=36;layout.minWidth=225;layout.preferredWidth=285;layout.flexibleWidth=1;
            var bg=go.GetComponent<Image>();bg.color=new Color32(48,58,66,255);
            var button=go.GetComponent<Button>();button.targetGraphic=bg;
            var colors=button.colors;colors.normalColor=Color.white;colors.highlightedColor=new Color(1.3f,1.3f,1.3f);
            colors.selectedColor=colors.highlightedColor;colors.pressedColor=new Color(.8f,.9f,.95f);button.colors=colors;
            var child=new GameObject("Label",typeof(RectTransform),typeof(TextMeshProUGUI));
            child.transform.SetParent(go.transform,false);
            var text=child.GetComponent<TextMeshProUGUI>();text.text="Required mods   ›";text.raycastTarget=false;
            text.alignment=TextAlignmentOptions.MidlineLeft;text.textWrappingMode=TextWrappingModes.NoWrap;text.overflowMode=TextOverflowModes.Ellipsis;text.richText=false;
            text.fontSize=16;text.color=new Color32(232,250,255,255);
            if(summary!=null&&summary.textComponent!=null)text.font=summary.textComponent.font; Instance.editorFont=text.font;
            var rect=text.rectTransform;rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.one;
            rect.offsetMin=new Vector2(13,0);rect.offsetMax=new Vector2(-8,0);
            if(nativeButton!=null){
                CopyButton(button,nativeButton);
                var label=nativeButton.GetComponentInChildren<TMP_Text>(true);
                if(label!=null){text.font=label.font;text.fontSharedMaterial=label.fontSharedMaterial;text.fontSize=label.fontSize;text.color=label.color;text.fontStyle=label.fontStyle;Instance.editorFont=text.font;}
                float nativeHeight=LayoutUtility.GetPreferredHeight((RectTransform)nativeButton.transform);
                if(nativeHeight>=20&&nativeHeight<=64)layout.minHeight=layout.preferredHeight=nativeHeight;
            }
            button.onClick.AddListener(()=>Instance?.OpenAuthor());
        } catch(Exception e) {
            if(!buttonWarning) {buttonWarning=true;Instance.Logger.LogWarning("Required Mods button could not attach. F8 remains available. "+e.Message);}
        }
    }
}
}
