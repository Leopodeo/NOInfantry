using System;
using System.Collections.Generic;
using UnityEngine;

namespace NOInfantry.Squads
{
    // One opaque draw for the helmet, night optics, mask and headset.
    // Everything shares a faction-specific atlas, including lens coatings.
    internal static class FieldHeadFinish
    {
        internal const int Cover=0,Canvas=1,Knit=2,Web=3,Shell=4,Metal=5,Edge=6,
            Seal=7,Housing=8,Grip=9,Optic=10,Sensor=11,Engraved=12,Tape=13,Buckle=14,
            Loop=15,Thread=16,Graphite=17,Foam=18,Rubber=19,Crown=20;
        const int W=4,H=6,Cell=160;
        static readonly Dictionary<(InfantryFactionLook,bool),Material[]> packs=new();
        static Texture2D normal,response;

        static float Grain(int x,int y,int k)
        {
            unchecked
            {
                uint h=(uint)(x*73856093^y*19349663^k*83492791);
                h^=h>>16;h*=0x7feb352du;h^=h>>15;
                return (h&255)/255f-.5f;
            }
        }
        static Texture2D Image(string name,int width,int height,Color32[] data,bool linear)
        {
            var t=new Texture2D(width,height,TextureFormat.RGBA32,true,linear)
                {name=name,filterMode=FilterMode.Trilinear,wrapMode=TextureWrapMode.Clamp,anisoLevel=4};
            t.SetPixels32(data);t.Apply(true,true);return t;
        }
        static Shader Lit()
        {
            return Shader.Find("Universal Render Pipeline/Lit")??Shader.Find("Standard");
        }
        static void Map(Material m,Texture t)
        {
            if(m.HasProperty("_MainTex"))m.SetTexture("_MainTex",t);
            if(m.HasProperty("_BaseMap"))m.SetTexture("_BaseMap",t);
            if(m.HasProperty("_Color"))m.SetColor("_Color",Color.white);
            if(m.HasProperty("_BaseColor"))m.SetColor("_BaseColor",Color.white);
        }

