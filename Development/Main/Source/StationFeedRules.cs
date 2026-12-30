using System;

namespace NOInfantry.Squads
{
    internal static class VcsFeedRules
    {
        // A stock Gun stores only whole boxes plus its currently loaded belt.
        // Leave the belt alone, reserve the box already in the reload timer
        // and record how many rounds are absent from the *last* spare box.
        internal static void Split(int capacity,int loaded,int total,bool loading,out int spare,out int missing)
        {
            int reserve=Math.Max(0,total-loaded);
            int boxes=reserve==0?0:1+(reserve-1)/capacity;
            spare=Math.Max(0,boxes-(loading?1:0));
            missing=boxes*capacity-reserve;
        }

        // Evidence of a spent belt is an empty chamber, a real reload, or
        // enough shots since the last sample to have emptied that chamber.
        // Logistics alone cannot open a cover.
        internal static bool NeedsService(bool launcher,int shots,int previous,int loaded,
            bool cycling,bool wasEmpty)
        {
            if(launcher)return shots>0||wasEmpty;
            return loaded==0||cycling||wasEmpty||previous>0&&shots>=previous;
        }
    }
}
