using NuclearOption.Networking;
namespace NOInfantry.Squads
{
    internal static class SquadOwnership
    {
        internal static bool Allows(bool sameFaction, ulong owner, ulong commander)
            => sameFaction && (owner==0 || owner==commander);

        internal static bool CanCommand(Squad squad,Player player)
            => squad!=null && squad.Vehicle!=null && player!=null && player.HQ!=null &&
               Allows(squad.Vehicle.HQ.Value==player.HQ,squad.CommandOwner,player.SteamID);

        internal static bool CanCollect(Squad squad,Player pilot)
            => squad.CommandOwner==0 || CanCommand(squad,pilot);

        internal static void RecordDeployment(Squad squad,Player pilot)
        {
            if(squad==null||!squad.Server||squad.CommandOwner!=0||pilot==null||pilot.SteamID==0||
               pilot.HQ==null||squad.Vehicle.HQ.Value!=pilot.HQ)return;
            squad.CommandOwner=pilot.SteamID;
            SquadNet.Dirty=true;
        }
    }
}