using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace NOInfantry.Squads
{
    // One close view per player. Finishes and mesh topology are shared for
    // the lifetime of the scene and never touch the stock infantry material.
    internal static class CannonFinish
    {
        const int W=256,Size=W*4;
        static Material dry,burnished;
        static Material[] both,one;
        // Cell order follows CannonModel. Metallic is the exposed surface,
        // zero for enamel over steel. Smoothness is the final URP target.
        static readonly Color32[] dye={
            new(75,77,64,255),new(54,62,54,255),new(41,43,43,255),new(104,96,72,255),
            new(36,61,72,255),new(162,140,95,255),new(140,148,147,255),new(32,64,69,255),
            new(181,146,91,255),new(153,63,32,255),new(79,85,86,255),new(71,73,56,255),
            new(124,113,84,255),new(88,80,56,255),new(206,200,167,255),new(22,24,24,255)};
        static readonly float[] metal={0,0,0,0,.13f,.64f,.88f,.11f,.79f,0,.60f,0,0,0,0,.07f};
        static readonly float[] polish={.195f,.169f,.135f,.062f,.42f,.31f,.45f,.48f,.366f,.19f,.268f,.077f,.12f,.064f,.14f,.108f};
        static bool Bare(int c)=>c==4||c==5||c==6||c==7||c==8||c==10;
        static Texture2D Atlas(Color32[] pixels,string name,bool linear)
        {
            var t=new Texture2D(Size,Size,TextureFormat.RGBA32,true,linear){
                name="VCS / 120 / "+name,wrapMode=TextureWrapMode.Clamp,
                filterMode=FilterMode.Trilinear,anisoLevel=6,hideFlags=HideFlags.DontSave};
            t.SetPixels32(pixels);t.Apply(true,true);return t;
        }
        static float N(int x,int y,int seed)
        {
            unchecked
            {
                uint h=(uint)(x*73856093 ^ y*19349663 ^ seed*83492791);
                h^=h>>16;h*=0x7feb352du;h^=h>>15;return (h&255u)*(1f/255)-.5f;
            }
        }
        // Three independent noise fields, shared by the cells. Broad tonal
        // changes, localised grime and fine pitting have different scales.
        static float[] Grain(int cell,int seed)
        {
            var f=new float[W*W];
            for(int y=0;y<W;y+=cell)for(int x=0;x<W;x+=cell)
            {
                int i=x/cell,j=y/cell,nextX=(i+1)%(W/cell),nextY=(j+1)%(W/cell);
                float a=N(i,j,seed),b=N(nextX,j,seed),c=N(i,nextY,seed),d=N(nextX,nextY,seed);
                for(int v=0;v<cell;v++)
                {
                    float l=(float)v/cell;l=l*l*(3-2*l);
                    float left=a+l*(c-a),right=b+l*(d-b);
                    for(int u=0;u<cell;u++)
                    {
                        float q=(float)u/cell;q=q*q*(3-2*q);
                        f[(y+v)*W+x+u]=left+q*(right-left);
                    }
                }
            }
            return f;
        }
        static byte Byte(float x)=>(byte)(x<=0?0:x>=255?255:x+.5f);
        internal static VcsAtlasPixels MakePixels()
        {
            var baseMap=new Color32[Size*Size];var packed=new Color32[baseMap.Length];
            var relief=new Color32[baseMap.Length];
            var large=Grain(64,131);var patina=Grain(16,54);var detail=Grain(4,28);
            for(int i=0;i<16;i++)
            {
                bool textile=i==3||i==11||i==13,paint=i==0||i==1||i==9||i==12;
                bool machined=i==6||i==10||i==8||i==5,lens=i==7||i==4;
                var baseCol=dye[i];float ma=metal[i],gloss=polish[i];
                float reliefStrength=textile?.24f:lens?.01f:machined?.053f:paint?.043f:.045f;
                for(int y=0;y<W;y++)for(int x=0;x<W;x++)
                {
                    int k=((i>>2)*W+y)*Size+(i&3)*W+x,m=((y+i*61)&255)*W+((x+i*87)&255);
                    float broad=large[m],p=patina[m],d=detail[m],n=N(x,y,i+33);
                    float dirt=System.Math.Max(0f,p+.52f*broad+.3f*d-.17f);
                    float nick=0,rough=0,tone=0;
                    if(paint)
                    {
                        // Sparse chips in islands. No full-height brushed bands on panels.
                        if(d+p*.49f+n*.24f>.554f&&broad<.075f)nick=.64f;
                        float scratch=N((x+3*i)>>4,2*y+(x>>3),129+i);
                        if(scratch>.487f&&p>.12f&&d>-.17f)nick=.43f;
                        tone=broad*.086f+p*.046f+d*.035f+n*.062f;
                        rough=d*.041f+n*.041f;
                    }
                    else if(machined)
                    {
                        float grain=N(x>>5,y,88+i)*.078f+N(x>>3,y,177)*.046f;
                        tone=broad*.11f+p*.084f+d*.051f+grain+n*.065f;
                        rough=grain+d*.038f;
                    }
                    else if(textile)
                    {
                        rough=((x+2*y)%6<3?.045f:-.045f)+((2*x-y+W)%5<2?.031f:-.029f);
                        tone=broad*.104f+p*.135f+d*.076f+n*.145f+rough;
                    }
                    else if(lens)tone=.32f*(x+y)/W-.11f;
                    else tone=.098f*broad+p*.079f+d*.08f+n*.105f;
                    float value=1+tone-dirt*(lens?.04f:paint?.153f:.21f);
                    baseMap[k]=new Color32(Byte(baseCol.r*value+nick*35+dirt*4),Byte(baseCol.g*value+nick*34),
                        Byte(baseCol.b*value+nick*40-dirt*4),255);
                    float a=gloss+rough*.52f+nick*.14f+.034f*broad-.089f*dirt;
                    packed[k]=new Color32(Byte((ma*(1-.41f*dirt)+nick*.66f)*255),Byte(255-dirt*53),0,
                        Byte(a*(255/(Bare(i)?.56f:.31f))));
                    float dx=N(x,y,71+i)*reliefStrength+rough*.49f,dy=n*reliefStrength+rough;
                    relief[k]=new Color32(Byte(127.5f+127.5f*dx),Byte(127.5f+127.5f*dy),
                        Byte(127.5f+127.5f*(float)System.Math.Sqrt(1-dx*dx-dy*dy)),255);
                }
            }
            return new VcsAtlasPixels(baseMap,packed,relief);
        }
        static void Build()
        {
            var pixels=VcsAtlasPixels.Cannon();
            var baseMap=pixels.Albedo;var packed=pixels.Packed;var relief=pixels.Normals;
            var paintMap=Atlas(baseMap,"paint, soot and patina",false);
            var pbr=Atlas(packed,"metal, occlusion and smoothness",true);
            var normal=Atlas(relief,"casting, machining and canvas",true);
            Material Finish(bool bare)
            {
                var m=new Material(VcsFieldWeapons.HandMaterial){hideFlags=HideFlags.DontSave,
                    name=bare?"VCS / 120 / burnished hardware":"VCS / 120 / matte field enamel"};
                m.mainTexture=paintMap;m.color=Color.white;
                if(m.HasProperty("_BaseMap"))m.SetTexture("_BaseMap",paintMap);
                if(m.HasProperty("_BaseColor"))m.SetColor("_BaseColor",Color.white);
                if(m.HasProperty("_WorkflowMode"))m.SetFloat("_WorkflowMode",1);
                m.DisableKeyword("_SPECULAR_SETUP");m.DisableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
                if(m.HasProperty("_SmoothnessTextureChannel"))m.SetFloat("_SmoothnessTextureChannel",0);
                if(m.HasProperty("_Metallic"))m.SetFloat("_Metallic",bare?.56f:0);
                float smooth=bare?.34f:.16f;
                if(m.HasProperty("_MetallicGlossMap"))
                {
                    m.SetTexture("_MetallicGlossMap",pbr);
                    m.EnableKeyword("_METALLICSPECGLOSSMAP");
                    if(m.HasProperty("_Glossiness"))m.EnableKeyword("_METALLICGLOSSMAP");
                    smooth=bare?.56f:.31f;
                }
                ArtSurface.Smoothness(m,smooth);
                if(m.HasProperty("_GlossMapScale"))m.SetFloat("_GlossMapScale",smooth);
                if(m.HasProperty("_OcclusionMap"))
                {
                    m.SetTexture("_OcclusionMap",pbr);m.EnableKeyword("_OCCLUSIONMAP");
                    if(m.HasProperty("_OcclusionStrength"))m.SetFloat("_OcclusionStrength",.78f);
                }
                if(m.HasProperty("_BumpMap"))
                {
                    m.SetTexture("_BumpMap",normal);m.EnableKeyword("_NORMALMAP");
                    if(m.HasProperty("_BumpScale"))m.SetFloat("_BumpScale",.87f);
                }
                return m;
            }
            dry=Finish(false);burnished=Finish(true);
            one=new[]{dry};both=new[]{dry,burnished};
        }
        internal static Material[] For(Mesh mesh)
        {
            if(!dry||!burnished)Build();
            return mesh.subMeshCount==2?both:one;
        }

        // Every pair of coplanar triangles shares an affine projection. The
        // same coordinate on a panel must sample exactly the same texel, even
        // for its fan of unequal triangles. Compute bounds per material so a
        // long barrel cannot squeeze the brass case or dial into a thin strip.
        internal static Mesh Create(MeshBuild b,string name)
        {
            var vertices=b.vertices;var uv=b.uvs;int count=vertices.Count;
            var bounds=new Bounds[48];var used=new bool[48];var group=new int[count];
            var flats=new List<int>(count);var metalTris=new List<int>(count/3);
            for(int i=0;i<count;i+=3)
            {
                int plane=EquipmentFinish.Plane(vertices[i],vertices[i+1],vertices[i+2]);
                int cell=Mathf.Clamp((int)(uv[i].x*16),0,15),id=cell*3+plane;
                var list=Bare(cell)?metalTris:flats;
                for(int j=i;j<i+3;j++)
                {
                    group[j]=id;list.Add(j);
                    if(!used[id]){bounds[id]=new Bounds(vertices[j],Vector3.zero);used[id]=true;}
                    else bounds[id].Encapsulate(vertices[j]);
                }
            }
            for(int id=0;id<48;id++)
            {
                if(!used[id])continue;
                int u=id%3==0?2:0,v=id%3==1?2:1;
                float scale=.898f/Mathf.Max(.17f,Mathf.Max(bounds[id].size[u],bounds[id].size[v]));
                var offset=bounds[id].center;
                float x=((id/3)&3)+.5f-offset[u]*scale,y=(id/12)+.5f-offset[v]*scale;
                for(int j=0;j<count;j++)if(group[j]==id)
                    uv[j]=new Vector2((x+vertices[j][u]*scale)*.25f,(y+vertices[j][v]*scale)*.25f);
            }
            var mesh=new Mesh{name="VCS / 120 / "+name,hideFlags=HideFlags.DontSave,
                indexFormat=count>65534?IndexFormat.UInt32:IndexFormat.UInt16};
            mesh.SetVertices(vertices);mesh.SetUVs(0,uv);
            mesh.subMeshCount=metalTris.Count>0?2:1;
            mesh.SetTriangles(flats,0,false);if(metalTris.Count>0)mesh.SetTriangles(metalTris,1,false);
            mesh.RecalculateBounds();mesh.RecalculateNormals();
            // Soft cylinders with sharp shoulders. 45-degree chamfers must
            // stay flat so light doesn't turn the casting into a balloon.
            var normals=mesh.normals;var smooth=(Vector3[])normals.Clone();
            var links=new int[count];var heads=new Dictionary<(Vector3Int,int),int>(count/2);
            for(int j=0;j<count;j++)
            {
                var key=(Vector3Int.RoundToInt(vertices[j]*100000f),group[j]/3);
                links[j]=heads.TryGetValue(key,out int head)?head:-1;heads[key]=j;
            }
            foreach(int head in heads.Values)
            for(int i=head;i>=0;i=links[i])
            {
                Vector3 n=normals[i],sum=Vector3.zero;
                for(int j=head;j>=0;j=links[j])if(Vector3.Dot(n,normals[j])>.855f)sum+=normals[j];
                if(sum.sqrMagnitude>.001f)smooth[i]=sum.normalized;
            }
            mesh.normals=smooth;mesh.RecalculateTangents();return mesh;
        }
    }
}
