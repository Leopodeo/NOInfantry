using UnityEngine;
namespace NOInfantry.Squads
{
    // Shared tempo for time-based infantry handling; never multiply physics dt,
    // gravity, carrier speed, or freefall. Existing per-action settings remain bases.
    internal static class DeploymentTempo
    {
        internal static float Value { get { return Plugin.DeploymentTempo==null?1f:Mathf.Clamp(TransportPolicy.DeploymentTempo,.5f,2f); } }
        internal static float Walking { get { return TransportPolicy.DismountSpeed*Value; } }
        internal static float Duration(float baseSeconds) { return baseSeconds/Value; }
    }
}
