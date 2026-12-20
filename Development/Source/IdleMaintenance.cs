using UnityEngine;
namespace NOInfantry.Squads
{
    internal static class IdleMaintenance
    {
        internal static long FullSteps,QuietSteps,SkippedSteps;
        internal static bool Measure;internal static long CpuTicks;
        internal static long Begin(){return Measure?System.Diagnostics.Stopwatch.GetTimestamp():0;}
        internal static void End(long at){if(at!=0)CpuTicks+=System.Diagnostics.Stopwatch.GetTimestamp()-at;}
        internal static void ResetCounters(){FullSteps=QuietSteps=SkippedSteps=CpuTicks=0;}
        internal static bool Quiet(Squad s)
        {
            return Plugin.IdleMaintenanceBudget.Value&&s.Mode==SquadMode.Ground&&s.SettledIdle&&
                !s.Combat.UnderFire&&!UrbanShelter.IsApproaching(s)&&
                !s.HasDestination&&s.WalkingSpeed<.05f&&!s.HasPendingManualOrder&&s.ChargeOrder==null&&!SFRescue.Owns(s)&&CombatIdleBudget.Sleeping(s);
        }
        internal static void Wake(Squad s){s.NextQuietPhysics=0;s.NextQuietView=0;}
        internal static bool ShouldRun(Squad s)
        {
            if(!Quiet(s)){s.NextQuietPhysics=0;FullSteps++;return true;}
            if(Time.time<s.NextQuietPhysics){SkippedSteps++;return false;}
            s.NextQuietPhysics=Time.time+Plugin.IdleMaintenanceInterval.Value*(.94f+(s.Vehicle.persistentID.Id%7)*.02f);
            QuietSteps++;return true;
        }
        internal static string Report()
        {
            int quiet=0,suspended=0;foreach(var s in Squad.Live){if(s==null||!s.Initialized||s.Vehicle.disabled)continue;if(Quiet(s))quiet++;foreach(var m in s.Members){if(CombatIdleBudget.Suspended(m.Weapon))suspended++;if(CombatIdleBudget.Suspended(m.Secondary))suspended++;}}
            return "Idle budget: quiet squads="+quiet+", suspended loaded guns="+suspended+", full/maintenance/skipped steps="+FullSteps+"/"+QuietSteps+"/"+SkippedSteps;
        }
    }
}
