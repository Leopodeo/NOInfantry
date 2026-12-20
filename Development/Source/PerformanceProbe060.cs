using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Explicit owned fixture only. Never hooks native methods in a player game.
    internal static class PerformanceProbe060
    {
        private static readonly Dictionary<MethodBase,int> indices=new Dictionary<MethodBase,int>();
        private static readonly List<string> names=new List<string>();
        private static long[,] ticks;private static int[,] calls;private static int firstFrame=-1,lastFrame;
        private static void Enter(out long __state){__state=FrameHitchCapture.Active?Stopwatch.GetTimestamp():0;}
        private static void Leave(MethodBase __originalMethod,long __state)
        {
            if(__state==0)return;long elapsed=Stopwatch.GetTimestamp()-__state;
            int frame=Time.frameCount;if(firstFrame<0)firstFrame=frame;frame-=firstFrame;
            if(frame>=ticks.GetLength(0))return;int index=indices[__originalMethod];
            ticks[frame,index]+=elapsed;calls[frame,index]++;lastFrame=frame;
        }
        internal static async UniTask Run(NuclearOption.SavedMission.Mission mission)
        {
            await UniTask.Delay(TimeSpan.FromSeconds(12),ignoreTimeScale:true);
            if(MissionManager.CurrentMission!=mission||!MissionManager.IsRunning||MissionManager.Runner==null)throw new Exception("Native Broomstick mission is not running");
            if(Squad.Live.Count<90)throw new Exception("Broomstick comparison expected at least90 squads, got "+Squad.Live.Count);
            QualitySettings.vSyncCount=0;Application.targetFrameRate=-1;
            var focus=Squad.Live.OrderBy(s=>s.Vehicle.persistentID.Id).First();
            foreach(var camera in Camera.allCameras){if(camera.CompareTag("MainCamera"))camera.tag="Untagged";camera.enabled=false;}
            var view=new GameObject("Broomstick CPU comparison camera").AddComponent<Camera>();view.tag="MainCamera";view.fieldOfView=65;
            view.transform.position=focus.transform.position+new Vector3(0,28,-40);view.transform.LookAt(focus.transform.position+Vector3.up);
            var harmony=new Harmony("NOInfantry.Owned.Performance060");
            try
            {
                foreach(var type in new[]{typeof(Squad),typeof(SoldierAppearance),typeof(Weapon),typeof(Gun),typeof(Turret),typeof(CombatAI),typeof(GroundVehicle),AccessTools.TypeByName("GroundAI")}.Where(t=>t!=null))
                    foreach(var method in type.GetMethods(BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.DeclaredOnly))
                        if((method.Name=="Update"||method.Name=="LateUpdate"||method.Name=="FixedUpdate")&&method.GetParameters().Length==0&&!method.IsAbstract)
                        {indices[method]=names.Count;names.Add(type.Name+"."+method.Name);}
                ticks=new long[16384,names.Count];calls=new int[16384,names.Count];
                foreach(var method in indices.Keys)harmony.Patch(method,prefix:new HarmonyMethod(typeof(PerformanceProbe060),nameof(Enter)),postfix:new HarmonyMethod(typeof(PerformanceProbe060),nameof(Leave)));
                await UniTask.Delay(TimeSpan.FromSeconds(4),ignoreTimeScale:true);
                FrameHitchCapture.LastPath=null;FrameHitchCapture.Start(30f);
                float until=Time.realtimeSinceStartup+45;
                while(FrameHitchCapture.Active&&Time.realtimeSinceStartup<until)await UniTask.Yield();
                if(FrameHitchCapture.Active||FrameHitchCapture.LastPath==null)throw new Exception("Broomstick trace did not complete");
                if(MissionManager.CurrentMission!=mission||!MissionManager.IsRunning||MissionManager.Runner==null)throw new Exception("Mission changed during capture");
                var text=new System.Text.StringBuilder("frame_offset,section,inclusive_ms,calls\n");var culture=CultureInfo.InvariantCulture;
                for(int f=0;f<=lastFrame;f++)for(int i=0;i<names.Count;i++)
                    if(calls[f,i]>0)text.Append(f).Append(',').Append(names[i]).Append(',').Append((ticks[f,i]*1000.0/Stopwatch.Frequency).ToString("F5",culture)).Append(',').Append(calls[f,i]).AppendLine();
                File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"performance060-sections.csv"),text.ToString());
                File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"performance060.txt"),
                    "Owned actual Operation Broomstick; static camera;1280x800; VSync0; uncapped.\n"+
                    "Inclusive temporary callback hooks add overhead and may overlap; not normal-player FPS.\n"+
                    "Version="+Plugin.Version+"; Squads="+Squad.Live.Count+"; Members="+Squad.Live.Sum(s=>s.Members.Length)+"; Units="+UnitRegistry.allUnits.Count+"\n"+
                    "Focus="+focus.transform.position+"; Trace="+FrameHitchCapture.LastPath+"\n"+
                    string.Join("\n",BepInEx.Bootstrap.Chainloader.PluginInfos.Values.Select(p=>p.Metadata.GUID+" "+p.Metadata.Version))+"\n");
            }
            finally{harmony.UnpatchSelf();}
        }
    }
}
