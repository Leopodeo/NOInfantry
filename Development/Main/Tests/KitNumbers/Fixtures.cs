namespace UnityEngine
{
    internal enum KeyCode { None=0,Alpha0=48,Keypad0=256 }
    internal static class Time { internal static int frameCount; }
    internal static class Input
    {
        internal static KeyCode Edge;
        internal static bool GetKeyDown(KeyCode key)=>Edge==key;
    }
}
namespace NOInfantry.Squads
{
    enum Role { Rifle,Recon,Sniper,Mortar }
    class TeamSpec {internal string Key="RIFLE_SQUAD";}
    class Squad
    {
        internal TeamSpec Spec=new();
        internal Member[] Members;
        internal bool Scout;
        public static implicit operator bool(Squad squad)=>squad!=null;
    }
    class Member
    {
        internal Role Role;
        internal Squad Owner;
        internal object Secondary;
        internal bool Detached,Crew,Launcher;
    }
    class DemolitionWeapon{}
    static class VcsLink {internal static Squad Local;internal static int Index;}
    static class FieldOperators {internal static bool Detached(Member m)=>m.Detached;}
    static class Emplacements {internal static bool CrewServed(Squad s,Member m)=>m.Crew;}
    static class VcsLauncher {internal static bool Available(Member m)=>m.Launcher;}
    static class SupportTeams {internal static bool Engineer(TeamSpec spec)=>spec.Key=="ENGINEER";}
    static class VcsScout {internal static bool Enabled(Squad s)=>s.Scout;}
}
