using System;
using UnityEngine;
using BepInEx.Configuration;

namespace NOInfantry.Squads
{
    internal enum FieldLayout { Field, Minimal, Section }
    internal enum InstrumentStyle { Flight, Slate, Amber }

    // One small retained material per finish. No live screen sampling or additional cameras.
    internal static class VcsInterface
    {
        internal readonly struct Finish
        {
            internal readonly Color32 Ink,Panel,Line,Key,Text,Dim,Signal,Row,Select,Rule;
            internal readonly string Name;
            internal Finish(string name,uint dark,uint panel,uint line,uint key,uint text,uint dim,uint signal,uint row,uint select,uint rule)
            {
                Name=name; Ink=C(dark);Panel=C(panel);Line=C(line);Key=C(key);Text=C(text);Dim=C(dim);
                Signal=C(signal);Row=C(row);Select=C(select);Rule=C(rule);
            }
            static Color32 C(uint c)=>new Color32((byte)(c>>24),(byte)(c>>16),(byte)(c>>8),(byte)c);
        }
        internal static readonly Finish[] Palettes={
            new Finish("Flight",0x070d0bea,0x101915cb,0x6a846fbb,0xb7f59aff,0xf2f6f1ff,0xd3ddd8ff,0xffcf81ff,0x141e19cf,0x263e2cf5,0x86b89160),
            new Finish("Slate",0x101212ee,0x1e2221d9,0x858d87ba,0xe1e7c1ff,0xf5f6f5ff,0xd1d8d1ff,0xf2bc68ff,0x242827ca,0x41483ef8,0xc4d3bc5b),
            new Finish("Amber",0x0f0b06f4,0x191610e0,0x886b44af,0xffbb60ff,0xffe6bcff,0xe0c7a6ff,0xffdf83ff,0x211c14d8,0x463116f6,0xc1894f70)
        };
        static ConfigEntry<InstrumentStyle> selected;
        static ConfigEntry<FieldLayout> layout;
        static ConfigEntry<bool> keepPlot,tips,liveControls;
        internal static bool LiveControls=>liveControls?.Value!=false;
        internal static void ToggleControls()=>liveControls.Value=!LiveControls;
        static ConfigEntry<KeyCode> menu,left,right,sight;
        static KeyCode prior;
        static string keyText;
        static readonly Texture2D[] surfaces=new Texture2D[3];
        static readonly Font[] fonts=new Font[3];
        static readonly bool[] lookedUp=new bool[3];
        internal static int Index=>Mathf.Clamp((int)(layout?.Value??FieldLayout.Field),0,2);
        internal static bool Quiet=>Index==1;
        internal static bool Section=>Index==2;
        internal static bool Tips=>tips?.Value!=false;
        internal static bool KeepPlot=>!Quiet||keepPlot?.Value==true;
        internal static int Tone=>Mathf.Clamp((int)(selected?.Value??InstrumentStyle.Flight),0,2);
        internal static ref readonly Finish P=>ref Palettes[Tone];
        internal static bool Slate=>Tone==1;
        internal static bool Amber=>Tone==2;
        // Rounded shoulder rather than intersecting horizontal and vertical
        // ramps. Keep the centre under the glyphs at full contrast.
        internal static float FilmAlpha(float u,float v)
        {
            float x=Mathf.Max(0,(Mathf.Abs(u)-.69f)/.31f);
            float y=Mathf.Max(0,(Mathf.Abs(v)-.31f)/.69f);
            return Mathf.SmoothStep(1,0,Mathf.Sqrt(x*x+y*y));
        }
        internal static Color Backing(float strength)
        {
            Color baseInk=Tone==2?new Color32(18,16,13,255):Tone==1?new Color32(14,17,17,255):new Color32(8,14,14,255);
            baseInk.a=Mathf.Clamp(strength+.085f,.57f,.86f);
            return baseInk;
        }
        internal static void Select(int style)
        {
            if(layout!=null&&(uint)style<3)layout.Value=(FieldLayout)style;
        }
        internal static void CycleTone()=>selected.Value=(InstrumentStyle)((Tone+1)%Palettes.Length);
        internal static void ToggleTips()=>tips.Value=!tips.Value;
        internal static void TogglePlot()=>keepPlot.Value=!keepPlot.Value;
        internal static KeyCode Key=>menu==null||TacticalInput.Reserved(menu.Value)?KeyCode.Q:menu.Value;
        internal static string KeyText
        {
            get
            {
                if(keyText==null||Key!=prior){prior=Key;keyText=prior.ToString().ToUpperInvariant();}
                return keyText;
            }
        }
        internal static KeyCode SightKey=>sight==null||TacticalInput.Reserved(sight.Value)||
            sight.Value==KeyCode.Mouse0||sight.Value==KeyCode.Mouse1||sight.Value==Key?
                (Key==KeyCode.Mouse3?KeyCode.Mouse4:KeyCode.Mouse3):sight.Value;
        internal static string SightLabel=>SightKey==KeyCode.Mouse3?"Mouse 4":SightKey==KeyCode.Mouse4?"Mouse 5":SightKey.ToString();
        internal static bool LeanLeft=>Held(left);
        internal static bool LeanRight=>Held(right);
        static bool Held(ConfigEntry<KeyCode> entry)=>entry!=null&&!TacticalInput.Reserved(entry.Value)&&entry.Value!=Key&&
            Input.GetKey(entry.Value)&&!(entry.Value==SightKey&&VcsKit.SightKeyHeld);
        internal static void Bind(ConfigFile cfg)
        {
            TacticalInput.Bind(cfg);
            layout=cfg.Bind("View","HUD layout",FieldLayout.Field,"Field, Minimal or Section. Change at any time under Controls in the command menu.");
            keepPlot=cfg.Bind("View","Map in minimal layout",false,"Keep the map in the Minimal layout, subject to your normal map settings.");
            liveControls=cfg.Bind("View","Show available controls",true,"Show a compact control reference for the current infantry or crew role. Turn off to keep only contextual prompts.");
            tips=cfg.Bind("View","Context hints",true,"Brief onboarding tips. Alerts and direct interaction prompts remain available.");
            selected=cfg.Bind("View","Interface style",InstrumentStyle.Flight,
                "Flight uses the aircraft palette, Slate uses a neutral graphite display, Amber uses a low-light instrument. Independent of HUD layout.");
            menu=cfg.Bind("Controls","Command menu",KeyCode.Q,"Open the command tablet, platoon and controls. T stays available for chat.");
            sight=cfg.Bind("Controls","Piggyback sight",KeyCode.Mouse3,"Toggle the 4-8x prism and its 1x red dot while aiming. Also available in Equipment under the command menu.");
            left=cfg.Bind("Controls","Lean left",KeyCode.Mouse3,"Lean left on foot. You can also use the arrow keys.");
            right=cfg.Bind("Controls","Lean right",KeyCode.None,"Optional additional right lean. E leans while aiming, right arrow also works.");
            // Only retire the previous factory binding, keeping explicit keyboard overrides.
            if(right.Value==KeyCode.Mouse4)right.Value=KeyCode.None;
        }
        internal static Font Family=>Face(Tone);
        internal static Font ListFace=>Face(1);
        internal static Font OsdFace=>Face(2);
        static Font Face(int i)
        {
                if(!lookedUp[i])
                {
                    lookedUp[i]=true;
                    try {
                        fonts[i]=Font.CreateDynamicFontFromOSFont(i==1?new[]{"Segoe UI","Arial"}:
                            i==2?new[]{"Consolas","Courier New"}:new[]{"Consolas","Lucida Console","Courier New"},16);
                        if(fonts[i])fonts[i].hideFlags=HideFlags.HideAndDontSave;
                    } catch(Exception) { fonts[i]=null; }
                }
                return fonts[i];
        }
        internal static void Clear()
        {
            for(int i=0;i<surfaces.Length;i++)
            {
                if(surfaces[i])UnityEngine.Object.Destroy(surfaces[i]);
                if(fonts[i])UnityEngine.Object.Destroy(fonts[i]);
                surfaces[i]=null;fonts[i]=null;lookedUp[i]=false;
            }
        }
        static Texture2D Material(int index)
        {
            if(surfaces[index])return surfaces[index];
            const int w=192,h=144;
            var t=new Texture2D(w,h,TextureFormat.RGBA32,false){name="BattleSpace / "+Palettes[index].Name,wrapMode=TextureWrapMode.Clamp,hideFlags=HideFlags.HideAndDontSave};
            var p=Palettes[index];var pixels=new Color32[w*h];uint r=19;
            for(int j=0;j<h;j++)for(int i=0;i<w;i++)
            {
                float x=(i+.5f)/w,y=(j+.5f)/h;
                r=unchecked(r*1664525u+1013904223u);
                float grit=((r>>24)-127.5f)*.018f;
                float k=index==1?y*.75f+.25f*(1-x):index==2?.25f+.54f*(1-x)*y:.25f+.60f*y-.24f*x;
                var c=Color32.Lerp(p.Ink,p.Row,Mathf.Clamp01(k));
                float a=index==1?253-2*x:index==2?252-4*x:251-5*x;
                if(index==2&&j%3==0)grit-=1.9f;
                pixels[j*w+i]=new Color32((byte)(c.r+grit),(byte)(c.g+grit),(byte)(c.b+grit),(byte)a);
            }
            t.SetPixels32(pixels);t.Apply(false,true);surfaces[index]=t;return t;
        }
        internal static void Fill(Rect r,Color c)
        {
            if(r.width<=0||r.height<=0)return;
            GUI.color=c;GUI.DrawTexture(r,Texture2D.whiteTexture);
        }
        internal static void Surface(Rect r,float opacity=1,bool right=false)
        {
            GUI.color=new Color(1,1,1,opacity);
            GUI.DrawTextureWithTexCoords(r,Material(Tone),new Rect(right?1:0,0,right?-1:1,1));
        }
        internal static void Edge(Rect r,Color color,float weight=1)
        {
            Fill(new Rect(r.x,r.y,r.width,weight),color);Fill(new Rect(r.x,r.yMax-weight,r.width,weight),color);
            Fill(new Rect(r.x,r.y+weight,weight,r.height-2*weight),color);Fill(new Rect(r.xMax-weight,r.y+weight,weight,r.height-2*weight),color);
        }
        internal static void Corners(Rect r, Color color, float a=9)
        {
            for(int i=0;i<4;i++)
            {
                float x=(i&1)==0?r.x:r.xMax-1,y=(i&2)==0?r.y:r.yMax-1;
                Fill(new Rect((i&1)==0?x:x-a+1,y,a,1),color);Fill(new Rect(x,(i&2)==0?y:y-a+1,1,a),color);
            }
        }
        internal static void Underlay(Rect r,bool right=false,float opacity=1)
        {
            if(Slate)
            {
                Surface(r,opacity,right);
                Fill(new Rect(r.x,r.y,r.width,1),P.Line);
                Fill(new Rect(right?r.xMax-35:r.x,r.y,35,2),P.Key);
            }
            else if(Amber)
            {
                Surface(r,opacity*.92f,right);Edge(r,P.Rule);
                Corners(r,P.Key,7);
            }
            else
            {
                Surface(r,opacity*.78f,right);
                Fill(new Rect(r.x,r.yMax-1,r.width,1),P.Rule);
                Fill(new Rect(right?r.xMax-2:r.x,r.y,2,r.height),P.Line);
            }
        }
    }
}
