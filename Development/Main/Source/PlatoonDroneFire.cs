using HarmonyLib;

namespace NOInfantry.Squads
{
    internal static partial class VcsDeployment
    {
        // Autonomous drone trucks use a launch reservation instead of a
        // WeaponStation. Their preparation and final release both call
        // Available(), so the same vehicle order also cancels a pending job.
        [HarmonyPrefix,HarmonyPatch(typeof(GroundDroneLauncher),"Available")]
        static bool DroneHold(GroundVehicle ___vehicle,ref bool __result)
        {
            if(fireOrders.Count==0||!___vehicle||!___vehicle.IsServer||
               !fireOrders.TryGetValue(___vehicle,out var order)||order.Net!=___vehicle.NetId||
                order.Side!=___vehicle.NetworkHQ)return true;
            __result=false;
            return false;
        }
    }
}
