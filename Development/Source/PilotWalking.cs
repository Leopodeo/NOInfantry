using UnityEngine;
namespace NOInfantry.Squads
{
    // Shared feet-space, origin-aware detours for the escorted native pilot.
    // Failed jobs expire; moving escorts cannot leave a pilot on an obsolete path.
    internal sealed class PilotWalking
    {
        private LocalPaths.Query path;
        private GlobalPosition goal;
        private int index, failures;
        private float retryAt, expires;
        internal void Clear()
        {if(path!=null)path.Cancelled=true;path=null;index=0;}
        internal bool Step(PilotDismounted pilot,Aircraft ignore,Vector3 from,Vector3 target,float speed,float dt,out Vector3 next)
        {
            var delta=target-from;delta.y=0;
            if(delta.sqrMagnitude<.01f){next=from;return true;}
            var proposed=from+delta.normalized*Mathf.Min(delta.magnitude,speed*dt);
            if(path!=null&&((target-goal.ToLocalPosition()).sqrMagnitude>9f||Time.time>expires))Clear();
            next=from;
            if(path==null&&WalkSurface.Step(from,proposed,pilot,ignore,0,out next))
            {Clear();failures=0;retryAt=0;return true;}
            if(path==null)
            {
                if(Time.time<retryAt)return false;
                goal=target.ToGlobalPosition();path=LocalPaths.Request(pilot,from,target,48,0,ignore);index=0;expires=Time.time+12;
            }
            if(!path.Done)return false;
            if(path.Points.Count==0)
            {Clear();retryAt=Time.time+Mathf.Min(8,1<<Mathf.Min(3,failures++));return false;}
            while(index<path.Points.Count&&(path.Points[index].ToLocalPosition()-from).sqrMagnitude<.09f)index++;
            if(index>=path.Points.Count){Clear();retryAt=Time.time+.5f;return false;}
            if(WalkSurface.Step(from,Vector3.MoveTowards(from,path.Points[index].ToLocalPosition(),speed*dt),pilot,ignore,0,out next))return true;
            Clear();retryAt=Time.time+1;return false;
        }
    }
}
