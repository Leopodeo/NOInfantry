namespace NOInfantry.Squads
{
    internal static class TransportPauseProgress
    {
        internal const float ClearForRelease=5f;
        internal enum Step { Wait, Resume }

        internal static Step Update(float now, float retryAt, bool warning, ref float clearSince)
        {
            if (warning)
            {
                clearSince = -1f;
                return Step.Wait;
            }
            if (now < retryAt) return Step.Wait;
            if (clearSince < 0f) clearSince = now;
            return now - clearSince >= 1f ? Step.Resume : Step.Wait;
        }
    }
}
