
namespace NOInfantry.Squads
{
    internal static class CarrierResumePolicy
    {
        internal static bool ShouldResume(bool originallyHeld,bool routeExisted,bool destinationChanged,
            bool alreadyDriving,float distanceSquared)
        {
            return !originallyHeld && routeExisted && !destinationChanged && !alreadyDriving && distanceSquared>625f;
        }
    }
}
