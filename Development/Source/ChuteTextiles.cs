using System.Collections.Generic;
using UnityEngine;

namespace NOInfantry.Squads
{
    // One opaque material, two shared indexed meshes. A panel spans its own
    // inset UV tile, so seam binding follows the curved edges of every gore.
    internal static class ChuteTextiles
    {
        private const int Tile=192, Cells=9, Gores=20;
        private static Material fabric;
        private static Mesh round,wing;
        internal static Mesh Wing => wing ? wing : (wing=BuildWing());
        internal static Mesh Round => round ? round : (round=BuildRound());
        private static readonly Color32[] dye={
            new Color32(101,113,77,255), new Color32(79,94,68,255),
            new Color32(52,68,57,255), new Color32(179,169,123,255),
            new Color32(139,145,100,255), new Color32(62,80,74,255),
            new Color32(25,34,32,255), new Color32(122,126,87,255)
        };
        internal static Material Fabric
        {
            get
            {
                if(fabric)return fabric;
                ModelAssets.Init();
                const int width=4*Tile,height=2*Tile;
                var pixels=new Color32[width*height];
                uint seed=337;
                for(int y=0;y<Tile;y++)for(int x=0;x<Tile;x++)
                {
                    float u=(x-5f)/(Tile-11),v=(y-5f)/(Tile-11);
                    var binding=Mathf.Min(Mathf.Min(x,Tile-1-x),Mathf.Min(y,Tile-1-y));
                    float fold=.93f+.07f*Mathf.Sin(Mathf.PI*u);
                    fold+=.023f*Mathf.Sin(22f*u+.9f*Mathf.Cos(9*v))+.014f*Mathf.Cos(57*v+13*u);
                    // The tiny reinforced grid and sewn cross-seams fade in the
                    // mip chain. The wider rib tapes stay legible in flybys.
                    if(x%12==1||y%12==1)fold*=.941f;
                    if(x%12==0||y%12==0)fold*=1.034f;
                    if(y==65||y==129)fold*=.72f;
                    if(y==66||y==130)fold*=1.13f;
                    if(binding<=8)fold*=binding==8?1.13f:binding==7&&((x+y)%5)<3?1.04f:.66f;
                    seed=unchecked(seed*1664525u+1013904223u);
                    fold+=(seed>>24)*.00022f-.028f;
                    for(int t=0;t<8;t++)
                    {
                        Color32 c=dye[t];
                        pixels[(y+Tile*(t/4))*width+x+(t%4)*Tile]=new Color32((byte)(c.r*fold),(byte)(c.g*fold),(byte)(c.b*fold),255);
                    }
                }
                var atlas=new Texture2D(width,height,TextureFormat.RGBA32,true,false){
                    name="NO Infantry ripstop • stitched panels",filterMode=FilterMode.Trilinear,wrapMode=TextureWrapMode.Clamp,anisoLevel=4};
                atlas.SetPixels32(pixels);atlas.Apply(true,true);
                fabric=new Material(ModelAssets.Material){name="NO Infantry matte ripstop",mainTexture=atlas,enableInstancing=true};
                if(fabric.HasProperty("_BaseMap"))fabric.SetTexture("_BaseMap",atlas);
                if(fabric.HasProperty("_BaseColor"))fabric.SetColor("_BaseColor",Color.white);
                if(fabric.HasProperty("_Metallic"))fabric.SetFloat("_Metallic",0);
                if(fabric.HasProperty("_Cull"))fabric.SetFloat("_Cull",0);
                // The inherited normal map has equipment UVs. Do not map gun
                // edge wear onto fabric.
                fabric.DisableKeyword("_NORMALMAP");
                ArtSurface.Smoothness(fabric,.095f);
                return fabric;
            }
        }

        private sealed class Skin
        {
            readonly List<Vector3> pos=new List<Vector3>(1700);
            readonly List<Vector2> uv=new List<Vector2>(1700);
            readonly List<int> indices=new List<int>(7200);
            internal void Strip(int cols,int rows,int tile,bool reverse,System.Func<float,float,Vector3> sample)
            {
                int first=pos.Count;
                for(int j=0;j<=rows;j++)for(int i=0;i<=cols;i++)
                {
                    float u=(float)i/cols,v=(float)j/rows;
                    pos.Add(sample(u,v));
                    float x=5.5f+u*(Tile-11),y=5.5f+v*(Tile-11);
                    uv.Add(new Vector2((tile%4+x/Tile)*.25f,(tile/4+y/Tile)*.5f));
                    if(i==0||j==0)continue;
                    int d=first+j*(cols+1)+i,a=d-cols-2,b=a+1,c=d-1;
                    if(reverse){int swap=b;b=c;c=swap;}
                    indices.Add(a);indices.Add(b);indices.Add(d);
                    indices.Add(a);indices.Add(d);indices.Add(c);
                }
            }
            internal Mesh Finish(string name)
            {
                var m=new Mesh{name=name};
                m.SetVertices(pos);m.SetUVs(0,uv);m.SetTriangles(indices,0);
                m.RecalculateNormals();m.RecalculateTangents();m.RecalculateBounds();
                return m;
            }
        }

