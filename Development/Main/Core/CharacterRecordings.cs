using System;
using System.IO;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.Networking;
using Cysharp.Threading.Tasks;

namespace NOInfantry.Squads
{
    // Private to the listener. Neither the voice IDs nor their timing are
    // serialized, and none of these methods advances the simulation RNG.
    internal enum Reaction : byte
    {
        Ready, Exit, Jump, Rope, Land, Hit, Hurt, Contact, Reload, Moving, Cover, Groan, Rescue, Count
    }

    internal static class CharacterRecordings
    {
        private sealed class Actor
        {
            internal string Name;
            internal AudioClip[] Voice;
        }
        private static readonly List<Actor> bdf=new List<Actor>(20),pala=new List<Actor>(20);
        private const int SamplesPerSecond=24000;
        internal static int BdfCount=>bdf.Count;
        internal static int PalaCount=>pala.Count;
        internal static int LoadedCalls {get; private set;}
        internal static bool Finished {get; private set;}
        private static bool loading;

        // A single Vorbis sheet per performer. Decode once, retain only the
        // short individual takes. No file opens, lookups by name or slicing
        // from the animation loop, even if a large stick lands all together.
        internal static async UniTask Load(string audio)
        {
            if(loading||Finished||SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null)return;
            loading=true;
            try
            {
                string dir=Path.Combine(audio,"Cast"),manifest=Path.Combine(dir,"cast.tsv");
                if(!File.Exists(manifest))return;
                var unique=new HashSet<string>();
                foreach(string line in File.ReadAllLines(manifest))
                {
                    if(unique.Count>=64)break;
                    string[] fields=line.Split('\t');
                    if(fields.Length!=1+(int)Reaction.Count)continue;
                    string name=fields[0];
                    int length=name.StartsWith("BDF",StringComparison.Ordinal)?3:
                       name.StartsWith("PALA",StringComparison.Ordinal)?4:0;
                    if(length==0||name.Length!=length+2||name[length]<'0'||name[length]>'9'||
                       name[length+1]<'0'||name[length+1]>'9'||!unique.Add(name))continue;
                    string path=Path.Combine(dir,name+".ogg");
                    if(!File.Exists(path))continue;
                    AudioClip sheet=null;
                    var actor=new Actor{Name=name,Voice=new AudioClip[(int)Reaction.Count]};
                    bool accepted=false;
                    try
                    {
                        using var request=UnityWebRequestMultimedia.GetAudioClip(new Uri(path).AbsoluteUri,AudioType.OGGVORBIS);
                        var decoder=(DownloadHandlerAudioClip)request.downloadHandler;
                        decoder.streamAudio=false;
                        decoder.compressed=false;
                        await request.SendWebRequest();
                        if(request.result!=UnityWebRequest.Result.Success)continue;
                        sheet=DownloadHandlerAudioClip.GetContent(request);
                        if(sheet==null||sheet.channels!=1||sheet.frequency!=SamplesPerSecond)continue;
                        int offset=0;
                        for(int i=0;i<actor.Voice.Length;i++)
                        {
                            if(!int.TryParse(fields[i+1],NumberStyles.None,CultureInfo.InvariantCulture,out int count)
                             ||count<2400||count>SamplesPerSecond*3||offset+count>sheet.samples)break;
                            var samples=new float[count];
                            if(!sheet.GetData(samples,offset))break;
                            var clip=AudioClip.Create("NO Infantry "+name+" "+(Reaction)i,count,1,SamplesPerSecond,false);
                            actor.Voice[i]=clip;
                            if(clip==null||!clip.SetData(samples,0))break;
                            clip.hideFlags=HideFlags.DontUnloadUnusedAsset;
                            offset+=count;
                            accepted=i==actor.Voice.Length-1 && offset==sheet.samples;
                        }
                        if(accepted)
                        {
                            (length==3?bdf:pala).Add(actor);
                            LoadedCalls+=actor.Voice.Length;
                        }
                    }
                    catch(Exception e)
                    {
                        Plugin.Log.LogWarning("Unavailable voice "+name+". "+e.Message);
                    }
                    finally
                    {
                        if(sheet!=null)UnityEngine.Object.Destroy(sheet);
                        if(!accepted)foreach(var take in actor.Voice)if(take!=null)UnityEngine.Object.Destroy(take);
                    }
                    await UniTask.Yield();
                }
                Plugin.Log.LogInfo("Infantry cast "+BdfCount+" BDF, "+PalaCount+" PALA. "+LoadedCalls+" calls ready.");
            }
            catch(Exception e){Plugin.Log.LogWarning("Infantry voice pack unavailable. "+e.Message);}
            finally {Finished=true;loading=false;}
        }

        // Wait for the roster to be complete so an actor never changes in
        // mid-sentence as new rows load. Slots are unique within one squad.
        internal static AudioClip Take(InfantryFactionLook side,uint identity,int slot,Reaction call)
        {
            if(!Finished||slot<0||call>=Reaction.Count)return null;
            var actors=side==InfantryFactionLook.BDF?bdf:side==InfantryFactionLook.PALA?pala:null;
            if(actors==null||actors.Count==0)return null;
            uint h=unchecked((identity^(identity>>16))*0x7feb352du);
            h^=h>>15;
            int first=(int)(h%(uint)actors.Count);
            return actors[(first+slot)%actors.Count].Voice[(int)call];
        }
    }
}
