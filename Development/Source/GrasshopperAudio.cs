using System;
using System.Linq;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class GrasshopperAudio
    {
        private static AudioSource donor;
        internal static AudioClip EngineClip=>RecordingBank.Pick(Recording.Microjet)??(donor==null?null:donor.clip);
        internal static void Preload()=>RecordingBank.Preload();

        internal static void FindCruiseLoop(Encyclopedia encyclopedia)
        {
            foreach(var name in new[]{"AGM-99","ALND-4"})
            foreach(var definition in encyclopedia.missiles)
            {
                if(definition?.unitPrefab==null)continue;
                var missile=definition.unitPrefab.GetComponent<Missile>();
                if(missile==null)continue;
                string text=definition.unitName+" "+definition.code+" "+missile.GetWeaponInfo()?.weaponName;
                if(text.IndexOf(name,StringComparison.OrdinalIgnoreCase)<0)continue;
                var motors=AccessTools.Field(typeof(Missile),"motors").GetValue(missile) as Array;
                if(motors!=null)
                    foreach(var motor in motors.Cast<object>().OrderByDescending(m=>F.Get<float>(m,"burnTime")))
                    {
                        var sources=F.Get<AudioSource[]>(motor,"audioSources");
                        donor=sources?.FirstOrDefault(source=>source!=null&&source.clip!=null&&source.loop);
                        donor??=sources?.FirstOrDefault(source=>source!=null&&source.clip!=null&&source.clip.length>1.5f);
                        if(donor!=null)break;
                    }
                donor??=F.Get<AudioSource>(missile,"flightSound");
                if(donor!=null&&donor.clip!=null)
                {
                    Plugin.Log.LogInfo("Grasshopper backup cruise loop "+name+" "+donor.clip.name);
                    return;
                }
            }
        }

        internal static AudioSource Engine(Transform shell)
        {
            var clip=EngineClip;if(clip==null)return null;
            var motor=new GameObject("Grasshopper cruise motor audio");
            motor.transform.SetParent(shell,false);
            motor.transform.localPosition=new Vector3(0,.27f,-.79f);
            var source=motor.AddComponent<AudioSource>();
            Configure(source,300f);source.minDistance=10f;
            source.clip=clip;
            source.loop=true;
            source.volume=0;
            return source;
        }

        private static void Configure(AudioSource source,float range)
        {
            source.playOnAwake=false;
            source.spatialBlend=1f;
            source.rolloffMode=AudioRolloffMode.Logarithmic;
            source.minDistance=2.3f;
            source.maxDistance=range;
            source.outputAudioMixerGroup=FieldAudio.Effects()??(donor!=null?donor.outputAudioMixerGroup:null);
        }

        internal static UniTask LoadImpacts()=>RecordingBank.Load();
        internal static bool ImpactReady=>RecordingBank.Has(Recording.Earth)&&RecordingBank.Has(Recording.Paving)&&RecordingBank.Has(Recording.ShellBreak);

        internal static void Touchdown(GameObject debris,bool hard)
        {
            if(debris==null)return;
            var ground=RecordingBank.Pick(hard?Recording.Paving:Recording.Earth);
            var shell=RecordingBank.Pick(Recording.ShellBreak);
            if(ground==null&&shell==null)return;
            var source=debris.AddComponent<AudioSource>();
            Configure(source,95f);
            source.minDistance=5.5f;
            source.pitch=(hard?.98f:.93f)+RecordingBank.Variation()*.04f;
            source.volume=Mathf.Clamp01(.93f*Plugin.EquipmentGain.Value);
            if(ground!=null)source.PlayOneShot(ground,.80f);
            if(shell!=null)source.PlayOneShot(shell,.66f);
        }
    }
}
