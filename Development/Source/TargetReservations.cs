using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Host-authoritative spread-fire reservations for expensive/limited infantry
    // weapons: the 23 mm AA cannon, AT-145, RPG and MANPADS. The first squad to
    // engage a target holds a short, self-renewing lease; another squad is denied
    // that target only while a distinct valid alternative exists, so an enemy is
    // never left unengaged. A lease releases when the holder dies, stops firing,
    // or the target is lost.
    internal static class TargetReservations
    {
        private sealed class Holder
        {
            internal Squad Squad;
            internal Member Member;
            internal float Until;
        }

        private static readonly Dictionary<uint,Holder> byTarget = new Dictionary<uint,Holder>();
        private static float nextPurge;

        internal static bool Enabled => Plugin.DistributeLimitedTargets == null || Plugin.DistributeLimitedTargets.Value;

        internal static bool Limited(Member member)
        {
            if (member == null || member.Owner == null) return false;
            if(LightGuidedLauncher.Is(member.Secondary))return true;
            if (CannonRules.IsLauncher(member)||AirDefense.HasCannon(member.Owner.Spec, member.Role)) return true;
            return member.Role == Role.AntiTank || member.Role == Role.GuidedAntiTank || member.Role == Role.Manpads;
        }

        internal static bool Authorize(Squad squad, Member member, Unit target)
        {
            if (!Enabled || !Limited(member) || target == null || squad == null || !squad.Server) return true;
            if(!ManpadsCoordination.Allows(squad,member,target))return false;
            uint tid = target.persistentID.Id;
            Holder held;
            if (byTarget.TryGetValue(tid, out held))
            {
                bool holderAlive = held.Squad != null && held.Squad.Vehicle != null &&
                    !held.Squad.Vehicle.disabled && held.Squad.AliveCount > 0 &&
                    held.Member!=null && held.Member.Part!=null && held.Member.Part.hitPoints>0;
                if (!holderAlive || Time.time >= held.Until) byTarget.Remove(tid);
                else if (held.Member == member)
                {
                    held.Until = Time.time + 2.5f;
                    return true;
                }
                else if (HasAlternative(squad, member, target)) return false;
            }
            byTarget[tid] = new Holder { Squad = squad, Member = member, Until = Time.time + 2.5f };
            return true;
        }

        private static bool HasAlternative(Squad squad, Member member, Unit current)
        {
            var hq = squad.Vehicle.HQ.Value;
            if (hq == null) return false;
            foreach (var unit in NativeContacts.For(hq))
            {
                if (unit == null || unit.disabled || unit == current || unit.HQ.Value == null || unit.HQ.Value == hq) continue;
                if (Alternative(squad, member, unit)) return true;
            }
            return false;
        }

        private static bool Alternative(Squad squad, Member member, Unit unit)
        {
            if (AirDefense.HasCannon(squad.Spec, member.Role))
            {
                float range = member.Weapon.info.targetRequirements.maxRange;
                if(!(unit is Aircraft)&&Plugin.AircraftTargetPriority.Value&&AirDefense.NearbyAircraft(squad,range))return false;
                return member.Weapon.GetAmmoTotal()>0&&(unit is Aircraft||unit is GroundVehicle)&&
                    (unit.transform.position-squad.transform.position).sqrMagnitude<=range*range&&
                    BuildingDamage.CanDamage(member.Weapon,unit)&&
                    ShotPath.Segment(member.Part.transform.position+Vector3.up*1.1f,
                        unit.transform.position+Vector3.up*.9f,squad.Vehicle,unit);
            }
            // AT-145 / RPG / MANPADS follow the same filters the launcher uses.
            return member.Secondary!=null&&ShortAT.Remaining(member.Secondary)>0&&
                LauncherLoadout.Appropriate(member,unit,true)&&LauncherLoadout.InRange(member,unit)&&
                BuildingDamage.CanDamage(member.Secondary,unit)&&LauncherLoadout.Clear(squad,member,unit);
        }

        internal static void Release(uint targetId) { byTarget.Remove(targetId); }
        internal static void Release(Squad squad)
        {
            foreach (var key in byTarget.Where(p => p.Value.Squad == squad).Select(p => p.Key).ToArray()) byTarget.Remove(key);
        }
        internal static void Tick()
        {
            if (Time.time < nextPurge) return;
            nextPurge = Time.time + 2f;
            ManpadsCoordination.Tick();
            if(byTarget.Count==0)return;
            foreach (var key in byTarget.Where(p => Time.time >= p.Value.Until).Select(p => p.Key).ToArray()) byTarget.Remove(key);
        }
        internal static void Reset() { byTarget.Clear(); ManpadsCoordination.Reset(); nextPurge = 0; }
    }
}
