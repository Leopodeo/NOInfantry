using HarmonyLib;
using System.Collections.Generic;

namespace NOInfantry.Squads
{
    internal static partial class VcsIndirect
    {
        // The stock faction snapshot (kind 30) already carries a flight
        // count per mission. The core drops it after reading each row. Bind
        // this display-only value to the exact mirrored mission instance
        // without changing the protocol or adding any simulated rounds.
        static readonly Dictionary<IndirectFire.Mission,byte> mirroredFlights=new();
        [HarmonyPatch(typeof(IndirectFire),"Mirror")]
        static class ReadFlights
        {
            static void Postfix(byte[] __0)
            {
                var rows=IndirectFire.missions;
                if(rows.Count==0){mirroredFlights.Clear();return;}
                if(__0==null||__0.Length<2||System.BitConverter.ToUInt16(__0,0)!=rows.Count)return;
                int at=2;
                foreach(var m in rows)
                {
                    if(at>__0.Length-26||System.BitConverter.ToUInt32(__0,at)!=m.Id||
                        System.BitConverter.ToUInt32(__0,at+4)!=m.TargetId||__0[at+25]!=m.Crews.Count)return;
                    at+=26+4*m.Crews.Count;
                }
                if(at!=__0.Length)return;
                mirroredFlights.Clear();
                at=2;
                foreach(var m in rows)
                {
                    if(__0[at+24]!=0)mirroredFlights[m]=__0[at+24];
                    at+=26+4*m.Crews.Count;
                }
            }
        }
        internal static int InFlight(Member gunner)
        {
            if(gunner==null||!gunner.Owner||IndirectFire.missions.Count==0)return 0;
            var vehicle=FieldOperators.For(gunner)?.Field?.Vehicle??gunner.Owner.Vehicle;
            if(!vehicle)return 0;
            var faction=vehicle.NetworkHQ;
            uint id=vehicle.persistentID.Id;
            int total=0;
            foreach(var m in IndirectFire.missions)
            {
                if(m.HQ!=faction||!m.Crews.Contains(id))continue;
                if(gunner.Owner.Server)total+=m.ActiveFlights;
                else if(mirroredFlights.TryGetValue(m,out var n))total+=n;
            }
            return total;
        }
        // NOInfantry spaces AI salvos by counting projectiles. A human crew
        // is already metered by its manual loading cycle. Keep the native
        // flight lists, including their real counts for AI and map clients.
        static bool RoomForHistory(FactionHQ hq)
        {
            // Fixed wire limits for a faction snapshot. These are command
            // counts, never limits on the number of projectiles in flight.
            int rows=0,assignments=0;
            foreach(var m in IndirectFire.missions)
                if(m.HQ==hq){rows++;assignments+=m.Crews.Count;}
            return rows<200&&assignments<2048;
        }
        static bool ManualJob(Breech b)
        {
            if(b?.Mission==null||b.Mission.Remaining<=0||!b.Gun||!b.Unit||
                b.Unit.disabled||!b.Unit.IsServer||b.Mission.HQ!=b.Unit.HQ.Value||
                !b.Mission.Crews.Contains(b.Unit.persistentID.Id)||!IndirectFire.missions.Contains(b.Mission)||
                VcsMotor.Driver(b.Gunner)!=b.Driver||Resolve(b.Gunner,out _)!=b.Gun||!Deployed(b))return false;
            return b.Mission.TargetId==0||IndirectFire.IsTarget(b.Mission.HQ,b.Mission.Target);
        }
        static bool OtherOrders(Breech b)
        {
            if(IndirectFire.missions.Count<2)return false;
            uint id=b.Unit.persistentID.Id;
            foreach(var m in IndirectFire.missions)
                if(m!=b.Mission&&m.Remaining>0&&m.Crews.Contains(id))return true;
            return false;
        }
        static Breech ManualTube(Squad squad)
        {
            if(!squad||seats.Count==0)return null;
            foreach(var b in seats.Values)
                if(!b.Field&&b.Gunner.Owner==squad&&ManualJob(b))return b;
            return null;
        }
        [HarmonyPatch(typeof(IndirectFire),"ForField")]
        static class PlayerHowitzerAssignment
        {
            static bool Prefix(FieldWeapon __0,ref IndirectFire.Mission __result)
            {
                if(guns.Count==0||!__0||!__0.Gun||!guns.TryGetValue(__0.Gun,out var b)||
                    b.Field!=__0||!ManualJob(b))return true;
                var m=b.Mission;
                if(m.ActiveFlights<3&&(m.TargetId==0||MortarSalvos.Count(m.HQ,m.Target)<3)&&!OtherOrders(b))return true;
                // The native howitzer still checks its firing block, supply,
                // trajectory, clearance and aim after choosing this mission.
                __result=IndirectFire.fieldAssignments[__0]=m;
                return false;
            }
        }
        [HarmonyPatch(typeof(IndirectFire),"Prepare")]
        static class PlayerTubeAssignment
        {
            static bool Prefix(Squad __0,ref bool __result)
            {
                if(seats.Count==0||!__0||__0.Spec?.HasMortar!=true)return true;
                var b=ManualTube(__0);
                if(b==null||b.Mission.ActiveFlights<3&&!OtherOrders(b))return true;
                var job=b.Mission;
                bool point=job.TargetId==0;
                // Keep using the core's staging batches and its range and
                // safety checks. Reassign only the player's own remaining order.
                if(IndirectFire.shot.Remove(__0)||IndirectFire.assigned.TryGetValue(__0,out var old)&&old!=job)
                {
                    IndirectFire.assigned.Remove(__0);
                    MortarOrders.ClearActive(__0);
                    MortarFireControl.OnDesignated(__0);
                }
                if(!Assigned(b))
                {
                    if(point)
                    {
                        MortarOrders.DesignatePoint(__0,job.Point);
                        if(!MortarOrders.TryPoint(__0,out var at)||
                            (job.Point.ToLocalPosition()-at.ToLocalPosition()).sqrMagnitude>=4f)return true;
                    }
                    else
                    {
                        MortarOrders.Designate(__0,job.Target);
                        if(MortarOrders.Target(__0)!=job.Target)return true;
                    }
                    IndirectFire.assigned[__0]=job;
                    if(point)LimitStagedRounds(b);
                }
                __result=true;return false;
            }
        }
        [HarmonyPatch(typeof(IndirectFire),"Authorize")]
        static class PlayerTubePermission
        {
            static void Postfix(Squad __0,ref bool __result)
            {
                if(__result||seats.Count==0)return;
                var b=ManualTube(__0);
                if(b!=null&&b.Mission.ActiveFlights>=3&&Assigned(b))__result=true;
            }
        }
        [HarmonyPatch(typeof(MortarSalvos),"Allowed")]
        static class PlayerTrackedRound
        {
            static void Postfix(Squad __0,Unit __1,ref bool __result)
            {
                if(__result||seats.Count==0||!__1)return;
                var b=ManualTube(__0);
                if(b!=null&&b.Mission.TargetId!=0&&b.Mission.Target==__1)__result=true;
            }
        }
    }
}
