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
        }

        // The isolated street test samples actual right of way. It never
        // changes ticket order or grants priority.
        internal string Describe(MemberNavigation.State state)
        {
            return (direction==state.Door.Sign?"go":"wait")+
                line.IndexOf(state)+"@"+(Time.time-state.Door.Joined).ToString("F1");
        }

        static readonly List<DoorTraffic> active=new List<DoorTraffic>(16);
        readonly List<MemberNavigation.State> line=new List<MemberNavigation.State>(12);
        readonly GlobalPosition middle,one,two;
        readonly Vector3 normal,side;
        readonly float half,width;
        readonly Collider left,right;
        int direction;
        float expires,started,lastClear,checkedAt=-1f;
        bool closed;
        internal static int Entered,Cleared,Released;
        internal static void Reset()
        {
            foreach(var gate in active)gate.closed=true;
            active.Clear();Entered=Cleared=Released=0;
        }

        DoorTraffic(Collider a,Collider b,Vector3 at,Vector3 axis,float depth,float gap)
        {
            middle=at.ToGlobalPosition();normal=axis;side=Vector3.Cross(Vector3.up,axis);
            left=a;right=b;one=a.bounds.center.ToGlobalPosition();two=b.bounds.center.ToGlobalPosition();
            half=depth;width=gap;expires=Time.time+12f;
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
            // sides. Deep alleys and moving doors use ordinary local paths.
            if(active.Count>=64||!WalkSurface.GroundNear(at,owner,null,0f,.88f,.88f,out var floor))return;
            var edge=axis*(depth+.87f);
            if(!WalkSurface.Step(floor,floor-edge,owner,null,0,out _)||
               !WalkSurface.Step(floor,floor+edge,owner,null,0,out _))return;
            active.Add(new DoorTraffic(first,other,floor,axis,depth,width));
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
                if(Mathf.Abs(d.y)>1.4f||d.sqrMagnitude>closest)continue;
                if(!g.Valid()){active.RemoveAt(i);continue;}
                var depth=Vector3.Dot(g.normal,d);
                float forward=Vector3.Dot(g.normal,destination-portal);
                int toward=forward>=0?1:-1;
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

        void Join(MemberNavigation.State m,int sign)
        {
            line.Remove(m);
            if(line.Count==0){direction=sign;started=lastClear=Time.time;}
            m.Door=new Ticket{Gate=this,Sign=sign,Joined=Time.time,Touched=Time.time};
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

        bool Steer(MemberNavigation.State m,Vector3 foot,out Vector3 step)
        {
            step=default;
            if(!Valid()||m.Door.Gate!=this){m.Door=default;return false;}
            m.Door.Touched=Time.time;expires=Time.time+12f;
            var axis=normal*m.Door.Sign;
            var lateral=side*m.Door.Sign;
            var rel=foot-middle.ToLocalPosition();
            float z=Vector3.Dot(rel,axis),x=Vector3.Dot(rel,lateral);
            if(z>=half+.88f){Release(m,true);return false;}
            // Let the waiting side keep its place while people are passing.
            // A genuinely blocked lane still hands back to pathfinding.
            if(Mathf.Abs(rel.y)>1.6f||Time.time-m.Door.Joined>20f||
                Time.time-m.Door.Joined>7f&&Time.time-lastClear>7f||
                m.Door.Stopped>0&&Time.time-m.Door.Stopped>1.35f)
            {Release(m,false);return false;}
            SwitchIfClear();
            int ahead=0;
            float limit=half+1.05f;
            bool waiting=m.Door.Sign!=direction;
            foreach(var other in line)
            {
                if(other==m)break;
                if(other.Door.Sign!=m.Door.Sign)continue;
                var d=other.GlobalWorld.ToLocalPosition()-middle.ToLocalPosition();
                if(Vector3.Dot(d,axis)>half+.86f)continue;
                ahead++;
                limit=Mathf.Min(limit,Vector3.Dot(d,axis)-.85f);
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
            float epsilon=waiting||ahead>0||width>.74f?.045f:.005f;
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
                gate.Join(m,sign);
            }
            if(m.Door.Gate.Steer(m,foot,out step))return true;
            return m.Door.Passed!=null&&m.Door.Passed.Leave(s,m,foot,slot??s.transform.position,out step);
        }
    }
}

