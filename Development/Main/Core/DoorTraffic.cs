using System.Collections.Generic;
using UnityEngine;

namespace NOInfantry.Squads
{
    // One short-lived right of way for a physical gap. Passengers, occupants
    // and cover orders do not participate. This proposes a walking direction
    // only: MemberNavigation still owns every footstep, speed and body sweep.
    internal sealed class DoorTraffic
    {
        internal struct Ticket
        {
            internal DoorTraffic Gate,Passed;
            internal int Sign;
            internal float Joined,Touched,NextProbe,Stopped,ClearUntil;
            internal float BestRemaining,ProgressAt,ExitDepth;
            internal bool InPassage=>Gate!=null&&Gate.alley&&!Gate.closed;
        }

        // The isolated street test samples actual right of way. It never
        // changes ticket order or grants priority.
        internal string Describe(MemberNavigation.State state)
        {
            return (direction==state.Door.Sign?"go":"wait")+
                line.IndexOf(state)+"@"+(Time.time-state.Door.Joined).ToString("F1");
        }
        internal string Geometry(Vector3 at)=>$"gap {width:F2} length {2f*half:F2} position {Vector3.Dot(at-middle.ToLocalPosition(),normal):F1}";

        static readonly List<DoorTraffic> active=new List<DoorTraffic>(16);
        readonly List<MemberNavigation.State> line=new List<MemberNavigation.State>(12);
        readonly GlobalPosition middle,one,two;
        readonly Vector3 normal,side;
        readonly float half,width;
        readonly Collider left,right;
        readonly bool alley;
        int direction;
        float expires,started,lastClear,checkedAt=-1f;
        bool closed;
        internal static int Entered,Cleared,Released;
        internal static void Reset()
        {
            foreach(var gate in active)gate.closed=true;
            active.Clear();Entered=Cleared=Released=0;
        }

        DoorTraffic(Collider a,Collider b,Vector3 at,Vector3 axis,float depth,float gap,bool deep=false)
        {
            middle=at.ToGlobalPosition();normal=axis;side=Vector3.Cross(Vector3.up,axis);
            left=a;right=b;one=a.bounds.center.ToGlobalPosition();two=b.bounds.center.ToGlobalPosition();
            half=depth;width=gap;expires=Time.time+12f;alley=deep;
        }

        bool Valid()
        {
            if(closed)return false;
            if(checkedAt==Time.fixedTime)return true;
            checkedAt=Time.fixedTime;
            if(expires<Time.time||!left||!right||!left.enabled||!right.enabled||
               !left.gameObject.activeInHierarchy||!right.gameObject.activeInHierarchy||
               (left.bounds.center-one.ToLocalPosition()).sqrMagnitude>.015f||
               (right.bounds.center-two.ToLocalPosition()).sqrMagnitude>.015f)
            {closed=true;return false;}
            for(int j=line.Count-1;j>=0;j--)
            {
                var m=line[j];
                if(m.Door.Gate!=this||Time.time-m.Door.Touched>.25f)
                {
                    if(m.Door.Gate==this)m.Door=default;
                    line.RemoveAt(j);
                }
            }
            return true;
        }

        internal static void See(Unit owner,Collider first,Collider other,Vector3 at,Vector3 axis,float depth,float width)
        {
            if(!first||!other||first==other||depth<=0f||axis.sqrMagnitude<.98f||
                first.attachedRigidbody&&!first.attachedRigidbody.isKinematic||
                other.attachedRigidbody&&!other.attachedRigidbody.isKinematic)return;
            for(int i=active.Count-1;i>=0;i--)
            {
                var g=active[i];
                if(!g.Valid()){active.RemoveAt(i);continue;}
                if((g.middle.ToLocalPosition()-at).sqrMagnitude>1.3f||Mathf.Abs(Vector3.Dot(axis,g.normal))<.9f)continue;
                g.expires=Time.time+12f;
                return;
            }
            // No traffic control without a walkable centre and room on both
            // sides. Deep alleys are detected from the actual walk below.
            if(active.Count>=64||!WalkSurface.GroundNear(at,owner,null,0f,.88f,.88f,out var floor))return;
            var edge=axis*(depth+.87f);
            if(!WalkSurface.Step(floor,floor-edge,owner,null,0,out _)||
               !WalkSurface.Step(floor,floor+edge,owner,null,0,out _))return;
            active.Add(new DoorTraffic(first,other,floor,axis,depth,width));
        }

