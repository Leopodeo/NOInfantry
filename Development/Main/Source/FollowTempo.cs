using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsFollow
    {
        sealed class Tempo
        {
            internal float Speed,Compress,WaitStart,Updated;
            internal uint Revision;
        }
        // Only the authoritative walker receives a boost. The client's normal
        // motion snapshots continue to carry the actual positions and strides.
        static readonly Dictionary<Squad,Tempo> tempo=new();
        internal static void StopPace(Squad s)
        {
            if(!ReferenceEquals(s,null))tempo.Remove(s);
        }
        internal static void SetPace(Squad s,Squad lead,int index,float lag)
        {
            if(!s||!lead||!s.Server||s.BikeRiding||(uint)index>=lead.Members.Length)
            {StopPace(s);return;}
            if(!tempo.TryGetValue(s,out var state))
            {
                state=new Tempo();
                tempo.Add(s,state);
            }
            float elapsed=Mathf.Clamp(Time.time-state.Updated,0,.8f);
            state.Revision=s.GroundOrderRevision;
            state.Updated=Time.time;
            var drive=VcsMotor.Driver(lead.Members[index]);
            float speed=drive==null?0:ParaFlight.Horizontal(drive.Velocity).magnitude;
            float hurry=Mathf.Max(Mathf.InverseLerp(3.8f,5.7f,speed),Mathf.InverseLerp(4,13,lag));
            state.Speed=Mathf.MoveTowards(state.Speed,Mathf.Lerp(3.75f,6.65f,hurry),elapsed*8);
            state.Compress=Mathf.MoveTowards(state.Compress,hurry,elapsed*1.6f);
            if(lag>5f||speed>4.5f)
            {
                // A retained turret contact counts as engagement activity. As
                // with a new manual route, allow a moving order to override it.
                if(s.EngagementPause.Active)s.EngagementPause.Override(true,Time.time);
                if(s.BlockedRetryAt>Time.time+1.6f)s.BlockedRetryAt=Time.time+1.6f;
            }
        }
        static bool Pace(Squad s,out Tempo state)
        {
            state=null;
            return tempo.Count!=0&&s&&s.HasDestination&&s.Mode==SquadMode.Ground&&s.Server&&
                !s.BikeRiding&&tempo.TryGetValue(s,out state)&&state.Revision==s.GroundOrderRevision&&
                Time.time-state.Updated<2f;
        }
        [HarmonyPatch(typeof(Motorbikes),nameof(Motorbikes.Speed))]
        static class March
        {
            static void Postfix(Squad __0,ref float __result)
            {
                if(Pace(__0,out var t))__result=Mathf.Max(__result,t.Speed);
            }
        }
        [HarmonyPatch(typeof(MemberNavigation),nameof(MemberNavigation.NeedsGroupWait))]
        static class Rally
        {
            static void Postfix(Squad __0,ref bool __result)
            {
                if(!Pace(__0,out var t))return;
                if(!__result){t.WaitStart=0;return;}
                if(t.WaitStart<=0)t.WaitStart=Time.time;
                // Keep the straggler's own recovery route, but do not immobilize
                // the entire squad for the usual 15-second wait during pursuit.
                if(Time.time-t.WaitStart>1.3f)__result=false;
            }
        }
        [HarmonyPatch(typeof(MemberNavigation),nameof(MemberNavigation.FormationTarget))]
        static class CloseRanks
        {
            [HarmonyPriority(Priority.Last)]
            static void Postfix(Squad __0,float __2,ref Vector3 __result)
            {
                if(__2<.8f||!Pace(__0,out var t)||t.Compress<.01f||__0.DroneTeam||
                    __0.Combat.CoverFeet!=null||__0.ShelterApproachFeet!=null)return;
                var tactics=VcsSquadTactics.Find(__0);
                if(tactics!=null&&(tactics.Disperse||tactics.Posture!=VcsSquadTactics.Form.Auto||
                    tactics.Formation==VcsSquadTactics.Form.File))return;
                var root=__0.transform.position;
                __result=root+(__result-root)*(1f-.23f*t.Compress);
            }
        }
        internal static bool Approach(Squad s,GlobalPosition mark)
        {
            // Moving a nearby rally point should not throw away the bounded
            // street search on each update. Retain the current corner and the
            // walker's collision checks. Replan on reversals or major changes.
            if(s.HasDestination&&s.ManualDestination&&!s.BikeRiding&&
               !s.Combat.WalkingToCover&&!s.ThreatDetour.Active&&s.Engagement==null)
            {
                Vector3 from=s.transform.position;
                var goal=ParaFlight.Horizontal(mark.ToLocalPosition()-from);
                var old=ParaFlight.Horizontal(s.Destination.ToLocalPosition()-from);
                // Give distant route searches time to complete while the
                // leader sprints. At close range keep the normal tight update.
                if(old.sqrMagnitude>40*40&&(goal-old).sqrMagnitude<Mathf.Min(28*28,old.sqrMagnitude*.024f))
                    return true;
                if(s.Route?.FollowingRoads!=true&&goal.sqrMagnitude<72*72&&Vector3.Dot(goal,old)>0&&
                    (s.LocalPath==null||(s.LocalPathGoal.ToLocalPosition()-mark.ToLocalPosition()).sqrMagnitude<400f))
                {
                    s.Destination=mark;
                    F.Set(s.Vehicle,"destination",mark);
                    // Offset the baseline by the leader's displacement. Only
                    // the squad's actual movement resets obstruction recovery.
                    if(s.LocalPath==null&&s.LastProgressDistance!=float.MaxValue)
                        s.LastProgressDistance+=goal.magnitude-old.magnitude;
                    SquadNet.Dirty=true;
                    return true;
                }
            }
            return GroundMovement.SetDestination(s,mark,true,boardingApproach:true);
        }
    }
}
