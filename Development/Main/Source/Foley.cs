using System;
using System.Collections.Generic;
using System.IO;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;
using Object=UnityEngine.Object;

namespace NOInfantry.Squads
{
    // One small resident bank of close-miked equipment, cut to the movement.
    // User clips take precedence. There is no disk I/O or decoding on a trigger.
    internal static class VcsFoley
    {
        sealed class Takes
        {
            internal readonly List<AudioClip> Clips=new();
            internal int Index;
        }
        static readonly Dictionary<string,Takes> audio=new(StringComparer.OrdinalIgnoreCase);
        static ConfigEntry<float> volume;
        static ConfigEntry<bool> acknowledgements;
        internal static bool Radio=>acknowledgements?.Value==true;
        internal static float Gain(string name)=>name!="Kill"&&audio.ContainsKey(name)?volume?.Value??1:1;
        internal static void Init(ConfigFile settings)
        {
            volume=settings.Bind("Sound","Weapon handling",1f,new ConfigDescription(
                "Local grip, sling, optics, magazine and breech sounds.",new AcceptableValueRange<float>(0,1.5f)));
            acknowledgements=settings.Bind("Sound","Radio acknowledgements",false,
                "Optional interface and transport radio tones. Weapon handling remains independent.");
            if(Application.isBatchMode||SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null)return;
            try
            {
                BuildConfirmation();
                using var stream=typeof(VcsFoley).Assembly.GetManifestResourceStream("VCS.Handling");
                if(stream==null)return;
                using var r=new BinaryReader(stream);
                if(r.ReadUInt32()!=0x31464856)throw new InvalidDataException("VCS handling archive");
                int rate=r.ReadInt32(),n=r.ReadInt32();
                if(rate!=32000||n<1||n>60)throw new InvalidDataException("VCS handling format");
                for(int i=0;i<n;i++)
                {
                    string key=r.ReadString();
                    int count=r.ReadInt32();
                    if(count<1||count>rate*2||key.Length>48)throw new InvalidDataException("VCS handling take");
                    var data=new float[count];
                    for(int j=0;j<count;j++)data[j]=r.ReadInt16()/32768f;
                    if(!audio.TryGetValue(key,out var row))audio[key]=row=new Takes();
                    var clip=AudioClip.Create("VCS / "+key+" "+(row.Clips.Count+1),count,1,rate,false);
                    if(!clip||!clip.SetData(data,0)){if(clip)Object.Destroy(clip);continue;}
                    row.Clips.Add(clip);
                }
            }
            catch(Exception e)
            {
                Clear();
                if(Plugin.Log!=null)Plugin.Log.LogWarning("NOInfantry: BattleSpace handling audio unavailable. Using core recordings. "+e.Message);
            }
        }
        // Short double mechanical snap with a damped metal tail. Generate it
        // once, outside combat. A user-provided Kill.wav still takes priority.
        static void BuildConfirmation()
        {
            if(audio.ContainsKey("Kill"))return;
            const int rate=32000;
            var data=new float[rate/5];
            var noise=new System.Random(7631);
            for(int j=0;j<2;j++)
            {
                int start=j*1450;
                for(int i=start;i<data.Length;i++)
                {
                    float t=(i-start)/(float)rate;
                    float strike=(float)(noise.NextDouble()*2-1)*Mathf.Exp(-t*205);
                    float ring=Mathf.Sin(t*(j==0?5174:9741))*Mathf.Exp(-t*(j==0?67:42));
                    float tail=Mathf.Sin(t*14873)*Mathf.Exp(-t*60);
                    data[i]+=(strike*.46f+ring*.38f+tail*.10f)*Mathf.Min(1,t*4000);
                }
            }
            var clip=AudioClip.Create("BattleSpace / confirmation",data.Length,1,rate,false);
            if(!clip||!clip.SetData(data,0)){if(clip)Object.Destroy(clip);return;}
            var row=new Takes();row.Clips.Add(clip);audio.Add("Kill",row);
        }
        internal static AudioClip Pick(string key)
        {
            if(!audio.TryGetValue(key,out var row)||row.Clips.Count==0)return null;
            var clip=row.Clips[row.Index];row.Index=(row.Index+1)%row.Clips.Count;
            return clip;
        }
        internal static void Clear()
        {
            foreach(var r in audio.Values)foreach(var c in r.Clips)if(c)Object.Destroy(c);
            audio.Clear();
        }
        // Only the possessed soldier gets this mix. Leave other characters,
        // AI chatter and other listeners' positional sound settings alone.
        internal static void Bind(Harmony harmony)
        {
            var core=typeof(Plugin).Assembly;
            var reactions=core.GetType("NOInfantry.Squads.FieldReactions");
            var call=reactions==null?null:AccessTools.Method(reactions,"Say");
            if(call!=null&&call.GetParameters().Length>=2&&call.GetParameters()[0].ParameterType==typeof(Squad)&&
                call.GetParameters()[1].ParameterType==typeof(int))
                harmony.Patch(call,prefix:new HarmonyMethod(typeof(VcsFoley),nameof(Speaker)));
            var audioType=core.GetType("NOInfantry.Squads.FieldAudio");
            var play=audioType==null?null:AccessTools.Method(audioType,"Play");
            if(play!=null&&play.GetParameters().Length==12&&play.GetParameters()[11].ParameterType==typeof(Transform))
                harmony.Patch(play,prefix:new HarmonyMethod(typeof(VcsFoley),nameof(LocalMagazine)));
        }
        static bool Speaker(Squad __0,int __1)=>!VcsLink.Local||__0!=VcsLink.Local||VcsLink.Index!=__1;
        static bool LocalMagazine(Recording __0,Transform __11)
        {
            if(__0!=Recording.MagOut&&__0!=Recording.MagIn&&__0!=Recording.Bolt)return true;
            var s=VcsLink.Local;int i=VcsLink.Index;
            if(!s||!__11||(uint)i>=s.Members.Length||!VcsHandling.Replaces(s.Members[i]))return true;
            var part=s.Members[i].Part;
            return !part||__11!=part.transform&&!__11.IsChildOf(part.transform);
        }
    }
}
