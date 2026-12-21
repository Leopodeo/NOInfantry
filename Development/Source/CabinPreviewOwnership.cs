namespace NOInfantry.Squads
{
    // Presentation only; never alters native cargo counts, network state or ownership.
    internal sealed class CabinPreviewOwnership
    {
        private bool handedOff;
        internal void Reset(){handedOff=false;}
        internal bool Visible(bool nativeCargoPresent,bool matchingRealPassenger)
        {
            if(!nativeCargoPresent){Reset();return false;}
            if(matchingRealPassenger)handedOff=true;
            return !handedOff;
        }
    }
}
