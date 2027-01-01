using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOInfantry.Squads
{
    // One dynamic canvas mesh for graticules, contacts and markers. Quad
    // coordinates are local to the panel, in the same units as the key rows.
    internal sealed class VehicleGlassInk : MaskableGraphic
    {
        struct Mark { public Vector2 A,B,C,D; public Color32 Ink; public Rect UV; }
        Texture bound;
        public override Texture mainTexture=>MapSymbols.Sheet;
        internal bool Symbol(Unit u,Vector2 p,float size,Color32 tint,bool friendly,bool stale,float bearing,bool hud=false)
        {
            if(plotted>=15800||!MapSymbols.Lookup(u,friendly,out var uv,hud))return false;
            float a=hud?0:MapSymbols.Heading(u,stale,bearing)*Mathf.Deg2Rad;
            var right=new Vector2(Mathf.Cos(a),-Mathf.Sin(a))*(size*.5f);
            var up=new Vector2(-right.y,right.x);
            var center=new Vector2(p.x,-p.y);
            Put(new Mark{A=center-right+up,B=center+right+up,C=center+right-up,D=center-right-up,Ink=tint,UV=uv});
            return true;
        }
        readonly List<Mark> marks=new(256);
        // Compare the exact command stream, including colour, until the
        // first difference. A stationary page can retain its Canvas mesh
        // even when an independent numeric readout or video has changed.
        int plotted;
        bool changed;
        internal void BeginPlot(){plotted=0;changed=false;}
        void Put(Mark m)
        {
            if(plotted==marks.Count)
            {
                marks.Add(m);changed=true;
            }
            else
            {
                if(!changed)
                {
                    var prev=marks[plotted];
                    changed=!prev.UV.Equals(m.UV)||!prev.A.Equals(m.A)||!prev.B.Equals(m.B)||!prev.C.Equals(m.C)||!prev.D.Equals(m.D)||
                        prev.Ink.r!=m.Ink.r||prev.Ink.g!=m.Ink.g||prev.Ink.b!=m.Ink.b||prev.Ink.a!=m.Ink.a;
                }
                if(changed)marks[plotted]=m;
            }
            plotted++;
        }
        internal void EndPlot()
        {
            if(plotted<marks.Count)
            {
                marks.RemoveRange(plotted,marks.Count-plotted);
                changed=true;
            }
            if(bound!=mainTexture){bound=mainTexture;SetMaterialDirty();}
            if(changed)SetVerticesDirty();
        }
        internal void RectAt(float x,float y,float w,float h,Color32 ink)
        {
            if(w<=0||h<=0||plotted>=15800)return;
            Put(new Mark{A=new Vector2(x,-y),B=new Vector2(x+w,-y),
                C=new Vector2(x+w,-y-h),D=new Vector2(x,-y-h),Ink=ink});
        }
        internal void Stroke(Vector2 a,Vector2 b,float width,Color32 ink)
        {
            if(plotted>=15800)return;
            Vector2 n=new Vector2(a.y-b.y,b.x-a.x).normalized*(width*.5f);
            var p=a-n;var q=b-n;var r=b+n;var s=a+n;
            Put(new Mark{A=new Vector2(p.x,-p.y),B=new Vector2(q.x,-q.y),
                C=new Vector2(r.x,-r.y),D=new Vector2(s.x,-s.y),Ink=ink});
        }
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            foreach(var m in marks)
            {
                int i=vh.currentVertCount;
                var uv=m.UV.width>0?m.UV:new Rect(MapSymbols.Solid,Vector2.zero);
                vh.AddVert(m.A,m.Ink,new Vector2(uv.xMin,uv.yMax));
                vh.AddVert(m.B,m.Ink,uv.max);
                vh.AddVert(m.C,m.Ink,new Vector2(uv.xMax,uv.yMin));
                vh.AddVert(m.D,m.Ink,uv.min);
                vh.AddTriangle(i,i+1,i+2);vh.AddTriangle(i,i+2,i+3);
            }
        }
    }

    internal static partial class VcsVehicle
    {
        static RectTransform workGlass;
        static Camera cabCamera;
        // A map selection can create the desk a frame before VcsView acquires
        // the eye. Bind on the first actual seat render and any camera swap.
        static void UseCabCamera(Camera camera)
        {
            if(cabCamera==camera)return;
            cabCamera=camera;
            if(workGlass)workGlass.GetComponent<Canvas>().worldCamera=camera;
        }
        static VehicleGlassInk ink;
        static RawImage relief;
        static Material reliefGrade;
        static bool painting;
        static float nextPaint;
        static readonly List<TextMeshProUGUI> characters=new(72);
        // A label belongs to this page for the lifetime of the desk.
        // Match requested values before reading any native TMP properties.
        struct LegendState
        {
            public float X,Y,W;
            public int Size;
            public TextAnchor Anchor;
            public bool Bold;
            public Color Tint;
            public string Value;
        }
        static readonly LegendState[] legendState=new LegendState[128];
        static int row,oldRows;
        const float GlassZ=-.01615f;

        // Both views use this exact frame and the same mapping from local
        // display pixels to metres. No on-screen rectangle covers the mesh.
        static RectTransform Glass(string name)
        {
            var obj=new GameObject(name,typeof(RectTransform),typeof(Canvas));
            var root=(RectTransform)obj.transform;
            root.SetParent(face,false);
            root.sizeDelta=new Vector2(ScreenW,ScreenH);
            root.localPosition=Vector3.forward*GlassZ;
            root.localScale=new Vector3(faceSize.x/ScreenW,faceSize.y/ScreenH,.0005f);
            var surface=obj.GetComponent<Canvas>();
            surface.renderMode=RenderMode.WorldSpace;
            var shade=obj.AddComponent<CanvasGroup>();
            shade.blocksRaycasts=false;shade.interactable=false;
            shade.alpha=GlassIntensity;
            surface.worldCamera=cabCamera?cabCamera:VcsView.Camera;
            surface.additionalShaderChannels=AdditionalCanvasShaderChannels.TexCoord1|AdditionalCanvasShaderChannels.Normal|AdditionalCanvasShaderChannels.Tangent;
            return root;
        }
        static RectTransform PanelLayer(string name)
        {
            var item=(RectTransform)new GameObject(name,typeof(RectTransform)).transform;
            item.SetParent(workGlass,false);
            item.anchorMin=item.anchorMax=item.pivot=new Vector2(0,1);
            item.anchoredPosition=Vector2.zero;
            item.sizeDelta=workGlass.sizeDelta;
            return item;
        }
        static void BuildWorkingPage()
        {
            workGlass=Glass("Vehicle multifunction display");
            var backdrop=PanelLayer("Backlight").gameObject.AddComponent<Image>();
            backdrop.raycastTarget=false;backdrop.color=plotBack;
            relief=PanelLayer("Terrain").gameObject.AddComponent<RawImage>();
            // The native map is a low-key relief plate. Raise local contrast
            // before compositing labels and leave the dimmer on the whole
            // glass. Never modify the game's shared material or map sprite.
            relief.raycastTarget=false;relief.color=new Color(1f,1f,1f,.77f);
            var original=relief.material;
            if(original&&original.HasProperty("_Color"))
            {
                reliefGrade=new Material(original){name="VCS / terrain backlight",hideFlags=HideFlags.DontSave};
                float gain=QualitySettings.activeColorSpace==ColorSpace.Linear?3.7f:1.9f;
                reliefGrade.SetColor("_Color",new Color(gain*.93f,gain,gain*.83f,1f));
                relief.material=reliefGrade;
            }
            BuildReverseImage();
            ink=PanelLayer("Plot").gameObject.AddComponent<VehicleGlassInk>();
            ink.raycastTarget=false;
            nextPaint=0;oldRows=row=0;
        }
        static void DropWorkingPage()
        {
            characters.Clear();System.Array.Clear(legendState,0,legendState.Length);
            if(reliefGrade)Object.Destroy(reliefGrade);
            reliefGrade=null;
            workGlass=null;ink=null;relief=null;painting=false;
            nextPaint=0;oldRows=row=0;
        }
        static void Legends(float x,float y,float w,string value,Color tint,int size,TextAnchor anchor,bool bold)
        {
            if(row>=legendState.Length)return;
            if(row>=characters.Count)
            {
                var field=PanelLayer("Legend").gameObject.AddComponent<TextMeshProUGUI>();
                field.raycastTarget=false;field.richText=false;
                field.enableAutoSizing=true;
                field.textWrappingMode=TextWrappingModes.NoWrap;
                field.overflowMode=TextOverflowModes.Truncate;
                characters.Add(field);
            }
            ref var last=ref legendState[row];
            var item=characters[row++];
            if(row>oldRows)item.gameObject.SetActive(true);
            if(last.Size==size&&last.X==x&&last.Y==y&&last.W==w&&last.Anchor==anchor&&
               last.Bold==bold&&last.Tint.Equals(tint)&&last.Value==value)return;
            last=new LegendState{X=x,Y=y,W=w,Size=size,Anchor=anchor,Bold=bold,Tint=tint,Value=value};
            var t=item.rectTransform;
            float h=size*1.52f;
            var xy=new Vector2(x,-y+h*.5f);
            var box=new Vector2(w,h);
            if(t.anchoredPosition!=xy)t.anchoredPosition=xy;
            if(t.sizeDelta!=box)t.sizeDelta=box;
            var font=bold?FontStyles.Bold:FontStyles.Normal;
            var align=anchor==TextAnchor.MiddleRight?TextAlignmentOptions.MidlineRight:
                anchor==TextAnchor.MiddleCenter?TextAlignmentOptions.Midline:TextAlignmentOptions.MidlineLeft;
            if(item.alignment!=align)item.alignment=align;
            if(item.fontStyle!=font)item.fontStyle=font;
            // Fitted names vary by mission. Shrink only an
            // overlong row. The glass never spills into its neighbour.
            if(item.fontSizeMax!=size)
            {
                item.fontSizeMin=Mathf.Max(10f,size*.77f);
                item.fontSizeMax=size;item.fontSize=size;
            }
            if(item.color!=tint)item.color=tint;
            if(item.text!=value)item.text=value;
        }
        static void RefreshWorkingPage(bool open)
        {
            if(!workGlass&&open)BuildWorkingPage();
            if(!workGlass)return;
            if(workGlass.gameObject.activeSelf!=open)
            {
                workGlass.gameObject.SetActive(open);nextPaint=0;
            }
            UpdateReverseVideo(open);
            if(!open||Time.unscaledTime<nextPaint)return;
            nextPaint=Time.unscaledTime+.032f;
            row=0;painting=true;ink.BeginPlot();
            if(drivePage||systemsPage)relief.enabled=false;
            try{ScreenPlate();}
            finally
            {
                painting=false;
                for(int i=row;i<oldRows;i++)characters[i].gameObject.SetActive(false);
                oldRows=row;ink.EndPlot();
            }
        }
        static void ProjectTerrain(Rect area,Vector2 position,float extent)
        {
            if(!VcsHud.ProjectMap(area,position,extent,out var texture,out var clip,out var uv))
            {relief.enabled=false;return;}
            var r=relief.rectTransform;
            relief.enabled=true;
            var xy=new Vector2(clip.x,-clip.y);
            if(r.anchoredPosition!=xy)r.anchoredPosition=xy;
            if(r.sizeDelta!=clip.size)r.sizeDelta=clip.size;
            relief.texture=texture;relief.uvRect=uv;
        }
        static void Ring(Rect area,Vector2 origin,float radius,bool minimum=false)
        {
            if(radius<2||!RingVisible(area,origin,radius))return;
            var tint=minimum?new Color32(246,164,72,210):new Color32(154,233,132,215);
            var point=origin+new Vector2(0,radius);
            for(int i=1;i<=180;i++)
            {
                float angle=i*(Mathf.PI*2/180f);
                var other=origin+new Vector2(Mathf.Sin(angle),Mathf.Cos(angle))*radius;
                if((!minimum||i%12<7)&&area.Contains(point)&&area.Contains(other))ink.Stroke(point,other,1.5f,tint);
                point=other;
            }
        }
    }
}
