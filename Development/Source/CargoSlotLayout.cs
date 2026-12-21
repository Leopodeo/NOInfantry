using System;

namespace NOInfantry.Squads
{
    // Wire layout is a property of the aircraft definition and protocol version,
    // never of an individual player's configured passenger limit. Both peers
    // must create the same ordered list of synthetic cargo slots.
    internal static class CargoSlotLayout
    {
        internal const int IbisMaximum=90, TarantulaMaximum=60, MercatorMaximum=120,
            ChimeraMaximum=64, PrimroseMaximum=40, KarMaximum=9;

        internal static int Count(int schemaSeats,int smallestTeam,int minimumSlots,int nativeSlots,int wireLimit)
        {
            if(schemaSeats<0||smallestTeam<=0||minimumSlots<0||nativeSlots<0||wireLimit<0)
                throw new ArgumentOutOfRangeException();
            int requested=Math.Max(minimumSlots,(schemaSeats+smallestTeam-1)/smallestTeam);
            return Math.Min(requested,Math.Max(0,wireLimit-nativeSlots));
        }
    }
}
