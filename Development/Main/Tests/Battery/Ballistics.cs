using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using BepInEx.Bootstrap;
using HarmonyLib;
using Newtonsoft.Json;
using NOInfantry.Squads;
using UnityEngine;
using UnityEngine.Rendering;

// Only present in the -Ballistics build. Observe the normal four-pad firing
// test without substituting a gun, input vector, projectile or virtual muzzle.
[BepInPlugin("leo.vcs.ballistics","Battery muzzle witness","1.0.0")]
[BepInDependency("leo.vcs.battery")]
[DefaultExecutionOrder(8402)]
public sealed class BatteryBallistics:BaseUnityPlugin
{
    Harmony hooks;
    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        hooks=new Harmony("leo.vcs.ballistics");
        VcsPeerTest.ObserveFire(hooks);
    }
    void LateUpdate(){VcsPeerTest.FlashSample();}
    void OnDestroy(){VcsPeerTest.ResetWitness();hooks?.UnpatchSelf();}
    public Dictionary<string,object> AgenticState()=>VcsPeerTest.FireReport();
}

public sealed partial class VcsPeerTest
{
    sealed class FirePad
    {
        internal readonly int Id;
        internal readonly int InitialBright;
        internal int Calls,Traces,WithTracer,Checked,FlashSamples,Serial,Mask,Photos,Bright,Errors;
        internal float Ballistic,Rendered,Flash,Eye=999,Body=999,Heading,TracerTip,Scale,Width,NativeScale,Variance;
        internal int PendingBit,FirstTraceCount,LastFlash;
        internal Transform Nozzle;
        internal Vector3 Issued;
        internal string Path,Problem="";
        internal FirePad(int id){Id=id;InitialBright=VcsShotFX.BrightTracers;}
        internal bool Sound=>Errors==0&&Traces>0&&Checked==Traces&&Calls==Traces&&
            Ballistic<.0031f&&Rendered<=.0601f&&Heading<.3f&&Eye>.65f&&Body>.30f;
        internal bool Lights=>WithTracer>0&&WithTracer==Traces&&Bright==WithTracer&&TracerTip<=.006f&&
            Scale>0&&Width>0&&Variance<.00001f&&Mathf.Abs(Scale-NativeScale)<.00001f&&
            Mathf.Abs(Width-.45f*NativeScale)<.00001f;
        internal bool Flame=>FlashSamples>0&&Flash<=.0601f;
    }
    static readonly string[] padName={"","HMG","Para-AA","PIVADS","Twin-23"};
    readonly FirePad[] results=new FirePad[5];
    FirePad witness;
    Camera side;
    Matrix4x4 priorView;
    int sideFrame;
    bool restoredSide;
    bool FourSizes
    {
        get
        {
            var a=results[1];var b=results[2];var c=results[3];var d=results[4];
            if(a==null||b==null||c==null||d==null)return false;
            return a.Width>0&&a.Width<c.Width&&c.Width<b.Width&&Mathf.Abs(b.Width-d.Width)<.00001f&&
                a.Scale>0&&a.Scale<c.Scale&&c.Scale<b.Scale&&Mathf.Abs(b.Scale-d.Scale)<.00001f;
        }
    }
    internal static Dictionary<string,object> FireReport()
    {
        var q=running;
        if(!q||q.witness==null)return new Dictionary<string,object>{{"pad",0}};
        var p=q.witness;
        return new Dictionary<string,object>{
            {"pad",p.Id},{"calls",p.Calls},{"traces",p.Traces},{"measured",p.Checked},
            {"error",p.Ballistic},{"visual",p.Rendered},{"axis",p.Heading},{"eye",p.Eye},{"body",p.Body},
            {"originOk",p.Sound},{"tracers",p.WithTracer},{"bright",p.Bright},{"tracerError",p.TracerTip},
            {"tracerOk",p.Lights},{"scale",p.Scale},{"width",p.Width},{"nativeScale",p.NativeScale},
            {"flashes",p.FlashSamples},{"flashError",p.Flash},{"flashOk",p.Flame},{"bursts",p.Mask},
            {"photos",p.Photos},{"sideRestored",q.restoredSide&&!q.side},
            {"sizes",q.FourSizes},{"errors",p.Errors},{"reason",p.Problem}
        };
    }

