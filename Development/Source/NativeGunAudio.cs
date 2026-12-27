using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    [HarmonyPatch(typeof(Gun),"ShotSound")]
    internal static class NativeGunAudio
    {
        [HarmonyPriority(Priority.First)]
        private static bool Prefix(Gun __instance)
        {
            var unit=__instance.attachedUnit;
            if(unit==null||ReplicaFire.Emission(__instance))return false;
            // Unit detail is updated in batches by the camera. It can lag a
            // spectator cut by seconds. Positional reports have a real listener,
            // finite range and voice pool. Only the native fallback needs LOD.
            if(FieldAudio.ReplaceReport(__instance))return false;
            if(unit.displayDetail<1f)return false;
            var sources=F.Get<AudioSource[]>(__instance,"sources");
            if(sources==null||sources.Length==0||sources[0]==null)return false;

            var clips=F.Get<AudioClip[]>(__instance,"fireSounds");
            var start=F.Get<AudioClip>(__instance,"fireStart");
            if(sources.Length==1&&clips!=null&&clips.Length>0)return true;
            if(sources.Length>1&&sources[1]!=null&&sources[1].clip!=null&&start!=null)return true;

            // A donor can have a start clip without a one-shot array, or a
            // missing loop source at this LOD. Audio must not abort SpawnBullet.
            if(start==null&&clips!=null)
                foreach(var clip in clips)
                    if(clip!=null){start=clip;break;}
            if(start!=null)sources[0].PlayOneShot(start);
            return false;
        }
    }
}
