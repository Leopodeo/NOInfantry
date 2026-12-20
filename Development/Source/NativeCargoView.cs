using System;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOInfantry.Squads
{
    // Retained menu UI using the game's actual button hierarchy, sprites, font
    // assets and transitions. No IMGUI skin or independent screen-space window.
    internal sealed partial class NativeCargoView
    {
        internal GameObject Root;
        internal Button Entry,BackButton,ResetButton;
        internal RectTransform EntrySlot;
        internal Button[] PlusButtons,MinusButtons,ChuteButtons;
        internal TMP_Text Summary,Notice,FieldQuantity;
        internal GameObject FieldPage;internal Button FieldPlus,FieldMinus;
        internal Button[] FieldPluses,FieldMinuses,FieldModes;
        internal Action RefreshFields;
        internal TMP_Text[] Quantities;
        internal Button template;
        internal TMP_Text textTemplate;
        internal static NativeCargoView Build(Transform host,Canvas canvas,Button button,TMP_Text text,Image surface,Action<int,int> change,Action close,Action reset,Action switchSupport=null,Action<int> toggleChutes=null,Func<int> fieldCount=null,Action<int> fieldChange=null,Func<int,int> fieldVariantCount=null,Action<int,int> fieldVariantChange=null,Func<int,bool> internalMode=null,Action<int> toggleInternalMode=null)
        {
            var view=new NativeCargoView{template=button,textTemplate=text};
            view.CreatePicker(host,canvas,change,close,reset,toggleChutes,fieldCount,fieldChange,fieldVariantCount,fieldVariantChange,internalMode,toggleInternalMode);
            return view;
        }
        // Native style controllers can recolour disabled buttons. A CanvasGroup
        // makes disabled state visibly grey/dim regardless of the active theme.
        internal static void SetEnabled(Button control,bool enabled)
        {
            if(control==null)return;
            control.interactable=enabled;
            var group=control.GetComponent<CanvasGroup>();if(group==null)group=control.gameObject.AddComponent<CanvasGroup>();
            group.alpha=enabled?1f:.35f;group.interactable=enabled;
        }
        internal void Destroy(){if(EntrySlot!=null)UnityEngine.Object.Destroy(EntrySlot.gameObject);if(Root!=null)UnityEngine.Object.Destroy(Root);}
        internal Button Button(Transform parent,string label,Action click)
        {
            // Copy appearance, never a settings-button subtree or its behaviours.
            // A mod window must not register native settings/style controllers.
            var rect=Rect(label,parent);var image=rect.gameObject.AddComponent<Image>();
            var donor=template.targetGraphic as Image;
            if(donor!=null){image.sprite=donor.sprite;image.type=donor.type;image.color=donor.color;image.pixelsPerUnitMultiplier=donor.pixelsPerUnitMultiplier;}
            var result=rect.gameObject.AddComponent<Button>();result.targetGraphic=image;
            result.colors=template.colors;result.transition=Selectable.Transition.ColorTint;
            result.navigation=new Navigation{mode=Navigation.Mode.None};
            result.onClick.AddListener(()=>click());
            var t=Text(rect,label,18);Stretch(t.rectTransform);t.alignment=TextAlignmentOptions.Center;t.margin=Vector4.zero;
            return result;
        }
        internal TMP_Text Text(Transform parent,string value,float size)
        {
            var rect=Rect("Label",parent);var t=rect.gameObject.AddComponent<TextMeshProUGUI>();
            t.font=textTemplate.font;t.fontSharedMaterial=textTemplate.fontSharedMaterial;t.color=textTemplate.color;t.fontStyle=textTemplate.fontStyle;

            t.fontSize=size;t.enableWordWrapping=true;t.overflowMode=TextOverflowModes.Truncate;t.text=value;t.raycastTarget=false;
            return t;
        }
        internal static Image Surface(Transform source)
        {
            for(var node=source;node!=null;node=node.parent)
            {
                var image=node.GetComponent<Image>();
                if(image!=null&&image.color.a>.15f&&Mathf.Max(image.color.r,image.color.g,image.color.b)<.4f)return image;
            }
            return GameAssets.i.settingsMenu.GetComponentsInChildren<Image>(true).FirstOrDefault(i=>i.name=="LeftPanel");
        }
        internal static void CopyStyle<T>(Component source,GameObject target) where T:NuclearOption.UIStyleSystem.StyleApplierBase
        {
            var style=source.GetComponent<T>();if(style==null)return;
            var copy=target.AddComponent<T>();copy.Context=style.Context;F.Set(copy,"styleLabel",F.Get<NuclearOption.UIStyleSystem.StyleLabel>(style,"styleLabel"));
        }
        internal static RectTransform Rect(string name,Transform parent){var go=new GameObject(name,typeof(RectTransform));go.transform.SetParent(parent,false);return (RectTransform)go.transform;}
        internal static void Stretch(RectTransform r){r.anchorMin=Vector2.zero;r.anchorMax=Vector2.one;r.offsetMin=r.offsetMax=Vector2.zero;}
        internal static void Place(RectTransform r,float left,float top,float right,float bottom){r.anchorMin=new Vector2(0,1);r.anchorMax=Vector2.one;r.offsetMin=new Vector2(left,bottom);r.offsetMax=new Vector2(right,top);}
        internal static void Right(RectTransform r,float x,float y,float w,float h){r.anchorMin=r.anchorMax=new Vector2(1,1);r.pivot=new Vector2(0,1);r.anchoredPosition=new Vector2(x,y);r.sizeDelta=new Vector2(w,h);}
        internal static void Bottom(RectTransform r,float x,float y,float w,float h){r.anchorMin=r.anchorMax=Vector2.zero;r.pivot=Vector2.zero;r.anchoredPosition=new Vector2(x,y);r.sizeDelta=new Vector2(w,h);}
    }
}
