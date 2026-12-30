using System.Collections.Generic;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Sparse visibility search in front of the existing layer-aware grid.
    // The grid works well on grade changes. It spends thousands of cells
    // rediscovering a straight house wall, and can sample either side of an
    // open doorway without ever testing its centre. Instead let the obstacle
    // itself propose a few corners. Geometry only *suggests* a route. Walking,
    // support, clearance and slope checks still decide every edge.
    internal sealed class StreetCorners
    {
        private struct Point
        {
            internal GlobalPosition Position;
            internal int Parent;
            internal float Cost;
        }
        private struct Edge
        {
            internal int From,To;
            internal float Estimate;
        }

        private readonly Unit owner;
        private readonly float offset;
        private readonly GlobalPosition start,goal;
        private readonly List<Point> nodes=new List<Point>(12);
        private readonly List<Edge> queue=new List<Edge>(24);
        private readonly List<Collider> solids=new List<Collider>(6);
        private static readonly RaycastHit[] hits=new RaycastHit[48];
        private int tests;
        private const float Clearance=.49f;
        // A bounded look at a nearby doorway. The full route is always
        // assigned and rechecked by the regular shared movement scheduler.
        private static readonly List<GlobalPosition> probe=new List<GlobalPosition>(8);
        internal static bool ShortAccess(Squad s,Vector3 from,Vector3 to)
        {
            if(ParaFlight.Horizontal(to-from).sqrMagnitude>40f*40f)return false;
            var path=new StreetCorners(s.Vehicle,from.ToGlobalPosition(),to.ToGlobalPosition(),.04f);
            probe.Clear();
            for(int i=0;i<17;i++)
            {
                int result=path.Advance(probe);
                if(result<0)return false;
                if(result==0)continue;
                float distance=0;
                for(int j=1;j<probe.Count;j++)distance+=Distance(probe[j-1],probe[j]);
                return distance<ParaFlight.Horizontal(to-from).magnitude+10f&&
                    Mathf.Abs(probe[probe.Count-1].ToLocalPosition().y-to.y)<.45f;
            }
            return false;
        }

        internal StreetCorners(Unit owner,GlobalPosition a,GlobalPosition b,float offset)
        {
            this.owner=owner;this.offset=offset;start=a;goal=b;
            nodes.Add(new Point{Position=a,Parent=0});
            Add(b);
        }

        private static float Distance(GlobalPosition a,GlobalPosition b)
        {
            var v=a-b;
            return Mathf.Sqrt(v.x*v.x+v.z*v.z);
        }

        private void Connect(int from,int to)
        {
            var a=nodes[from];var b=nodes[to];
            float score=a.Cost+Distance(a.Position,b.Position)+1.14f*Distance(b.Position,goal);
            queue.Add(new Edge{From=from,To=to,Estimate=score});
        }
        private void Add(GlobalPosition p)
        {
            if(nodes.Count>=42)return;
            if(nodes.Count>=2)
            {
                if(Distance(start,p)+Distance(goal,p)>Distance(start,goal)+86f)return;
                for(int i=0;i<nodes.Count;i++)if(Distance(nodes[i].Position,p)<.12f)return;
            }
            int next=nodes.Count;
            nodes.Add(new Point{Position=p,Parent=-1});
            for(int i=0;i<next;i++)if(nodes[i].Parent>=0)Connect(i,next);
        }

        private void Discover(Vector3 a,Vector3 b)
        {
            var v=ParaFlight.Horizontal(b-a);
            float length=v.magnitude;
            if(length<.01f)return;
            int n=Physics.CapsuleCastNonAlloc(a+Vector3.up*.5f,a+Vector3.up*1.72f,.28f,
                v/length,hits,length+.05f,WalkSurface.Mask,QueryTriggerInteraction.Ignore);
            Collider best=null;
            float near=float.PositiveInfinity;
            for(int i=0;i<n;i++)
            {
                var h=hits[i];var c=h.collider;
                if(c==null||c is TerrainCollider||h.distance>=near||WalkSurface.Ignore(c,owner,null))continue;
                var box=c.bounds;
                if(box.max.y<a.y+.23f||box.size.x>155f||box.size.z>155f)continue;
                if(h.distance<.002f&&Vector3.Dot(h.normal,v)>0f)continue;
                best=c;near=h.distance;
            }
            if(best==null||solids.Contains(best)||solids.Count>=10)return;
            solids.Add(best);
            Footprint(best,out var center,out var across,out var along);
            center.y=a.y;
            Opening(owner,best,center,across,along,a+v*(near/length),this);
            for(int i=0;i<4;i++)
                Add((center+((i&1)==0?across:-across)+((i&2)==0?along:-along)).ToGlobalPosition());
        }

        private static void Footprint(Collider best,out Vector3 center,out Vector3 across,out Vector3 along)
        {
            Bounds bounds=best.bounds;
            center=bounds.center;
            across=Vector3.right*(bounds.extents.x+Clearance);
            along=Vector3.forward*(bounds.extents.z+Clearance);
            // Preserve a diagonal street's real outline rather than inflating
            // it to the full world-axis rectangle, which can close the street.
            var t=best.transform;
            if(Mathf.Abs(t.up.y)>.995f&&(best is BoxCollider||best is MeshCollider))
            {
                var local=best is BoxCollider cube ? new Bounds(cube.center,cube.size) :
                    ((MeshCollider)best).sharedMesh!=null ? ((MeshCollider)best).sharedMesh.bounds : default;
                if(local.size.sqrMagnitude>.0001f)
                {
                    center=t.TransformPoint(local.center);
                    across=ParaFlight.Horizontal(t.TransformVector(Vector3.right*local.extents.x));
                    along=ParaFlight.Horizontal(t.TransformVector(Vector3.forward*local.extents.z));
                    across+=across.normalized*Clearance;
                    along+=along.normalized*Clearance;
                }
            }
        }

        // A squad may be on a direct path through an opening without ever
        // asking for a detour. Look one shoulder ahead on alternating samples.
        internal static void Preview(Unit owner,Vector3 foot,Vector3 heading,float shoulder)
        {
            var from=foot+Vector3.up*.92f+Vector3.Cross(Vector3.up,heading)*shoulder;
            if(!Physics.Raycast(from,heading,out var h,10.5f,WalkSurface.Mask,QueryTriggerInteraction.Ignore))return;
            var c=h.collider;
            if(!c||c is TerrainCollider||Mathf.Abs(h.normal.y)>.2f||WalkSurface.Ignore(c,owner,null))return;
            var size=c.bounds.size;
            if(size.x>155f||size.z>155f||size.y<.85f)return;
            Footprint(c,out var center,out var across,out var along);
            center.y=foot.y;
            Opening(owner,c,center,across,along,h.point,null);
        }

        private static void Opening(Unit owner,Collider best,Vector3 center,Vector3 across,Vector3 along,
            Vector3 impact,StreetCorners search)
        {
            // A doorway only a little wider than a body may not admit a
            // nominal .49 m corner on either jamb. Sample the opening from
            // the jamb itself. Put both shoulders of its route on the same
            // centreline, so a turn is completed before crossing the sill.
            var halfA=across.magnitude-Clearance;
            var halfB=along.magnitude-Clearance;
            if(halfA>.2f&&halfB>.2f)
            {
                var longAxis=halfA>=halfB?across:along;
                var depth=halfA>=halfB?along:across;
                var axis=longAxis.normalized;
                var towards=Vector3.Dot(impact-center,axis);
                var edge=axis*(longAxis.magnitude-Clearance);
                if(towards<0){axis=-axis;edge=-edge;}
                if(search!=null||depth.magnitude<1.6f&&longAxis.magnitude-Mathf.Abs(towards)<4.5f)
                    Gap(center+edge,axis,depth,best,owner,search);
                if(search!=null)Gap(center-edge,-axis,depth,best,owner,search);
            }
        }

        private static void Gap(Vector3 end,Vector3 direction,Vector3 halfDepth,Collider jamb,Unit owner,StreetCorners search)
        {
            // No ray is taken from inside the jamb. The other end can be a
            // second wall, a parked vehicle or a piece of wreckage.
            const float edge=.025f;
            var at=end+Vector3.up*.92f+direction*edge;
            int n=Physics.RaycastNonAlloc(at,direction,hits,1.42f,WalkSurface.Mask,QueryTriggerInteraction.Ignore);
            float width=float.PositiveInfinity;
            Collider opposite=null;
            for(int j=0;j<n;j++)
            {
                var h=hits[j];var other=h.collider;
                if(other==null||other==jamb||other is TerrainCollider||WalkSurface.Ignore(other,owner,null))continue;
                if(h.distance+edge<width){width=h.distance+edge;opposite=other;}
            }
            if(width<.61f||width>1.38f)return;
            var center=end+direction*(width*.5f);
            if(halfDepth.magnitude<1.6f)
                DoorTraffic.See(owner,jamb,opposite,center,halfDepth.normalized,halfDepth.magnitude-Clearance,width);
            if(search!=null)
            {
                var extent=halfDepth+halfDepth.normalized*.30f;
                search.Add((center-extent).ToGlobalPosition());
                search.Add((center+extent).ToGlobalPosition());
            }
        }

        // Test a bounded length per scheduler slice, even beside a long hangar.
        private Edge active;
        private bool tracing;
        private GlobalPosition cursor;
        internal int Advance(List<GlobalPosition> output)
        {
            if(!tracing)
            {
                if(++tests>116)return -1;
                int next=-1;
                float best=float.PositiveInfinity;
                for(int i=0;i<queue.Count;i++)
                {
                    var q=queue[i];
                    if(q.Estimate>=best||nodes[q.To].Parent>=0)continue;
                    best=q.Estimate;next=i;
                }
                if(next<0)return -1;
                active=queue[next];
                queue[next]=queue[queue.Count-1];queue.RemoveAt(queue.Count-1);
                cursor=nodes[active.From].Position;tracing=true;
            }
            var p=cursor.ToLocalPosition();
            var node=nodes[active.To];
            var d=ParaFlight.Horizontal(node.Position.ToLocalPosition()-p);
            var step=p+Vector3.ClampMagnitude(d,5.5f);
            if(!WalkSurface.Step(p,step,owner,null,offset,out var end))
            {
                Discover(p,step);
                tracing=false;
                return 0;
            }
            if(d.sqrMagnitude>5.51f*5.51f)
            {
                cursor=end.ToGlobalPosition();
                return 0;
            }
            tracing=false;
            node.Position=end.ToGlobalPosition();
            node.Parent=active.From;
            node.Cost=nodes[active.From].Cost+Distance(nodes[active.From].Position,node.Position);
            nodes[active.To]=node;
            if(active.To==1)
            {
                for(int i=1;i!=0;i=nodes[i].Parent)output.Add(nodes[i].Position);
                output.Add(start);output.Reverse();
                return 1;
            }
            for(int i=1;i<nodes.Count;i++)if(nodes[i].Parent<0)Connect(active.To,i);
            return 0;
        }
    }
}
