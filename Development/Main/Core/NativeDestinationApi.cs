using System;
using System.Reflection;
using HarmonyLib;
using NuclearOption.Networking;

namespace NOInfantry.Squads
{
    // One binding for the patch and internal calls. 0.35 added a
    // formation-command flag; independent infantry moves leave it false.
    internal static class NativeDestinationApi
    {
        private static readonly MethodInfo current = AccessTools.DeclaredMethod(typeof(UnitCommand), "ServerSetDestination",
            new[] { typeof(GlobalPosition), typeof(Player), typeof(bool) });
        private static readonly MethodInfo legacy = current == null
            ? AccessTools.DeclaredMethod(typeof(UnitCommand), "ServerSetDestination", new[] { typeof(GlobalPosition), typeof(Player) })
            : null;
        internal static MethodInfo Method => current ?? legacy;

        internal static bool TrySend(UnitCommand command, GlobalPosition waypoint, Player player)
        {
            if (command == null || !command.IsServer) return false;
            if (current != null) { current.Invoke(command, new object[] { waypoint, player, false }); return true; }
            if (legacy != null) { legacy.Invoke(command, new object[] { waypoint, player }); return true; }
            return false;
        }
    }
}
