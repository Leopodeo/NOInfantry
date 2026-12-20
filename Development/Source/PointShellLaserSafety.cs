using HarmonyLib;
namespace NOInfantry.Squads
{
    // An area mission has no target Unit. Native shell SlowChecks asks this
    // API even for that valid state; Dictionary.TryGetValue(null) throws.
    [HarmonyPatch(typeof(FactionHQ),"IsTargetLased")]
    internal static class PointShellLaserSafety
    {private static bool Prefix(Unit __0,ref bool __result){if(__0!=null)return true;__result=false;return false;}}
}
