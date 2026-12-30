using System;
using System.Collections.Generic;
namespace NOInfantry.Squads
{
    // Only the optional game supply cargo candidate is gated. Native choices,
    // their ordering and the ordinary generator's random selection stay intact.
    internal static class OptionalSupplyCargo
    {
        internal static bool Allowed(bool eligibleAutomaticAircraft,bool hasNativeDemand)=>eligibleAutomaticAircraft&&hasNativeDemand;
        internal static void Filter<T>(List<T> candidates,bool automaticSelection,bool allowSupply,Predicate<T> isSupply)
        {
            if(automaticSelection&&!allowSupply&&candidates!=null&&isSupply!=null)candidates.RemoveAll(isSupply);
        }
    }
}
