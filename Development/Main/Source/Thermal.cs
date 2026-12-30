using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.Rendering.RenderGraphModule;
using Object=UnityEngine.Object;

namespace NOInfantry.Squads
{
    // One scoped pass on the gunner camera. Uses the world's existing opaque
    // depth and scene color. No additional camera, material swaps or changes
    // to the simulation, targeting list, sensors or other players.
    internal static partial class VcsThermal
    {
        internal const CursorFlags Flag=(CursorFlags)(1<<28);
        internal static bool Equipped=>VcsDirectLoad.Station&&VcsDirectLoad.Kind==2&&
            VcsKit.Slot==2&&!VcsVehicle.Active&&!VcsDirectLoad.Active&&VcsLink.Local;
        internal static bool Active=>Equipped&&Vcs.Aim>.78f&&!VcsView.Blocked&&!Vcs.Roster;
        internal static bool Pointer{get;private set;}
        internal static int Frames{get;private set;}
        internal static int Zoom{get;private set;}=4;
        internal static float Gain{get;private set;}=1.1f;
        internal static bool White{get;private set;}=true;
        static bool lines=true,unavailable;
        static float nextRefresh,glowUntil;
        static int held=-1;
        static Shader shader;
        static Material sensor;
        static readonly Material[] body=new Material[4];
        static readonly int HeatId=Shader.PropertyToID("_VcsVisibleHeat"),GainId=Shader.PropertyToID("_VcsGain");
        static readonly int OpticsId=Shader.PropertyToID("_VcsOptics");
        static Sensor pass;
        internal static bool Available=>!unavailable;
        static Unit scannedFrom;
        static bool Load()
        {
            if(unavailable)return false;
            if(sensor&&shader)return true;
            AssetBundle bundle=null;
            try
            {
                if(!shader)
                {
                    using var stream=typeof(VcsThermal).Assembly.GetManifestResourceStream("VCS.Optics");
                    using var memory=new MemoryStream();
                    stream.CopyTo(memory);
                    bundle=AssetBundle.LoadFromMemory(memory.ToArray());
                    shader=bundle?bundle.LoadAsset<Shader>("Assets/Thermal.shader"):null;
                }
                if(!shader||!shader.isSupported||shader.passCount<2)throw new NotSupportedException("Phosphor shader unavailable");
                sensor=new Material(shader){hideFlags=HideFlags.HideAndDontSave};
                for(int i=0;i<body.Length;i++)
                {
                    var mat=new Material(shader){hideFlags=HideFlags.HideAndDontSave};
                    mat.SetFloat("_BodyHeat",i switch {0=>.33f,1=>.53f,2=>.72f,_=>.82f});
                    body[i]=mat;
                }
                pass??=new Sensor();
                return true;
            }
            catch(Exception e)
            {
                unavailable=true;
                Debug.LogWarning("VCS / optic using day channel. "+e.Message);
                return false;
            }
            finally{if(bundle)bundle.Unload(false);}
        }

        internal static void Cursor()
        {
            bool want=!VcsCommand.Busy&&Active&&(Input.GetMouseButton(1)||VcsPad.Aim)&&
                (Input.GetKey(KeyCode.LeftAlt)||Input.GetKey(KeyCode.RightAlt));
            if(want==Pointer)return;
            Pointer=want;
            CursorManager.SetFlag(Flag,Pointer);
        }
        internal static void Clear()
        {
            if(Pointer){Pointer=false;CursorManager.SetFlag(Flag,false);}
            scannedFrom=null;nextRefresh=0;visible.Clear();targets.Clear();meshes.Clear();
            Zoom=4;Gain=1.1f;White=lines=true;glowUntil=0;held=-1;
        }
        internal static void Controls(int step)
        {
            if(!Active)return;
            int k=step<0?0:step>0?1:Input.GetKeyDown(KeyCode.P)?2:
                Input.GetKeyDown(KeyCode.Equals)?3:Input.GetKeyDown(KeyCode.Minus)?4:
                Input.GetKeyDown(KeyCode.Backslash)?5:-1;
            if(Pointer&&Input.GetMouseButtonDown(0))k=Hover();
            if(k<0)return;
            switch(k)
            {
                case 0:Zoom=Mathf.Min(8,Zoom*2);break;
                case 1:Zoom=Mathf.Max(2,Zoom/2);break;
                case 2:White=!White;break;
                case 3:Gain=Mathf.Min(1.7f,Gain+.15f);break;
                case 4:Gain=Mathf.Max(.65f,Gain-.15f);break;
                case 5:lines=!lines;break;
            }
            held=k;glowUntil=Time.unscaledTime+.165f;
            VcsSoundPack.Play("OpticStep",Recording.Buckle,.47f,k<3?-.15f:.15f,.96f);
        }

