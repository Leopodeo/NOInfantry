using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;

[BepInPlugin("leo.vcs.comms","VCS intercom test","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
public sealed class VcsPeerTest : BaseUnityPlugin
{
    ConfigEntry<int> step;
    int fired,verified,played,samples,errors;
    bool ready;
    string reason="";
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"ready",ready},{"played",played},{"verified",verified},{"samples",samples},{"errors",errors},
        {"reason",reason},{"rate",AudioSettings.outputSampleRate},{"gain",Vcs.Gain}
    };
    void Awake()
    {
        if(Environment.GetCommandLineArgs().Contains("-agentic"))
            step=Config.Bind("Probe","Step",0,"Play cue (1 through 6)");
    }
    void Update()
    {
        if(step==null||errors!=0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try
        {
            ready=Vcs.Gain>0f&&AudioSettings.outputSampleRate>0&&AudioSettings.dspTime>.01;
            if(!ready||step.Value<=fired||step.Value<1||step.Value>6)return;
            fired=step.Value;
            int id=fired-1;
            VcsAudio.Cue(id);
            var clips=(AudioClip[])AccessTools.Field(typeof(VcsAudio),"clips").GetValue(null);
            var clip=clips[id];
            var source=(AudioSource)AccessTools.Field(typeof(VcsAudio),"source").GetValue(null);
            if(!clip||clip.channels!=1||clip.frequency!=48000||clip.loadState!=AudioDataLoadState.Loaded)
                throw new Exception("Incomplete or missing intercom clip "+id);
            samples=clip.samples;
            using var stream=typeof(VcsAudio).Assembly.GetManifestResourceStream("VCS.Radio"+id);
            using var buffer=new MemoryStream();
            stream.CopyTo(buffer);
            var bytes=buffer.ToArray();
            var data=new float[samples];
            if(samples<=0||samples*2!=bytes.Length||!clip.GetData(data,0))throw new Exception("Missing samples");
            float peak=0;
            for(int j=0;j<samples;j++)
            {
                if(Mathf.Abs(data[j]-BitConverter.ToInt16(bytes,j*2)/32768f)>.0001f)
                    throw new Exception("PCM mismatch in clip "+id);
                peak=Mathf.Max(peak,Mathf.Abs(data[j]));
            }
            if(!(peak>.01f&&peak<1f))throw new Exception("Unexpected peak level");
            verified++;
            if(!source||source.mute||source.volume<=0||!source.isPlaying)
                throw new Exception("VCS source did not begin playback");
            played=fired;
        }
        catch(Exception ex){errors++;reason=ex.Message;Logger.LogError(ex);}
    }
}
