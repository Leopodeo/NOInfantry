using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class FpvQuadArt
    {
        const int Carbon=0, Polymer=1, Gunmetal=2, Webbing=3, Rubber=4, Steel=5, Copper=6, Lens=7,
            Sky=8, Bone=9, Ochre=10, Pack=11, Sleeve=12, Red=13, Smoke=14, Board=15;
        const int Tile=512;
        static Material composite;
        static readonly Color32[] dye={
            new Color32(56,61,64,255),new Color32(31,35,39,255),new Color32(68,76,80,255),
            new Color32(81,80,74,255),new Color32(22,25,27,255),new Color32(147,154,156,255),
            new Color32(128,87,63,255),new Color32(38,87,104,255),new Color32(136,181,183,255),
            new Color32(197,195,172,255),new Color32(115,112,102,255),new Color32(80,87,88,255),
            new Color32(64,68,61,255),new Color32(73,61,57,255),new Color32(60,66,71,255),
            new Color32(40,55,48,255)
        };
        // Half of the sheet belongs to the carbon cut, the other half to
        // smaller swatches. UVs stay in model space across adjacent cuts.
        static void Map(Mesh mesh)
        {
            var xyz=mesh.vertices;
            var uv=mesh.uv;
            // The one-piece mid LOD includes both outboard rotors. Give it
            // extra padding so its tips cannot sample a neighbouring swatch.
            float span=mesh.bounds.extents.x>.22f?.738f:.488f;
            for(int i=0;i<xyz.Length;i+=3)
            {
                int plane=EquipmentFinish.Plane(xyz[i],xyz[i+1],xyz[i+2]);
                int tile=Mathf.Clamp(Mathf.FloorToInt(uv[i].x*16),0,15);
                for(int j=i;j<i+3;j++)
                {
                    var p=xyz[j];
                    float u=.5f+(plane==0?p.z:p.x)/span;
                    float v=.5f+(plane==1?p.z:p.y)/span;
                    if(tile==0)uv[j]=new Vector2(.5f*u,v);
                    else uv[j]=new Vector2(.5f+.125f*((tile&3)+u),.25f*((tile>>2)+v));
                }
            }
            mesh.uv=uv;
            mesh.RecalculateTangents();
        }
        static Texture2D Sheet(string name,Color32[] texels,bool linear)
        {
            var t=new Texture2D(Tile*2,Tile,TextureFormat.RGBA32,true,linear)
            {
                name="FPV / "+name,hideFlags=HideFlags.DontSave,filterMode=FilterMode.Trilinear,
                wrapMode=TextureWrapMode.Clamp,anisoLevel=5
            };
            t.SetPixels32(texels);t.Apply(true,true);return t;
        }
        static Material Finish()
        {
            if(composite)return composite;
            ModelAssets.Init();
            var albedo=new Color32[Tile*Tile*2];
            var surface=new Color32[albedo.Length];
            var relief=new Color32[albedo.Length];
            for(int y=0;y<Tile;y++)for(int x=0;x<Tile*2;x++)
            {
                int i=y*Tile*2+x;
                // A 64-pixel repeat is an integer number of twill courses.
                // Reuse it across the large panel when first equipping.
                if(x<Tile&&(x>=64||y>=64))
                {
                    int src=(y&63)*Tile*2+(x&63);
                    albedo[i]=albedo[src];surface[i]=surface[src];relief[i]=relief[src];
                    continue;
                }
                int tile=x<Tile?0:((x-Tile)>>7)+(y>>7)*4;
                float grain=EquipmentFinish.Noise(x,y,231);
                float v=1f+.10f*grain,dx=.045f*grain,dy=.04f*EquipmentFinish.Noise(x,y,84);
                float metal=0,shine=.16f;
                if(tile==Carbon)
                {
                    // Offset the over-two/under-two pattern on each bundle.
                    // A tiny normal variation catches sunlight on the fibres,
                    // while mipmaps keep it quiet beyond arm's length.
                    int u=x+y,w=Tile+x-y;
                    bool warp=(((u>>2)-(w>>2))&3)<2;
                    int phase=(warp?w:u)&3;
                    float bevel=phase==0?-.10f:phase==3?.10f:0;
                    v=(warp?.825f:1.04f)+(phase==0||phase==3?-.069f:.049f)+grain*.066f;
                    dx+=bevel;dy+=warp?-bevel:bevel;
                    shine=warp?.25f:.185f;
                }
                else if(tile==Webbing)
                {
                    bool pick=((x+2*y)%4)<2;
                    v+=pick?.096f:-.091f;dy+=pick?.11f:-.11f;shine=.072f;
                }
                else if(tile==Copper||tile==Steel||tile==Gunmetal)
                {
                    metal=tile==Gunmetal?.37f:.57f;
                    shine=tile==Gunmetal?.265f:.40f;
                    v+=.097f*EquipmentFinish.Noise(x>>4,y,31);
                }
                else if(tile==Lens||tile==Sky)
                {
                    float a=((y&127)+.32f*(x&127))/128f;
                    v=.44f+.25f*a+.31f*Mathf.Clamp01(1-10*Mathf.Abs(.73f-a));
                    dx=dy=0;shine=.71f;metal=.09f;
                }
                else if(tile==Rubber||tile==Sleeve)
                {
                    v+=((x^y)&1)==0?.04f:-.04f;shine=.073f;
                }
                else if(tile==Smoke)shine=.29f;
                var c=dye[tile];
                albedo[i]=new Color32((byte)(c.r*v),(byte)(c.g*v),(byte)(c.b*v),255);
                surface[i]=new Color32((byte)(metal*255),0,0,(byte)(shine*255));
                relief[i]=new Color32((byte)(128+127*dx),(byte)(128+127*dy),
                    (byte)(128+127*Mathf.Sqrt(1-dx*dx-dy*dy)),255);
            }
            var paint=Sheet("carbon and anodized finish",albedo,false);
            var result=new Material(ModelAssets.Material)
                {name="FPV / composite",hideFlags=HideFlags.DontSave,mainTexture=paint};
            if(result.HasProperty("_BaseMap"))result.SetTexture("_BaseMap",paint);
            if(result.HasProperty("_MetallicGlossMap"))
            {
                result.SetTexture("_MetallicGlossMap",Sheet("surface response",surface,true));
                ArtSurface.Smoothness(result,.76f);
                if(result.HasProperty("_GlossMapScale"))result.SetFloat("_GlossMapScale",.76f);
            }
            if(result.HasProperty("_BumpMap"))
                result.SetTexture("_BumpMap",Sheet("fibre relief",relief,true));
            return composite=result;
        }
    }
}