        // A whole block can be one non-convex collider. Its bounding box
        // says nothing about the space between two faces of that same mesh.
        // Measure the interior from the squad's actual track. Only accept
        // straight, walkable passages between opposing static surfaces.
        static bool Face(Vector3 at,Vector3 across,out RaycastHit hit)
        {
            return Physics.Raycast(at+Vector3.up*.99f,across,out hit,1.66f,
                PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore)&&
                hit.distance>.25f&&hit.collider&&!(hit.collider is TerrainCollider)&&
                !hit.collider.attachedRigidbody&&Mathf.Abs(hit.normal.y)<.15f;
        }

        static float Extent(Vector3 at,Vector3 along,Vector3 across,float radius)
        {
            float last=0;
            for(float d=1.2f;d<=32f;d+=1.2f)
            {
                var test=at+along*d;
                if(!Face(test,across,out var a)||!Face(test,-across,out var b)||
                    Mathf.Abs(a.distance-radius)>.09f||Mathf.Abs(b.distance-radius)>.09f)break;
                last=d;
            }
            return last;
        }

        internal bool Covers(Vector3 foot,Vector3 heading)
        {
            var delta=foot-middle.ToLocalPosition();
            return Valid()&&Mathf.Abs(delta.y)<1.5f&&Mathf.Abs(Vector3.Dot(delta,normal))<=half+1f&&
                Mathf.Abs(Vector3.Dot(delta,side))<=width*.5f&&Mathf.Abs(Vector3.Dot(heading,normal))>.75f;
        }

        internal static DoorTraffic Passage(Unit owner,Vector3 foot,Vector3 heading)
        {
            var side=Vector3.Cross(Vector3.up,heading);
            if(!Face(foot,side,out var a)||!Face(foot,-side,out var b)||
                Vector3.Dot(a.normal,b.normal)>-.99f)return null;
            var across=ParaFlight.Horizontal(b.normal).normalized;
            if(Vector3.Dot(across,side)<.8f)return null;
            float radius=Vector3.Dot(a.point-b.point,across)*.5f;
            if(radius<.305f||radius>.86f)return null;
            var axis=Vector3.Cross(across,Vector3.up);
            var at=foot+across*(Vector3.Dot(a.point-foot,across)-radius);
            for(int i=active.Count-1;i>=0;i--)
            {
                var existing=active[i];
                if(!existing.Valid()){active.RemoveAt(i);continue;}
                if(existing.alley&&existing.Covers(at,axis))return existing;
            }
            if(active.Count>=64)return null;
            float back=Extent(at,-axis,across,radius),ahead=Extent(at,axis,across,radius);
            if(back+ahead<2.4f)return null;
            var mid=at+axis*((ahead-back)*.5f);
            float half=(back+ahead)*.5f+.70f;
            if(half>22f||!WalkSurface.GroundNear(mid,owner,null,0f,1.2f,1.2f,out var floor))return null;
            var span=axis*(half+1.05f);
            if(!WalkSurface.Step(floor,floor-span,owner,null,0,out _)||
               !WalkSurface.Step(floor,floor+span,owner,null,0,out _))return null;
            var lane=new DoorTraffic(a.collider,b.collider,floor,axis,half,radius*2f,true);
            active.Add(lane);
            return lane;
        }

