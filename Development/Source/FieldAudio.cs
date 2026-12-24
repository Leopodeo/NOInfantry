using System;
using UnityEngine;
using UnityEngine.Audio;

namespace NOInfantry.Squads
{
    // One world-space, finite mix. A platoon cannot consume every voice on a
    // client. Each category has its own budget, including the reflection tails.
    internal static class FieldAudio
    {
        internal enum Bus : byte { Foot, Gun, Air, Hardware, Reflection, Heavy }
        private sealed class Voice
        {
            internal AudioSource Source;
            internal AudioLowPassFilter Filter;
            internal GlobalPosition Position;
            internal double End;
            internal float Loudness;
        }
        private static readonly int[] ends={0,10,20,24,29,33,37};
        private static readonly Voice[] voices=new Voice[37];
        private static readonly float[] nextTail=new float[6];
        private static readonly float[] nextEvent=new float[(int)Recording.Count];
        private static int cameraFrame=-1;
        private static Camera current;
        private static AudioListener audioListener;
        private static int listenerFrame;
        private static float nextListenerScan;
        private static float[] cueUntil;
        private static GlobalPosition[] cuePositions;
        private static double lastAudioTime;
        private static float lastTime;
        private static bool warned;
        internal static int Emitted {get; private set;}
        internal static int Reports {get; private set;}
        internal static int Reflections {get; private set;}
        internal static int InstalledVoices {get; private set;}
        internal static Camera Listener
        {
            get
            {
                if(cameraFrame!=Time.frameCount){cameraFrame=Time.frameCount;current=Camera.main;}
                return current;
            }
        }
        internal static bool TryListenerPosition(out Vector3 position)
        {
            var cam=Listener;
            if(cam!=null&&listenerFrame!=Time.frameCount)
            {
                listenerFrame=Time.frameCount;
                var attached=cam.GetComponent<AudioListener>();
                if(attached!=null&&attached.isActiveAndEnabled)audioListener=attached;
            }
            if(audioListener==null||!audioListener.isActiveAndEnabled)
            {
                if(Time.unscaledTime>=nextListenerScan||Time.unscaledTime<nextListenerScan-.5f)
                {
                    nextListenerScan=Time.unscaledTime+.5f;
                    audioListener=null;
                    foreach(var candidate in UnityEngine.Object.FindObjectsOfType<AudioListener>())
                        if(candidate!=null&&candidate.isActiveAndEnabled){audioListener=candidate;break;}
                }
            }
            if(audioListener!=null&&audioListener.isActiveAndEnabled){position=audioListener.transform.position;return true;}
            if(cam!=null){position=cam.transform.position;return true;}
            position=default;return false;
        }
        internal static bool Within(Vector3 source,float radius)
        {
            return TryListenerPosition(out var listener) && (listener-source).sqrMagnitude<radius*radius;
        }
        // Bounded per-recording spatial memory: duplicate events at the same
        // emitter are suppressed, independent nearby emitters retain their voices.
        private static bool CueBlocked(int id,Vector3 position,float now,float cooldown)
        {
            if(cooldown<=0||cueUntil==null)return false;
            int start=id*8;
            for(int i=start;i<start+8;i++)
                if(cueUntil[i]>now&&cueUntil[i]<=now+cooldown+.001f&&
                    (cuePositions[i].ToLocalPosition()-position).sqrMagnitude<.36f)return true;
            return false;
        }
        private static void RememberCue(int id,GlobalPosition position,float now,float cooldown)
        {
            if(cooldown<=0)return;
            if(cueUntil==null){cueUntil=new float[(int)Recording.Count*8];cuePositions=new GlobalPosition[cueUntil.Length];}
            int start=id*8,best=start;
            for(int i=start;i<start+8;i++)
            {
                if(cueUntil[i]<=now){best=i;break;}
                if(cueUntil[i]<cueUntil[best])best=i;
            }
            cueUntil[best]=now+cooldown;cuePositions[best]=position;
        }
        internal static AudioMixerGroup Effects(bool heavy=false)
        {
            var mgr=SoundManager.i;
            return mgr==null?null:heavy && mgr.HeavyEffectsMixer!=null ? mgr.HeavyEffectsMixer : mgr.EffectsMixer;
        }
        private static Voice Create(int index,Bus bus)
        {
            var go=new GameObject("NO Infantry · "+bus+" "+index);
            var source=go.AddComponent<AudioSource>();
            source.playOnAwake=false;
            if(PresentationChecks031.recording)source.ignoreListenerPause=true;
            source.spatialBlend=1;
            source.spread=bus==Bus.Reflection ? 145f : bus==Bus.Heavy ? 32f : 9f;
            source.rolloffMode=AudioRolloffMode.Linear;
            source.dopplerLevel=0;
            source.priority=bus==Bus.Heavy ? 85 : bus==Bus.Gun ? 113 : bus==Bus.Reflection ? 166 : 147;
            var filter=go.AddComponent<AudioLowPassFilter>();
            filter.enabled=false;
            if(PresentationChecks031.recording)go.AddComponent<SourceProbe031>();
            InstalledVoices++;
            return voices[index]=new Voice{Source=source,Filter=filter};
        }
        private static float Gain(Bus bus)
        {
            // Adjust the base mix so existing F1 sliders keep their relative
            // levels. A saved zero still mutes the corresponding sounds.
            float reports=1.6f*(Plugin.ReportGain?.Value??1f);
            float equipment=Plugin.EquipmentGain?.Value??1f;
            switch(bus)
            {
                case Bus.Foot: return 2f*(Plugin.StepsGain?.Value??1f);
                case Bus.Heavy:
                case Bus.Gun: return reports;
                case Bus.Reflection: return reports*(Plugin.ReflectionGain?.Value??1f);
                case Bus.Air: return 1.8f*equipment;
                default: return 1.5f*equipment;
            }
        }
        internal static void Tick()
        {
            if(InstalledVoices==0)return;
            double audioNow=PresentationChecks031.recording?Time.realtimeSinceStartupAsDouble:AudioSettings.dspTime;
            if(Time.time<lastTime || audioNow<lastAudioTime)
            {
                Array.Clear(nextTail,0,nextTail.Length);
                Array.Clear(nextEvent,0,nextEvent.Length);if(cueUntil!=null)Array.Clear(cueUntil,0,cueUntil.Length);
                for(int i=0;i<voices.Length;i++)if(voices[i]!=null)voices[i].End=0;
            }
            lastTime=Time.time;lastAudioTime=audioNow;
            for(int i=0;i<voices.Length;i++)
            {
                var v=voices[i];
                if(v==null||v.End==0)continue;
                if(v.Source==null || audioNow>v.End){v.End=0;continue;}
                // Floating origin can shift between the shot and the echo.
                var point=v.Position.ToLocalPosition();
                if((v.Source.transform.position-point).sqrMagnitude>.01f)v.Source.transform.position=point;
            }
        }
        internal static void Shutdown()
        {
            for(int i=0;i<voices.Length;i++)
            {
                var v=voices[i];
                if(v?.Source!=null)UnityEngine.Object.Destroy(v.Source.gameObject);
                voices[i]=null;
            }
            InstalledVoices=0;audioListener=null;listenerFrame=-1;nextListenerScan=0;
            Array.Clear(nextTail,0,nextTail.Length);
            Array.Clear(nextEvent,0,nextEvent.Length);if(cueUntil!=null)Array.Clear(cueUntil,0,cueUntil.Length);
        }
        internal static bool Play(Recording sound,Vector3 position,Bus bus,float gain,float range,
            float pitch=1,float cooldown=0,bool enclosed=false,float delay=0,AudioMixerGroup mixer=null)
        {
            if(!TryListenerPosition(out var listenerPosition)||(listenerPosition-position).sqrMagnitude>=range*range)return false;
            gain*=Gain(bus);
            if(gain<=.0001f)return false;
            float time=Time.time;
            int id=(int)sound;
            if(CueBlocked(id,position,time,cooldown))return false;
            var clip=RecordingBank.Pick(sound);
            if(clip==null)return false;
            float distance=Vector3.Distance(listenerPosition,position);
            bool gun=bus==Bus.Gun||bus==Bus.Heavy||bus==Bus.Reflection;
            bool cabin=CameraStateManager.cameraMode==CameraMode.cockpit;
            bool partition=(cabin!=enclosed);
            float near=bus==Bus.Heavy?32f:gun?15f:bus==Bus.Foot?3.5f:bus==Bus.Air?9f:6f;
            // Direct sound falls off quickly. Reflected reports carry farther.
            float apparent=bus==Bus.Reflection?46:near;
            gain*=Mathf.Pow(apparent/Mathf.Max(apparent,distance),gun?.72f:.78f);
            float cutoff=gun?Mathf.Lerp(20500,2950,Mathf.Sqrt(distance/range)):19000;
            if(partition){gain*=gun?.56f:.49f;cutoff=Mathf.Min(cutoff,gun?1850:2390);}
            else if(enclosed){gain*=.92f;cutoff=6700;}
            double now=PresentationChecks031.recording?Time.realtimeSinceStartupAsDouble:AudioSettings.dspTime;
            int index=-1,softest=-1;
            float threshold=gain*.55f;
            for(int i=ends[(int)bus];i<ends[1+(int)bus];i++)
            {
                var v=voices[i];
                if(v==null||v.Source==null||v.End<=now){index=i;break;}
                if(v.Loudness<threshold){softest=i;threshold=v.Loudness;}
            }
            if(index<0)index=softest;
            if(index<0)return false;
            var voice=voices[index];
            if(voice==null||voice.Source==null)voice=Create(index,bus);
            var src=voice.Source;
            if(voice.End>now||src.isPlaying)src.Stop();
            src.transform.position=position;
            src.outputAudioMixerGroup=mixer!=null?mixer:Effects(bus==Bus.Heavy);
            src.pitch=Mathf.Clamp(pitch*(.964f+.072f*RecordingBank.Variation()),.55f,1.52f);
            src.maxDistance=range; src.minDistance=near;
            src.volume=Mathf.Clamp01(gain);
            if(PresentationChecks031.recording)src.GetComponent<SourceProbe031>().Gain=src.volume*(1f-Mathf.InverseLerp(near,range,distance));
            voice.Filter.enabled=cutoff<17200;
            if(voice.Filter.enabled)voice.Filter.cutoffFrequency=cutoff;
            src.clip=clip;
            if(delay>0)src.PlayDelayed(delay);else src.Play();
            voice.Position=position.ToGlobalPosition();
            voice.Loudness=gain;
            voice.End=now+delay+clip.length/src.pitch;
            RememberCue(id,voice.Position,time,cooldown);
            Emitted++;
            if(bus==Bus.Gun||bus==Bus.Heavy)Reports++;
            if(bus==Bus.Reflection)Reflections++;
            return true;
        }

