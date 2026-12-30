using System.Collections.Generic;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal enum DeckCue { Idle, Ahead, Back, Left, Right, Stop, Ready, Launch, Hover, Lower, Land, Lift, Clear, OnSlope, WaveOff, Rollout }

    // One coordinator per visible ship. All decisions use deck-relative
    // positions and velocities. This never writes flight controls or AI orders.
    internal sealed class DeckTraffic
    {
        internal struct Contact
        {
            internal Vector3 Position,Velocity,Forward,Spot,Axis,End;
            internal bool Pad,Ground,Recovery;
            internal float Throttle,Width;
        }
        internal sealed class Station
        {
            internal DeckHand Hand;
            internal Aircraft Aircraft;
            internal Contact Current;
            internal bool cleared,arriving,landed,departing;
            internal float AssignedAt;
            internal float stable=-1,touch=-1,clearAt=-1,lowAt=-1;
            internal Station(DeckHand hand){Hand=hand;}
            internal void Reset(float now)
            {
                Aircraft=null;cleared=arriving=landed=departing=false;
                stable=touch=clearAt=lowAt=-1;
                Hand.Signal(DeckCue.Idle,now,Hand.Post.Yaw);
            }
            internal DeckCue Decide(Contact c,bool blocked,float now)
            {
                Vector3 to=c.Spot-c.Position;
                float height=-to.y;to.y=0;
                var forward=c.Forward;forward.y=0;forward.Normalize();
                var right=Vector3.Cross(Vector3.up,forward);
                float longitudinal=Vector3.Dot(to,forward),lateral=Vector3.Dot(to,right);
                float speed=Vector3.ProjectOnPlane(c.Velocity,Vector3.up).magnitude;
                if(c.Recovery)
                {
                    if(c.Ground)return speed>6?DeckCue.Rollout:DeckCue.Clear;
                    if(blocked)return DeckCue.WaveOff;
                    var aim=c.Spot+c.Axis*22;
                    var side=Vector3.Cross(Vector3.up,c.Axis);
                    float left=Vector3.Dot(aim-c.Position,side);
                    float range=Mathf.Max(0,Vector3.Dot(aim-c.Position,c.Axis));
                    float error=c.Position.y-aim.y-(1.4f+.062f*range);
                    if(range<18&&(Mathf.Abs(left)>c.Width*.48f||error>7))return DeckCue.WaveOff;
                    if(Mathf.Abs(left)>Mathf.Max(1.7f,range*.023f))return left>0?DeckCue.Right:DeckCue.Left;
                    if(Mathf.Abs(error)>Mathf.Max(1.1f,range*.017f))return error>0?DeckCue.Lower:DeckCue.Lift;
                    return DeckCue.OnSlope;
                }
                if(c.Pad)
                {
                    if(c.Ground)
                    {
                        if(!landed){touch=now;landed=true;}
                        if(arriving)
                        {
                            if(c.Throttle<.32f)lowAt=now;
                            if(now-touch<2.2f)return DeckCue.Land;
                            if(lowAt<0||c.Throttle<.37f)return DeckCue.Idle;
                            arriving=false;
                        }
                        if(blocked){stable=-1;return DeckCue.Stop;}
                        if(c.Throttle<.15f){stable=-1;return DeckCue.Idle;}
                        if(stable<0)stable=now;
                        return now-stable<.85f?DeckCue.Hover:DeckCue.Lift;
                    }
                    if(landed||departing)
                    {
                        departing=true;
                        if(height>14||to.sqrMagnitude>25*25)return DeckCue.Clear;
                        return blocked?DeckCue.Hover:DeckCue.Lift;
                    }
                    arriving=true;
                    if(blocked){stable=-1;return DeckCue.Hover;}
                    if(to.sqrMagnitude>2.25f*2.25f)
                    {
                        stable=-1;
                        if(Mathf.Abs(lateral)>Mathf.Abs(longitudinal))
                            return lateral>0?DeckCue.Right:DeckCue.Left;
                        return longitudinal>0?DeckCue.Ahead:DeckCue.Back;
                    }
                    if(speed>1.75f||c.Velocity.y< -3.2f){stable=-1;return DeckCue.Hover;}
                    if(stable<0)stable=now;
                    if(now-stable<.55f)return DeckCue.Hover;
                    return height>3.9f?DeckCue.Lower:DeckCue.Land;
                }
                // A fixed-wing pass is a launch only at deck height on a
                // takeoff runway. Ignore landing rolls and overflights.
                if(!c.Ground||speed>8f||Vector3.Dot(c.Position-c.End,c.Axis)>-8f)return DeckCue.Clear;
                if(blocked)
                {
                    cleared=false;stable=-1;
                    return DeckCue.Stop;
                }
                if(cleared)
                {
                    if(c.Throttle<.04f&&now-clearAt>3f){cleared=false;stable=-1;return DeckCue.Idle;}
                    return now-clearAt<1.6f?DeckCue.Launch:DeckCue.Idle;
                }
                float turn=Vector3.SignedAngle(forward,c.Axis,Vector3.up);
                float cross=Vector3.Dot(to,Vector3.Cross(Vector3.up,c.Axis));
                if(Mathf.Abs(cross)>Mathf.Min(2.1f,c.Width*.14f)||Mathf.Abs(turn)>7f)
                {
                    stable=-1;
                    float correction=Mathf.Abs(cross)>2.1f?cross:Mathf.Abs(turn)>7f?turn:cross;
                    return correction>0?DeckCue.Right:DeckCue.Left;
                }
                if(Vector3.Dot(to,c.Axis)>2.8f){stable=-1;return DeckCue.Ahead;}
                if(speed>1.6f){stable=-1;return DeckCue.Stop;}
                if(c.Throttle<.06f){stable=-1;return DeckCue.Idle;}
                if(stable<0)stable=now;
                if(now-stable<1.25f||c.Throttle<.28f)return DeckCue.Ready;
                cleared=true;clearAt=now;
                return DeckCue.Launch;
            }
        }

        readonly List<Station> stations=new List<Station>();
        readonly Transform root;
        readonly Ship ship;
        readonly Airbase deck;
        internal DeckTraffic(Ship ship,Airbase deck,List<DeckHand> hands)
        {
            this.ship=ship;this.deck=deck;root=ship.transform;
            foreach(var h in hands)if(h.Post.Job==DeckJob.Director)stations.Add(new Station(h));
        }
        internal void Reset(float now){foreach(var s in stations)s.Reset(now);}

        Vector3 Velocity(Aircraft a)
        {
            var deckVelocity=ship.rb?ship.rb.GetPointVelocity(a.transform.position):Vector3.zero;
            return root.InverseTransformDirection((a.rb?a.rb.linearVelocity:Vector3.zero)-deckVelocity);
        }
        internal bool Locate(Aircraft a,out Contact c,bool recovering=false)
        {
            c=default;
            if(!a||a.disabled||!(a.definition is AircraftDefinition def)||
                (a.transform.position-root.position).sqrMagnitude>280*280)return false;
            c.Position=root.InverseTransformPoint(a.transform.position);
            c.Forward=root.InverseTransformDirection(a.transform.forward);
            c.Velocity=Velocity(a);
            // IsLanded also tests absolute speed, which includes the ship.
            // Use the native touchdown threshold while moving with the deck.
            c.Ground=a.radarAlt<=.2f||a.IsLanded()&&Mathf.Abs(c.Velocity.y)<.45f&&a.radarAlt<.55f;
            c.Throttle=a.GetInputs()?.throttle??0f;
            c.Pad=def.aircraftParameters.verticalLanding||a.autopilot is AutopilotHelo;
            float best=float.MaxValue;
            if(c.Pad)
            {
                if(!deck){c.Spot=new Vector3(0,-1.95f,-32);c.Width=12;}
                else
                {
                    if(deck.verticalLandingPoints==null)return false;
                    foreach(var pad in deck.verticalLandingPoints)
                    {
                        if(pad==null||!pad.point)continue;
                        var p=root.InverseTransformPoint(pad.point.position);
                        float dist=(c.Position-p).sqrMagnitude;
                        if(dist>=best)continue;
                        best=dist;c.Spot=p;c.Width=pad.size;
                    }
                    if(best==float.MaxValue)return false;
                }
                var delta=c.Position-c.Spot;
                if(delta.y< -1.5f||delta.y>50)return false;
                delta.y=0;
                float radius=c.Ground?Mathf.Max(7f,c.Width*.55f):66f;
                if(delta.sqrMagnitude>radius*radius)return false;
                if(!c.Ground&&delta.magnitude>13f&&Vector3.Dot(delta.normalized,c.Velocity)>1.5f)return false;
                return c.Ground||c.Velocity.sqrMagnitude<38*38;
            }
            if(!deck||deck.runways==null)return false;
            if(!c.Ground||recovering)
            {
                foreach(var runway in deck.runways)
                {
                    if(runway==null||!runway.Landing||!runway.Start||!runway.End)continue;
                    var threshold=root.InverseTransformPoint(runway.Start.position);
                    var finish=root.InverseTransformPoint(runway.End.position);
                    Vector3 direction=finish-threshold;direction.y=0;
                    float length=direction.magnitude;
                    if(length<15)continue;
                    direction/=length;
                    var delta=c.Position-threshold;
                    float along=Vector3.Dot(delta,direction);
                    float width=runway.GetWidth();
                    if(along< -350||along>length||delta.y< -2||delta.y>36||
                        Mathf.Abs(Vector3.Dot(delta,Vector3.Cross(Vector3.up,direction)))>width*.62f+Mathf.Max(0,-along)*.13f||
                        Vector3.Dot(c.Forward,direction)<.83f||Vector3.Dot(c.Velocity,direction)<7||
                        c.Velocity.y>1.3f||!c.Ground&&along>38||c.Ground&&along< -4)continue;
                    c.Recovery=true;c.Spot=threshold;c.End=finish;c.Axis=direction;c.Width=width;
                    return true;
                }
                return false;
            }
            if(c.Velocity.sqrMagnitude>10*10)return false;
            foreach(var strip in deck.runways)
            {
                if(strip==null||!strip.Start||!strip.End||!strip.Takeoff)continue;
                var start=root.InverseTransformPoint(strip.Start.position);
                var end=root.InverseTransformPoint(strip.End.position);
                var axis=end-start;axis.y=0;
                float len=axis.magnitude;if(len<12)continue;axis/=len;
                var delta=c.Position-start;
                float along=Vector3.Dot(delta,axis);
                float across=Mathf.Abs(Vector3.Dot(delta,Vector3.Cross(Vector3.up,axis)));
                if(along< -18||along>len-12||Mathf.Abs(delta.y)>9||across>strip.GetWidth()*.83f||
                    Vector3.Dot(c.Forward,axis)<.2f)continue;
                float score=across*4+Mathf.Abs(along)*.18f;
                if(score>=best)continue;
                best=score;c.Spot=start;c.Axis=axis;c.End=end;c.Width=strip.GetWidth();
            }
            return best<float.MaxValue;
        }
        internal static bool Obstructs(Contact own,Vector3 other,Vector3 velocity,float radius)
        {
            // Project the whole swept path across the pad or runway. Both
            // parked and crossing traffic count. Ignore high overflights.
            var origin=own.Pad||own.Recovery?own.Spot:own.Position;
            var offset=other-origin;
            float length=own.Pad?0:Vector3.Dot(own.End-origin,own.Axis);
            float margin=radius+(own.Pad?Mathf.Max(5,own.Width*.4f):own.Width*.46f);
            for(int step=0;step<4;step++)
            {
                var d=offset+velocity*(step*.65f);
                if(d.y< -3||d.y>(own.Pad?30:14))continue;
                d.y=0;
                if(!own.Pad)
                {
                    float ahead=Vector3.Dot(d,own.Axis);
                    if(ahead< -radius||ahead>length+radius)continue;
                    d-=own.Axis*ahead;
                }
                if(d.sqrMagnitude<margin*margin)return true;
            }
            return false;
        }
        bool Blocked(Station s)
        {
            var all=UnitRegistry.allAircraft;
            for(int i=0;i<all.Count;i++)
            {
                var a=all[i];if(!a||a==s.Aircraft||!a.gameObject.activeInHierarchy||
                    (a.transform.position-root.position).sqrMagnitude>310*310)continue;
                if(Obstructs(s.Current,root.InverseTransformPoint(a.transform.position),Velocity(a),
                    Mathf.Clamp(a.maxRadius*.65f,3.8f,13)))return true;
            }
            return false;
        }
        internal static bool Conflicts(Contact a,Contact b)
        {
            if(a.Pad||b.Pad)
            {
                if(a.Pad&&b.Pad)return (a.Spot-b.Spot).sqrMagnitude<Mathf.Pow((a.Width+b.Width)*.5f,2);
                return a.Pad?Obstructs(b,a.Spot,Vector3.zero,a.Width*.5f):Obstructs(a,b.Spot,Vector3.zero,b.Width*.5f);
            }
            // Sample the other lane, including intersections well beyond the
            // two-second physical obstruction check.
            var start=b.Recovery?b.Spot:b.Position;
            var count=Mathf.Max(1,Mathf.CeilToInt((b.End-start).magnitude/7));
            for(int i=0;i<=count;i++)
                if(Obstructs(a,Vector3.Lerp(start,b.End,i/(float)count),Vector3.zero,b.Width*.45f))return true;
            return false;
        }
        internal static bool Yields(Station own,Station other,int ownIndex,int otherIndex)
        {
            if(!Conflicts(own.Current,other.Current))return false;
            if(own.Current.Recovery!=other.Current.Recovery)return other.Current.Recovery;
            if(own.cleared!=other.cleared)return other.cleared;
            if(own.Current.Pad&&other.Current.Pad&&own.Current.Ground!=other.Current.Ground)
                return !own.Current.Ground;
            if(!own.Current.Pad&&!other.Current.Pad&&Vector3.Dot(own.Current.Axis,other.Current.Axis)>.94f)
            {
                float offset=Vector3.Dot(other.Current.Position-own.Current.Position,own.Current.Axis);
                if(Mathf.Abs(offset)>3)return offset>0;
            }
            return other.AssignedAt<own.AssignedAt||other.AssignedAt==own.AssignedAt&&otherIndex<ownIndex;
        }
        internal void Update(float now,bool emergency=false)
        {
            var all=UnitRegistry.allAircraft;
            if(all==null){Reset(now);return;}
            foreach(var s in stations)
            {
                if(!s.Aircraft)
                {
                    if(!ReferenceEquals(s.Aircraft,null))s.Reset(now);
                    if(!emergency&&s.Hand.Cue!=DeckCue.Idle)s.Reset(now);
                    continue;
                }
                bool wasRecovery=s.Current.Recovery;
                if(!s.Aircraft.gameObject.activeInHierarchy||!Locate(s.Aircraft,out s.Current,wasRecovery)||
                    wasRecovery&&!s.Current.Recovery)s.Reset(now);
            }
            for(int i=0;i<all.Count;i++)
            {
                var a=all[i];
                if(!a||!a.gameObject.activeInHierarchy)continue;
                bool assigned=false;
                foreach(var s in stations)if(s.Aircraft==a){assigned=true;break;}
                if(assigned||!Locate(a,out var c))continue;
                if(!c.Recovery&&c.Ground&&c.Velocity.sqrMagnitude>8*8)continue;
                if(!c.Recovery&&!c.Ground&&(c.Velocity.y>1.5f||c.Velocity.sqrMagnitude>34*34))continue;
                if(c.Ground&&c.Throttle<.04f&&c.Velocity.sqrMagnitude<.16f)continue;
                Station best=null;float score=float.MaxValue;
                foreach(var s in stations)
                {
                    if(s.Aircraft)continue;
                    float d=(s.Hand.Post.Local-(c.Pad?c.Spot:c.Position)).sqrMagnitude;
                    if(d<score){score=d;best=s;}
                }
                if(best==null&&c.Recovery)
                {
                    foreach(var s in stations)if(!s.Current.Recovery&&!s.cleared&&s.Current.Ground)
                    {best=s;s.Reset(now);break;}
                }
                if(best==null)continue;
                best.Aircraft=a;best.Current=c;best.AssignedAt=now;
            }
            for(int index=0;index<stations.Count;index++)
            {
                var s=stations[index];
                if(!s.Aircraft)
                {
                    if(emergency)s.Hand.Signal(DeckCue.Stop,now,s.Hand.Post.Yaw);
                    continue;
                }
                bool wait=emergency||Blocked(s);
                for(int j=0;!wait&&j<stations.Count;j++)
                    if(index!=j&&stations[j].Aircraft)wait=Yields(s,stations[j],index,j);
                var cue=s.Decide(s.Current,wait,now);
                if(emergency&&!s.Current.Recovery&&s.Current.Ground)cue=DeckCue.Stop;
                if(cue==DeckCue.Clear||cue==DeckCue.Idle&&!s.cleared&&(!s.arriving||s.Current.Throttle<.12f))
                {
                    if(cue==DeckCue.Idle&&s.arriving&&now-s.touch<4){s.Hand.Signal(cue,now,s.Hand.Post.Yaw);continue;}
                    s.Reset(now);continue;
                }
                var look=s.Current.Position-s.Hand.Post.Local;
                s.Hand.Signal(cue,now,Mathf.Atan2(look.x,look.z)*Mathf.Rad2Deg);
            }
        }
    }
}