        static DoorTraffic Find(Squad s,Vector3 here,Vector3 destination,out int sign)
        {
            sign=0;
            DoorTraffic best=null;
            float closest=7.6f*7.6f;
            for(int i=active.Count-1;i>=0;i--)
            {
                var g=active[i];
                if(g.expires<Time.time){g.closed=true;active.RemoveAt(i);continue;}
                var portal=g.middle.ToLocalPosition();
                var d=portal-here;
                if(Mathf.Abs(d.y)>1.4f||d.sqrMagnitude>closest&&!g.alley)continue;
                if(g.alley&&s.WalkTrail?.Passage!=g)continue;
                if(!g.Valid()){active.RemoveAt(i);continue;}
                var depth=Vector3.Dot(g.normal,d);
                float forward=Vector3.Dot(g.normal,destination-portal);
                int toward=forward>=0?1:-1;
                if(g.alley)
                {
                    // Measure distance to the entrance, not the midpoint. A
                    // walker already inside must keep moving toward the exit.
                    float along=depth*toward;
                    if(Mathf.Abs(forward)<g.half+.18f||
                       along< -Mathf.Min(g.half+.65f,Mathf.Abs(forward)-.12f)||along>g.half+6.6f)continue;
                    float lateral=Mathf.Abs(Vector3.Dot(d,g.side));
                    if(lateral>6.2f||along<g.half&&lateral>g.width*.5f)continue;
                    var mouth=portal-g.normal*(toward*(g.half+.72f));
                    if(along>=g.half&&!WalkSurface.Segment(here,mouth,s.Vehicle,null))continue;
                    sign=toward;
                    return g;
                }
                if(depth*toward<-.03f||Mathf.Abs(forward)<g.half+.7f||Mathf.Abs(depth)>6.6f)continue;
                // Don't borrow a nearby doorway when the intended walk goes
                // down the street alongside it or through a different opening.
                float offset=Vector3.Dot(d,g.side);
                if(Mathf.Abs(offset)>4.4f)continue;
                float cross=Vector3.Dot(destination-here,g.side)*depth/(depth+forward)-offset;
                if(Mathf.Abs(cross)>2.7f&&Mathf.Abs(offset)>1.6f)continue;
                var entry=portal-g.normal*(toward*(g.half+.54f));
                if(Mathf.Abs(depth)>g.half+.4f&&!WalkSurface.Segment(here,entry,s.Vehicle,null))continue;
                best=g;closest=d.sqrMagnitude;sign=toward;
            }
            return best;
        }

        float Distance(MemberNavigation.State m)
        {
            var d=m.GlobalWorld.ToLocalPosition()-middle.ToLocalPosition();
            return -Vector3.Dot(normal,d)*m.Door.Sign+Mathf.Abs(Vector3.Dot(side,d))*.84f;
        }

        void Join(MemberNavigation.State m,int sign,Vector3 destination)
        {
            line.Remove(m);
            if(line.Count==0){direction=sign;started=lastClear=Time.time;}
            // End the file early when the player's order is just outside
            // the mouth. The exit buffer must never push past that order.
            float end=half+.88f;
            if(alley)end=Mathf.Min(end,Vector3.Dot(destination-middle.ToLocalPosition(),normal)*sign-.06f);
            m.Door=new Ticket{Gate=this,Sign=sign,Joined=Time.time,Touched=Time.time,
                BestRemaining=float.PositiveInfinity,ProgressAt=Time.time,ExitDepth=end};
            // Insert near arrivals ahead of distant ones. Keep established
            // order for close ties, so a moving crowd doesn't sort every step.
            float cost=Distance(m);
            int next=line.Count;
            for(int j=0;j<line.Count;j++)
                if(line[j].Door.Sign==sign&&Distance(line[j])>cost+.15f){next=j;break;}
            line.Insert(next,m);
            if(m.Route!=null){m.Route.Cancelled=true;m.Route=null;}
            m.TrailUntil=m.YieldUntil=m.BlockedSince=m.RestUntil=m.ObstructedUntil=m.BestProgressAt=0f;
            m.YieldSlot=false;
            Entered++;
        }

        void SwitchIfClear()
        {
            bool serving=false,opposing=false,committed=false;
            foreach(var peer in line)
            {
                if(peer.Door.Sign!=direction){opposing=true;continue;}
                serving=true;
                var delta=peer.GlobalWorld.ToLocalPosition()-middle.ToLocalPosition();
                if(Vector3.Dot(delta,normal)*direction> -half-.65f&&Mathf.Abs(Vector3.Dot(delta,side))<.61f)
                    committed=true;
            }
            if(opposing&&(!serving||!committed&&Time.time-started>4f))
            {direction=-direction;started=Time.time;}
        }

