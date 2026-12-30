using System;
using System.IO;
using UnityEngine;
namespace NOInfantry.Squads
{
    internal static class VcsAudio
    {
        static readonly AudioClip[] clips=new AudioClip[6];
        static AudioSource source;
        static bool failed;
        internal static void Cue(int id)
        {
            if(failed||GameManager.IsHeadless||Vcs.Gain<=0||!Plugin.Instance)return;
            try
            {
                if(VcsSoundPack.Play("Radio"+id,null,Vcs.Gain))return;
                if(!source)
                {
                    source=Plugin.Instance.gameObject.AddComponent<AudioSource>();
                    source.playOnAwake=false;source.spatialBlend=0;source.priority=70;
                }
                if(!clips[id])
                {
                    var path=Path.Combine(Path.GetDirectoryName(Plugin.Instance.Info.Location),"VCS","Radio"+id+".pcm");
                    byte[] data;
                    using(var resource=typeof(VcsAudio).Assembly.GetManifestResourceStream("VCS.Radio"+id))
                    {
                        if(resource==null)data=File.ReadAllBytes(path);
                        else {using var buffer=new MemoryStream();resource.CopyTo(buffer);data=buffer.ToArray();}
                    }
                    var samples=new float[data.Length/2];
                    for(int i=0;i<samples.Length;i++)samples[i]=BitConverter.ToInt16(data,i*2)/32768f;
                    var clip=AudioClip.Create("VCS radio "+id,samples.Length,1,48000,false);
                    clip.SetData(samples,0);clips[id]=clip;
                }
                source.PlayOneShot(clips[id],Mathf.Clamp01(Vcs.Gain));
            }
            catch(Exception e){failed=true;Plugin.Log.LogWarning("Radio cues unavailable: "+e.Message);}
        }
        internal static void Clear()
        {
            if(source)UnityEngine.Object.Destroy(source);
            foreach(var clip in clips)if(clip)UnityEngine.Object.Destroy(clip);
        }
    }
}