        // All weapon sound work happens at the original ShotSound call, after
        // fire-control checks. Do not start a report just because a target exists.
        internal static bool ReplaceReport(Gun gun)
        {
            if(!RecordingBank.Finished || (Plugin.RecordedReports?.Value==false)||gun==null)return false;
            try
            {
                var unit=gun.attachedUnit;
                if(unit==null)return false;
                Recording sound;
                bool inside=false;
                if(unit.TryGetComponent<Squad>(out var squad)&&squad.Members!=null)
                {
                    Member found=null;
                    for(int i=0;i<squad.Members.Length;i++)
                    {
                        var m=squad.Members[i];
                        if(m!=null&&(m.Weapon==gun||m.Secondary==gun)){found=m;inside=UrbanShelter.Inside(squad,i);break;}
                    }
                    if(found==null)return false;
                    if(SupportTeams.Cannon(gun.info))sound=Recording.FieldGun;
                    else if(InfantryProjectiles.IsRocket(gun.info)||gun.info.shortName=="40mm")sound=Recording.Launcher;
                    else if(found.Weapon==gun&&AirDefense.HasCannon(squad.Spec,found.Role))sound=Recording.BurstCannon;
                    else if(found.Role==Role.Mortar&&found.Weapon==gun)sound=Recording.Mortar;
                    else if(found.Role==Role.Sniper)sound=Recording.Marksman;
                    else if(found.Role==Role.LightMachineGun||found.Role==Role.MachineGun)
                        sound=Recording.MachineGun;
                    else sound=Recording.Rifle;
                }
                else if(unit.TryGetComponent<FieldWeapon>(out var mount)&&mount.Gun==gun)
                    sound=SupportTeams.Cannon(gun.info)?Recording.FieldGun:Recording.BurstCannon;
                else return false;
                if(!RecordingBank.Has(sound))return false;
                var muzzles=F.Get<Transform[]>(gun,"muzzles");
                var origin=muzzles!=null&&muzzles.Length>0&&muzzles[0]!=null?muzzles[0].position:gun.transform.position;
                return TryReport(sound,origin,inside);
            }
            catch(Exception e)
            {
                if(!warned){warned=true;Plugin.Log.LogWarning("Recorded report failed, using native sound. "+e.Message);}
                return false;
            }
        }

