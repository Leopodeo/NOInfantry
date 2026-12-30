using System;
using HarmonyLib;
using System.Reflection.Emit;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;

// A diagnostic-only observer for an A/B run. No time, actor pose or LOD overrides.
// Count active renderer index buffers once outside the timed interval.
[BepInPlugin("leo.vcs.benchmark","Rifleman frame time comparison","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed class VcsPeerTest : BaseUnityPlugin
{
    BepInEx.Configuration.ConfigEntry<int> step;
    sealed class Observer:CameraBaseState
    {
        internal VcsPeerTest probe;
        float oldNear,oldFov;
        public override void EnterState(CameraStateManager m)
        {
            oldNear=m.mainCamera.nearClipPlane;oldFov=m.desiredFOV;
            m.mainCamera.nearClipPlane=.028f;m.cameraVelocity=Vector3.zero;
        }
        public override void LeaveState(CameraStateManager m)
        {
            if(m.mainCamera)m.mainCamera.nearClipPlane=oldNear;
            m.SetDesiredFoV(oldFov,oldFov);
        }
        public override void ChangeState(CameraStateManager m){}
        public override void FixedUpdateState(CameraStateManager m){}
        public override void UpdateState(CameraStateManager m){if(probe)probe.Frame(m);}
    }
    readonly List<float> samples=new List<float>(8192);
    readonly FrameTiming[] timing=new FrameTiming[1];
    readonly List<float> gpu=new List<float>(8192);
    readonly List<float> cpu=new List<float>(8192);
    float gpuMedian,cpuMedian,gpuP95;
    Squad[] squads;
    Aircraft parked;
    Transform soldier;
    Observer observer;
    int index,view=-1,done=-1,errors,high,head,proxy,parts,active,focused,soldiers;
    double start,previous;
    float fps,median,p95,fov;
    bool restored,ready;
    string reason="";
    static long poseTicks,poseBytes,poses,explicitSamples,steps;
    static long stamp,alloc;
    static void Begin()
    {
        stamp=System.Diagnostics.Stopwatch.GetTimestamp();
        alloc=GC.GetAllocatedBytesForCurrentThread();
    }
    static void End()
    {
        poseBytes+=GC.GetAllocatedBytesForCurrentThread()-alloc;
        poseTicks+=System.Diagnostics.Stopwatch.GetTimestamp()-stamp;
        poses++;
    }
    static void CountSample(Animation animation)
    {
        explicitSamples++;
        animation.Sample();
    }
    static IEnumerable<CodeInstruction> Count(IEnumerable<CodeInstruction> instructions)
    {
        var sample=AccessTools.Method(typeof(Animation),"Sample");
        foreach(var op in instructions)
        {
            if(op.Calls(sample)){op.opcode=OpCodes.Call;op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(CountSample));}
            yield return op;
        }
    }
    void Awake()
    {
        if(Environment.GetCommandLineArgs().Contains("-agentic"))
        {
            new Harmony("vcs.bench.pose").Patch(AccessTools.Method(typeof(SoldierAppearance),"LateUpdate"),
                new HarmonyMethod(typeof(VcsPeerTest),nameof(Begin)),new HarmonyMethod(typeof(VcsPeerTest),nameof(End)),
                new HarmonyMethod(typeof(VcsPeerTest),nameof(Count)));
            step=Config.Bind("Probe","View",0,"Range of the fixed field observer.");
        }
    }
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"view",view},{"done",done},{"ready",ready},{"reason",reason},{"frames",samples.Count},
        {"fps",fps},{"medianMs",median},{"p95Ms",p95},{"high",high},{"head",head},{"proxy",proxy},
        {"parts",parts},{"active",active},{"errors",errors},{"focus",focused},{"soldiers",soldiers},
        {"gpuMedian",gpuMedian},{"gpuP95",gpuP95},{"cpuMedian",cpuMedian},{"gpuFrames",gpu.Count},
        {"resolution",Screen.width+"x"+Screen.height},{"fov",fov},{"bias",QualitySettings.lodBias},{"restored",restored}
    };
    void LateUpdate()
    {
        if(step==null||errors!=0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try{Observe();}catch(Exception ex){errors++;reason=ex.GetBaseException().Message;Logger.LogError(ex);}
    }
    void Observe()
    {
        var cm=CameraStateManager.i;
        if(!cm||!cm.mainCamera)return;
        if(squads==null)
        {
            if(!GameManager.GetLocalPlayer<Player>(out var p)||!p||!p.HQ||!p.Aircraft||
                !p.Aircraft.IsLanded()||p.Aircraft.rb.linearVelocity.sqrMagnitude>4||cm.currentState!=cm.cockpitState)return;
            var found=Squad.Live.Where(x=>x&&x.Initialized&&x.Server&&x.Mode==SquadMode.Ground&&
                x.Spec.Key=="RIFLE_SQUAD"&&x.AliveCount==6&&SquadOwnership.CanCommand(x,p)).OrderByDescending(x=>x.transform.position.x).ToArray();
            if(found.Length!=4){reason="waiting for four squads: "+found.Length;return;}
            if((index=VcsRules.Leader(found[0]))<0)return;
            parked=p.Aircraft;squads=found;
            foreach(var s in found)
            {
                NavigationPolicy.Hold(s);
                MapOrderReceipt.Send(MapOrderReceipt.Route(MapOrderReceipt.NextId(),new[]{s},(s.transform.position+Vector3.right*350).ToGlobalPosition(),false));
            }
            observer=new Observer{probe=this};cm.SetFollowingUnit(null);cm.SwitchState(observer);
            return;
        }
        if(view==4){restored=cm.currentState==cm.cockpitState&&cm.followingUnit==parked;return;}
        if(cm.currentState!=observer)cm.SwitchState(observer);
        var m=squads[0].Members[index];
        if(!soldier)soldier=m.Part.transform.Find("Blueprinter soldier visual");
        if(!soldier){reason="Waiting for normal high-detail visual";return;}
        ready=true;
        double now=Time.realtimeSinceStartupAsDouble;
        if(view!=step.Value)
        {
            view=step.Value;start=now;samples.Clear();gpu.Clear();cpu.Clear();focused=0;previous=0;
            if(view==4){cm.SetFollowingUnit(parked);cm.SwitchState(cm.cockpitState);return;}
        }
        Frame(cm);
        if(done==view||now-start<2.0)return;
        if(previous==0)poseTicks=poseBytes=poses=explicitSamples=steps=0;
        if(previous!=0){
            foreach(var q in squads)if(q.WalkingSpeed>.2f)steps++;
            samples.Add((float)((now-previous)*1000.0));
            if(Application.isFocused)focused++;
            if(FrameTimingManager.GetLatestTimings(1,timing)>0)
            {
                if(timing[0].gpuFrameTime>0)gpu.Add((float)timing[0].gpuFrameTime);
                var main=timing[0].cpuMainThreadFrameTime-timing[0].cpuMainThreadPresentWaitTime;
                if(main>0)cpu.Add((float)main);
            }
        }
        previous=now;
        if(now-start<8.0||samples.Count<2)return;
        samples.Sort();gpu.Sort();cpu.Sort();
        gpuMedian=gpu.Count>0?gpu[gpu.Count/2]:0;
        gpuP95=gpu.Count>0?gpu[(int)((gpu.Count-1)*.95f)]:0;
        cpuMedian=cpu.Count>0?cpu[cpu.Count/2]:0;
        fps=(float)(1000.0*samples.Count/samples.Sum(d=>(double)d));
        median=samples[samples.Count/2];p95=samples[(int)((samples.Count-1)*.95f)];
        fov=cm.mainCamera.fieldOfView;
        soldiers=squads.Sum(x=>x.AliveCount);
        var levels=m.Model.LOD.GetLODs();
        high=head=proxy=parts=active=0;
        for(int i=0;i<levels.Length;i++)
        {
            var seen=new HashSet<Renderer>();
            foreach(var r in levels[i].renderers)
            {
                if(!r||!r.enabled||!r.gameObject.activeInHierarchy||!seen.Add(r))continue;
                Mesh mesh=r is SkinnedMeshRenderer sk ? sk.sharedMesh:r.GetComponent<MeshFilter>()?.sharedMesh;
                if(!mesh)continue;
                int triangles=0;
                for(int s=0;s<mesh.subMeshCount;s++)
                    if(mesh.GetTopology(s)==MeshTopology.Triangles)triangles+=(int)mesh.GetIndexCount(s)/3;
                if(i==0){high+=triangles;parts++;if(r.name=="Ibis soldier head")head+=triangles;}
                else proxy+=triangles;
                Logger.LogInfo("BENCH_MESH view="+view+" LOD="+i+" name="+r.name+" mesh="+mesh.name+" triangles="+triangles+" seen="+r.isVisible);
            }
        }
        var planes=GeometryUtility.CalculateFrustumPlanes(cm.mainCamera);
        foreach(var q in squads)foreach(var a in q.Members)
            if(a.Part&&GeometryUtility.TestPlanesAABB(planes,new Bounds(a.Part.transform.position+Vector3.up*.89f,new Vector3(.84f,1.88f,.84f))))active++;
        Logger.LogInfo("BENCH_SUMMARY "+view+" fps="+fps+" median="+median+" p95="+p95+" high="+high+" head="+head+" proxy="+proxy+" visibleBounds="+active+" count="+samples.Count+" gpu50="+gpuMedian+" gpu95="+gpuP95+" cpu50="+cpuMedian+" gpuFrames="+gpu.Count);
        float n=samples.Count;
        Logger.LogInfo($"BENCH_COST view={view} poseMs={poseTicks*1000d/System.Diagnostics.Stopwatch.Frequency/n:F3} poseBytes={poseBytes/n:F0} poses={poses/n:F1} explicitSamples={explicitSamples/n:F1} walkingSquads={steps/n:F1}");
        done=view;
    }
    void Frame(CameraStateManager cm)
    {
        if(squads==null||view==4||!squads[0].Members[index].Part)return;
        Vector3 p=squads[0].Members[index].Part.transform.position+Vector3.up*.95f;
        Vector3 offset=view==1?new Vector3(0,6f,68):view==2?new Vector3(0,15,175):new Vector3(0,3,28);
        Vector3 eye=p+offset;
        cm.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(p-eye,Vector3.up));
        cm.SetDesiredFoV(60f,60f);
    }
}
