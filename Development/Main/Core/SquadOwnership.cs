using NuclearOption.Networking;
namespace NOInfantry.Squads
{
    internal static class SquadOwnership
    {
        internal static bool Allows(bool sameFaction, ulong owner, ulong commander)
            => sameFaction && (owner==0 || owner==commander);

        internal static bool HasOwner(Squad squad)
            => squad!=null&&(squad.CommandOwner!=0||squad.CommandPlayerId!=0);

        // Sessions can share a platform ID, particularly in local multiplayer.
        // Never treat a zero platform ID as public when a live player owns it.
        internal static bool CanCommand(Squad squad,Player player)
            => squad!=null && squad.Vehicle!=null && player!=null && player.HQ!=null &&
               (squad.CommandPlayerId==0||squad.CommandPlayerId==player.NetId) &&
               Allows(squad.Vehicle.HQ.Value==player.HQ,squad.CommandOwner,player.SteamID);

        internal static bool CanCollect(Squad squad,Player pilot)
            => !HasOwner(squad)||CanCommand(squad,pilot);

        internal static void SetOwner(Squad squad,Player player)
        {
            if(!squad||!squad.Server)return;
            squad.CommandPlayerId=player?player.NetId:0;
            squad.CommandOwner=player?player.SteamID:0;
            SquadNet.Dirty=true;
        }

        internal static void RecordDeployment(Squad squad,Player pilot)
        {
            if(squad==null||!squad.Server||HasOwner(squad)||pilot==null||
               pilot.HQ==null||squad.Vehicle.HQ.Value!=pilot.HQ)return;
            SetOwner(squad,pilot);
        }
    }
}
