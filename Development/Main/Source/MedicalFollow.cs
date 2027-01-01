using System;

namespace NOInfantry.Squads
{
    internal static partial class VcsFollow
    {
        // A pickup temporarily pins the squad. Keep the *original* follow
        // record, including the route that the next follow toggle restores.
        // The booking owns this callback until cancellation or casualty split.
        internal static Action PauseForPickup(Squad s)
        {
            int i=Find(s);
            var prior=i>=0&&Active(s)&&!orders[i].Exiting&&Current(orders[i])?orders[i]:null;
            EndForTask(s);
            NavigationPolicy.Hold(s);
            if(prior==null)return null;
            prior.Revision=s.GroundOrderRevision;
            return ()=>
            {
                if(!s||!Current(prior)||!CanFollow(s)||Find(s)>=0||
                   s.HasDestination||s.BlockedRetryAt>0||VcsTransport.Assigned(s)||
                   !VcsLink.Controls(prior.Player,s))return;
                int lead=VcsLink.ControlledMember(s);
                if(lead<0||!VcsLink.Active(s,lead)||!VcsRules.Eligible(s,lead))return;
                // The same customer can change soldiers while waiting. Refresh
                // only the lease fields. The saved route and order revision stay.
                prior.Leader=lead;
                prior.Token=VcsLink.Assignment(s);
                VcsLink.CancelFollowOnMove(s);
                prior.Next=0;
                orders.Add(prior);
                Send(prior,true);
            };
        }
    }
}
