namespace NOInfantry.Squads
{
    internal static partial class VcsFpv
    {
        // Native replication draws exactly one model on each observing peer.
        // Only the pilot inside this specific airframe sees through its lens.
        static bool IsRiding(uint id)
        {
            if(!VcsScout.Open||id==0)return false;
            var f=Find(VcsLink.Local);
            return f!=null&&f.Active&&f.AirframeId==id;
        }
    }
}
