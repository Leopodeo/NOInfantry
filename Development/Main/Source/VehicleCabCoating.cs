using System.Threading.Tasks;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        // Preserve the receiver's sixteen UV cells, but give the crew room a
        // finish of its own. No new shader, lights, material slots or renderers.
        // Generate only when a human enters a ground vehicle. A slow worker
        // leaves the normal equipment texture in place until the upload is ready.
        static class CabCoating
        {
            const int Edge=128;
            static readonly Color32[] dye=
            {
                new(112,121,99,255),new(74,84,78,255),new(39,44,45,255),new(102,103,78,255),
                new(34,75,84,255),new(149,134,102,255),new(145,153,151,255),new(118,170,84,255),
                new(202,145,66,255),new(193,71,38,255),new(83,92,90,255),new(73,76,65,255),
                new(181,170,135,255),new(131,105,78,255),new(234,229,199,255),new(17,21,21,255)
            };
            // Per-finish smoothness before the shared URP scalar. Rubber keys,
            // crinkle paint and webbing must not pick up a machined highlight.
            static readonly byte[] shine={64,69,55,33,157,53,151,101,96,72,95,34,41,38,72,42};
            static Task<VcsAtlasPixels> worker;
            static Texture2D albedo,surface,normal;
            static bool failed;

            internal static void Prepare()
            {
                if(!albedo&&worker==null&&!failed)worker=Task.Run(Pixels);
            }
            static float Grain(int x,int y,int seed)
            {
                unchecked
                {
                    uint n=(uint)(x*75371571^y*3970387^seed*177539);
                    n^=n>>13;n*=0xa803f451;n^=n>>16;
                    return (n&65535u)*(1f/65535f)-.5f;
                }
            }
            static float Patch(int x,int y,int step,int seed)
            {
                int i=x/step,j=y/step;
                float a=(float)(x%step)/step,b=(float)(y%step)/step;
                a=a*a*(3-2*a);b=b*b*(3-2*b);
                return ((1-a)*Grain(i,j,seed)+a*Grain(i+1,j,seed))*(1-b)+
                    ((1-a)*Grain(i,j+1,seed)+a*Grain(i+1,j+1,seed))*b;
            }
            static byte B(float value)=>(byte)(value>=255?255:value<=0?0:value+.5f);

            // Managed value buffers only. No Unity objects on this thread.
            static VcsAtlasPixels Pixels()
            {
                int size=16*Edge*Edge;
                var colour=new Color32[size];var gloss=new Color32[size];var normals=new Color32[size];
                for(int cell=0;cell<16;cell++)
                {
                    bool canvas=cell==3||cell==11||cell==13,metal=cell==6||cell==10;
                    bool coating=cell==0||cell==1||cell==5,rubber=cell==15||cell==2;
                    var baseColour=dye[cell];
                    for(int y=0;y<Edge;y++)for(int x=0;x<Edge;x++)
                    {
                        int k=(y*16+cell)*Edge+x;
                        float macro=Patch(x,y,24,cell+193),detail=Patch(x,y,5,cell+109);
                        float grit=Grain(x,y,cell+17);
                        float soil=System.Math.Max(0,detail+macro*.72f-.23f);
                        float tooth=canvas?((x+2*y)%5<2?.057f:-.036f):metal?.063f*Grain(x/8,y,321+cell):0;
                        float chip=coating&&macro+detail*.50f+grit*.33f>.76f?.42f:0;
                        float value=1+macro*(rubber?.042f:.12f)+grit*(rubber?.074f:.11f)+
                            detail*.086f-soil*.28f+chip+tooth;
                        colour[k]=new Color32(B(baseColour.r*value),B(baseColour.g*value),B(baseColour.b*value),255);
                        gloss[k]=new Color32(B((metal?cell==6?177:82:2)+chip*205),
                            B(255-soil*86),0,B(shine[cell]+detail*16+grit*21-soil*33));
                        float relief=canvas?26:metal?9:rubber?11:15;
                        float dx=Grain(x,y,cell+710)*relief+tooth*102,dy=grit*relief-tooth*133;
                        normals[k]=new Color32(B(128+dx),B(128+dy),254,255);
                    }
                }
                return new VcsAtlasPixels(colour,gloss,normals);
            }

            static Texture2D Upload(string name,Color32[] data,bool linear)
            {
                var t=new Texture2D(Edge*16,Edge,TextureFormat.RGBA32,true,linear)
                {
                    name="VCS / cab / "+name,hideFlags=HideFlags.DontSave,wrapMode=TextureWrapMode.Clamp,
                    anisoLevel=4,filterMode=FilterMode.Trilinear
                };
                t.SetPixels32(data);t.Apply(true,true);return t;
            }

            internal static void ApplyReady()
            {
                if(worker==null||!worker.IsCompleted||!cabinet)return;
                var done=worker;worker=null;
                if(done.Status!=TaskStatus.RanToCompletion)
                {
                    failed=true;
                    Debug.LogWarning("VCS: Cabin surface preparation failed, retaining the shared finish. "+done.Exception);
                    return;
                }
                var pixels=done.Result;
                var m=cabinet;
                albedo=Upload("powder coat and webbing",pixels.Albedo,false);
                m.mainTexture=albedo;
                if(m.HasProperty("_BaseMap"))m.SetTexture("_BaseMap",albedo);
                if(m.HasProperty("_EmissionMap"))m.SetTexture("_EmissionMap",albedo);
                if(m.HasProperty("_WorkflowMode"))m.SetFloat("_WorkflowMode",1);
                m.DisableKeyword("_SPECULAR_SETUP");
                m.DisableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
                if(m.HasProperty("_SmoothnessTextureChannel"))m.SetFloat("_SmoothnessTextureChannel",0);
                if(m.HasProperty("_Metallic"))m.SetFloat("_Metallic",0);
                if(m.HasProperty("_MetallicGlossMap"))
                {
                    surface=Upload("surface response",pixels.Packed,true);
                    m.SetTexture("_MetallicGlossMap",surface);
                    m.EnableKeyword("_METALLICSPECGLOSSMAP");
                    if(m.HasProperty("_Glossiness"))m.EnableKeyword("_METALLICGLOSSMAP");
                    if(m.HasProperty("_OcclusionMap"))
                    {
                        m.SetTexture("_OcclusionMap",surface);m.EnableKeyword("_OCCLUSIONMAP");
                        if(m.HasProperty("_OcclusionStrength"))m.SetFloat("_OcclusionStrength",.75f);
                    }
                    ArtSurface.Smoothness(m,.57f);
                    if(m.HasProperty("_GlossMapScale"))m.SetFloat("_GlossMapScale",.57f);
                }
                else ArtSurface.Smoothness(m,.13f);
                if(m.HasProperty("_BumpMap"))
                {
                    normal=Upload("pressed grain",pixels.Normals,true);
                    m.SetTexture("_BumpMap",normal);m.EnableKeyword("_NORMALMAP");
                    if(m.HasProperty("_BumpScale"))m.SetFloat("_BumpScale",.74f);
                }
                ApplyCabLight();
            }

            internal static void Drop()
            {
                if(albedo)Object.Destroy(albedo);
                if(surface)Object.Destroy(surface);
                if(normal)Object.Destroy(normal);
                albedo=surface=normal=null;
                worker=null;failed=false;
            }
        }
    }
}
