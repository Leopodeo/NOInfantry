using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOInfantry.Squads
{
    // One colour scale for mod-owned panels. Map symbols and native controls
    // retain their faction colours and their own interaction states.
    internal static class FlightStyle
    {
        // Keep the default BattleSpace finish available without loading an add-on.
        internal static readonly Color Panel=new Color32(7,13,11,245), Row=new Color32(20,30,25,249),
            Key=new Color32(34,44,39,255), Active=new Color32(38,62,44,255),
            Ink=new Color32(242,246,241,255), Muted=new Color32(211,221,216,255),
            Accent=new Color32(183,245,154,255), Signal=new Color32(255,207,129,255),
            Line=new Color32(106,132,111,187), Rule=new Color32(134,184,145,96);
        internal static Color WithAlpha(Color tone,float alpha){tone.a=alpha;return tone;}
        internal static void Search(TMP_InputField field)
        {
            field.selectionColor=WithAlpha(Accent,.24f);
            field.customCaretColor=true;
            field.caretColor=Accent;
        }
        internal static void Tint(Button button,Color normal)
        {
            var c=button.colors;
            c.normalColor=c.selectedColor=normal;
            // Pressed keys still need readable lettering on a bright map.
            bool primary=normal==Accent;
            c.highlightedColor=primary?Color.Lerp(normal,Ink,.45f):Color.Lerp(normal,Ink,.12f);
            c.pressedColor=primary?Color.Lerp(normal,Active,.2f):Color.Lerp(normal,Accent,.19f);
            c.disabledColor=Row;c.colorMultiplier=1;c.fadeDuration=.065f;
            button.colors=c;
        }
    }

    // The game's 80-unit hardpoint row has a header above a 40-unit control.
    // Participate as one hardpoint, with no fixed minimum width forcing its
    // siblings out of the selector. Fit after layout, in local canvas units.
    internal sealed class CargoEntryFit : MonoBehaviour, ILayoutSelfController
    {
        private RectTransform slot,control,host;
        private TMP_Text title,count;
        private bool horizontal,manual;
        private string value="0/0";
        internal void Bind(Button button,TMP_Text label,TMP_Text heading,RectTransform parent)
        {
            slot=(RectTransform)transform;control=(RectTransform)button.transform;
            host=parent;title=heading;count=label;
            var layout=host==null?null:host.GetComponent<LayoutGroup>();
            horizontal=layout is HorizontalLayoutGroup;
            manual=layout==null;
            var element=gameObject.AddComponent<LayoutElement>();
            element.minWidth=0;element.preferredWidth=horizontal?82:128;element.flexibleWidth=horizontal?1:0;
            element.minHeight=0;element.preferredHeight=horizontal?80:34;element.flexibleHeight=0;
            slot.sizeDelta=new Vector2(128,element.preferredHeight);
            if(manual)
            {
                slot.anchorMin=slot.anchorMax=slot.pivot=Vector2.right;
                slot.anchoredPosition=new Vector2(-4,4);
            }
            // Use the same border and title as adjacent weapon stations.
            // Copy graphics only. The native selector remains in control of sizing.
            if(horizontal)
            {
                var station=host.GetComponentInChildren<WeaponSelector>(true);
                var frame=station==null?null:station.GetComponent<Image>();
                if(frame!=null)
                {
                    var background=slot.gameObject.AddComponent<Image>();
                    background.sprite=frame.sprite;background.type=frame.type;
                    background.fillCenter=frame.fillCenter;
                    background.pixelsPerUnitMultiplier=frame.pixelsPerUnitMultiplier;
                    background.color=frame.color;background.raycastTarget=false;
                }
            }
            // Sample the real Manage Cargo control once, without cloning
            // any listeners, dropdowns, navigation or hover behaviours.
            if(host!=null)foreach(var other in host.GetComponentsInChildren<Button>(true))
            {
                if(other==button||other.name!="ManageCargoButton"||other.image==null)continue;
                button.image.sprite=other.image.sprite;button.image.type=other.image.type;
                button.image.color=other.image.color;button.colors=other.colors;
                button.image.pixelsPerUnitMultiplier=other.image.pixelsPerUnitMultiplier;
                var text=other.GetComponentInChildren<TMP_Text>(true);
                if(text!=null){count.font=text.font;count.fontSharedMaterial=text.fontSharedMaterial;count.color=text.color;}
                break;
            }
            foreach(var t in new[]{title,count})
            {
                t.enableAutoSizing=true;t.fontSizeMin=8;t.fontSizeMax=18;
                t.alignment=TextAlignmentOptions.Center;t.enableWordWrapping=false;
                t.margin=Vector4.zero;t.overflowMode=TextOverflowModes.Truncate;
            }
            Fit();
        }
        internal void SetCount(int used,int total){value=used+"/"+total;Fit();}
        public void SetLayoutHorizontal()=>Fit();
        public void SetLayoutVertical()=>Fit();
        private void OnRectTransformDimensionsChange()=>Fit();
        private void Fit()
        {
            if(!control||!slot||!title||!count)return;
            var size=slot.rect.size;
            float w=size.x,h=size.y;
            if(host!=null)
            {
                if(host.rect.height>0)h=Mathf.Min(h,Mathf.Max(0,host.rect.height-(manual?8:0)));
                if(host.rect.width>0)w=Mathf.Min(w,Mathf.Max(0,host.rect.width-(manual?8:0)));
            }
            bool stack=horizontal&&h>=50;
            float inset=Mathf.Min(2,w*.05f);
            float left=manual?size.x-w:(size.x-w)*.5f;
            float bottom=manual?0:(size.y-h)*.5f;
            float width=Mathf.Max(0,w-2*inset);
            float height=stack?Mathf.Min(40,h*.5f):Mathf.Clamp(h-4,0,36);
            float gap=stack?Mathf.Min(5,h/16):(h-height)*.5f;
            SetBounds(control,left+inset,bottom+gap,width,height);
            title.enabled=stack;
            if(stack)
            {
                SetBounds(title.rectTransform,left+inset,bottom+height,width,h-height);
                title.text=width<62?"INF":width<116?"Inf Cargo":"Infantry Cargo";
            }
            count.text=stack?(width>=109?"Load  "+value:value):width>=100?"INF CARGO "+value:width>=65?"INF "+value:"INF";
        }
        private static void SetBounds(RectTransform r,float x,float y,float width,float height)
        {
            r.anchorMin=r.anchorMax=r.pivot=Vector2.zero;
            r.sizeDelta=new Vector2(width,height);
            r.anchoredPosition=new Vector2(x,y);
        }
    }
}
