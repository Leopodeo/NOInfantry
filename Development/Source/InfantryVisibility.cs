using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class InfantryVisibility
    {
        internal const float FieldOptical=3500f, FieldRadar=.3f;
        internal static bool Special(TeamSpec spec)=>spec!=null&&(spec.Key=="CSAR_SF"||spec.Key==FieldSpotter.Key);
        internal static float RangeScale(TeamSpec spec)=>Special(spec)?(Plugin.SpecialOpticalScale?.Value??1f/3f):1f;
        internal static bool Matched=>Plugin.MatchEmplacementVisibility?.Value==true;

        internal static float Optical(TeamSpec spec)
        {
            float basis=Matched?FieldOptical:Plugin.OpticalVisibility.Value;
            // SOF and its observer variant share the only exception. Specialist
            // equipment (including a parachute) no longer conceals a whole team.
            return basis*RangeScale(spec);
        }

        internal static float Firing(TeamSpec spec)
        {
            // Weapon.TrackFiringVisibility adds this amount to the current
            // visibility and subtracts it again after firing stops.
            if(Special(spec))return Matched?0f:Plugin.SpecialFiringIncrease.Value;
            if(!Matched)return Plugin.FiringVisibility.Value;
            var donor=CannonPresentation.Donor;
            return Matched&&donor&&donor.info?donor.info.visibilityWhenFired:Plugin.FiringVisibility.Value;
        }

        internal static float Radar(TeamSpec spec)
        {
            return Matched||Plugin.MatchEmplacementRadar.Value?FieldRadar:spec.Members.Length*Plugin.RadarPerSoldier.Value;
        }
    }
}
