using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsFieldWeapons
    {
        static Material gloveMaterial;
        internal static Material GloveMaterial
        {
            get
            {
                if(gloveMaterial)return gloveMaterial;
                var m=new Material(HandMaterial){name="VCS / leather, soft shell and ripstop",hideFlags=HideFlags.DontSave};
                VcsTailor.Dress(m);
                return gloveMaterial=m;
            }
        }
    }

    internal sealed partial class VcsTailor
    {
        // A separate textile atlas keeps coated metal highlights off the
        // fingers. Broad woven colour changes survive the first mip levels.
        const int Tile=160;
        static Texture2D Atlas(Color32[] pixels,bool linear,string title)
        {
            var texture=new Texture2D(16*Tile,Tile,TextureFormat.RGBA32,true,linear){
                wrapMode=TextureWrapMode.Clamp,anisoLevel=6,filterMode=FilterMode.Trilinear,
                name="VCS / "+title,hideFlags=HideFlags.DontSave};
            texture.SetPixels32(pixels);texture.Apply(true,true);return texture;
        }
        static float N(int x,int y,int seed)=>EquipmentFinish.Noise(x,y,seed);
        static float Value(int x,int y,int size,int seed)
        {
            int a=x/size,b=y/size;
            float s=(x%size)/(float)size,t=(y%size)/(float)size;
            s=s*s*(3-2*s);t=t*t*(3-2*t);
            float e=N(a,b,seed),f=N(a+1,b,seed),g=N(a,b+1,seed),h=N(a+1,b+1,seed);
            return (e+s*(f-e))*(1-t)+(g+s*(h-g))*t;
        }
        internal static VcsAtlasPixels MakePixels()
        {
            Color C(byte r,byte g,byte b)=>new Color32(r,g,b,255);
            Color[] color={C(85,89,65),C(71,73,61),C(33,35,34),C(76,80,61),
                C(126,127,99),C(109,91,68),C(52,55,52),C(89,93,76),C(82,68,54),
                C(145,53,39),C(58,61,55),C(46,45,39),C(186,178,151),C(108,92,69),
                C(154,132,97),C(18,19,18)};
            var texels=new Color32[Tile*Tile*16];
            var surface=new Color32[texels.Length];
            var normals=new Color32[texels.Length];
            for(int i=0;i<16;i++)
            {
                bool camo=i==3||i==13;
                bool twill=camo||i==5||i==7||i==11||i==12||i==9;
                bool tpr=i==2||i==6;
                float gloss=tpr?.29f:twill?.112f:.256f;
                for(int y=0;y<Tile;y++)for(int x=0;x<Tile;x++)
                {
                    int k=y*Tile*16+i*Tile+x;
                    float grain=N(x,y,21+i),patch=Value(x,y,14,144+i),tooth=Value(x,y,3,242+i);
                    float v=1+patch*.19f+tooth*.116f+grain*.16f;
                    var dye=color[i];
                    float ridge=0;
                    if(camo)
                    {
                        float region=Value(x,y,32,49)+.44f*Value(x,y,11,94)+.16f*tooth;
                        // Irregular clusters of short stepped and curved shapes.
                        // Both uniform variants use the same cuts.
                        int shade=region<-.23f?0:region<-.10f?1:region<.166f?2:region<.334f?3:4;
                        if(i==3)dye=shade switch {0=>C(49,54,45),1=>C(85,76,59),3=>C(103,104,75),4=>C(121,113,88),_=>color[i]};
                        else dye=shade switch {0=>C(72,63,51),1=>C(91,76,59),3=>C(122,106,81),4=>C(138,119,90),_=>color[i]};
                    }
                    if(twill)
                    {
                        ridge=((x+2*y)%6<3?.055f:-.049f)+((2*x-y+320)%5<2?.026f:-.017f);
                        if(camo||i==7||i==5)
                            ridge+=x%19==0||y%19==0?.043f:x%19==1||y%19==1?-.039f:0;
                        v+=ridge;
                    }
                    else if(tpr)
                    {
                        var dot=((x+(y/4%2)*2)%4==0&&y%4==0);
                        ridge=dot?-.062f:.009f;
                        v=.98f+.23f*(v-1)+grain*.066f+ridge;
                    }
                    else
                    {
                        // A shallow grain with compressed valleys in the hide.
                        ridge=tooth*tooth*-.27f+.016f;
                        v+=ridge;
                    }
                    float dx=N(x,y,631+i)*.18f+ridge,dy=N(x,y,774+i)*.18f+ridge;
                    var albedo=dye*v;albedo.a=1;
                    texels[k]=albedo;
                    surface[k]=new Color(0,1,0,gloss+patch*.047f+grain*.05f);
                    normals[k]=new Color(.5f+dx*.5f,.5f+dy*.5f,.5f+.5f*(float)System.Math.Sqrt(1-dx*dx-dy*dy),1);
                }
            }
            return new VcsAtlasPixels(texels,surface,normals);
        }
        internal static void Dress(Material material)
        {
            var pixels=VcsAtlasPixels.Gloves();
            var texels=pixels.Albedo;var surface=pixels.Packed;var normals=pixels.Normals;
            var cloth=Atlas(texels,false,"woven glove and sleeve colours");
            material.mainTexture=cloth;
            if(material.HasProperty("_BaseMap"))material.SetTexture("_BaseMap",cloth);
            if(material.HasProperty("_BaseColor"))material.SetColor("_BaseColor",Color.white);
            if(material.HasProperty("_Metallic"))material.SetFloat("_Metallic",0);
            if(material.HasProperty("_MetallicGlossMap"))
            {
                material.SetTexture("_MetallicGlossMap",Atlas(surface,true,"leather and knits / smoothness"));
                material.EnableKeyword("_METALLICSPECGLOSSMAP");
                if(material.HasProperty("_Glossiness"))material.EnableKeyword("_METALLICGLOSSMAP");
                ArtSurface.Smoothness(material,.62f);
                if(material.HasProperty("_GlossMapScale"))material.SetFloat("_GlossMapScale",.62f);
            }
            else ArtSurface.Smoothness(material,.113f);
            if(material.HasProperty("_BumpMap"))
            {
                material.SetTexture("_BumpMap",Atlas(normals,true,"thread relief"));material.EnableKeyword("_NORMALMAP");
                if(material.HasProperty("_BumpScale"))material.SetFloat("_BumpScale",.89f);
            }
        }
    }
}
