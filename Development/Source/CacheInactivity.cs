using System;

namespace NOInfantry.Squads
{
    // Pure game-inventory lifetime bookkeeping. Only explicitly AI-created caches
    // are armed; a refill alone is not use. The caller supplies scaled game time.
    internal sealed class CacheInactivity
    {
        internal const float GraceSeconds = 20f * 60f;
        internal bool Armed { get; private set; }
        internal float LastActivity { get; private set; }
        private float lastObserved, stock;

        internal void Arm(bool aiCreated, float now, float capacity)
        {
            if(Armed || !aiCreated || !Finite(now) || !Finite(capacity)) return;
            Armed = true;
            LastActivity = lastObserved = now;
            stock = capacity;
        }

        internal void Observe(float now, float capacity)
        {
            if(!Armed || !Finite(now) || !Finite(capacity)) return;
            if(now < lastObserved || capacity < stock) LastActivity = now;
            lastObserved = now;
            stock = capacity;
        }

        internal bool Expired(float now) => Armed && Finite(now) && now >= LastActivity && now - LastActivity >= GraceSeconds;
        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
