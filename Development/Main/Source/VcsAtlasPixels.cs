using System;
using System.Threading.Tasks;
using UnityEngine;

namespace NOInfantry.Squads
{
    // One background worker during loading. Only value types and managed
    // pixel buffers go here. Unity textures and materials stay on the main thread.
    internal sealed class VcsAtlasPixels
    {
        internal readonly Color32[] Albedo, Packed, Normals;
        internal VcsAtlasPixels(Color32[] albedo, Color32[] packed, Color32[] normals)
        {
            Albedo=albedo;
            Packed=packed;
            Normals=normals;
        }

        static Task<VcsAtlasPixels> gloves,cannon;

        internal static void Warm()
        {
            gloves=Task.Run(()=>Prepare(VcsTailor.MakePixels));
            cannon=gloves.ContinueWith(_=>Prepare(CannonFinish.MakePixels),TaskScheduler.Default);
        }

        static VcsAtlasPixels Prepare(Func<VcsAtlasPixels> generate)
        {
            try { return generate(); }
            catch(Exception) { return null; } // Retry through the normal path on first use.
        }

        // Called only on the main thread. Release each CPU buffer after use.
        // Never block a frame waiting for a worker or depend on warmup for correctness.
        static VcsAtlasPixels Take(ref Task<VcsAtlasPixels> slot,Func<VcsAtlasPixels> generate)
        {
            var task=slot;
            slot=null;
            if(task!=null && task.Status==TaskStatus.RanToCompletion)
            {
                var ready=task.Result;
                if(ready!=null)return ready;
                Debug.LogWarning("NOInfantry: BattleSpace texture warmup failed. Regenerating on demand.");
            }
            return generate();
        }

        internal static VcsAtlasPixels Gloves()=>Take(ref gloves,VcsTailor.MakePixels);
        internal static VcsAtlasPixels Cannon()=>Take(ref cannon,CannonFinish.MakePixels);
    }
}