    internal static void ObserveFire(Harmony h)
    {
        var type=typeof(VcsPeerTest);
        h.Patch(AccessTools.Method(typeof(BulletSim),nameof(BulletSim.AddBullet)),
            prefix:new HarmonyMethod(type,nameof(RequestedRound)){priority=Priority.Last},
            postfix:new HarmonyMethod(type,nameof(EndRound)));
        h.Patch(AccessTools.Method(typeof(BulletSim.Bullet),"TrajectoryTrace"),
            prefix:new HarmonyMethod(type,nameof(NativeTrajectory)){priority=Priority.Last});
        h.Patch(AccessTools.Method(typeof(VcsHud),"Draw"),prefix:new HarmonyMethod(type,nameof(ShowSight)));
        RenderPipelineManager.beginCameraRendering+=BeginSide;
        RenderPipelineManager.endCameraRendering+=AfterSide;
    }
    internal static void ResetWitness()
    {
        RenderPipelineManager.beginCameraRendering-=BeginSide;
        RenderPipelineManager.endCameraRendering-=AfterSide;
        if(running)running.RestoreView();
    }
    void Fault(Exception ex)
    {
        if(witness==null)return;
        if(witness.Errors++==0){witness.Problem=ex.GetBaseException().Message;Logger.LogError(ex);}
    }
    bool Sampling=>profile>0&&profile<=4&&station&&Controlling&&weapon&&VcsDirectLoad.Station;
    FirePad CurrentPad()
    {
        if(witness!=null&&witness.Id==profile)return witness;
        restoredSide=false;
        return results[profile]=witness=new FirePad(profile);
    }
    static void RequestedRound(BulletSim __instance,Transform __0)
    {
        var q=running;
        if(!q||!q.Sampling||!__0)return;
        try
        {
            if(F.Get<Gun>(__instance,"gun")!=q.weapon||F.Get<bool>(__instance,"visualOnly"))return;
            var p=q.CurrentPad();
            p.Calls++;p.Nozzle=__0;p.Issued=__0.position;
        }
        catch(Exception ex){q.Fault(ex);}
    }
    static void EndRound(Transform __0)
    {
        var q=running;if(q&&q.witness!=null&&q.witness.Nozzle==__0)q.witness.Nozzle=null;
    }
    static void NativeTrajectory(BulletSim.Bullet __instance,Transform __0,Unit __2,float __4,bool __5)
    {
        // Initial native integration receives a Transform. Continuation ticks
        // supply null. Measure before the game advances by velocity * dt.
        var q=running;var p=q?q.witness:null;
        if(p==null||__5||!__0||p.Nozzle!=__0||!q.Sampling)return;
        try
        {
            Unit source=q.field?q.field.Vehicle:q.team.Vehicle;
            if(__2!=source)return;
            p.Traces++;
            if(p.Traces>1)p.Variance=Mathf.Max(p.Variance,Mathf.Abs(p.NativeScale-__4));
            p.NativeScale=__4;
            var eye=VcsView.Camera.transform.position;
            var start=__0.position;
            var drive=VcsMotor.Driver(q.gunner);
            // The portable lease counts in the firing prefix. The field
            // station counts once the entire native SpawnBullet returns.
            int serial=drive.Shots+(q.Portable?0:1);
            if(!VcsBore.Solution(q.gunner,serial,out var physical,out var axis)||
               !VcsBore.Visual(q.gunner,serial,out var visible,out _))
                throw new InvalidOperationException("Live gun had no paired bore solution");
            p.Ballistic=Mathf.Max(p.Ballistic,Mathf.Max((p.Issued-start).magnitude,(start-physical).magnitude));
            p.Rendered=Mathf.Max(p.Rendered,(start-visible).magnitude);
            p.Heading=Mathf.Max(p.Heading,Vector3.Angle(__0.forward,axis));
            p.Eye=Mathf.Min(p.Eye,(eye-start).magnitude);
            p.Body=Mathf.Min(p.Body,Vector3.Distance(start,q.gunner.Hitbox.bounds.ClosestPoint(start)));
            p.Serial=serial;
            if(__instance.tracer&&__instance.tracer.gameObject.activeInHierarchy)
            {
                p.WithTracer++;
                p.TracerTip=Mathf.Max(p.TracerTip,(__instance.tracer.transform.position-start).magnitude);
            }
            p.Checked++;
            if(p.Checked==1||p.Checked==p.FirstTraceCount+1||!p.Sound)
                q.Logger.LogInfo($"Pad {p.Id} live trajectory {p.Checked} origin {start:F3}, bore {visible:F3}, eye {p.Eye:F3}m, body clearance {p.Body:F3}m, start error {p.Ballistic:F5}m, visual error {p.Rendered:F4}m, axis {p.Heading:F3} degrees.");
        }
        catch(Exception ex){q.Fault(ex);}
    }

