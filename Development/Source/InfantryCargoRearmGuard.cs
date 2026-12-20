using UnityEngine;

namespace NOInfantry.Squads
{
    // A cargo item is not ammunition: replenishing infantry cargo can reset
    // selected manifests, duplicate squad value or replace living passengers.
    // This is a guard for the direct native Weapon.Rearm call path only.
    // Generic aircraft loadout replacement, if triggered by another mod,
    // remains outside this interception and requires a separate integration.
    internal static class InfantryCargoRearmGuard
    {
        public static bool Prefix(Weapon __instance)
        {
            var cargo=__instance as MountedUnit;
            return cargo==null||!Plugin.ProtectInfantryCargoRearm.Value||!Catalog.Is(cargo.definition);
        }
    }
}
