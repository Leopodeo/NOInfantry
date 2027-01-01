using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace NOInfantry.Squads
{
    internal static partial class VcsScout
    {
        static bool chartCaptured,chartLinked;
        static int releaseFrame=-1;
        static ChartPass chartPass;
        internal static bool ChartVideo=>Open&&(Video||VcsFpv.Live(observer));
        static bool OnChart=>DynamicMap.mapMaximized&&ChartVideo&&observer==VcsLink.Local&&
            !VcsDeath.Blocked&&!VcsView.InMenu&&!VcsCommand.Busy&&Application.isFocused&&Time.timeScale>0;
        internal static bool ChartPointer=>Input.GetKey(KeyCode.LeftAlt)||Input.GetKey(KeyCode.RightAlt);
        // Ignore pointer displacement as the game moves the cursor back to centre.
        internal static bool MouseOnMap=>releaseFrame==Time.frameCount||DynamicMap.mapMaximized&&
            (ChartPointer||!chartCaptured||Input.GetKeyUp(KeyCode.LeftAlt)||Input.GetKeyUp(KeyCode.RightAlt));

        internal static bool MapCommands(Squad s)
        {
            if(!Open||!DynamicMap.mapMaximized)return false;
            if(!Application.isFocused||VcsView.InMenu||Time.timeScale<=0||VcsDeath.Blocked)return true;
            if(!ChartVideo)
            {
                if(VcsKit.DronePressed||VcsPad.Back)Close(true);
                return true;
            }
            // Same receiver, flight integrator and lease-checked network commands as full screen.
            Commands(s);
            return true;
        }

        // Do not change the game's Map flag or its global ForceHidden override. A menu,
        // chat, loss of focus or Alt gives control immediately back to the game.
        [HarmonyPrefix,HarmonyPatch(typeof(CursorManager),"set_Visible")]
        static void ChartCursor(ref bool __0)
        {
            if(__0&&chartCaptured&&CursorManager.GetFlags()==CursorFlags.Map)__0=false;
        }

        [HarmonyPrefix,HarmonyPriority(Priority.First+260),HarmonyPatch(typeof(DynamicMap),"MapControls")]
        static bool ChartMapInput(ref bool ___isDragging)
        {
            if(!OnChart||ChartPointer)return true;
            ___isDragging=false;
            return false;
        }
        [HarmonyPrefix,HarmonyPriority(Priority.First+260),HarmonyPatch(typeof(DynamicMap),"SelectFromMap")]
        static bool ChartSelect()=>!OnChart||ChartPointer;

        static void CaptureChart(bool capture)
        {
            if(capture==chartCaptured)return;
            chartCaptured=capture;
            releaseFrame=Time.frameCount;
            CursorManager.Refresh();
        }
        static void UpdateChart()
        {
            if(!OnChart){CloseChart();return;}
            CaptureChart(!ChartPointer);
            if(chartLinked)return;
            chartPass??=new ChartPass();
            RenderPipelineManager.beginCameraRendering+=OnChartCamera;
            chartLinked=true;
        }
        static void CloseChart()
        {
            CaptureChart(false);
            if(!chartLinked)return;
            chartLinked=false;
            RenderPipelineManager.beginCameraRendering-=OnChartCamera;
            chartPass?.Dispose();
        }
        static void OnChartCamera(ScriptableRenderContext context,Camera rendered)
        {
            if(!chartLinked||!rendered||rendered!=VcsView.Camera||!OnChart||
                !rendered.TryGetComponent<UniversalAdditionalCameraData>(out var data)||data.scriptableRenderer==null)return;
            if(chartPass.Prepare(rendered))data.scriptableRenderer.EnqueuePass(chartPass);
        }
        internal static Texture ChartPicture=>chartLinked?chartPass?.Live:null;

        // Reuse the main camera's rendered drone image after the thermal pass.
        // No second culling pass, camera, scene render or CPU readback.
        sealed class ChartPass:ScriptableRenderPass
        {
            sealed class Capture {internal TextureHandle Source;internal ChartPass Owner;}
            RTHandle frame;
            int sampled=-10;
            bool failed;
            internal Texture Live=>Time.frameCount-sampled<=3?frame?.rt:null;
            internal ChartPass()
            {
                renderPassEvent=(RenderPassEvent)((int)RenderPassEvent.BeforeRenderingPostProcessing+1);
                requiresIntermediateTexture=true;
            }
            internal bool Prepare(Camera cam)
            {
                if(failed)return false;
                int width=512,height=Mathf.Clamp(Mathf.RoundToInt(width/Mathf.Max(.5f,cam.aspect)),128,512);
                if(frame!=null&&frame.rt&&frame.rt.height==height&&frame.rt.IsCreated())return true;
                Dispose();
                var texture=new RenderTexture(width,height,0,RenderTextureFormat.ARGB32)
                {
                    name="BattleSpace / drone chart monitor",hideFlags=HideFlags.DontSave,
                    filterMode=FilterMode.Bilinear,useMipMap=false,autoGenerateMips=false
                };
                if(!texture.Create()){Object.Destroy(texture);failed=true;return false;}
                frame=RTHandles.Alloc(texture,true);
                return true;
            }
            internal void Dispose()
            {
                frame?.Release();frame=null;sampled=-10;failed=false;
            }
            public override void RecordRenderGraph(RenderGraph graph,ContextContainer current)
            {
                if(frame==null||!frame.rt)return;
                var resources=current.Get<UniversalResourceData>();
                if(resources.isActiveTargetBackBuffer)return;
                var input=resources.activeColorTexture;
                if(!input.IsValid())return;
                var output=graph.ImportTexture(frame);
                using(var builder=graph.AddRasterRenderPass<Capture>("BattleSpace / drone chart monitor",out var data))
                {
                    data.Owner=this;data.Source=input;
                    builder.UseTexture(input,AccessFlags.Read);
                    builder.SetRenderAttachment(output,0,AccessFlags.Write);
                    builder.AllowPassCulling(false);
                    builder.SetRenderFunc((Capture d,RasterGraphContext ctx)=>{
                        RTHandle original=d.Source;
                        Blitter.BlitTexture(ctx.cmd,original,new Vector4(1,1,0,0),0f,true);
                        d.Owner.sampled=Time.frameCount;
                    });
                }
            }
        }
    }

    internal static partial class VcsHud
    {
        static void ScoutMapHud(Squad s)
        {
            if(!VcsScout.ChartVideo||!s||!VcsView.Camera||Event.current.type!=EventType.Repaint)return;
            var fpv=VcsFpv.Find(s);
            var recon=VcsScout.Channel;
            bool quad=fpv!=null&&fpv.Active;
            if(!quad&&recon==null)return;
            float width=Mathf.Clamp(w*.212f,250f,354f);
            float height=Mathf.Clamp(width/Mathf.Max(VcsView.Camera.aspect,.5f),84f,h*.31f);
            var view=new Rect(w-width-46,104,width,height);
            bool mouse=VcsScout.ChartPointer;
            // Keep every chart location accessible while the cursor is free.
            if(mouse&&new Rect(view.x-4,view.y-25,width+8,height+72).Contains(VcsDismount.Cursor))return;
            int remaining=Mathf.Max(0,Mathf.CeilToInt(quad?FpvSquad.Endurance-fpv.Age:
                (DroneFlight.Duration-recon.Age)/DroneFlightProfile.FuelRate(recon.CruiseSpeed)));
            float speed=quad?fpv.Velocity.magnitude:recon.CruiseSpeed;
            float alt=quad?fpv.Altitude:VcsScout.Clearance;
            float hdg=quad?fpv.Yaw:recon.Heading;
            var tint=GUI.color;
            try
            {
                Box(view.x-2,view.y-22,width+4,height+66,new Color(.018f,.03f,.027f,.94f));
                string title=quad?(fpv.Wing?"KESTREL  ":"FPV  ")+fpv.FlightId.ToString("00"):"UAS  "+recon.Id;
                Text(view.x+6,view.y-11,width-10,title+(VcsScout.Infrared?"    IR":"    DAY"),Bright,13,TextAnchor.MiddleLeft,true);
                Text(view.x+6,view.y-11,width-12,$"{remaining/60:00}:{remaining%60:00}",remaining<60?Amber:Mint,13,TextAnchor.MiddleRight,true);
                var frame=VcsScout.ChartPicture;
                if(frame)
                {
                    GUI.color=Color.white;
                    GUI.DrawTexture(view,frame);
                    VcsDatalink.ChartMarks(s.Vehicle,VcsView.Camera,view,quad?null:VcsScout.Mark);
                    var mid=view.center;
                    Box(mid.x-6,mid.y-1,12,2,Color.black);
                    Box(mid.x-5,mid.y-.5f,10,1,Color.white);
                    Box(mid.x-1,mid.y-4,2,8,Color.black);
                    Box(mid.x-.5f,mid.y-3,1,6,Color.white);
                }
                else Text(view.x,view.center.y,view.width,"Receiving video",Soft,13);
                Text(view.x,view.yMax+12,width,$"{speed*3.6f:0} km/h     {TacticalRules.Bearing(hdg):000}°     {alt:0} m AGL",Bright,13);
                Text(view.x,view.yMax+31,width,mouse?"Release Alt to steer":"Flying    /    Hold Alt for map",mouse?Amber:Mint,12);
            }
            finally{GUI.color=tint;}
        }
    }
}
