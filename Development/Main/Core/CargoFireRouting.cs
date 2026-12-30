using System.Collections.Generic;
using HarmonyLib;
namespace NOInfantry.Squads
{
    // A cargo release is not a missile salvo at the currently locked targets.
    // Keep native Ready/Safety/LaunchMount/networking, but cap this invocation
    // to one target without editing the player's actual target selection.
    [HarmonyPatch(typeof(WeaponManager),"Fire")]
    internal static class CargoFireRouting
    {
        private static void Prefix(WeaponManager __instance,out List<Unit> __state)
        {
            __state=null;
            if(!MenuFlightSafety.CargoStation(F.Get<WeaponStation>(__instance,"currentWeaponStation")))return;
            var targets=F.Get<List<Unit>>(__instance,"targetList");
            if(targets==null||targets.Count<2)return;
            __state=targets;F.Set(__instance,"targetList",new List<Unit>{targets[0]});
        }
        private static void Finalizer(WeaponManager __instance,List<Unit> __state)
        {if(__state!=null)F.Set(__instance,"targetList",__state);}
    }
}
