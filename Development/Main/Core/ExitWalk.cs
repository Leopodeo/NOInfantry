using UnityEngine;
namespace NOInfantry.Squads
{
    // After leaving a ramp, time drives the requested stride only. The feet
    // retain the actual elevation, support layer and verified path they used.
    internal struct ExitWalk
    {
        private GlobalPosition foot;
        private bool placed;
        private float refresh,retry;
        private LocalPaths.Query path;
        private int cursor,failures;
        private WalkerClearance escape;
        private float tryNearby;
        // A pad light, parapet or newly abandoned vehicle can make a single
        // formation slot impossible. Choose a reachable point on this side
        // of the obstruction. The caller still walks every step to that point.
        private bool TryNearby(Squad s,int member,Unit carrier,Vector3 start,Vector3 goal)
        {
            if(Time.time<tryNearby||ParaFlight.Horizontal(start-goal).sqrMagnitude>5.5f*5.5f)return false;
            tryNearby=Time.time+1.25f;
            for(int k=0;k<32;k++)
            {
                var radius=.8f+(k/8)*1.15f;
                var proposed=goal+Quaternion.AngleAxis(k*137.508f,Vector3.up)*Vector3.forward*radius;
                var local=s.transform.InverseTransformPoint(proposed);
                bool other=false;
                for(int j=0;j<s.Members.Length;j++)
                {
                    if(member==j||s.Members[j].Part.hitPoints<=0f)continue;
                    if(ParaFlight.Horizontal(local-GroundFormation.DeploymentSlot(s,j)).sqrMagnitude<.85f*.85f)
                    {other=true;break;}
                }
                if(other||!WalkSurface.Step(start,proposed,s.Vehicle,carrier,.04f,out var floor)||
                    !WalkSurface.Free(floor,s.Vehicle,carrier))continue;
                if(carrier!=null)
                {
                    var ramp=s.transform.TransformPoint(s.Deployment.FootFor(member));
                    var behind=ParaFlight.Horizontal(ramp-carrier.transform.position).normalized;
                    if(Vector3.Dot(floor-ramp,behind)<1f)continue;
                }
                s.Deployment.SetFoot(s,member,s.transform.InverseTransformPoint(floor));
                Cancel();
                return true;
            }
            return false;
        }
        private bool directed;
        private GlobalPosition lastOrder;
        internal void Command(bool ordered,Vector3 target)
        {
            if(ordered==directed&&(!ordered||(target.ToGlobalPosition()-lastOrder).sqrMagnitude<6.25f))return;
            Cancel();
            directed=ordered;
            lastOrder=target.ToGlobalPosition();
            retry=0;
        }
        internal void Seed(Vector3 at)
        {
            Cancel();
            foot=at.ToGlobalPosition();
            placed=true;
            refresh=retry=0;
            failures=0;
        }
        internal void Cancel()
        {
            if(path!=null)path.Cancelled=true;
            path=null;
        }
        internal Vector3 Advance(Squad s,int member,bool slot,Unit carrier,Vector3 start,Vector3 desired,Vector3 goal,
            float stride,bool waiting,ref bool arrived,ref Vector3 direction)
        {
            var owner=s.Vehicle;
            if(!placed)
            {
                // Step-off was probed while laying out the exit. Never use a
                // point several metres along a time line as the initial floor.
                var seed=desired;seed.y=start.y;
                if((seed-start).sqrMagnitude>4f||
                   !WalkSurface.GroundNear(seed,owner,carrier,.04f,.78f,.85f,out var floor,true)||
                   !WalkSurface.Free(floor,owner,carrier))
                {
                    if(!WalkSurface.GroundNear(start,owner,carrier,.04f,.65f,.85f,out floor,true))
                        floor=start;
                }
                foot=floor.ToGlobalPosition();
                placed=true;
            }
            var p=foot.ToLocalPosition();
            var point=desired;
            if(path!=null)
            {
                if(path.Cancelled){Cancel();}
                else if(!path.Done)
                {
                    arrived=false;
                    return p;
                }
                else
                {
                    while(cursor<path.Points.Count&&ParaFlight.Horizontal(path.Points[cursor].ToLocalPosition()-p).sqrMagnitude<.0025f)cursor++;
                    if(cursor<path.Points.Count)point=path.Points[cursor].ToLocalPosition();
                    else
                    {
                        if(path.Points.Count==0)failures++;
                        Cancel();retry=Time.time+.35f;
                    }
                }
            }
            var step=Vector3.ClampMagnitude(ParaFlight.Horizontal(point-p),stride);
            if(step.sqrMagnitude>.000001f||Time.time>=refresh)
            {
                refresh=Time.time+.35f;
                Vector3 next;
                if(WalkSurface.Step(p,p+step,owner,carrier,.04f,out next))
                {
                    if(step.sqrMagnitude>.0001f&&!waiting)direction=s.transform.InverseTransformDirection(next-p);
                    foot=next.ToGlobalPosition();
                    p=next;
                }
                else if(escape.TryStep(p,owner,carrier,.04f,stride,out next))
                {
                    Cancel();foot=next.ToGlobalPosition();p=next;
                }
                else if(slot&&TryNearby(s,member,carrier,p,goal))
                {
                    arrived=false;
                    return p;
                }
                else if(Time.time>=retry)
                {
                    Cancel();
                    var target=goal;
                    if(!WalkSurface.Free(target,owner,carrier))target=s.transform.position;
                    path=LocalPaths.Request(owner,p,Vector3.MoveTowards(p,target,22f),12f,.04f,carrier,
                        shortWalk:true,refine:failures>0);
                    cursor=1;
                    retry=Time.time+.6f;
                }
            }
            if(arrived)
            {
                var error=ParaFlight.Horizontal(p-goal).sqrMagnitude;
                // Keep the reachable footprint if the exact formation slot
                // is occupied. No changing floor or warping across the block.
                arrived=error<.04f || failures>=2&&error<2.25f;
            }
            return p;
        }
    }
}