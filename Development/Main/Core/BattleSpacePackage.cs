using System;
namespace NOInfantry.Squads
{
    internal sealed class BattleSpaceClock
    {
        internal const int Count=7;
        internal const double Period=2.2;
        double unlock,advance;
        internal int Slide{get;private set;}
        internal void Begin(double now){unlock=now+6;Select(0,now);}
        internal int Remaining(double now)=>(int)Math.Ceiling(Math.Max(0,unlock-now));
        internal void Select(int i,double now){Slide=(i%Count+Count)%Count;advance=now+Period;}
        internal bool Tick(double now)
        {
            if(now<advance)return false;
            Slide=(Slide+1)%Count;
            advance=now-advance>Period?now+Period:advance+Period;
            return true;
        }
    }
}
