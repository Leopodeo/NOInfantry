using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class InfantryVisibility
    {
        private static bool Scout(TeamSpec spec) => spec.Key=="RECON" || spec.Key=="CSAR_SF";

        internal static float Optical(TeamSpec spec)
        {
            if(ParachutePlan.Capable(spec))return 20f;
            return Scout(spec)?Mathf.Min(250f,Plugin.OpticalVisibility.Value*.2f):Plugin.OpticalVisibility.Value;
        }

        internal static float Firing(TeamSpec spec)
        {
            if(ParachutePlan.Capable(spec))return 75f;
            return Scout(spec)?Mathf.Min(650f,Plugin.FiringVisibility.Value*.3f):Plugin.FiringVisibility.Value;
        }

        internal static float Radar(TeamSpec spec)
        {
            if(ParachutePlan.Capable(spec))return 0f;
            float perSoldier=Plugin.RadarPerSoldier.Value;
            return spec.Members.Length*(Scout(spec)?Mathf.Min(.01f,perSoldier*.08f):perSoldier);
        }
    }
}
