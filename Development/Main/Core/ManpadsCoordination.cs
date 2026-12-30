using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
namespace NOInfantry.Squads
{
    // Learn only from our native infrared missiles, never global enemy flares.
    internal static class ManpadsCoordination
    {
        private sealed class Shot {internal Missile Missile;internal Unit Target;internal FactionHQ HQ;internal float Until;}
        private sealed class Defeat {internal Unit Target;internal FactionHQ HQ;internal float Until;}
        private static readonly Dictionary<Missile,Shot> shots=new Dictionary<Missile,Shot>();
        private static readonly List<Defeat> defeats=new List<Defeat>();
        private static readonly List<Missile> expired=new List<Missile>();
        internal static void Reset(){shots.Clear();defeats.Clear();expired.Clear();}
        internal static bool Covered(FactionHQ hq,Unit target)
        {
            foreach(var shot in shots.Values)if(shot.HQ==hq&&shot.Target==target&&shot.Missile!=null&&
                !shot.Missile.disabled&&Time.time<shot.Until&&shot.Missile.targetID==target.persistentID)return true;
            foreach(var defeat in defeats)if(defeat.HQ==hq&&defeat.Target==target&&Time.time<defeat.Until)return true;
            return false;
        }
        internal static bool Allows(Squad squad,Member member,Unit target)
        {
            if(!TargetReservations.Enabled||member.Role!=Role.Manpads||target==null||!Covered(squad.Vehicle.HQ.Value as FactionHQ,target))return true;
            // Keep the only suitable threat engageable, including an aircraft
            // that has decoyed a previous shot. A usable alternative wins first.
            foreach(var candidate in NativeContacts.For(squad.Vehicle.HQ.Value))
                if(candidate!=null&&candidate!=target&&!candidate.disabled&&candidate.HQ.Value!=null&&
                   candidate.HQ.Value!=squad.Vehicle.HQ.Value&&!Covered(squad.Vehicle.HQ.Value as FactionHQ,candidate)&&
                   LauncherLoadout.Appropriate(member,candidate)&&LauncherLoadout.InRange(member,candidate)&&
                   LauncherLoadout.Clear(squad,member,candidate))return false;
            return true;
        }
        internal static void Tick()
        {
            expired.Clear();foreach(var pair in shots)if(pair.Key==null||pair.Key.disabled||Time.time>=pair.Value.Until)expired.Add(pair.Key);
            foreach(var key in expired)shots.Remove(key);
            for(int i=defeats.Count-1;i>=0;i--)if(defeats[i].Target==null||defeats[i].Target.disabled||Time.time>=defeats[i].Until)defeats.RemoveAt(i);
        }
        [HarmonyPatch(typeof(Spawner),"SpawnMissile",new[]{typeof(MissileDefinition),typeof(Vector3),typeof(Quaternion),typeof(Vector3),typeof(Unit),typeof(Unit)})]
        private static class Launched
        {
            private static void Postfix(Unit __4,Unit __5,Missile __result)
            {
                if(__result==null||__4==null||__5==null||__5.GetComponent<Squad>()==null||__result.GetComponent<IRSeeker>()==null)return;
                shots[__result]=new Shot{Missile=__result,Target=__4,HQ=__5.HQ.Value as FactionHQ,Until=Time.time+25f};
            }
        }
        [HarmonyPatch(typeof(IRSeeker),"IRSeeker_OnTargetFlare")]
        private static class FlaredOff
        {
            private static void Postfix(IRSeeker __instance)
            {
                var missile=__instance.GetComponent<Missile>();Shot shot;
                // Native LoseLock clears targetID only when its flare rejection
                // actually fails. Merely releasing a flare is not a defeat.
                if(missile==null||!shots.TryGetValue(missile,out shot)||missile.targetID==shot.Target.persistentID)return;
                defeats.Add(new Defeat{Target=shot.Target,HQ=shot.HQ,Until=Time.time+8f});shots.Remove(missile);
            }
        }
    }
}
