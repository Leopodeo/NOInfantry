// Shared by the waypoint and platoon simulators. FollowTempo.cs is compiled
// as-is, including the native postfix implementations. No live Harmony patches.
class HarmonyPatch : Attribute {public HarmonyPatch(){}public HarmonyPatch(Type t,string n){}}
class HarmonyPriority : Attribute {public HarmonyPriority(int n){}}
static class Priority {internal const int Last=0;}
static class MemberNavigation
{
    internal static void NeedsGroupWait(){}
    internal static void FormationTarget(){}
}
static class VcsMotor
{
    internal class Drive {internal Vector3 Velocity;}
    internal static Drive Driver(Member m)=>m.Drive;
}
partial class Squad
{
    internal bool BikeRiding,WalkingToCover,DroneTeam,FollowingRoads;
    internal object LocalPath,CoverFeet;
    internal GlobalPosition LocalPathGoal;
    internal float LastProgressDistance=float.MaxValue,NoProgressSeconds;
    internal Squad Route=>this;
    internal class Guard
    {
        internal bool Active;
        internal void Override(bool value,float time)=>Active=false;
    }
    internal Guard ThreatDetour=new(),EngagementPause=new();
}
internal static partial class VcsFollow
{
    internal static float PaceForTest(Squad s)=>Pace(s,out var t)?t.Speed:0;
}
