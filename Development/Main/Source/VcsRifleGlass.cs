using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace NOInfantry.Squads
{
    // One world-space sight, on the receiver. The main eye keeps the player's
    // peripheral view and post-processing. The second eye renders the same ray
    // from the same origin through a much smaller, square frustum.
    internal static class VcsRifleGlass
    {
        internal const float Overscan=1.05f;
        internal static bool Active{get;private set;}
        internal static bool Unavailable{get;private set;}
        internal static Camera LensCamera=>eye;
        internal static int Frames{get;private set;}
        internal static Vector2 Center{get;private set;}
        internal static float Radius{get;private set;}
        internal static float Focal{get;private set;}

        static readonly float BaseFocal=.5f/Mathf.Tan(67f*.5f*Mathf.Deg2Rad);
        static readonly List<Renderer> parts=new(32),hidden=new(48);
        static Camera main,eye;
        static Mesh disc;
        static MeshRenderer lens;
        static Material material;
        static RenderTexture image;
        static bool subscribed;
        static int requested=-1,pending=-1;
        static Vector2 origin,scale,steering;
        static float nextFrame,renderedFocal,renderedRadius;
        static Vector3 position,direction;

        // Callers use both real pixels and scaled GUI units. Factor out the
        // main projection before applying the angular scale of the optic.
        internal static Vector2 Project(Vector2 point,float width,float height)
        {
            if(!Active||width<=0||height<=0)return point;
            var size=new Vector2(width/Screen.width,height/Screen.height);
            var d=(point/size-origin)*scale;
            return (Center+d*VcsOpticalGlass.Bend(d.magnitude/Radius))*size;
        }
        internal static float Offset(float pixels,float radius)=>
            Active&&radius>0?pixels*VcsOpticalGlass.Bend(Mathf.Abs(pixels)/radius):pixels;

        static Mesh Disc(bool sprite)
        {
            // The central fan projects linearly. Only the rim needs extra
            // vertices. At 1.048 the bent edge overlaps the bezel by 0.6%.
            const int spokes=96,rings=16;
            var v=new Vector3[1+spokes*rings];
            var uv=new Vector2[v.Length];
            var indices=new int[spokes*(2*rings-1)*3];
            uv[0]=new Vector2(.5f,.5f);
            int k=0;
            for(int i=0;i<spokes;i++)
            {
                float a=i*2*Mathf.PI/spokes;
                var axis=new Vector2(Mathf.Cos(a),Mathf.Sin(a));
                for(int j=0;j<rings;j++)
                {
                    float r=Mathf.Lerp(.46f,1.048f,j/(rings-1f));
                    int n=1+j*spokes+i,b=1+j*spokes+(i+1)%spokes;
                    v[n]=axis*(r*VcsOpticalGlass.Bend(r));
                    uv[n]=uv[0]+axis*(r*.5f/Overscan);
                    indices[k++]=j==0?0:n-spokes;indices[k++]=b;indices[k++]=n;
                    if(j==0)continue;
                    indices[k++]=n-spokes;indices[k++]=b-spokes;indices[k++]=b;
                }
            }
            var mesh=new Mesh{name="VCS / refractive ocular",hideFlags=HideFlags.DontSave};
            mesh.vertices=v;mesh.uv=uv;mesh.triangles=indices;
            if(sprite)
            {
                var colors=new Color32[v.Length];
                for(int i=0;i<colors.Length;i++)colors[i]=new Color32(255,255,255,255);
                mesh.colors32=colors;
            }
            mesh.UploadMeshData(true);
            return mesh;
        }

        static Material Unlit(string name,string texture)
        {
            var shader=Shader.Find(name);
            if(!shader||!shader.isSupported)return null;
            var m=new Material(shader){name="VCS / rifle optic",hideFlags=HideFlags.DontSave};
            if(!m.HasProperty(texture)||m.passCount==0){Object.Destroy(m);return null;}
            if(m.HasProperty("_BaseColor"))m.SetColor("_BaseColor",Color.white);
            if(m.HasProperty("_ZWrite"))m.SetFloat("_ZWrite",1);
            return m;
        }
        internal static Material CreateUnlit()
        {
            var surface=Unlit("Universal Render Pipeline/Unlit","_BaseMap")??Unlit("Unlit/Texture","_MainTex");
            if(surface)return surface;
            // Some builds strip the standalone unlit shader. This pass draws
            // after the coating on the far surface of the lens.
            surface=Unlit("Sprites/Default","_MainTex");
            if(surface)surface.renderQueue=(int)RenderQueue.Transparent+1;
            return surface;
        }
        static bool Attach(Transform receiver,Vector3 centre,float radius)
        {
            if(!material)material=CreateUnlit();
            if(!material)return false;
            if(!disc)disc=Disc(material.shader.name=="Sprites/Default");
            if(!lens)
            {
                var obj=new GameObject("VCS / rifle image"){hideFlags=HideFlags.DontSave};
                obj.layer=receiver.gameObject.layer;
                obj.AddComponent<MeshFilter>().sharedMesh=disc;
                lens=obj.AddComponent<MeshRenderer>();lens.enabled=false;
                lens.sharedMaterial=material;lens.shadowCastingMode=ShadowCastingMode.Off;
                lens.receiveShadows=false;lens.motionVectorGenerationMode=MotionVectorGenerationMode.ForceNoMotion;
                lens.lightProbeUsage=LightProbeUsage.Off;lens.reflectionProbeUsage=ReflectionProbeUsage.Off;
            }
            var glass=lens.transform;
            if(glass.parent!=receiver)glass.SetParent(receiver,false);
            glass.localPosition=centre;glass.localScale=new Vector3(radius,radius,1);
            // Counter-roll the lens so the magnified horizon always follows
            // the main eye, even during the rifle's small recoil animation.
            glass.localRotation=Quaternion.Inverse(receiver.rotation)*main.transform.rotation;
            return true;
        }
        static bool Prepare()
        {
            if(!eye)
            {
                var obj=new GameObject("VCS / rifle camera"){hideFlags=HideFlags.DontSave};
                eye=obj.AddComponent<Camera>();eye.enabled=false;
                eye.clearFlags=CameraClearFlags.Skybox;
                eye.allowMSAA=false;eye.useOcclusionCulling=true;
                var urp=eye.GetUniversalAdditionalCameraData();
                urp.renderShadows=urp.renderPostProcessing=urp.requiresColorTexture=urp.requiresDepthTexture=false;
            }
            // Bucket by visible diameter, with a little supersampling. Keep
            // the buffer across recoil and variable sniper magnification.
            int size=Mathf.Clamp(Mathf.CeilToInt(Radius*Overscan*2.2f/64)*64,384,960);
            if(image&&(size>image.width+64||size<image.width-192))
            {
                eye.targetTexture=null;Object.Destroy(image);image=null;Active=false;
            }
            if(!image)
            {
                // Preserve highlights before the primary eye's tonemap. An
                // RGB target also makes sky samples opaque on the sprite path.
                var format=RenderTextureFormat.ARGB32;
                if((main.allowHDR||material.shader.name=="Sprites/Default")&&
                    SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RGB111110Float))
                    format=RenderTextureFormat.RGB111110Float;
                else if(main.allowHDR&&SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.DefaultHDR))
                    format=RenderTextureFormat.DefaultHDR;
                image=new RenderTexture(size,size,24,format){
                    name="VCS / rifle picture",hideFlags=HideFlags.DontSave,filterMode=FilterMode.Bilinear,
                    wrapMode=TextureWrapMode.Clamp,useMipMap=false,autoGenerateMips=false};
            }
            if(!image.IsCreated())
            {
                if(!image.Create())return false;
                Active=false;
            }
            if(eye.targetTexture!=image)
            {
                eye.targetTexture=image;eye.aspect=1;
                eye.allowHDR=image.format!=RenderTextureFormat.ARGB32;
                if(material.HasProperty("_BaseMap"))material.SetTexture("_BaseMap",image);
                else material.mainTexture=image;
            }
            lens.enabled=Active;
            return true;
        }

        static bool Measure()
        {
            var p=main.WorldToScreenPoint(lens.transform.position);
            Radius=0;
            if(p.z<=main.nearClipPlane)return false;
            var m=main.projectionMatrix;
            float w=Screen.width*.5f,h=Screen.height*.5f;
            float fx=w*m.m00,fy=h*m.m11;
            if(fx<=0||fy<=0)return false;
            Radius=fy*lens.transform.lossyScale.y/p.z;
            Center=new Vector2(p.x,Screen.height-p.y);
            Focal=Screen.height*BaseFocal*VcsKit.Magnification;
            origin=new Vector2(w*(1-m.m02),h*(1+m.m12));
            scale=new Vector2(Focal/fx,Focal/fy);
            return Radius>1&&Center.x>-Radius&&Center.x<Screen.width+Radius&&
                Center.y>-Radius&&Center.y<Screen.height+Radius;
        }

        static void Aim()
        {
            eye.transform.SetPositionAndRotation(main.transform.position,main.transform.rotation);
            eye.fieldOfView=2*Mathf.Atan(Radius*Overscan/Focal)*Mathf.Rad2Deg;
        }
        internal static void Update(Camera camera,Transform receiver,Vector3 localCentre,float localRadius)
        {
            if(Unavailable||!VcsKit.Picture||VcsKit.TopDot||!camera||!camera.isActiveAndEnabled||
                !receiver||!receiver.gameObject.activeInHierarchy||localRadius<=0||camera.orthographic||
                VcsVehicle.Active||GameManager.IsHeadless||SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)
            {Stow();return;}
            try
            {
                Restore();
                main=camera;requested=Time.frameCount;
                if(camera.stereoEnabled||GraphicsSettings.currentRenderPipeline is not UniversalRenderPipelineAsset||
                    !Attach(receiver,localCentre,localRadius))
                {Fail("unsupported lens renderer");return;}
                if(!Measure()){Stow();return;}
                if(!Prepare()){Fail("could not create the lens target");return;}
                if(!subscribed)
                {
                    RenderPipelineManager.beginCameraRendering+=Before;
                    RenderPipelineManager.endCameraRendering+=After;
                    subscribed=true;
                }
                if(pending>=0&&requested-pending>4){Fail("lens camera missed its render");return;}

                // Refresh a steady sight at 30 Hz for moving targets. Aim,
                // travel, kick and zoom always get the current scene.
                if(Active&&Time.unscaledTime<nextFrame&&Vcs.Kick<=0&&Vcs.Travel<=0&&
                    Vcs.Yaw==steering.x&&Vcs.Pitch==steering.y&&Focal==renderedFocal&&
                    Mathf.Abs(Radius-renderedRadius)<.35f&&
                    (main.transform.position-position).sqrMagnitude<.000025f&&
                    (main.transform.forward-direction).sqrMagnitude*Focal*Focal<.25f)return;

                var background=main.backgroundColor;background.a=1;
                eye.depth=main.depth-8;eye.backgroundColor=background;
                eye.nearClipPlane=main.nearClipPlane;
                eye.farClipPlane=Mathf.Clamp(main.farClipPlane,1000,16000);
                eye.cullingMask=main.cullingMask&~(1<<5); // omit UI
                Aim();
                if(pending<0)pending=requested;
                eye.enabled=true;
            }
            catch(System.Exception e){Fail(e.Message);}
        }

        // Hide only the first-person assembly and its owner, and only for
        // this camera. The weapon and the player share world layers.
        static void Hide(Transform root)
        {
            if(!root)return;
            root.GetComponentsInChildren(false,parts);
            foreach(var r in parts)
            {
                if(!r||!r.enabled||r.forceRenderingOff)continue;
                hidden.Add(r);r.forceRenderingOff=true;
            }
            parts.Clear();
        }
        static void Restore()
        {
            foreach(var r in hidden)if(r)r.forceRenderingOff=false;
            hidden.Clear();
        }
        static void Before(ScriptableRenderContext context,Camera rendered)
        {
            if(rendered==main)
            {
                Restore();
                if(requested!=Time.frameCount)Stow();
                return;
            }
            if(rendered!=eye||!main||!lens)return;
            try
            {
                // The native camera state can settle after the hands update.
                // Match that final pose, including leaning and recoil.
                if(!Measure()){Radius=0;return;}
                Aim();
                var receiver=lens.transform.parent;
                if(!receiver){Radius=0;return;}
                Hide(receiver.parent&&receiver.parent!=main.transform?receiver.parent:receiver);
                if(VcsShotFX.Visible)Hide(main.transform.Find("VCS / muzzle flash"));
                var s=VcsLink.Local;
                if(s&&(uint)VcsLink.Index<s.Members.Length&&s.Members[VcsLink.Index]?.Part!=null)
                    Hide(s.Members[VcsLink.Index].Part.transform);
            }
            catch(System.Exception e){Fail(e.Message);}
        }
        static void After(ScriptableRenderContext context,Camera rendered)
        {
            if(rendered!=eye)return;
            Restore();
            eye.enabled=false;pending=-1;
            if(!lens||!main||!image||Radius<=1||requested!=Time.frameCount){Stow();return;}
            position=eye.transform.position;direction=eye.transform.forward;
            steering=new Vector2(Vcs.Yaw,Vcs.Pitch);
            renderedFocal=Focal;renderedRadius=Radius;nextFrame=Time.unscaledTime+1f/30;
            lens.enabled=true;Active=true;Frames++;
            VcsOpticalGlass.PictureRendered();
        }

        static void Fail(string reason)
        {
            Unavailable=true;Clear();
            Plugin.Log?.LogWarning("BattleSpace rifle optic using full-screen fallback: "+reason);
        }
        internal static void Stow()
        {
            if(requested<0&&!subscribed)return;
            Restore();
            requested=pending=-1;Active=false;main=null;
            Center=default;Radius=Focal=0;
            if(subscribed)
            {
                RenderPipelineManager.beginCameraRendering-=Before;
                RenderPipelineManager.endCameraRendering-=After;
                subscribed=false;
            }
            if(lens)lens.enabled=false;
            if(eye){eye.enabled=false;eye.targetTexture=null;}
            if(image&&image.IsCreated())image.Release();
        }
        internal static void Clear()
        {
            Stow();
            if(eye)Object.Destroy(eye.gameObject);
            if(lens)Object.Destroy(lens.gameObject);
            if(image)Object.Destroy(image);
            if(material)Object.Destroy(material);
            if(disc)Object.Destroy(disc);
            eye=null;lens=null;image=null;material=null;disc=null;
        }
    }
}
