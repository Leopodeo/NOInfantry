using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Networking;
using Object=UnityEngine.Object;

namespace NOInfantry.Squads
{
    // One finite set of named keys. Local overrides never cross the network.
    [HarmonyPatch]
    internal static class VcsSoundPack
    {
        static readonly string[] cues={"Crack","Impact","Hit","Kill","FriendlyHit","Suppression","Load","Deploy","Revive","Switch",
            "Radio0","Radio1","Radio2","Radio3","Radio4","Radio5","Precision20","Lean","Contact","Casualty",
            "AimIn","AimOut","GrenadePin","Throw","Board","Dismount","ScreenOpen","ScreenClose","CommandOpen","CommandSend",
            "BikeKey","BikeStarter","Shoulder","Sling","ShiftGrip","KitSweep","OpticStep","Action","BoltSnap","Lanyard",
            "BreechEnter","BreechExit","BreechGrip","BreechSlide","BreechOpen","CaseDrop","RoundTake","RoundAlign","RoundSeat","BreechShut",
            "FeedOpen","FeedLift","FeedEngage","FeedClose",
            "JumpWind","HarnessTension","HarnessRelease","DeploymentHandle",
            "VehicleKey","VehicleOrder","VehicleDenied","VehicleKnob","VehicleLever","VehicleCamera"};
        static Dictionary<string,AudioClip> bank=new(StringComparer.OrdinalIgnoreCase);
        static readonly AudioSource[] channels=new AudioSource[8];
        static int next;
        static Vcs owner;
        static ConfigEntry<float> mix;
        static ConfigEntry<bool> overrides;
        internal static float JumpMix=>mix?.Value??0f;
        internal static AudioClip WindOverride=>overrides?.Value==true&&bank.TryGetValue("JumpWind",out var wind)?wind:null;
        static bool reading;
        internal static string DirectoryPath=>Path.Combine(Paths.ConfigPath,"BattleSpace","Audio");
        internal static void Init(Vcs plugin,ConfigFile config)
        {
            owner=plugin;VcsFoley.Init(config);
            mix=config.Bind("Sound","First person effects",.72f,new ConfigDescription("Near misses, tactile feedback and local sound pack gain.",new AcceptableValueRange<float>(0,1)));
            overrides=config.Bind("Sound","Use custom clips",true,"Read WAV and OGG replacements from BepInEx/config/BattleSpace/Audio. Use Commands / Display & keys / Refresh custom audio to reload.");
            if(!Application.isBatchMode){overrides.SettingChanged+=Change;Reload();}
        }
        static void Change(object sender,EventArgs args)=>Reload();
        internal static void Radio(bool alert)
        {
            if(!Play(alert?"Casualty":"Contact",null,Vcs.Gain))VcsAudio.Cue(alert?3:2);
        }
        internal static void Reload()
        {
            if(!owner||reading||Application.isBatchMode)return;
            owner.StartCoroutine(LoadBank());
        }
        static IEnumerator LoadBank()
        {
            reading=true;
            try
            {
                using var lifetime=new LoadLifetime();
                var job=Read(lifetime.Clips);
                for(;;)
                {
                    bool more;
                    try{more=job.MoveNext();}
                    catch(Exception error)
                    {
                        Plugin.Log.LogWarning("NOInfantry: BattleSpace sound reload stopped. Keeping the last sound pack. "+error.Message);
                        break;
                    }
                    if(!more){lifetime.Complete=true;break;}
                    yield return job.Current;
                }
            }
            finally{reading=false;}
        }
        sealed class LoadLifetime:IDisposable
        {
            internal readonly Dictionary<string,AudioClip> Clips=new(StringComparer.OrdinalIgnoreCase);
            internal bool Complete;
            public void Dispose()
            {
                if(!Complete&&Clips!=bank)foreach(var clip in Clips.Values)if(clip)Object.Destroy(clip);
            }
        }
        static IEnumerator Read(Dictionary<string,AudioClip> fresh)
        {
            var items=new List<string>(cues);items.AddRange(Enum.GetNames(typeof(Recording)));items.Remove("Count");
            string home=DirectoryPath;
            try
            {
                Directory.CreateDirectory(home);
                var index=Path.Combine(home,"Sound pack.txt");
                if(File.Exists(index)&&!File.Exists(Path.Combine(home,"BattleSpace handling.txt")))
                    File.WriteAllText(Path.Combine(home,"BattleSpace handling.txt"),"Optional handling overrides, PCM WAV or Vorbis OGG.\r\n"+string.Join("\r\n",cues));
                if(!File.Exists(index))File.WriteAllText(index,"Drop a short PCM WAV or Vorbis OGG here, for example Crack.wav or Mortar.ogg. WAV takes priority. Max 12 MiB and 15 seconds. Use Commands / Display & keys / Refresh custom audio in a mission to refresh. Remove a file and refresh to restore the stock sound.\r\n\r\n"+string.Join("\r\n",items));
            }
            catch(Exception e){Plugin.Log.LogWarning("NOInfantry: BattleSpace sound folder unavailable: "+e.Message);yield break;}
            if(overrides.Value)foreach(var key in items)
            {
                if(fresh.ContainsKey(key))continue;
                string path=Path.Combine(home,key+".wav");
                var type=AudioType.WAV;
                if(!File.Exists(path)){path=Path.ChangeExtension(path,".ogg");type=AudioType.OGGVORBIS;}
                if(!File.Exists(path))
                {
                    // Players may still have per-cue overrides in the previous folder.
                    path=Path.Combine(Paths.ConfigPath,"VCS","Audio",key+".wav");
                    type=AudioType.WAV;
                    if(!File.Exists(path)){path=Path.ChangeExtension(path,".ogg");type=AudioType.OGGVORBIS;}
                    if(!File.Exists(path))continue;
                }
                UnityWebRequest request;
                try
                {
                    if(new FileInfo(path).Length>12*1024*1024){Plugin.Log.LogWarning("NOInfantry: BattleSpace sound too large "+key);continue;}
                    request=UnityWebRequestMultimedia.GetAudioClip(new Uri(path).AbsoluteUri,type);
                    request.timeout=6;
                }
                catch(Exception e){Plugin.Log.LogWarning("NOInfantry: BattleSpace sound "+key+": "+e.Message);continue;}
                using(request)
                {
                    UnityWebRequestAsyncOperation operation;
                    try{operation=request.SendWebRequest();}
                    catch(Exception e){Plugin.Log.LogWarning("NOInfantry: BattleSpace sound skipped "+key+": "+e.Message);continue;}
                    yield return operation;
                    if(request.result!=UnityWebRequest.Result.Success){Plugin.Log.LogWarning("NOInfantry: BattleSpace sound "+key+" skipped");continue;}
                    try
                    {
                        var clip=DownloadHandlerAudioClip.GetContent(request);
                        if(clip&&clip.length>0&&clip.length<=15&&clip.channels<=2)fresh[key]=clip;
                        else if(clip)Object.Destroy(clip);
                    }
                    catch(Exception e){Plugin.Log.LogWarning("NOInfantry: BattleSpace audio decode "+key+": "+e.Message);}
                }
            }
            var retired=bank;bank=fresh;
            foreach(var clip in retired.Values)if(clip)Object.Destroy(clip,17);
            if(bank.Count>0)Plugin.Log.LogInfo("NOInfantry: BattleSpace loaded "+bank.Count+" local sound overrides.");
        }
        [HarmonyPostfix,HarmonyPatch(typeof(RecordingBank),"Pick",new[]{typeof(Recording)})]
        static void Override(Recording __0,ref AudioClip __result)
        {
            if(overrides?.Value==true&&bank.Count>0&&bank.TryGetValue(__0.ToString(),out var clip)&&clip)__result=clip;
        }
        internal static bool Play(string name,Recording? fallback=null,float volume=1,float pan=0,float pitch=1)
        {
            if(!owner||GameManager.IsHeadless||Application.isBatchMode||!Application.isFocused||mix.Value<=0)return false;
            if(!overrides.Value||!bank.TryGetValue(name,out var clip)||!clip)
            {
                string take=name=="MagOut"?"ReleaseMag":name=="MagIn"?"SeatMag":name;
                clip=VcsFoley.Pick(take);
                if(!clip&&fallback.HasValue)clip=RecordingBank.Pick(fallback.Value);
                if(!clip)return false;
            }
            volume*=VcsFoley.Gain(name=="MagOut"?"ReleaseMag":name=="MagIn"?"SeatMag":name);
            if(volume<=0)return false;
            int i=next++%channels.Length;
            var s=channels[i];
            if(!s)
            {
                channels[i]=s=owner.gameObject.AddComponent<AudioSource>();
                s.playOnAwake=false;s.spatialBlend=0;s.priority=60;s.loop=false;
            }
            s.panStereo=Mathf.Clamp(pan,-1,1);
            s.pitch=Mathf.Clamp(pitch,.5f,2);
            s.volume=Mathf.Clamp01(mix.Value*volume);s.clip=clip;s.Play();
            return true;
        }
        internal static void Clear()
        {
            foreach(var clip in bank.Values)if(clip)Object.Destroy(clip);
            foreach(var channel in channels)if(channel)Object.Destroy(channel);
            if(overrides!=null)overrides.SettingChanged-=Change;
            VcsFoley.Clear();bank.Clear();owner=null;reading=false;
        }
    }
}