    internal static void FlashSample()
    {
        var q=running;
        if(!q)return;
        try
        {
            if(q.side&&q.sideFrame!=Time.frameCount)q.RestoreView();
            if(q.Sampling)q.SampleEffects(q.CurrentPad());
        }
        catch(Exception ex){q.RestoreView();q.Fault(ex);}
    }
    void SampleEffects(FirePad p)
    {
        if(p.Path!=null&&File.Exists(p.Path+".png")&&File.Exists(p.Path+".json"))
        {p.Photos|=p.PendingBit;p.Path=null;}
        p.Bright=Mathf.Max(p.Bright,VcsShotFX.BrightTracers-p.InitialBright);
        if(!cycled)p.FirstTraceCount=p.Traces;
        if(!VcsShotFX.StationVisible||p.Serial==0||p.LastFlash==p.Serial||
           !VcsBore.Visual(gunner,p.Serial,out var tip,out var direction))return;
        p.LastFlash=p.Serial;
        var flash=VcsShotFX.FlashPosition;
        p.FlashSamples++;
        p.Flash=Mathf.Max(p.Flash,Vector3.Distance(flash,tip));
        p.Width=VcsShotFX.TracerWidth;p.Scale=VcsShotFX.TracerScale;
        int bit=cycled?2:1;
        if((p.Mask&bit)!=0||bit==2&&p.Traces<=p.FirstTraceCount)return;
        p.Mask|=bit;
        Logger.LogInfo($"Pad {profile} burst {bit}: visible tip {tip:F4}, flame {flash:F4}, maximum flash error {p.Flash:F4}m, core width {p.Width:F5}m, visual scale {p.Scale:F3}, native size {p.NativeScale:F3}.");
        if(bit==2)SideView(tip,direction);
        p.PendingBit=bit;
        p.Path=FirePicture("0"+profile+"-"+padName[profile]+(bit==1?"-Gunner-Flash":"-Side-Flash"));
    }

    // Only the second burst receives an alternate view matrix for one drawn
    // frame. Keep the actual camera, muzzle, controls and transforms untouched.
    // The test can therefore catch a flash parented incorrectly to the eye.
    int overlayFrame=-1;
    bool installedView,priorCustom,sawSide;
    Matrix4x4 reviewView;
    static bool ShowSight()=>!running||Time.frameCount!=running.overlayFrame;
    void SideView(Vector3 tip,Vector3 forward)
    {
        var cam=VcsView.Camera;
        var axis=Quaternion.LookRotation(forward,Vector3.up);
        var target=tip-forward*.31f;
        var position=target+axis*new Vector3(-1.28f,.22f,-.78f);
        var rot=Quaternion.LookRotation(target-position,Vector3.up);
        reviewView=Matrix4x4.Scale(new Vector3(1,1,-1))*Matrix4x4.TRS(position,rot,Vector3.one).inverse;
        overlayFrame=sideFrame=Time.frameCount;side=cam;installedView=false;
    }
    static bool SameMatrix(Matrix4x4 a,Matrix4x4 b)
    {
        for(int i=0;i<16;i++)if(Mathf.Abs(a[i]-b[i])>.0001f)return false;
        return true;
    }
    static void BeginSide(ScriptableRenderContext _,Camera camera)
    {
        var q=running;
        if(!q||!q.side||q.side!=camera||q.sideFrame!=Time.frameCount||q.installedView)return;
        q.priorView=camera.worldToCameraMatrix;
        camera.ResetWorldToCameraMatrix();
        q.priorCustom=!SameMatrix(q.priorView,camera.worldToCameraMatrix);
        camera.worldToCameraMatrix=q.reviewView;
        q.installedView=true;
        q.sawSide=SameMatrix(q.reviewView,camera.worldToCameraMatrix);
    }
    static void AfterSide(ScriptableRenderContext _,Camera camera)
    {
        var q=running;
        if(q&&q.side&&q.side==camera)q.RestoreView();
    }
    void RestoreView()
    {
        if(!side)return;
        if(installedView)
        {
            if(priorCustom)side.worldToCameraMatrix=priorView;
            else side.ResetWorldToCameraMatrix();
            restoredSide=sawSide&&SameMatrix(priorView,side.worldToCameraMatrix)&&sideFrame==Time.frameCount;
        }
        installedView=false;side=null;
    }
    static string FirePicture(string name)
    {
        var host=Chainloader.PluginInfos["com.baanish.nuclearoption.agenticframework"].Instance;
        var type=host.GetType();
        var run=(string)AccessTools.Field(type,"runDir").GetValue(host);
        var trace=AccessTools.Field(type,"trace").GetValue(host);
        var sample=(Action<JsonTextWriter,Dictionary<string,string>>)AccessTools.Field(type,"writeSample").GetValue(host);
        Action<JsonTextWriter> read=w=>sample(w,null);
        var args=new Dictionary<string,string>{{"name",name},{"hide_chat","true"}};
        var reply=(Dictionary<string,object>)AccessTools.Method("NoAgenticFramework.Act:Screenshot")
            .Invoke(null,new object[]{args,host,run,trace,read});
        if(!reply.TryGetValue("accepted",out var ok)||!true.Equals(ok))
            throw new InvalidOperationException("Framework rejected flash capture");
        return Path.Combine(run,"shots",name);
    }
}