        void Release(MemberNavigation.State m,bool passed)
        {
            int sign=m.Door.Sign;
            line.Remove(m);
            m.Door=default;
            m.NextTrailCheck=m.RouteRetryAt=m.CheckProgressAt=m.NextNarrowCheck=m.BestProgressAt=0f;
            if(passed)
            {
                Cleared++;lastClear=Time.time;
                m.Door.Passed=this;m.Door.Sign=sign;
                m.Door.ClearUntil=Time.time+4.5f;
                m.Door.NextProbe=Time.time+.22f;
                m.ColumnUntil=m.TrailUntil=0;
                m.BlockedSince=m.ObstructedUntil=0;
            }
            else{Released++;m.Door.NextProbe=Time.time+1.75f;}
        }

        // Compare the remaining approach to the centre line before entering
        // the passage, then longitudinal position. Registration order alone
        // can put the person standing in the opening BEHIND one at the wall.
        float Remaining(float x,float z)
        {
            float before=Mathf.Max(0f,-half-.84f-z);
            return before>0f?half+.84f+Mathf.Sqrt(x*x+before*before):-z+Mathf.Abs(x);
        }

        bool Steer(MemberNavigation.State m,Vector3 foot,out Vector3 step)
        {
            step=default;
            if(!Valid()||m.Door.Gate!=this){m.Door=default;return false;}
            m.Door.Touched=Time.time;expires=Time.time+12f;
            var axis=normal*m.Door.Sign;
            var lateral=side*m.Door.Sign;
            var rel=foot-middle.ToLocalPosition();
            float z=Vector3.Dot(rel,axis),x=Vector3.Dot(rel,lateral);
            if(z>=m.Door.ExitDepth){Release(m,true);return false;}
            // Let the waiting side keep its place while people are passing.
            // A genuinely blocked lane still hands back to pathfinding.
            float crossing=alley?half*1.1f:0;
            if(Mathf.Abs(rel.y)>1.6f||Time.time-m.Door.Joined>20f+crossing||
                Time.time-m.Door.Joined>7f+crossing&&Time.time-lastClear>7f+crossing||
                m.Door.Stopped>0&&Time.time-m.Door.Stopped>1.35f)
            {Release(m,false);return false;}
            SwitchIfClear();
            int ahead=0;
            float limit=alley?m.Door.ExitDepth+.05f:half+1.05f;
            bool waiting=m.Door.Sign!=direction;
            float remaining=alley?Remaining(x,z):0;
            if(alley)
            {
                if(waiting||remaining<m.Door.BestRemaining-.12f)
                {
                    m.Door.BestRemaining=remaining;m.Door.ProgressAt=Time.time;
                }
                // A tiny sideways shuffle resets BlockedSince but does not
                // clear a jam. Return the walker to normal routing promptly.
                else if(Time.time-m.Door.ProgressAt>1.6f)
                {Release(m,false);return false;}
            }
            bool earlier=true;
            foreach(var other in line)
            {
                if(other==m){if(!alley||waiting)break;earlier=false;continue;}
                if(other.Door.Sign!=m.Door.Sign)continue;
                var d=other.GlobalWorld.ToLocalPosition()-middle.ToLocalPosition();
                float depth=Vector3.Dot(d,axis);
                if(depth>half+.86f)continue;
                if(alley&&!waiting)
                {
                    float difference=Remaining(Vector3.Dot(d,lateral),depth)-remaining;
                    if(difference>.03f||!earlier&&difference>=-.03f)continue;
                }
                ahead++;
                limit=Mathf.Min(limit,depth-.85f);
            }
            float aimX=0f,aimZ=limit;
            if(waiting)
            {
                // Leave the outgoing centre line clear. Retain the nearer
                // shoulder so opposing pedestrians never swap sides mid-wait.
                aimX=x<-.28f?-1.24f:1.24f;
                aimZ=-half-1.08f-Mathf.Min(6,ahead)*.87f;
                m.Door.Stopped=0f;
            }
            else if(alley)
            {
                // Queue behind the preceding *foot*, not behind its exit.
                // In particular a lateral step onto the centre line must be
                // possible while another soldier is still inside the alley.
                float entry=-half-.84f;
                float margin=Mathf.Clamp((width-.58f)*.5f-.008f,.007f,.25f);
                if(z< -half+.5f&&Mathf.Abs(x)>margin)
                {
                    if(z<entry&&limit<entry)
                        aimX=x*(1f-Mathf.Clamp01((limit-z)/(entry-z)));
                    aimZ=Mathf.Min(limit,Mathf.Max(z,entry));
                }
                // Don't squeeze onto a spot beside a walker ahead. A person
                // whose body already fits can move forward and centre on
                // the way in, avoiding a sideways shove into the queue.
                if(aimZ<z||ahead>0&&limit<=z+.02f)
                {
                    aimZ=z;aimX=x;
                }
                else if(z>=entry&&Mathf.Abs(x)<=margin)aimZ=Mathf.Min(aimZ,z+1.5f);
                if(m.BlockedSince<=0)m.Door.Stopped=0;
                else if(m.Door.Stopped<=0)m.Door.Stopped=Time.time;
            }
            else
            {
                // Finish lateral alignment before the first jamb. Behind
                // the leader, each walker follows the actual preceding foot.
                // A 61 cm slot only leaves 15 mm per side for the 29 cm
                // radius sweep. Keep lateral and stop tolerances smaller.
                if(Mathf.Abs(x)>Mathf.Clamp((width-.58f)*.34f,.008f,.16f)&&z< -half)
                    aimZ=Mathf.Min(aimZ,Mathf.Max(z,-half-.48f));
                if(ahead>0)
                {
                    aimZ=Mathf.Min(aimZ,half+1.05f-.85f*ahead);
                    // A long queue fans out on the approach. Hold the
                    // current footprint until a slot ahead becomes free,
                    // rather than squeezing into a line behind the group.
                    if(aimZ<z+.08f){aimZ=z;aimX=x;}
                    else if(z< -half-.55f)aimX=x*(1f-Mathf.Clamp01((aimZ-z)/(-half-.55f-z)));
                }
                if(m.BlockedSince<=0||ahead>0)m.Door.Stopped=0;
                else if(m.Door.Stopped<=0)m.Door.Stopped=Time.time;
            }
            step=lateral*(aimX-x)+axis*(aimZ-z);
            float epsilon=alley&&!waiting?.005f:waiting||ahead>0||width>.74f?.045f:.005f;
            if(step.sqrMagnitude<epsilon*epsilon)step=Vector3.zero;
            return true;
        }

