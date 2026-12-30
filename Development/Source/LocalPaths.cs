using System;
using System.Collections.Generic;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Bounded physical detours supplement the native road graph; this chooses
    // walking paths only, never objectives, enemies or separate soldier AI units.
    internal static class LocalPaths
    {
        internal sealed class Query
        {
            private sealed class Cell
            {
                internal int X,Z;internal GlobalPosition Position;internal bool Walkable,Closed;
                internal float Cost=float.MaxValue,Estimate;internal Cell Parent;
            }
            internal readonly List<GlobalPosition> Points=new List<GlobalPosition>();
            internal bool Done,Cancelled,ReachedGoal;
            internal int Expanded;
            private readonly Unit owner,carrier;
            private StreetCorners streets;
            private readonly bool streetSearch,nearFormation;
            internal bool CornersOnly;
            private readonly GlobalPosition start,goal;
            private readonly float spacing,margin,offset;
            private readonly bool shortWalk;
            private readonly Func<Vector3,bool> corridor;
            private readonly Dictionary<long,Cell> cells=new Dictionary<long,Cell>();
            private readonly List<Cell> open=new List<Cell>();
            private Cell best;
            private float bestDistance=float.MaxValue;
            private readonly int minX,maxX,minZ,maxZ;
            internal Query(Unit owner,GlobalPosition start,GlobalPosition goal,float radius,float offset,Unit carrier,Func<Vector3,bool> corridor,bool shortWalk=false,bool refine=false,GlobalPosition? streetGoal=null)
            {
                this.shortWalk=shortWalk;
                if(streetGoal.HasValue&&corridor==null&&carrier==null)
                {
                    streets=new StreetCorners(owner,start,streetGoal.Value,offset);
                    streetSearch=true;
                    nearFormation=!shortWalk&&radius<=12f&&Distance(start,goal)<=20f;
                }
                this.owner=owner;this.carrier=carrier;this.start=start;this.goal=goal;this.offset=offset;this.corridor=corridor;
                margin=Mathf.Clamp(radius,8,128);
                float width=Mathf.Abs(goal.x-start.x)+margin*2,depth=Mathf.Abs(goal.z-start.z)+margin*2;
                // Keep narrow walkable gaps represented in wide city searches.
                // Expanded nodes and shared per-frame work remain bounded.
                // Short routes between adjacent vehicles need to resolve the
                // walkable gap. Keep the coarser grid for long road detours.
                spacing=refine?.34f:margin<=12f && Distance(start,goal)<=25f ? .72f :
                    Mathf.Clamp(Mathf.Sqrt(width*depth/3000),1.25f,2f);
                minX=Mathf.FloorToInt((Mathf.Min(start.x,goal.x)-start.x-margin)/spacing);maxX=Mathf.CeilToInt((Mathf.Max(start.x,goal.x)-start.x+margin)/spacing);
                minZ=Mathf.FloorToInt((Mathf.Min(start.z,goal.z)-start.z-margin)/spacing);maxZ=Mathf.CeilToInt((Mathf.Max(start.z,goal.z)-start.z+margin)/spacing);
                // Use the squad's actual feet as the seed. A road constraint
                // or an overlap at its current position must not reject every
                // exit. Each outgoing step still requires physical clearance.
                var first=new Cell{Position=start,Estimate=Distance(start,goal),Walkable=true,Cost=0};
                best=first;bestDistance=first.Estimate;
                Push(first);
            }
            private static float Distance(GlobalPosition a,GlobalPosition b)
            {float x=a.x-b.x,z=a.z-b.z;return Mathf.Sqrt(x*x+z*z);}
            private Cell Get(int x,int z,float height)
            {
                var guess=new GlobalPosition(start.x+x*spacing,height,start.z+z*spacing).ToLocalPosition();
                Vector3 point=guess;
                // Do not cache an unwalkable X/Z column: another approach can
                // reach a different supported layer. Cache valid surface layers.
                var from=new GlobalPosition(start.x+x*spacing,height,start.z+z*spacing).ToLocalPosition();
                float window=spacing*1.42f*Mathf.Tan(Plugin.InfantrySlopeLimit.Value*Mathf.Deg2Rad)+.1f;
                bool supported=(corridor==null||corridor(guess))&&WalkSurface.GroundNear(guess,owner,carrier,offset,window,window,out point);
                long layer=supported?(long)Mathf.RoundToInt(point.ToGlobalPosition().y*4f):0;
                long key=(((long)(x+4096)&8191)<<40)|(((long)(z+4096)&8191)<<24)|(layer&0xffffff);
                Cell cell;if(supported&&cells.TryGetValue(key,out cell))return cell;
                cell=new Cell{X=x,Z=z,Walkable=supported&&WalkSurface.Free(point,owner,carrier)};
                if(cell.Walkable){cell.Position=point.ToGlobalPosition();cells[key]=cell;}
                cell.Estimate=cell.Walkable?Distance(cell.Position,goal):float.MaxValue;return cell;
            }
            private float Score(Cell cell){return cell.Cost+cell.Estimate*(shortWalk?1.26f:1.02f);}
            // Several soldiers arriving at the same wreck should not each have
            // to expand a full grid while the others wait. Probe one shoulder
            // per scheduler slice, then fall back to the ordinary grid. Both
            // legs must be walkable, including the first step away from a hull.
            private int shoulder;
            private bool TryShoulder()
            {
                if(!shortWalk||corridor!=null||shoulder>=6||bestDistance<5f)return false;
                int probe=shoulder++;
                var p=start.ToLocalPosition();
                var forward=ParaFlight.Horizontal(goal.ToLocalPosition()-p).normalized;
                var side=Vector3.Cross(Vector3.up,forward)*((probe&1)==0?1f:-1f);
                float width=probe<2?1.45f:probe<4?3f:4.7f;
                var corner=p+side*width-forward*(width*.35f);
                if(WalkSurface.Step(p,corner,owner,carrier,offset,out var first))
                {
                    var second=p+side*width+forward*Mathf.Min(bestDistance,4.2f+width*.65f);
                    if(WalkSurface.Step(first,second,owner,carrier,offset,out var end) &&
                        Distance(end.ToGlobalPosition(),goal)<bestDistance-1.6f)
                    {
                        Done=true;
                        Points.Add(start);
                        Points.Add(first.ToGlobalPosition());
                        Points.Add(end.ToGlobalPosition());
                        open.Clear();cells.Clear();
                    }
                }
                return true;
            }
            private void Push(Cell cell)
            {
                open.Add(cell);int i=open.Count-1;
                while(i>0){int p=(i-1)/2;if(Score(open[p])<=Score(cell))break;open[i]=open[p];i=p;}open[i]=cell;
            }
            private Cell Pop()
            {
                var result=open[0];var last=open[open.Count-1];open.RemoveAt(open.Count-1);if(open.Count==0)return result;
                int i=0;while(i*2+1<open.Count){int child=i*2+1;if(child+1<open.Count&&Score(open[child+1])<Score(open[child]))child++;if(Score(last)<=Score(open[child]))break;open[i]=open[child];i=child;}open[i]=last;return result;
            }
            // The first short search for the whole formation unblocks an
            // entire squad. Under load it used to get the same single step as
            // each separate straggler. Do not spend extra on long road searches.
            internal int SharedSteps=>shortWalk&&carrier!=null&&corridor!=null?3:
                nearFormation&&streets==null?2:0;
            internal void Expand()
            {
                if(Done||Cancelled)return;
                if(owner==null||owner.disabled){Cancelled=true;return;}
                if(streets!=null)
                {
                    int result=streets.Advance(Points);
                    if(result==0)return;
                    streets=null;
                    if(result>0){ReachedGoal=Done=true;open.Clear();cells.Clear();return;}
                    if(CornersOnly){Finish(null,false);return;}
                }
                if(TryShoulder())return;
                Cell current=null;while(open.Count>0){current=Pop();if(!current.Closed)break;current=null;}
                int budget=shortWalk?(spacing<.5f?620:288):streetSearch&&margin<=12?290:streetSearch&&margin<=32?1200:4096;
                if(current==null||Expanded>=budget){Finish(best,false);return;}
                current.Closed=true;Expanded++;
                if(current.Estimate<bestDistance){bestDistance=current.Estimate;best=current;}
                // Walkers need a way around the obstruction in front of them,
                // not an exhaustive route to a formation slot that keeps moving.
                // Return a usable partial walk when a verified forward stretch
                // has opened. Command and road searches retain their old limits.
                if(shortWalk && Expanded>1 && Distance(start,goal)-current.Estimate>3.5f &&
                   current.Estimate>4f)
                {
                    var p=current.Position.ToLocalPosition();
                    var straight=Vector3.MoveTowards(p,goal.ToLocalPosition(),2.5f);
                    if(WalkSurface.Step(p,straight,owner,carrier,offset,out _))
                    {Finish(current,false);return;}
                }
                if(current.Estimate<=spacing*.9f)
                {
                    Vector3 final;var here=current.Position.ToLocalPosition();var desired=new GlobalPosition(goal.x,current.Position.y,goal.z).ToLocalPosition();
                    if(WalkSurface.Step(here,desired,owner,carrier,offset,out final))
                    {Finish(current,true);Points.Add(final.ToGlobalPosition());return;}
                }
                for(int dz=-1;dz<=1;dz++)for(int dx=-1;dx<=1;dx++)
                {
                    if(dx==0&&dz==0)continue;int x=current.X+dx,z=current.Z+dz;
                    if(x<minX||x>maxX||z<minZ||z>maxZ)continue;
                    var next=Get(x,z,current.Position.y);if(next.Closed||!next.Walkable)continue;
                    float cost=current.Cost+Distance(current.Position,next.Position)+Mathf.Abs(next.Position.y-current.Position.y)*.35f;
                    Vector3 verified;
                    if(cost>=next.Cost||!WalkSurface.Step(current.Position.ToLocalPosition(),next.Position.ToLocalPosition(),owner,carrier,offset,out verified)||Mathf.Abs(verified.y-next.Position.ToLocalPosition().y)>.08f)continue;
                    if(Mathf.Abs(next.Position.y-current.Position.y)>.65f+spacing*1.42f*Mathf.Tan(Plugin.InfantrySlopeLimit.Value*Mathf.Deg2Rad))continue;
                    next.Cost=cost;next.Parent=current;Push(next);
                }
            }
            private void Finish(Cell cell,bool reached)
            {
                Done=true;ReachedGoal=reached;
                if(cell==null||(!reached&&Distance(start,goal)-cell.Estimate<.75f)){open.Clear();cells.Clear();return;}
                while(cell!=null){Points.Add(cell.Position);cell=cell.Parent;}Points.Reverse();
                open.Clear();cells.Clear();
            }
        }
        private static readonly List<Query> pending=new List<Query>();
        private static int cursor;
        internal static void Reset()
        {
            foreach(var query in pending)query.Cancelled=true;
            pending.Clear();cursor=0;
            GroundAircraftClearance.Reset();
            DoorTraffic.Reset();
            StreetSpacing.Reset();
            WalkSurface.ClearOwners();
        }
        internal static Query Request(Unit owner,Vector3 start,Vector3 goal,float radius,float offset,Unit carrier=null,Func<Vector3,bool> corridor=null,bool shortWalk=false,bool refine=false,GlobalPosition? streetGoal=null)
        {var query=new Query(owner,start.ToGlobalPosition(),goal.ToGlobalPosition(),radius,offset,carrier,corridor,shortWalk,refine,streetGoal);pending.Add(query);return query;}
        internal static void Tick()
        {
            float until=Time.realtimeSinceStartup+.0015f;int steps=0;
            while(pending.Count>0&&steps<128&&(steps==0||Time.realtimeSinceStartup<until))
            {
                if(cursor>=pending.Count)cursor=0;var query=pending[cursor];
                if(query.Done||query.Cancelled){pending.RemoveAt(cursor);continue;}
                query.Expand();cursor++;steps++;
                // Give shared routes a short burst, still inside both global
                // caps. Round-robin continues with the next pending request.
                int extra=query.SharedSteps;
                for(int i=0;i<extra&&!query.Done&&!query.Cancelled&&steps<128&&Time.realtimeSinceStartup<until;i++)
                {query.Expand();steps++;}
            }
        }
    }
}
