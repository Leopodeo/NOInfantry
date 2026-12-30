using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace NOInfantry.Squads
{
    // Bend the image already rendered by the player's camera. Only the outer
    // annulus is resampled. The aiming axis stays at native pixel resolution.
    internal static class VcsOpticalGlass
    {
        internal const float Radius=.435f;
        const float Start=.46f;
        static int drawn=-1;
        static Refraction pass;
        static Mesh annulus;
        static float aspect;
        static Material coating;
        static int textureId;
        static bool unsupported;
        internal static int Frames{get;private set;}

        internal static void PictureRendered()=>Frames++;
        internal static float Bend(float radius)
        {
            float t=Mathf.Clamp01((radius-Start)/.63f);
            return 1f-.046f*t*t;
        }
        // The mesh maps source radius to screen radius, so the exact same
        // transform places the HUD, report hit areas and angular graduations.
        internal static Vector2 Project(Vector2 p,float width,float height)
        {
            if(VcsRifleGlass.Active)return VcsRifleGlass.Project(p,width,height);
            if(drawn!=Time.frameCount)return p;
            var center=new Vector2(width*.5f,height*.5f);
            var d=p-center;
            float radius=d.magnitude/(Radius*height);
            return radius<=Start||radius>1.08f?p:center+d*Bend(radius);
        }
        internal static float Offset(float pixels,float radius)=>
            VcsRifleGlass.Active?VcsRifleGlass.Offset(pixels,radius):
            drawn==Time.frameCount?pixels*Bend(Mathf.Abs(pixels)/radius):pixels;

        static void Build(float ratio)
        {
            if(annulus&&Mathf.Abs(aspect-ratio)<.0001f)return;
            if(annulus)Object.Destroy(annulus);
            aspect=ratio;
            const int spokes=112,rings=22;
            var vertices=new Vector3[(rings+1)*spokes];
            var texels=new Vector2[vertices.Length];
            var triangles=new int[spokes*rings*6];
            float flip=SystemInfo.graphicsUVStartsAtTop?-1:1;
            for(int i=0;i<spokes;i++)
            {
                float angle=i*(2*Mathf.PI/spokes);
                float x=Mathf.Cos(angle)*Radius/ratio,y=Mathf.Sin(angle)*Radius;
                for(int j=0;j<=rings;j++)
                {
                    float r=Mathf.Lerp(Start,1.08f,j/(float)rings);
                    int n=j*spokes+i;
                    vertices[n]=new Vector3(x,y,0)*(2*r*Bend(r));
                    texels[n]=new Vector2(.5f+x*r,.5f+flip*y*r);
                    if(j==rings)continue;
                    int next=j*spokes+(i+1)%spokes,k=6*n;
                    triangles[k]=n;triangles[k+1]=next;triangles[k+2]=n+spokes;
                    triangles[k+3]=next;triangles[k+4]=next+spokes;triangles[k+5]=n+spokes;
                }
            }
            annulus=new Mesh{name="VCS / ocular refraction",hideFlags=HideFlags.HideAndDontSave};
            annulus.vertices=vertices;annulus.uv=texels;annulus.triangles=triangles;
            annulus.UploadMeshData(true);
        }

        static Material LensMaterial(string name,string texture)
        {
            var shader=Shader.Find(name);
            if(!shader||!shader.isSupported)return null;
            var material=new Material(shader){name="VCS / ocular",hideFlags=HideFlags.HideAndDontSave};
            textureId=Shader.PropertyToID(texture);
            if(material.HasProperty(textureId)&&material.passCount>0)return material;
            Object.Destroy(material);
            return null;
        }
        static bool Prepare()
        {
            if(coating)return true;
            if(unsupported)return false;
            // Both stock shaders consume mesh UVs. The procedural full-screen
            // blit shader would ignore them and lose the radial displacement.
            coating=LensMaterial("Hidden/BlitCopy","_MainTex");
            if(coating)return true;
            coating=LensMaterial("Universal Render Pipeline/Unlit","_BaseMap");
            if(coating)
            {
                coating.SetFloat("_Cull",0);
                coating.SetFloat("_ZWrite",0);
                return true;
            }
            unsupported=true;
            return false;
        }
        internal static void Begin(Camera cam)
        {
            if(!cam||!cam.isActiveAndEnabled||cam.stereoEnabled||cam.orthographic||GameManager.IsHeadless)return;
            // The on-foot tube owns its own optical surface. Do not bend the
            // peripheral view or the piggyback dot with the full-screen pass.
            if(VcsKit.Tube&&!VcsVehicle.Active&&(!VcsRifleGlass.Unavailable||VcsKit.TopDot))return;
            if(!VcsKit.DoorScope)
            {
                if(VcsVehicle.Active||!VcsKit.Zoomed||VcsCannonLoad.Active||VcsDirectLoad.Active||
                    VcsHowitzer.Active||VcsThermal.Active||VcsFirePanel.Open||VcsScout.Open||VcsMotorcycle.Active)return;
                var s=VcsLink.Local;
                if(!s||(uint)VcsLink.Index>=s.Members.Length||VcsMedical.Assisting(s.Members[VcsLink.Index]))return;
            }
            if(!cam.TryGetComponent<UniversalAdditionalCameraData>(out var data)||
                data.scriptableRenderer==null||!Prepare())return;
            Build(Screen.width/(float)Mathf.Max(1,Screen.height));
            data.scriptableRenderer.EnqueuePass(pass??=new Refraction());
        }
        internal static void Clear()
        {
            if(annulus)Object.Destroy(annulus);
            if(coating)Object.Destroy(coating);
            annulus=null;coating=null;drawn=-1;pass=null;unsupported=false;
        }

        sealed class Refraction:ScriptableRenderPass
        {
            sealed class Image
            {
                internal TextureHandle Texture;
                internal Matrix4x4 Placement;
                internal int Frame;
            }
            readonly MaterialPropertyBlock sample=new();
            internal Refraction()
            {
                renderPassEvent=RenderPassEvent.BeforeRenderingPostProcessing;
                requiresIntermediateTexture=true;
            }
            public override void RecordRenderGraph(RenderGraph graph,ContextContainer frame)
            {
                var resources=frame.Get<UniversalResourceData>();
                if(resources.isActiveTargetBackBuffer||!coating||!annulus)return;
                var target=resources.activeColorTexture;
                if(!target.IsValid())return;
                var camera=frame.Get<UniversalCameraData>();
                // A plane in the existing camera, including projection jitter.
                // Keep all camera and global shader matrices untouched.
                var projection=GL.GetGPUProjectionMatrix(camera.GetProjectionMatrix(),true);
                if(Mathf.Abs(projection.m00)<.001f||Mathf.Abs(projection.m11)<.001f)return;
                float z=Mathf.Min(32,camera.camera.farClipPlane*.5f);
                float sx=z/projection.m00,sy=z/projection.m11;
                var placement=camera.GetViewMatrix().inverse*Matrix4x4.TRS(
                    new Vector3(sx*projection.m02,sy*projection.m12,-z),Quaternion.identity,new Vector3(sx,sy,1));
                var desc=graph.GetTextureDesc(target);
                desc.name="VCS / ocular source";desc.clearBuffer=false;
                desc.msaaSamples=MSAASamples.None;desc.bindTextureMS=false;
                var source=graph.CreateTexture(desc);
                using(var builder=graph.AddRasterRenderPass<Image>("VCS / Sample glass",out var data))
                {
                    data.Texture=target;
                    builder.UseTexture(target,AccessFlags.Read);
                    builder.SetRenderAttachment(source,0,AccessFlags.Write);
                    builder.SetRenderFunc((Image d,RasterGraphContext ctx)=>{
                        RTHandle original=d.Texture;
                        Blitter.BlitTexture(ctx.cmd,original,new Vector4(1,1,0,0),0f,false);
                    });
                }
                using(var builder=graph.AddRasterRenderPass<Image>("VCS / Refract rim",out var data))
                {
                    data.Texture=source;data.Placement=placement;data.Frame=Time.frameCount;
                    builder.UseTexture(source,AccessFlags.Read);
                    builder.SetRenderAttachment(target,0,AccessFlags.ReadWrite);
                    builder.AllowPassCulling(false);
                    builder.SetRenderFunc((Image d,RasterGraphContext ctx)=>{
                        RTHandle scene=d.Texture;
                        if(!scene.rt||!annulus||!coating)return;
                        sample.SetTexture(textureId,scene.rt);
                        ctx.cmd.DrawMesh(annulus,d.Placement,coating,0,0,sample);
                        sample.Clear();
                        drawn=d.Frame;Frames++;
                    });
                }
            }
        }
    }
}