        // The first walker can cross before the centre of its squad.
        // Following the centre's recorded steps at that point can pull the
        // walker backwards through the oncoming queue. Leave room for the
        // next person until the moving formation is on the same side.
        bool Leave(Squad s,MemberNavigation.State m,Vector3 foot,Vector3 slot,out Vector3 step)
        {
            step=default;
            if(Time.time>=m.Door.ClearUntil||closed||!s.HasDestination)return false;
            var centre=middle.ToLocalPosition();
            var along=normal*m.Door.Sign;
            float depth=Vector3.Dot(foot-centre,along);
            float wanted=Vector3.Dot(s.Destination.ToLocalPosition()-centre,along);
            if(wanted<half+.7f||depth>=Mathf.Min(wanted-.10f,half+2.55f)||
                Vector3.Dot(slot-centre,along)>half+1.75f&&depth>=half+1.4f)
            {
                m.NextTrailCheck=Time.time+.7f;
                return false;
            }
            // Keep the walk short. Never pull anyone beyond the actual
            // destination. No forced steps if another surface blocks the way.
            float progress=Mathf.Min(wanted,half+2.7f)-depth;
            if(progress>.045f)step=along*progress;
            return true;
        }

        internal static bool Guide(Squad s,MemberNavigation.State m,Vector3 foot,out Vector3 step,Vector3? slot=null)
        {
            step=default;
            if(m.Door.Passed!=null)
            {
                if(m.Door.Passed.Leave(s,m,foot,slot??s.transform.position,out step))return true;
                m.Door=default;
            }
            if(m.Door.Gate==null)
            {
                if(active.Count==0||Time.time<m.Door.NextProbe)return false;
                m.Door.NextProbe=Time.time+.22f;
                Vector3 goal=s.HasDestination?s.Destination.ToLocalPosition():s.transform.position;
                var gate=Find(s,foot,goal,out int sign);
                if(gate==null)return false;
                gate.Join(m,sign,goal);
            }
            if(m.Door.Gate.Steer(m,foot,out step))return true;
            return m.Door.Passed!=null&&m.Door.Passed.Leave(s,m,foot,slot??s.transform.position,out step);
        }
    }
}

