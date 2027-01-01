// Private graphical test. Supply only the local rifle input. No audio,
// gameplay counters, mission music state or player preferences are written.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;

[BepInPlugin("leo.vcs.musictest","BattleSpace native music observation","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    static VcsPeerTest instance;
    Harmony hooks;
    ConfigEntry<int> step;
    Squad squad;
    Player player;
    Aircraft original;
    object music;
    float parked=-1,claimed=-1,began=-1,lastShot=-1,releaseTime=-1;
    float initial,peak,level,average,air,slider,master,sourceVolume,priorVolume;
    int baselineLayer=-1,peakLayer=-1,index=-1,updates,extra,nativeFrames,rounds,ammo,spent,emissions,errors;
    int firstSample=-1;
    bool requested,ready,trigger,selected,playback,foreground,muted,listenerPaused,returning,complete;
    AudioSource watched;
    string status="Waiting for parked aircraft",limits="",muteReason="";
    bool Fired=>rounds>=12&&emissions>=12&&spent>=12;
    bool Raised=>Fired&&peak>initial+.04f&&peakLayer>baselineLayer&&extra>=3;
    bool Output=>Raised&&selected&&(playback||muted&&Time.time-began>=14);
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"ready",ready},{"fired",Fired},{"raised",Raised},{"selected",selected},{"playback",playback},
        {"muted",muted},{"output",Output},{"handoff",complete},{"errors",errors},{"status",status},
        {"baseline",initial},{"peak",peak},{"baselineLayer",baselineLayer},{"peakLayer",peakLayer},
        {"rounds",rounds},{"spawned",emissions},{"spent",spent},{"extra",extra},{"nativeFrames",nativeFrames},
        {"layers",limits},{"audio",$"master {master:F2}, music {slider:F2}, listener {AudioListener.volume:F2}, source {sourceVolume:F2}, foreground {foreground}, muted {muteReason}"},
        {"native",$"updates {updates}, intensity {level:F4}, layer {index}, average {average:F4}, aircraft {air:F4}"}
    };
    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic")){enabled=false;return;}
        instance=this;
        step=Config.Bind("Probe","Step",0,"1 fire, 2 return to aircraft");
        hooks=new Harmony("leo.vcs.musictest");
        HarmonyMethod Hook(string method)=>new HarmonyMethod(typeof(VcsPeerTest),method);
        hooks.Patch(AccessTools.DeclaredMethod(typeof(Aircraft).Assembly.GetType("DynamicMusic"),"Update"),
            prefix:Hook(nameof(Before)),postfix:Hook(nameof(After)));
        hooks.Patch(AccessTools.Method(typeof(Vcs),"ReadInput"),postfix:Hook(nameof(Rifle)));
        hooks.Patch(AccessTools.Method(typeof(Gun),"SpawnBullet"),postfix:Hook(nameof(Emission)));
    }
    void OnDestroy(){instance=null;hooks?.UnpatchSelf();}
    static T Field<T>(object value,string key)=>(T)AccessTools.Field(value.GetType(),key).GetValue(value);
    void Fail(string message){if(errors++==0){trigger=false;status=message;Logger.LogError(message);}}
    static void Rifle(ref VcsInput __result)
    {
        var q=instance;
        if(!q||!q.squad||VcsLink.Local!=q.squad||VcsLink.Index!=1||q.returning)return;
        // A series of short pulls, aimed down at empty terrain. The game
        // controls rate, magazine consumption and projectile generation.
        __result=new VcsInput{Slot=0,Yaw=90,Pitch=24,Fire=q.trigger};
    }
    static void Emission(Gun __instance)
    {
        var q=instance;
        if(q&&q.began>=0&&!q.returning&&q.squad&&VcsLink.Local==q.squad&&
           InfantryTurretIndex.Shooter(__instance)==q.squad.Members[1])q.emissions++;
    }
    static void Before(object __instance,out float __state)
    {
        __state=Field<float>(__instance,"averageIntensity");
    }
    static void After(object __instance,float __state)
    {
        var q=instance;
        if(!q||q.complete||q.errors!=0||!q.requested||!MissionManager.IsRunning||Time.deltaTime<=0)return;
        try{q.Observe(__instance,__state);}catch(Exception e){q.Fail(e.GetBaseException().Message);}
    }
    void Observe(object value,float previous)
    {
        if(music==null)
        {
            music=value;
            var layers=Field<Array>(value,"layers");
            limits=string.Join(", ",layers.Cast<object>().Select(l=>Field<float>(l,"minIntensity").ToString("F3")));
            slider=AudioMixerVolume.GetPref(AudioMixerVolume.Music);
            master=AudioMixerVolume.GetPref(AudioMixerVolume.Master);
        }
        if(!ReferenceEquals(music,value))return;
        updates++;
        level=Field<float>(value,"intensity");
        index=Field<int>(value,"activeLayerIndex");
        average=Field<float>(value,"averageIntensity");
        bool flying=Field<bool>(value,"inAircraft");
        var tracker=Field<IntensityTracker>(value,"intensityTracker");
        air=flying&&tracker?tracker.Intensity:0;
        // The native Update applies this lerp to its clamped input. This
        // comparison uses only game fields before and after the real Update.
        float stock=Mathf.Lerp(previous,Mathf.Clamp01(air),Time.deltaTime/Field<float>(value,"decayTime"));
        if(returning)
        {
            bool restored=!VcsLink.Local&&!VcsView.Active&&GameManager.GetLocalAircraft(out var aircraft)&&
                aircraft==original&&flying&&tracker&&Mathf.Abs(average-stock)<.000001f;
            nativeFrames=restored?nativeFrames+1:0;
            return;
        }
        if(began<0||!VcsLink.Local||VcsLink.Shots==0)return;
        if(average>stock+.000001f)extra++;
        peak=Mathf.Max(peak,level);peakLayer=Math.Max(peakLayer,index);
        foreground=MusicManager.i&&MusicManager.i.IsPlaying();
        if(index<=baselineLayer||index<0||!Field<bool>(value,"playing"))return;
        var layer=Field<Array>(value,"layers").GetValue(index);
        var clip=Field<AudioClip>(layer,"clip");
        var sources=Field<Dictionary<AudioClip,AudioSource>>(value,"sources");
        if(!clip||!sources.TryGetValue(clip,out var source)||!source||source.clip!=clip||
           Field<string>(value,"currentClip")!=clip.name)return;
        selected=true;
        sourceVolume=Mathf.Max(sourceVolume,source.volume);
        listenerPaused=AudioListener.pause&&!source.ignoreListenerPause;
        muteReason=master<=0?"master slider":slider<=0?"music slider":source.mute?"source":
            listenerPaused?"listener paused":AudioListener.volume<=0&&!source.ignoreListenerVolume?"listener volume":"";
        muted=muteReason!="";
        if(watched!=source){watched=source;firstSample=-1;priorVolume=0;}
        if(!source.isPlaying||source.volume<.01f)return;
        int sample=source.timeSamples;
        if(firstSample<0){firstSample=sample;priorVolume=source.volume;}
        else if(sample!=firstSample&&source.volume>=priorVolume)playback=true;
    }
    void LateUpdate()
    {
        if(errors!=0||complete||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try{Run(Time.time);}catch(Exception e){Fail(e.GetBaseException().Message);}
    }
    void Run(float now)
    {
        if(!requested)
        {
            if(!GameManager.GetLocalPlayer<Player>(out player)||!player||!player.HQ||player.AircraftSpawnPending||
               !GameManager.GetLocalAircraft(out original)||!original||!original.IsLanded()||!original.rb||
               original.rb.linearVelocity.sqrMagnitude>4||!DynamicMap.i){parked=-1;return;}
            if(parked<0)parked=now;
            if(now-parked<2)return;
            squad=Squad.Live.FirstOrDefault(x=>x&&x.Server&&x.Initialized&&x.Spec.Key=="FPV_TEAM"&&
                x.Mode==SquadMode.Ground&&x.Members[1].Role==Role.Rifle&&VcsRules.Eligible(x,1)&&SquadOwnership.CanCommand(x,player));
            if(!squad)return;
            NavigationPolicy.Hold(squad);
            if(DynamicMap.mapMaximized)DynamicMap.i.Minimize();
            VcsLink.Take(squad,1);requested=true;status="Taking rifleman";return;
        }
        if(returning)
        {
            if(now-releaseTime>2&&nativeFrames>=8&&!VcsLink.Pending&&VcsLink.Assignment(squad)==0)
            {complete=true;status="Parked aircraft and native music input restored";}
            return;
        }
        if(VcsLink.Local!=squad||VcsLink.Index!=1||!VcsView.Active||!VcsLink.Controls(player,squad))
        {if(ready)Fail("Lost infantry control before release");return;}
        if(!ready)
        {
            if(claimed<0)claimed=now;
            if(now-claimed<2||updates<5||VcsLink.Ammo<12)return;
            if(!VcsKit.Primary||VcsLink.Shots!=0){Fail("Expected a fresh rifle before firing");return;}
            ready=true;status="Rifle ready, native music baseline recorded";
        }
        if(began<0)
        {
            initial=peak=level;baselineLayer=peakLayer=index;ammo=VcsLink.Ammo;
            if(step.Value!=1)return;
            began=now;status="Firing rifle";
        }
        if(rounds!=VcsLink.Shots){rounds=VcsLink.Shots;lastShot=now;}
        spent=Math.Max(spent,ammo-VcsLink.Ammo);
        trigger=rounds<Math.Min(ammo-1,24)&&now-began<24&&now-lastShot>.32f;
        if(Fired)status=Output?"Layer confirmed":"Waiting for native layer selection and playback";
        if(step.Value!=2)return;
        if(!Output){Fail("Release before native music evidence");return;}
        trigger=false;returning=true;releaseTime=now;status="Returning to native flight music";
        VcsLink.Release();
    }
}