        // A radial unwrap keeps the coating centred on the convex objectives.
        // Sky tint, a narrow arc and a dark retaining ring are non-emissive.
        // There is no alpha, even in mip levels or on fallback shaders.
        static Color Coating(float u,float v,bool sensor)
        {
            float a=(u-.045f)*Mathf.PI*2/.91f;
            float radius=Mathf.Clamp01((.955f-v)/.91f);
            float x=Mathf.Cos(a)*radius,y=Mathf.Sin(a)*radius;
            float d=y-.39f+.18f*x+.22f*x*x;
            float edge=Mathf.SmoothStep(1,0,Mathf.InverseLerp(.80f,1,radius));
            float arc=Mathf.Exp(-d*d*1700f)*Mathf.Clamp01(.81f-x);
            float haze=Mathf.Exp(-d*d*32f);
            float flare=Mathf.Exp(-((x+.38f)*(x+.38f)+(y-.54f)*(y-.54f))*68);
            float reflection=.20f*haze+.27f*arc+.36f*flare;
            float grade=Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.7f,.76f,y));
            Color dark=sensor?C(22,16,24):C(9,17,21);
            Color sky=sensor?C(74,53,55):C(42,78,87);
            Color light=sensor?C(136,101,84):C(104,143,156);
            var tint=Color.Lerp(dark,sky,grade*.73f)+light*reflection;
            return Color.Lerp(C(8,12,13),tint,edge);
        }

        static Color C(int r,int g,int b)=>new Color32((byte)r,(byte)g,(byte)b,255);
        static Color[] Palette(InfantryFactionLook look,bool special)
        {
            bool tan=look==InfantryFactionLook.PALA;
            Color baseCloth=special?(tan?C(68,58,50):C(54,63,69)):(tan?C(119,103,76):C(77,88,68));
            var colors=new[]{
                baseCloth,baseCloth*.86f,Color.Lerp(baseCloth,C(37,39,35),.71f),baseCloth*.72f,
                C(43,46,45),C(62,66,65),C(112,114,106),C(17,21,21),
                Color.Lerp(baseCloth,C(48,52,48),.23f),C(33,36,35),C(17,35,39),C(27,20,26),
                C(181,196,192),C(165,178,150),Color.Lerp(baseCloth,C(145,135,110),.34f),baseCloth*.69f,
                Color.Lerp(baseCloth,C(145,132,110),.59f),C(57,61,60),C(34,35,34),C(36,39,38)
            };
            for(int i=0;i<colors.Length;i++)colors[i].a=1;
            return colors;
        }

        internal static Material[] For(InfantryFactionLook look,bool special)
        {
            if(look==InfantryFactionLook.Unknown)look=InfantryFactionLook.BDF;
            if(packs.TryGetValue((look,special),out var cached)&&cached.Length==1&&cached[0])return cached;
            var shader=Lit();if(!shader)return null;
            const int w=W*Cell,h=H*Cell;
            var palette=Palette(look,special);
            var basePixels=new Color32[w*h];
            bool build=!normal||!response;
            var normals=build?new Color32[w*h]:null;
            var metal=build?new Color32[w*h]:null;
            for(int tile=0;tile<palette.Length;tile++)
            {
                bool textile=tile==Cover||tile==Canvas||tile==Web||tile==Knit||tile==Loop||tile==Foam;
                bool optic=tile==Optic||tile==Sensor;
                float smooth=optic?.91f:tile==Metal||tile==Edge?.46f:tile==Shell?.23f:textile?.067f:.17f;
                float metallic=optic?.23f:tile==Metal||tile==Edge?.52f:0;
                for(int y=0;y<Cell;y++)for(int x=0;x<Cell;x++)
                {
                    int i=(tile/W*Cell+y)*w+tile%W*Cell+x;
                    float grain=Grain(x,y,tile),mid=Grain(x/3,y/2,31),broad=Grain(x/12,y/11,41);
                    float twill=(x+2*y)%6<3?1:-1;
                    float rib=tile==Knit?(x%5<2?-.065f:.042f):tile==Web?(y%4<2?.04f:-.04f):0;
                    Color c=palette[tile];
                    if(tile==Cover)
                    {
                        var cloth=UniformFinish.Cloth(new Color32(123,118,105,255),x,y,Cell*4,Cell*6,look,special);
                        c=Color.Lerp((Color)cloth,c,.15f);
                    }
                    float gain=1+(textile?.135f:.044f)*grain+(textile?.07f:.012f)*mid+
                        (textile?.033f:.006f)*broad+(textile?.016f:0)*twill+rib;
                    if(tile==Loop||tile==Foam)gain+=mid*.13f;
                    if(tile==Tape)gain+=((x+y)%8<3?-.04f:.04f);
                    float u=x/(Cell-1f),v=y/(Cell-1f);
                    if(optic)
                    {
                        c=Coating(u,v,tile==Sensor);
                        gain=1;
                    }
                    if(tile==Grip)
                    {
                        // Rubber focus-ring ribs and end stops.
                        float ribbing=Mathf.Cos((u-.045f)*2*Mathf.PI*36/.91f);
                        gain*=v>.32f&&v<.67f?.94f+.21f*ribbing:.77f;
                        rib+=ribbing*.14f;
                    }
                    if(tile==Housing)
                    {
                        float bevel=Mathf.Min(Mathf.Abs(v-.046f),Mathf.Abs(v-.954f));
                        float wear=Mathf.Clamp01(1-bevel*55)*Mathf.Clamp01(.56f+mid+grain*.32f);
                        c=Color.Lerp(c,palette[Edge],wear*.58f);
                        gain*=.96f+.07f*Mathf.Sin(v*Mathf.PI);
                    }
                    c*=gain;c.a=1;basePixels[i]=c;
                    if(build)
                    {
                        float nx=.5f+grain*(textile?.10f:.025f)+rib*.48f;
                        float ny=.5f+mid*(textile?.085f:.019f)+(textile?.016f:0)*twill;
                        normals[i]=optic?new Color(.5f,.5f,1,1):new Color(nx,ny,1,1);
                        metal[i]=new Color(metallic,1,0,smooth*(1+.08f*grain));
                    }
                }
            }
            // A dedicated 640 x 160 unwrap keeps the twill sharp around the
            // entire brim. Sewn cover tapes, seams and hook-and-loop panels
            // share the shell surface and remain attached at silhouette angles.
            for(int y=0;y<Cell;y++)for(int x=0;x<w;x++)
            {
                int i=(Cell*5+y)*w+x;
                float u=Mathf.Abs((x/(w-1f)-.5f)/.98f),v=(y/(Cell-1f)-.045f)/.91f;
                float grain=Grain(x,y,225),rib=(x+2*y)%6<3?.021f:-.021f;
                float seam=Mathf.Min(Mathf.Abs(u-.078f),Mathf.Min(Mathf.Abs(u-.288f),Mathf.Abs(u-.405f)))*w;
                float pad=Mathf.Max(Mathf.Abs(u-.222f)*w-37,Mathf.Abs(v-.399f)*Cell-22);
                float strap=Mathf.Max(Mathf.Min(Mathf.Abs(u-.118f),Mathf.Abs(u-.363f))*w-8,Mathf.Abs(v-.455f)*Cell-35);
                var cloth=UniformFinish.Cloth(new Color32(137,127,116,255),x,y,Cell*4,Cell*6,look,special);
                Color c=Color.Lerp((Color)cloth,palette[Cover],.13f);
                float height=0;
                if(seam<1.6f&&v<.87f){c*=seam<.66f?.74f:1.04f;height=.15f;}
                if(pad<=0){c=palette[Loop];height=.035f;}
                if(strap<=0){c=palette[Web];height=.046f;}
                float d=Mathf.Min(Mathf.Abs(pad),Mathf.Abs(strap));
                if(d<1.1f){c*=.59f;height=-.22f;}
                if(d>1.55f&&d<2.8f&&(x+y)%5<3)c*=1.24f;
                c*=1+grain*(pad<0?.29f:.13f)+rib;c.a=1;
                basePixels[i]=c;
                if(build)
                {
                    normals[i]=new Color(.5f+height+grain*.14f,.5f+rib+grain*.041f,1,1);
                    metal[i]=new Color(0,1,0,.065f);
                }
            }
            if(build)
            {
                normal=Image("NOInfantry / helmet twill normal",w,h,normals,true);
                response=Image("NOInfantry / NVG and helmet response",w,h,metal,true);
            }
            var material=new Material(shader){name="NOInfantry / matte NVG helmet "+look+(special?" SF":""),enableInstancing=true};
            Map(material,Image(material.name,w,h,basePixels,false));
            ArtSurface.Headwear(material,response,normal);
            return packs[(look,special)]=new[]{material};
        }
    }
}
