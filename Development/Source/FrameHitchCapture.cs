using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Opt-in, finite capture. No managed-method hooks, live per-frame logging,
    // scene scans or file writes in the sample loop.
    internal sealed class FrameHitchCapture:MonoBehaviour
    {
        private struct Frame
        {
            internal int Number,Squads,Gen0,Gen1,Gen2,F7;
            internal float At,Ms,Wall,Maintenance;
            internal long Heap;
            internal long Main,Render,GC,Wait,Physics,Alloc,Present,WaitFPS,MaintenanceAlloc;
            internal double GPUFrame,CPUFrame,CPUPresent;
        }
        private static FrameHitchCapture instance;
        private Frame[] frames;
        private int count,skip;
        private float until,started,nextMemory;
        private long heap;
        private long previousStamp;
        private float currentMaintenance,previousMaintenance;
        private long allocationStart,currentAllocation,previousAllocation;
        private readonly FrameTiming[] timingSample=new FrameTiming[1];
        private static readonly Func<long> allocationReader=AllocationReader();
        private static Func<long> AllocationReader()
        {
            try{var m=typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread",Type.EmptyTypes);if(m==null)return null;
                var read=(Func<long>)Delegate.CreateDelegate(typeof(Func<long>),m);long before=read();var probe=new byte[4096];long after=read();GC.KeepAlive(probe);
                return after-before>=4096?read:null;
            }catch(Exception){return null;}
        }

        private readonly Dictionary<string,ProfilerRecorder> counters=new Dictionary<string,ProfilerRecorder>();
        private string metadata;
        internal static string LastPath;
        internal static bool Active=>instance!=null&&instance.frames!=null;
        internal static long EnterUpdate(){if(!Active)return 0;instance.allocationStart=allocationReader==null?-1:allocationReader();return Stopwatch.GetTimestamp();}
        internal static void LeaveUpdate(long start){if(start!=0&&Active){instance.currentMaintenance=(float)((Stopwatch.GetTimestamp()-start)*1000.0/Stopwatch.Frequency);instance.currentAllocation=allocationReader==null?-1:allocationReader()-instance.allocationStart;}}
        private void Awake(){instance=this;}
        internal static void Start(float seconds=30f)
        {
            if(instance==null)return;
            if(Active){instance.Finish();return;}
            instance.Begin(seconds);
        }
        private void Begin(float seconds)
        {
            var available=new List<ProfilerRecorderHandle>();ProfilerRecorderHandle.GetAvailable(available);
            var wanted=new HashSet<string>{"Main Thread","Render Thread","GC.Collect","GC Allocated In Frame","WaitForJobGroupID","Physics.Simulate","Gfx.WaitForPresentOnGfxThread","WaitForTargetFPS","Gfx.PresentFrame","Gfx.WaitForRenderThread","GC.UsedMemory"};
            foreach(var handle in available)
            {
                var info=ProfilerRecorderHandle.GetDescription(handle);
                if(wanted.Contains(info.Name)&&!counters.ContainsKey(info.Name))
                    try{counters[info.Name]=ProfilerRecorder.StartNew(info.Category,info.Name,1);}catch(Exception){}
            }
            frames=new Frame[16384];count=0;skip=2;started=Time.realtimeSinceStartup;until=started+Mathf.Clamp(seconds,.4f,60f);nextMemory=0;previousStamp=Stopwatch.GetTimestamp();
            int processes=-1;try{processes=Process.GetProcessesByName("NuclearOption").Length;}catch(Exception){}
            metadata="# NO Infantry "+Plugin.Version+" frame trace; UTC "+DateTime.UtcNow.ToString("u")+"\n"+
                "# Whole-frame duration and Unity counters describe the last completed frame; maintenance timing is the preceding Plugin.Update only, not all mod/game work.\n"+
                "# wall_ms is the independent Stopwatch interval between recorder LateUpdates; frame_ms is Unity unscaledDeltaTime and can be quantized.\n"+
                "# Profiler setup frames skipped. Missing native counters are zero; available: "+string.Join(";",counters.Keys)+"\n"+
                "# Maintenance allocation bytes: -1 means unavailable; excludes native patches and other mod/game scripts. GPU/CPU/present frame timing is delayed and may be unavailable (zero), not evidence of zero GPU cost.\n"+
                "# Graphics "+SystemInfo.graphicsDeviceName+"; CPU "+SystemInfo.processorType+"; VSync "+QualitySettings.vSyncCount+"; targetFPS "+Application.targetFrameRate+"; NuclearOption processes "+processes+"; focused "+Application.isFocused+"; render "+Screen.width+"x"+Screen.height+"; mode "+Screen.fullScreenMode+"; driver "+SystemInfo.graphicsDeviceVersion+"\n";
            TransportUI.Notice("Frame trace started. Reproduce the hitch. CSV saves automatically in Diagnostics after "+seconds.ToString("0.#")+" s.");
        }
        private long Read(string name){ProfilerRecorder value;return counters.TryGetValue(name,out value)&&value.Valid?value.LastValue:0;}
        private void LateUpdate()
        {
            if(frames==null)return;
            long stamp=Stopwatch.GetTimestamp();float wall=(float)((stamp-previousStamp)*1000.0/Stopwatch.Frequency);previousStamp=stamp;
            if(skip--<=0)
            {
                if(Time.realtimeSinceStartup>=nextMemory){nextMemory=Time.realtimeSinceStartup+.5f;heap=GC.GetTotalMemory(false);}
                FrameTimingManager.CaptureFrameTimings();uint timed=FrameTimingManager.GetLatestTimings(1,timingSample);
                frames[count++]=new Frame{Number=Time.frameCount,At=Time.realtimeSinceStartup-started,Ms=Time.unscaledDeltaTime*1000f,Wall=wall,Maintenance=previousMaintenance,Heap=heap,
                    Squads=Squad.Live.Count,F7=SquadCommandUI.IsOpen?1:0,Gen0=GC.CollectionCount(0),Gen1=GC.CollectionCount(1),Gen2=GC.CollectionCount(2),
                    MaintenanceAlloc=previousAllocation,GPUFrame=timed==0?0:timingSample[0].gpuFrameTime,CPUFrame=timed==0?0:timingSample[0].cpuFrameTime,CPUPresent=timed==0?0:timingSample[0].cpuMainThreadPresentWaitTime,Present=Read("Gfx.WaitForPresentOnGfxThread"),WaitFPS=Read("WaitForTargetFPS"),Main=Read("Main Thread"),Render=Read("Render Thread"),GC=Read("GC.Collect"),Wait=Read("WaitForJobGroupID"),Physics=Read("Physics.Simulate"),Alloc=Read("GC Allocated In Frame")};
            }
            previousMaintenance=currentMaintenance;previousAllocation=currentAllocation;currentMaintenance=0;currentAllocation=0;
            if(count==frames.Length||Time.realtimeSinceStartup>=until)Finish();
        }
        private void Finish()
        {
            if(frames==null)return;
            foreach(var counter in counters.Values)counter.Dispose();counters.Clear();
            try
            {
                var directory=Path.Combine(Path.GetDirectoryName(Plugin.Instance.Info.Location),"Diagnostics");Directory.CreateDirectory(directory);
                var path=Path.Combine(directory,"NOInfantry_FrameTrace_"+DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff")+".csv");
                var text=new StringBuilder(count*120);text.Append(metadata);
                text.AppendLine("frame,seconds,frame_ms,wall_ms,maintenance_ms,main_ms,render_ms,gc_ms,jobwait_ms,physics_ms,allocated_bytes,heap_bytes,gen0,gen1,gen2,squads,f7_open,maintenance_allocated_bytes,present_wait_ms,targetfps_wait_ms,gpu_frame_ms,cpu_frame_ms,cpu_present_ms");
                var culture=CultureInfo.InvariantCulture;
                for(int i=0;i<count;i++)
                {
                    var f=frames[i];text.Append(f.Number).Append(',').Append(f.At.ToString("F3",culture)).Append(',').Append(f.Ms.ToString("F3",culture)).Append(',').Append(f.Wall.ToString("F4",culture)).Append(',').Append(f.Maintenance.ToString("F4",culture));
                    foreach(long value in new[]{f.Main,f.Render,f.GC,f.Wait,f.Physics})text.Append(',').Append((value/1000000.0).ToString("F4",culture));
                    text.Append(',').Append(f.Alloc).Append(',').Append(f.Heap).Append(',').Append(f.Gen0).Append(',').Append(f.Gen1).Append(',').Append(f.Gen2).Append(',').Append(f.Squads).Append(',').Append(f.F7).Append(',').Append(f.MaintenanceAlloc).Append(',').Append((f.Present/1000000.0).ToString("F4",culture)).Append(',').Append((f.WaitFPS/1000000.0).ToString("F4",culture)).Append(',').Append(f.GPUFrame.ToString("F4",culture)).Append(',').Append(f.CPUFrame.ToString("F4",culture)).Append(',').Append(f.CPUPresent.ToString("F4",culture)).AppendLine();
                }
                File.WriteAllText(path,text.ToString(),new UTF8Encoding(false));LastPath=path;
                Plugin.Log.LogInfo("Frame trace saved ("+count+" frames): "+path);TransportUI.Notice("Frame trace saved: "+Path.GetFileName(path));
            }
            catch(Exception ex){Plugin.Log.LogWarning("Frame trace export failed: "+ex.Message);TransportUI.Notice("Frame trace export failed: "+ex.Message);}
            finally{frames=null;count=0;}
        }
        private void OnDestroy(){Finish();if(instance==this)instance=null;}
    }
}
