using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class RegroupRecovery
    {
        // State lives with each member and is discarded on mission teardown.
        internal static void Reset() { }

        internal static bool Slot(Squad s,int i,Vector3 center,out Vector3 point)
        {
            var desired=center+s.transform.rotation*GroundFormation.CompactSlot(i,s.Members.Length);
            for(int k=0;k<40;k++)
            {
                float angle=k*137.5f*Mathf.Deg2Rad,r=k==0?0:1+(k/8)*1.4f;
                var p=desired+new Vector3(Mathf.Cos(angle)*r,0,Mathf.Sin(angle)*r);
                if(WalkSurface.GroundNear(p,s.Vehicle,null,.04f,1.5f,2,out point)&&WalkSurface.Free(point,s.Vehicle,null))return true;
            }
            point=center;
            return false;
        }

        // A newly blocked member cannot inherit an older member's timeout.
        // Renew only for a meaningful reduction in separation, never for a
        // repeated sideways step. A blocked route is a reason to replan, not warp.
        internal static bool Due(MemberNavigation.State state,float gap,bool blocked,float now)
        {
            if(!blocked && gap<=25f)
            {
                state.RecoveryDue=state.ClosestGap=0f;
                return false;
            }
            if(state.RecoveryDue<=0f || gap<state.ClosestGap-2f)
            {
                state.RecoveryDue=now+40f;
                state.ClosestGap=gap;
                return false;
            }
            return now>=state.RecoveryDue;
        }

        internal static void Tick(Squad s)
        {
            if(s.MemberMotion==null || !s.Server)return;
            bool independent=s.Mode!=SquadMode.Ground || UrbanShelter.IsApproaching(s) || s.ShelterSlots!=null;
            bool skip=independent||s.Combat.UnderFire;
            for(int i=0;i<s.Members.Length;i++)
            {
                var state=s.MemberMotion[i];
                var m=s.Members[i];
                if(state==null)continue;
                if(m==null || m.Model==null || m.Part==null || m.Model.Dead ||
                   m.Part.hitPoints<=0 || FieldOperators.Detached(m))
                {
                    state.ClearRecovery();
                    continue;
                }
                if(skip)
                {
                    // Pressure and doorway movement suspend regroup timers,
                    // not the walker's local obstacle history. Clearing it on
                    // every tick prevented a second, finer search under fire.
                    state.RecoveryDue=state.ClosestGap=0f;
                    if(independent)state.CatchingUp=false;
                    continue;
                }
                float gap=Vector3.Distance(state.GlobalWorld.ToLocalPosition(),s.transform.position);
                if(!Due(state,gap,state.BlockedSince>0f,Time.time))continue;
                GroundTransport.ReportRecovery(s,i,state.GlobalWorld.ToLocalPosition(),gap);
                // A closed lane must not move this soldier across a wall. Park
                // briefly and retry on changed geometry or a new player order.
                // Keep the command, network identity and actual feet intact.
                state.RecoveryDue=Time.time+40f;
                state.CatchingUp=true;
                state.WaitForOpening(s,4f);
                InfantryDiagnostics.Event("regroup_wait_for_opening",s,"member="+i+" gap="+gap.ToString("F1"));
            }
        }
    }
}
