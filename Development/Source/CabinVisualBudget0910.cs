using System.Diagnostics;
using UnityEngine;
namespace NOInfantry.Squads
{
    // Bounded presentation creation; actual seats, native cargo and the
    // synchronous boarding/dismount handoff remain unchanged.
    internal static class CabinVisualBudget0910
    {
        private static int frame=-1,created;
        private static long spent;
        private static readonly long allowance=Stopwatch.Frequency*6/1000;
        internal static bool Begin(bool force,out long mark)
        {
            mark=0;
            if(force)return true;
            if(frame!=Time.frameCount){frame=Time.frameCount;created=0;spent=0;}
            if((created>=8||spent>=allowance)&&created>0)return false;
            created++;mark=Stopwatch.GetTimestamp();return true;
        }
        internal static void End(long mark)
        {
            if(mark!=0&&frame==Time.frameCount)spent+=Stopwatch.GetTimestamp()-mark;
        }
    }
}