        // Continuous elliptical planform. The spanwise arches are pressure
        // bulges between the actual rib boundaries, including the inlet.
        internal static Vector3 WingSkin(float x,float t,bool upper)
        {
            float s=x*x;
            float cell=Mathf.Abs(Mathf.Sin(Mathf.PI*(x+1)*Cells*.5f));
            float depth=(1.19f-.23f*s);
            float camber=.114f*Mathf.Sin(Mathf.PI*t);
            float thick=(.116f*(1-t)+.131f*Mathf.Sin(Mathf.PI*Mathf.Pow(t,.68f)))*(1-.18f*s);
            float edge=(-.45f*s-.32f*s*s);
            float balloon=cell*(.054f+.022f*Mathf.Sin(Mathf.PI*t))*(1-t*t);
            float y=edge+camber+(upper?thick+balloon:-thick-.62f*balloon);
            return new Vector3(x*2.85f,y,(1-2*t)*depth-.22f*s+.026f*cell*(1-t));
        }
        private static Mesh BuildWing()
        {
            var b=new Skin();
            for(int i=0;i<Cells;i++)
            {
                float start=-1f+2f*i/Cells;
                int panel=i==0||i==8?2:i==1||i==7?3:i==4?5:i%2==0?0:1;
                b.Strip(6,9,panel,false,(u,v)=>WingSkin(start+2*u/Cells,v,true));
                b.Strip(6,8,panel==3?3:panel==2?5:7,true,(u,v)=>WingSkin(start+2*u/Cells,v,false));
                // Recessed dark intakes. The ribs on the sides remain visible
                // rather than painting black rectangles across the leading edge.
                b.Strip(6,1,6,false,(u,v)=>{
                    float x=start+2*u/Cells;
                    var p=Vector3.Lerp(WingSkin(x,0,false),WingSkin(x,0,true),v);
                    return p+Vector3.back*.17f;
                });
                for(int face=0;face<2;face++)
                {
                    bool above=face==1;
                    b.Strip(6,1,5,above,(u,v)=>WingSkin(start+2*u/Cells,0,above)+Vector3.back*(.17f*v));
                }
            }
            for(int i=0;i<=Cells;i++)
            {
                float s=-1+2f*i/Cells;
                bool end=i==0||i==Cells;
                b.Strip(end?9:2,1,end?2:4,s<0,(u,v)=>{
                    var lo=WingSkin(s,end?u:.16f*u,false);
                    var hi=WingSkin(s,end?u:.16f*u,true);
                    return Vector3.Lerp(lo,hi,v);
                });
            }
            return b.Finish("NO Infantry nine-cell wing • ribbed intakes");
        }
        internal static Vector3 Skirt(int i) => Dome(i,0,1);
        private static Vector3 Dome(int i,float u,float v)
        {
            float theta=(i+u)*2f*Mathf.PI/Gores;
            float arch=.101f+v*1.387f;
            float scallop=Mathf.Sin(Mathf.PI*u);
            float pressure=.105f*scallop*Mathf.Sin(v*2.15f);
            float radius=2.31f*Mathf.Sin(arch)+pressure;
            float y=1.53f*Mathf.Cos(arch)+.94f*pressure+.093f*scallop*v*v-.12f;
            return new Vector3(Mathf.Cos(theta)*radius,y,Mathf.Sin(theta)*radius);
        }
        private static Mesh BuildRound()
        {
            var b=new Skin();
            for(int i=0;i<Gores;i++)
            {
                int tone=i%10==0?3:i%5==1?2:i%2==0?1:0;
                b.Strip(5,9,tone,false,(u,v)=>Dome(i,u,v));
                b.Strip(5,1,5,false,(u,v)=>Dome(i,u,1)+Vector3.down*(.059f*v));
                b.Strip(5,1,2,true,(u,v)=>Dome(i,u,0)+Vector3.down*(.080f*v));
            }
            return b.Finish("NO Infantry vented canopy • 20 shaped gores");
        }
    }
}
