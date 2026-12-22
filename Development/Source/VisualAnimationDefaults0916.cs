using System;
using BepInEx.Configuration;

namespace NOInfantry.Squads
{
    internal static class VisualAnimationDefaults0916
    {
        internal const float Distance=5000f;
        internal const int WalkFrames=12;
        private const double Turn=2*Math.PI;
        internal static int WalkPoseIndex(float phase,float movement)
        {
            if(movement<=.08f||float.IsNaN(phase)||float.IsInfinity(phase))return -1;
            double wrapped=phase%Turn;
            if(wrapped<0)wrapped+=Turn;
            return (int)Math.Floor(wrapped*WalkFrames/Turn+.5)%WalkFrames;
        }
        internal static void Migrate(ConfigFile config,ConfigEntry<float> distance)
        {
            var migrated=config.Bind("Compatibility","WalkingAnimationDistanceMigration0916",false,
                "One-time migration of the old default 500 m walking animation budget. Custom distances and future edits are preserved.");
            if(migrated.Value)return;
            if(distance.Value==500f)distance.Value=Distance;
            migrated.Value=true;
            config.Save();
        }
    }
}
