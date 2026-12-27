using System;
using System.IO;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

namespace NOInfantry.Squads
{
    // One bank per client. Components only retain a clip for the duration of a
    // voice. Native audio is still available while the pack is being decoded.
    internal static class RecordingBank
    {
        private static readonly AudioClip[][] rows = new AudioClip[(int)Recording.Count][];
        private static readonly byte[] last = new byte[rows.Length];
        private static uint sequence = 0xa39b73f1;
        private static bool loading;
        internal static bool Finished { get; private set; }
        internal static int Decoded { get; private set; }
        internal static bool Ready => Finished && Decoded == RecordingIndex.Clips;
        internal static void Preload()
        {
            if (!loading && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                Load().Forget();
        }

        internal static async UniTask Load()
        {
            if (Finished) return;
            if (loading) { await UniTask.WaitUntil(()=>Finished); return; }
            loading=true;
            var folder=Path.Combine(Path.GetDirectoryName(typeof(RecordingBank).Assembly.Location),"Audio");
            try
            {
                if (!Directory.Exists(folder))
                {
                    Plugin.Log.LogWarning("NO Infantry Audio folder missing. Keeping native sound effects.");
                    return;
                }
                // Small independent loader. Speech is optional and never holds
                // back the effects or the game's launch.
                CharacterRecordings.Load(folder).Forget();
                for (int i=0;i<rows.Length;i++)
                {
                    var row=rows[i]=new AudioClip[RecordingIndex.Variants[i]];
                    for (int k=0;k<row.Length;k++)
                    {
                        string id=((Recording)i).ToString()+"-"+k;
                        string path=Path.Combine(folder,id+".ogg");
                        if (!File.Exists(path)) continue;
                        try
                        {
                            using var request=UnityWebRequestMultimedia.GetAudioClip(new Uri(path).AbsoluteUri,AudioType.OGGVORBIS);
                            await request.SendWebRequest();
                            if (request.result!=UnityWebRequest.Result.Success) continue;
                            var clip=DownloadHandlerAudioClip.GetContent(request);
                            if (clip==null||clip.samples==0) continue;
                            clip.name="NO Infantry "+id;
                            clip.hideFlags=HideFlags.DontUnloadUnusedAsset;
                            row[k]=clip;
                            Decoded++;
                        }
                        catch(Exception ex) { Plugin.Log.LogWarning("Recording "+id+" is unavailable. "+ex.Message); }
                    }
                }
                var status="Recorded audio "+Decoded+"/"+RecordingIndex.Clips+" clips decoded.";
                if (Decoded!=RecordingIndex.Clips) Plugin.Log.LogWarning(status);
                else Plugin.Log.LogInfo(status);
            }
            finally { Finished=true; }
        }

        // Local variation must not advance Unity's random stream used by the game.
        internal static float Variation()
        {
            sequence^=sequence<<13; sequence^=sequence>>17; sequence^=sequence<<5;
            return (sequence&0xffffu)/65536f;
        }
        internal static bool Has(Recording sound)
        {
            var row=rows[(int)sound];
            if(row!=null)for(int i=0;i<row.Length;i++)if(row[i]!=null)return true;
            return false;
        }
        internal static AudioClip Pick(Recording sound)
        {
            int id=(int)sound;
            var row=rows[id];
            if (row==null) return null;
            if (row.Length==1) return row[0];
            int i=(last[id]+1+(int)(Variation()*(row.Length-1)))%row.Length;
            for (int b=0;b<row.Length;b++,i=(i+1)%row.Length)
                if (row[i]!=null){last[id]=(byte)i;return row[i];}
            return null;
        }
    }
}