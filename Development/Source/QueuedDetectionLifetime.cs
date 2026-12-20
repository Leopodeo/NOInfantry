using NuclearOption.Networking;
using HarmonyLib;
using NuclearOption.Jobs;

namespace NOInfantry.Squads
{
    // An asynchronous scene job can finish after the aircraft's player has
    // detached from its faction. The inactive receiver no longer owns that job.
    // Leave active receivers and all ordinary live results to the game.
    [HarmonyPatch(typeof(DetectionRequest), nameof(DetectionRequest.ProcessResult))]
    internal static class QueuedDetectionLifetime
    {
        private static bool noted;
        private static bool Prefix(ref DetectionRequest __instance)
        {
            var receiver=__instance.Detector;
            if(receiver==null||receiver.isActiveAndEnabled||
                !(receiver.GetAttachedUnit() is Aircraft aircraft))return true;
            var formerPlayer=aircraft.GetPlayer();
            if(formerPlayer==null||formerPlayer.HQ!=null)return true;
            if(!noted)
            {
                noted=true;
                Plugin.Log.LogInfo("Discarded a completed scene job for an inactive aircraft receiver with a detached player faction.");
            }
            return false;
        }
    }
}

