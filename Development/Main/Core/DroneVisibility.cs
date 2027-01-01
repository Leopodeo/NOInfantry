using HarmonyLib;
using NuclearOption.Jobs;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class DroneVisibility
    {
        internal const float RadarRange=6000f, VisualRange=2000f;

        internal static bool Within(TargetDetector detector,Unit target,float range)
        {
            if(!ReconDroneAirframe.Is(target))return true;
            if(ReconDroneAirframe.IsFpv(target))
                range=range==RadarRange?0f:ReconDroneAirframe.IsWing(target)?
                    ReconDroneAirframe.WingOpticalSignature:ReconDroneAirframe.FpvOpticalSignature;
            if(range<=0)return false;
            var scanner=detector.GetScanPoint();
            return scanner!=null&&(target.transform.position-scanner.position).sqrMagnitude<=range*range;
        }

        [HarmonyPatch(typeof(DetectorManager),"RequestRadarCheck")]
        private static class RadarReports
        {
            private static bool Prefix(TargetDetector __0,Unit __1)=>Within(__0,__1,RadarRange);
        }

        [HarmonyPatch(typeof(TargetDetector),"InVisualRange")]
        private static class OpticalReports
        {
            private static void Postfix(TargetDetector __instance,Unit __0,ref bool __result)
            {
                if(__result)__result=Within(__instance,__0,VisualRange);
            }
        }
    }
}
