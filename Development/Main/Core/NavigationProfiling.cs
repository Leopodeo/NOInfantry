using System;
using System.Collections.Generic;
using System.Text;
using System.Diagnostics;
using UnityEngine;

namespace NOInfantry.Squads
{
    // OFF by default. Timing is aggregated across squads rather than emitting
    // per-soldier/per-frame logs, which would itself cause a frame-rate drop.
    internal static class NavigationProfiling
    {
        private sealed class Sample
        {
            internal double TotalMs, PeakMs, CurrentFrameMs, PeakFrameMs;
            internal int Calls, Frame=-1;
            internal float NextLog;
        }
        private static readonly Dictionary<string,Sample> samples=new Dictionary<string,Sample>();
        private static readonly float[] recentFrames=new float[2048];
        private static int frameIndex,frameCount;
        internal static void RecordFrame()
        {
            if(Plugin.NavigationDiagnostics==null||!Plugin.NavigationDiagnostics.Value)return;
            recentFrames[frameIndex]=Time.unscaledDeltaTime*1000f;
            frameIndex=(frameIndex+1)%recentFrames.Length;
            frameCount=Math.Min(frameCount+1,recentFrames.Length);
        }
        internal static long Begin()
        {return Plugin.NavigationDiagnostics!=null&&Plugin.NavigationDiagnostics.Value?Stopwatch.GetTimestamp():0L;}
        internal static void End(string label,long start)
        {
            if(start==0L)return;
            double elapsedMs=(Stopwatch.GetTimestamp()-start)*1000.0/Stopwatch.Frequency;
            Sample sample;
            if(!samples.TryGetValue(label,out sample))samples[label]=sample=new Sample{NextLog=Time.unscaledTime+10f};
            sample.TotalMs+=elapsedMs;sample.PeakMs=Math.Max(sample.PeakMs,elapsedMs);sample.Calls++;
            if(sample.Frame!=Time.frameCount){sample.Frame=Time.frameCount;sample.CurrentFrameMs=0;}
            sample.CurrentFrameMs+=elapsedMs;
            sample.PeakFrameMs=Math.Max(sample.PeakFrameMs,sample.CurrentFrameMs);
            if(Time.unscaledTime<sample.NextLog)return;
            if(Squad.Live.Count>0||Transport.TrackedCarrierCount>0||CSAR.PassengerCount>0)Plugin.Log.LogInfo("Infantry navigation profile ["+label+"] "+sample.Calls+
                " calls / 10s, mean="+(sample.TotalMs/Math.Max(1,sample.Calls)).ToString("F3")+
                "ms, slowest="+sample.PeakMs.ToString("F3")+"ms; " +
                "this is instrumented runtime cost, not an overall FPS benchmark.");
            sample.TotalMs=0;sample.PeakMs=0;sample.PeakFrameMs=sample.CurrentFrameMs;
            sample.Calls=0;sample.NextLog=Time.unscaledTime+10f;
        }
        internal static string Report()
        {
            var sb=new StringBuilder();
            if(samples.Count==0)sb.AppendLine("No samples. Enable NavigationProfiling while reproducing the problem.");
            if(frameCount>0)
            {
                var ordered=new float[frameCount];
                Array.Copy(recentFrames,ordered,frameCount);
                Array.Sort(ordered);
                int over50=frameCount-Array.FindLastIndex(ordered,value=>value<50f)-1;
                int over100=frameCount-Array.FindLastIndex(ordered,value=>value<100f)-1;
                sb.AppendLine("Recent frame wall time ("+frameCount+" frames): median "+ordered[(frameCount-1)/2].ToString("F1")+
                    "ms, p95 "+ordered[(int)((frameCount-1)*.95f)].ToString("F1")+"ms, p99 "+
                    ordered[(int)((frameCount-1)*.99f)].ToString("F1")+"ms, max "+ordered[frameCount-1].ToString("F1")+
                    "ms, >=50ms "+over50+", >=100ms "+over100+". Includes game and rendering.");
            }
            foreach(var kv in samples)
            {
                var x=kv.Value;
                sb.AppendLine(kv.Key+": "+x.Calls+" calls, total "+x.TotalMs.ToString("F2")+
                    "ms, peak call "+x.PeakMs.ToString("F2")+"ms, peak frame "+x.PeakFrameMs.ToString("F2")+"ms");
            }
            return sb.ToString();
        }
        internal static void Reset(){samples.Clear();frameIndex=0;frameCount=0;}
    }
}
