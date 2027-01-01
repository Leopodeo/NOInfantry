using System;
namespace NOInfantry.Squads
{
    // These values are shared by throw requests, live reports and late-join snapshots.
    internal enum SmokeTint:byte { Gray=0, Red=1, Green=2, Purple=3, Yellow=4 }
    internal static class VcsGrenadeRules
    {
        internal static SmokeTint NextTint(SmokeTint tint)=>tint==SmokeTint.Yellow?SmokeTint.Gray:tint+1;
        internal static string HudTint(SmokeTint tint)=>tint switch
        {
            SmokeTint.Red=>"RED", SmokeTint.Green=>"GREEN", SmokeTint.Purple=>"PURPLE",
            SmokeTint.Yellow=>"YELLOW", _=>"GRAY"
        };

        // The legacy low two bytes are slot and strength. Frag always uses the original request.
        internal static uint ThrowArg(byte slot,int power,SmokeTint tint)=>
            power<0||power>101?uint.MaxValue:((uint)slot<<8)|(uint)power|(slot==7?(uint)tint<<16:0u);
        internal static bool TryThrow(uint arg,byte slot,out int power,out SmokeTint tint)
        {
            power=(int)(arg&255);
            tint=(SmokeTint)(arg>>16);
            return (slot==6||slot==7)&&((arg>>8)&255)==slot&&power<=101&&
                (arg>>16)<=(slot==7?(uint)SmokeTint.Yellow:0u);
        }

        // All reports (including late joins and withdrawals) carry the same opaque uint ID.
        // Reserve three high bits for tint. Older peers still see their ordinary smoke screen.
        internal static uint NextReport(ref uint sequence,SmokeTint tint=SmokeTint.Gray)
        {
            sequence=sequence>=0x1fffffffu?1u:sequence+1;
            return sequence|((uint)tint<<29);
        }
        internal static SmokeTint ReportTint(uint id)=>(SmokeTint)(id>>29);

        internal static int Frags(bool assault,bool grenadier,bool specialist)=>
            grenadier?6:specialist?5:assault?4:3;
        internal static int Screens(bool assault,bool scout,bool grenadier)=>assault||scout||grenadier?3:2;
        internal static bool ScreenNeeded(bool retreat,bool moving,bool underFire,bool exposed)=>
            retreat||(moving&&underFire&&exposed);
        internal static bool FriendlyClear(float distanceSquared)=>distanceSquared>=19*19;
        internal static bool FragCandidate(bool obscured,float distance)=>
            !obscured&&distance>=20&&distance<=36;
        internal const float FragFuse=3.3f;
        internal static float Lead(float speed,float age)=>
            age>.45f||speed<.15f?0:Math.Min(12f,speed*FragFuse);
        internal static int Priority(int nearby,bool covered)=>nearby*2+(covered?1:0);
        static float Ease(float t)
        {
            t=Math.Max(0,Math.Min(1,t));
            return t*t*(3-2*t);
        }
        internal static float Radius(float age)=>.7f+7.3f*Math.Max(0,Math.Min(1,age/3));
        internal static float Opacity(float age)=>Ease(age/.8f)*(1-Ease((age-22)/4));
        // Intersection with the finite eye-to-target segment. Near misses,
        // tangents and thin edge wisps must not blind a whole formation.
        internal static bool Occludes(float length,float projection,float perpendicularSquared,float radius,float opacity)
        {
            if(opacity<.18f||length<.25f)return false;
            float chord=radius*radius-perpendicularSquared;
            if(chord<=0)return false;
            float half=(float)Math.Sqrt(chord);
            float inside=Math.Min(length,projection+half)-Math.Max(0,projection-half);
            return inside*opacity>=1.1f;
        }
    }
}