        readonly struct HeatPart
        {
            internal readonly Renderer Shape;
            internal readonly int Count,Level;
            internal readonly Mesh Mesh;
            internal HeatPart(Renderer r,Mesh mesh,int level){Shape=r;Mesh=mesh;Count=mesh.subMeshCount;Level=level;}
            // The core can replace a skinned LOD while a thermal observation
            // is cached. Never submit the old layout on a different skin.
            internal bool Valid=>Drawn(Shape)&&Mesh&&Shape.isVisible&&
                (Shape is SkinnedMeshRenderer skin?VcsRigGuard.Ready(skin,Mesh):
                    Shape.TryGetComponent<MeshFilter>(out var mf)&&mf.sharedMesh==Mesh);
        }
        static readonly List<HeatPart> visible=new(256);
        static readonly List<Renderer> meshes=new(128);
        static readonly HashSet<Renderer> targets=new();
        static readonly Plane[] frustum=new Plane[6];
        static Vector3 lastAim;
        static int lastZoom;
        static bool Drawn(Renderer r)=>r&&r.enabled&&!r.forceRenderingOff&&r.gameObject.activeInHierarchy&&
            r.shadowCastingMode!=ShadowCastingMode.ShadowsOnly;
        static void Scan(Camera cam,bool vehicle)
        {
            var t=cam.transform;
            var s=VcsLink.Local;
            Unit user=vehicle?VcsVehicle.Local:s?s.Vehicle:null;
            int scale=vehicle?Mathf.RoundToInt(VcsVehicle.OpticZoom):VcsScout.Infrared?VcsScout.Power:Zoom;
            if(user&&user==scannedFrom&&Time.unscaledTime<nextRefresh&&lastZoom==scale&&Vector3.Dot(lastAim,t.forward)>.999f)return;
            nextRefresh=Time.unscaledTime+.105f;lastAim=t.forward;lastZoom=scale;scannedFrom=user;
            visible.Clear();targets.Clear();
            if(!user||(!vehicle&&(uint)VcsLink.Index>=s.Members.Length))return;
            var own=vehicle?null:FieldOperators.For(s.Members[VcsLink.Index])?.Field;
            var units=UnitRegistry.allUnits;
            if(units==null)return;
            GeometryUtility.CalculateFrustumPlanes(cam,frustum);
            var from=t.position;
            float limit=Mathf.Cos(Mathf.Clamp(cam.fieldOfView*.58f*Mathf.Max(1f,cam.aspect)+3f,2,85)*Mathf.Deg2Rad);
            for(int i=units.Count-1;i>=0&&visible.Count<1600;i--)
            {
                var u=units[i];
                if(!u||u==user||s&&u==s.Vehicle||own&&u==own.Vehicle||!(u is GroundVehicle||u is Aircraft||u is PilotDismounted))continue;
                var pos=u.transform.position;
                var d=pos-from;
                float sq=d.sqrMagnitude;
                if(sq>cam.farClipPlane*cam.farClipPlane||sq<.5f||Vector3.Dot(d,lastAim)+15f<limit*Mathf.Sqrt(sq))continue;
                if(VcsGrenades.HasSmoke&&VcsGrenades.Blocked(from,pos))continue;
                int level=u.disabled?0:u is PilotDismounted?2:u.HasIRSignature()?2:1;
                u.GetComponentsInChildren<Renderer>(false,meshes);
                for(int j=0;j<meshes.Count;j++)
                {
                    var r=meshes[j];
                    if(!Drawn(r)||!(r is MeshRenderer||r is SkinnedMeshRenderer)||
                        (cam.cullingMask&(1<<r.gameObject.layer))==0||!GeometryUtility.TestPlanesAABB(frustum,r.bounds)||
                        !targets.Add(r))continue;
                    Mesh mesh=r is SkinnedMeshRenderer skin?skin.sharedMesh:
                        r.TryGetComponent<MeshFilter>(out var mf)?mf.sharedMesh:null;
                    if(!mesh||mesh.subMeshCount<1)continue;
                    var material=r.sharedMaterial;
                    if(!material||material.renderQueue>2500)continue;
                    visible.Add(new HeatPart(r,mesh,r is SkinnedMeshRenderer&&level>0?3:level));
                }
            }
            meshes.Clear();
        }
        internal static void Begin(Camera cam)=>RenderChannel(cam,VcsVehicle.Active&&VcsVehicle.SensorThermal);
        internal static void Cab(Camera cam)=>RenderChannel(cam,true);
        static void RenderChannel(Camera cam,bool vehicle)
        {
            if(!(Active||vehicle||VcsScout.Infrared)||!cam||!cam.TryGetComponent<UniversalAdditionalCameraData>(out var data)||
                data.scriptableRenderer==null||!Load())return;
            Scan(cam,vehicle);
            var tuning=vehicle?VcsVehicle.OpticGeneration switch
            {
                1=>new Vector4(640,.45f,.072f,0),
                2=>new Vector4(900,.23f,.034f,0),
                _=>new Vector4(1440,.06f,.012f,0)
            }:VcsScout.Infrared?new Vector4(768,.34f,.052f,0):new Vector4(512,.63f,.129f,0);
            sensor.SetVector(OpticsId,tuning);
            sensor.SetVector(GainId,vehicle?new Vector4(VcsVehicle.OpticGain,VcsVehicle.OpticNoise,0,VcsVehicle.OpticWhite?0:1):
                VcsScout.Infrared?new Vector4(1f,1,0,0):new Vector4(Gain,lines?1.32f:.25f,0,White?0:1));
            data.scriptableRenderer.EnqueuePass(pass);
        }
        sealed class Sensor:ScriptableRenderPass
        {
            static readonly bool singleChannel=SupportsMask();
            static bool SupportsMask()
            {
                const UnityEngine.Experimental.Rendering.GraphicsFormat format=UnityEngine.Experimental.Rendering.GraphicsFormat.R8_UNorm;
                return SystemInfo.IsFormatSupported(format,UnityEngine.Experimental.Rendering.GraphicsFormatUsage.Render)&&
                    SystemInfo.IsFormatSupported(format,UnityEngine.Experimental.Rendering.GraphicsFormatUsage.Sample)&&
                    SystemInfo.IsFormatSupported(format,UnityEngine.Experimental.Rendering.GraphicsFormatUsage.Linear);
            }
            sealed class Emission{internal List<HeatPart> parts;}
            sealed class Display{internal TextureHandle scene,mask;}
            internal Sensor()
            {
                renderPassEvent=RenderPassEvent.BeforeRenderingPostProcessing;
                requiresIntermediateTexture=true;
            }
            public override void RecordRenderGraph(RenderGraph graph,ContextContainer frame)
            {
                var r=frame.Get<UniversalResourceData>();
                if(r.isActiveTargetBackBuffer||!sensor)return;
                var src=r.activeColorTexture;
                var depth=r.activeDepthTexture;
                if(!src.IsValid()||!depth.IsValid())return;
                var desc=graph.GetTextureDesc(src);
                desc.name="VCS / Line of sight heat";
                desc.clearBuffer=true;desc.clearColor=Color.black;
                // Thermal.shader samples only .r. Avoid an HDR color buffer for a
                // one-channel mask. Match the camera's sample count and retain
                // its original format for the composited view and MSAA fallback.
                var heatDesc=desc;
                if(desc.msaaSamples==MSAASamples.None&&singleChannel)
                    heatDesc.colorFormat=UnityEngine.Experimental.Rendering.GraphicsFormat.R8_UNorm;
                var heat=graph.CreateTexture(heatDesc);
                using(var builder=graph.AddRasterRenderPass<Emission>("VCS / Heat",out var data))
                {
                    data.parts=visible;
                    builder.SetRenderAttachment(heat,0,AccessFlags.Write);
                    builder.SetRenderAttachmentDepth(depth,AccessFlags.Read);
                    builder.SetRenderFunc((Emission d,RasterGraphContext ctx)=>{
                        for(int i=0;i<d.parts.Count;i++)
                        {
                            var v=d.parts[i];
                            if(!v.Valid)continue;
                            for(int sub=0;sub<v.Count;sub++)ctx.cmd.DrawRenderer(v.Shape,body[v.Level],sub,0);
                        }
                    });
                }
                desc.name="VCS / thermal sensor";desc.clearBuffer=false;
                var output=graph.CreateTexture(desc);
                using(var builder=graph.AddRasterRenderPass<Display>("VCS / Sight",out var data))
                {
                    data.scene=src;data.mask=heat;
                    builder.UseTexture(src,AccessFlags.Read);
                    builder.UseTexture(heat,AccessFlags.Read);
                    builder.SetRenderAttachment(output,0,AccessFlags.Write);
                    builder.AllowGlobalStateModification(true);
                    builder.SetRenderFunc((Display d,RasterGraphContext ctx)=>{
                        ctx.cmd.SetGlobalTexture(HeatId,d.mask);
                        RTHandle original=d.scene;
                        Blitter.BlitTexture(ctx.cmd,original,new Vector4(1,1,0,0),sensor,1);
                    });
                }
                // The game stacks other views on the main camera. Keep its
                // original target alive for any following overlay camera.
                using(var builder=graph.AddRasterRenderPass<Display>("VCS / Present sight",out var data))
                {
                    data.scene=output;
                    builder.UseTexture(output,AccessFlags.Read);
                    builder.SetRenderAttachment(src,0,AccessFlags.Write);
                    builder.AllowPassCulling(false);
                    builder.SetRenderFunc((Display d,RasterGraphContext ctx)=>{
                        RTHandle image=d.scene;
                        Blitter.BlitTexture(ctx.cmd,image,new Vector4(1,1,0,0),0f,false);
                        Frames++;
                    });
                }
            }
        }
    }
}
