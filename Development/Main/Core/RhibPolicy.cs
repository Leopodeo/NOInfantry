// The game adapter owns all objects, orders and timers.
// Speeds in m/s, distances in metres, durations in seconds. Use local water level.
namespace NOInfantry.Squads
{
    internal static class RhibPolicy
    {
        internal const string TeamKey = "CSAR_SF";
        internal const int TeamSize = 8;
        internal const int MaxBoats = 1;
        internal const string CombinedMount = "cargoBayMount";
        internal const int RequiredBayMask = 1 | 2; // CargoBayOccupancy.Bays.Front | Rear
        internal const float MaxRampGap = .50f; // Signed lip height. Immersion is water contact.
        internal const float ResetRampGap = 1.5f; // Retract after a climb, pause through hover bobble.
        internal const float MaxReleaseSpeed = 50f / 3.6f, MaxVerticalSpeed = 1.5f;
        internal const float MinWaterDepth = 1.5f, ClearSeconds = 1f;
        internal const float ForwardSpeed = 60f * 1852f / 3600f, ApproachSpeed = 3f;
        internal const float ApproachRadius = 60f, LandingRadius = 8f;
        internal const float WaterArrivalRadius = 4f;
        internal const float MaxLandingSpeed = 0.75f;
        internal const float ShoreRange = 6f, ShoreStopSeconds = 8f, StoppedSpeed = .25f;
        internal const float RetrySeconds = 5f;
        internal const int MaxRetries = 3;

        internal enum Decision
        {
            WrongAircraft, AlreadyLoaded, BayConflict, NoRoom, Load,
            WaitForRamp, WaitForWater, WaitForHeight, SlowDown, WaitForClearance, Release
        }

        // Bay checks must include other cargo, occupied seats and the aircraft mass limit.
        internal static Decision Load(bool tarantula, int boats, string mount, int occupiedBays, int freeSeats, bool massFits)
        {
            if (!tarantula) return Decision.WrongAircraft;
            if (boats >= MaxBoats) return Decision.AlreadyLoaded;
            if (mount != CombinedMount || occupiedBays != 0) return Decision.BayConflict;
            if (freeSeats < TeamSize || !massFits) return Decision.NoRoom;
            return Decision.Load;
        }

        // Run only for an embarked package with an explicit release request.
        internal static Decision Release(bool rampOpen, bool overWater, float depth, float rampGap,
            float horizontalSpeed, float verticalSpeed, bool corridorClear, float continuousClearTime)
        {
            if (!rampOpen) return Decision.WaitForRamp;
            if (!overWater || !(depth >= MinWaterDepth)) return Decision.WaitForWater;
            if (!(rampGap <= MaxRampGap) || float.IsInfinity(rampGap)) return Decision.WaitForHeight;
            if (!(horizontalSpeed >= 0 && horizontalSpeed <= MaxReleaseSpeed &&
                  verticalSpeed >= -MaxVerticalSpeed && verticalSpeed <= MaxVerticalSpeed)) return Decision.SlowDown;
            if (!corridorClear || !(continuousClearTime >= ClearSeconds)) return Decision.WaitForClearance;
            return Decision.Release;
        }

        internal static bool Stopped(float speedSquared) => speedSquared <= StoppedSpeed*StoppedSpeed;
        internal static bool ReadyToLand(float stoppedAtShoreSeconds) => stoppedAtShoreSeconds >= ShoreStopSeconds;
        internal static float HullDistanceSquared(float side,float forward,float halfWidth,float stern,float bow)
        {
            float across=System.Math.Max(0f,System.Math.Abs(side)-halfWidth);
            float along=System.Math.Max(0f,System.Math.Max(stern-forward,forward-bow));
            return across*across+along*along;
        }
    }
}