        internal static void Report(Recording sound,Vector3 origin,bool enclosed=false) => TryReport(sound,origin,enclosed);
        private static bool TryReport(Recording sound,Vector3 origin,bool enclosed)
        {
            bool heavy=sound==Recording.Mortar||sound==Recording.FieldGun||sound==Recording.Launcher;
            bool cannon=sound==Recording.BurstCannon;
            float range=heavy?1700f:cannon?1000f:680f;
            if(Plugin.ReportGain?.Value<=0)return true; // Explicit mute is not a playback error.
            if(!TryListenerPosition(out var listenerPosition))return false;
            float meters=Vector3.Distance(listenerPosition,origin);
            if(meters>=range)return true; // Intentional audio range.
            float delay=Mathf.Min(.84f,Mathf.Max(0,meters-12f)/343f);
            var bus=heavy?Bus.Heavy:Bus.Gun;
            float volume=heavy?.86f:cannon?.54f:sound==Recording.Marksman?.58f:.44f;
            if(!Play(sound,origin,bus,volume,range,1,0,enclosed,delay))return false;
            // At street level the nearest hard return starts earlier. At range
            // use the actual outdoor recording without a chain of raycasts.
            int b=(int)bus;
            if(nextTail[b]>Time.time||Plugin.ReflectionGain?.Value==0)return true;
            nextTail[b]=Time.time+(heavy?.22f:.31f);
            bool room=enclosed;
            // Spend at most one short ceiling test and two lateral queries
            // per reflection interval, irrespective of platoon or burst size.
            if(!room&&meters<115f)
                room=Physics.Raycast(origin,Vector3.up,5.1f,PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore);
            if(room)
            {
                Play(Recording.InteriorReturn,origin,Bus.Reflection,heavy?.36f:.27f,range,.98f,0,true,delay+.022f);
                return true;
            }
            if(meters<139f)
            {
                var toward=Vector3.ProjectOnPlane(listenerPosition-origin,Vector3.up);
                var across=toward.sqrMagnitude<.025f?Vector3.right:Vector3.Cross(toward,Vector3.up).normalized;
                bool wall=false;Vector3 at=origin;float threshold=39;
                for(int side=-1;side<=1;side+=2)
                {
                    if(!Physics.Raycast(origin,across*side,out var hit,threshold,PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore)
                        ||Mathf.Abs(hit.normal.y)>.56f||hit.distance<.36f)continue;
                    threshold=hit.distance;at=hit.point;wall=true;
                }
                if(wall)
                {
                    float reach=Vector3.Distance(at,listenerPosition);
                    float extra=Mathf.Clamp((threshold+reach-meters)/343f,.018f,.21f);
                    float strength=Mathf.Lerp(.30f,.115f,threshold/39f);
                    Play(Recording.FacadeReturn,at,Bus.Reflection,strength,range,heavy?.83f:1,0,false,delay+extra);
                    return true;
                }
            }
            Play(heavy||cannon?Recording.LowTail:Recording.ReportTail,origin,Bus.Reflection,
                heavy?.39f:.24f,range*1.2f,.96f,0,false,delay+(heavy?.22f:.108f));
            return true;
        }
    }
}