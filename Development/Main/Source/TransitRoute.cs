using System;
using UnityEngine;
using SeatLayout=NOInfantry.Squads.Cabin;

namespace NOInfantry.Squads
{
    internal static partial class VcsTransit
    {
        internal static GroundTransportHatch.Mount Mount(Unit unit)
        {
            if(unit is GroundVehicle truck)
            {
                var hull=truck.GetComponent<MeshCollider>();
                if(hull&&hull.sharedMesh)return GroundTransportHatch.Placement(truck,hull);
            }
            var layout=KarTransport.CabinLayout();
            return new GroundTransportHatch.Mount(new Vector3(0,layout.Floor,layout.Rear),1.22f,1.44f,0,false);
        }
        // The walking path is measured on the real floor and the active door
        // anchors, including side doors and the inclined section of the ramp.
        // Advancing along it consumes distance from input, never a timer.
        sealed class Walker
        {
            internal readonly int Index;
            internal readonly Unit Carrier;
            internal readonly uint Id;
            internal Leg State;
            internal object Session;
            internal Vector3 Local,Previous;
            internal float Received,Yaw;
            internal Vector3 Display=>Vector3.Lerp(Previous,Local,Mathf.Clamp01((Time.unscaledTime-Received)/.055f));
            internal Vector3 World(bool server)=>Frame.TransformPoint(server?Local:Display);
            internal float Head=>State==Leg.Approach?1.57f:State==Leg.Threshold?Mathf.Min(head,1.06f):head;

            readonly Transform Frame;
            readonly bool enclosed;
            readonly float head,lower,upper,port,starboard,floor;
            readonly Vector3 seat;
            readonly float facing;
            Vector3 step,lip,inside,join;
            float lastMove,legDistance,accessAt,sideShift,beginTime;
            bool prepared,admitted,opened;
            float a,b,length;
            Vector3 inward;
            internal Walker(Squad s,int i,Unit unit)
            {
                Index=i;Carrier=unit;Frame=unit.transform;Id=s.CarrierId;
                int rank=0;
                for(int n=0;n<i;n++){
                    var m=s.Members[n];
                    if(m.Part&&m.Part.hitPoints>0&&!m.Model.Dead&&!FieldOperators.Detached(m))rank++;
                }
                if(unit is Aircraft aircraft&&!KarTransport.Is(aircraft.definition))
                {
                    var layout=SeatLayout.For(aircraft);
                    int slot=s.Boarding?.AssignedSeats!=null?s.Boarding.AssignedSeats[i]:
                        Motorbikes.Slot(s.Spec,s.SeatOffset,Mathf.Max(0,s.AliveCount-1-rank));
                    var arrangement=new SeatLayout.SeatPose(aircraft);
                    arrangement.At(s.Spec,Mathf.Max(0,slot),out seat,out facing,out _);
                    head=CompactAirTransport.Is(aircraft.definition)?(CompactAirTransport.Vepr(aircraft.definition)?.91f:1.04f):1.54f;
                    floor=seat.y;
                    lower=Mathf.Min(layout.Rear+.32f,seat.z);
                    var field=FieldCabin.Passengers(aircraft);
                    if(field!=null)lower=Mathf.Max(lower,field.Bulkhead+.20f);
                    upper=Mathf.Max(lower+.04f,Mathf.Max(seat.z,layout.Front-.35f));
                    float half=Mathf.Max(.12f,layout.HalfWidth-.61f);
                    port=-half;starboard=half;
                    if(layout.DoubleBenches)
                    {
                        if(seat.x<0){port=Mathf.Min(-.91f,-half);starboard=-.89f;}
                        else {port=.89f;starboard=Mathf.Max(.91f,half);}
                    }
                    if(CompactAirTransport.Vandal(aircraft.definition))
                    {
                        port=seat.x<0?Mathf.Min(-.21f,-half):.20f;
                        starboard=seat.x<0?-.2f:Mathf.Max(.21f,half);
                    }
                }
                else
                {
                    enclosed=true;
                    var m=Mount(unit);int assigned=rank%6;
                    float side=(assigned&1)==0?-1:1;
                    seat=m.Sill+new Vector3(side*m.Width*.27f,.022f*m.Height,.553f+assigned/2*.505f);
                    facing=-side*110f;floor=seat.y;
                    lower=m.Sill.z+.24f;upper=m.Sill.z+1.86f;
                    // Two people facing inwards share a narrow passage. Reserve
                    // shoulder and helmet clearance on both sides, measured
                    // from the real door centre even on an offset hatch.
                    var space=Mathf.Clamp((m.Width-1.10f)*.35f,.056f,.23f);
                    port=m.Sill.x-space;starboard=m.Sill.x+space;
                    head=Mathf.Clamp(m.Height*Mathf.Cos(m.Tilt*Mathf.Deg2Rad)*.80f,.58f,1.33f);
                }
            }

            internal bool Begin(Squad s)
            {
                lastMove=beginTime=Time.time;
                var m=s.Members[Index];Local=Frame.InverseTransformPoint(m.Part.transform.position);
                if(s.Mode==SquadMode.Boarding)
                {
                    var board=s.Boarding;
                    if(board?.Phases==null||Index>=board.Phases.Length)return false;
                    byte phase=board.Phases[Index];
                    if(phase==4||phase==3||phase==5){Local=phase==4?seat:Local;State=Leg.Inside;}
                    else if(phase==2||phase==1)State=Leg.Threshold;
                    else State=Leg.Approach;
                    // AI may have been walking around a fuselage before takeover.
                    // Far-away passengers use the normal obstacle-aware approach.
                    if(State==Leg.Approach)
                    {
                        if(!ReadDoor(s)||Horizontal(Local-step).sqrMagnitude>4.5f*4.5f)return false;
                    }
                    if(State==Leg.Threshold)
                    {
                        if(!ReadDoor(s))return false;
                        legDistance=Nearest(Local);
                    }
                }
                else if(s.Mode==SquadMode.Deploying)
                {
                    if(s.Deployment==null)return false;
                    State=Leg.Inside;
                    if(enclosed&&s.Deployment.ReleaseTimes!=null&&Time.time<s.Deployment.ReleaseTimes[Index])
                        Local=seat;
                    else if(ReadDoor(s)&&Vector3.Dot(Local-join,inward)<-.08f)
                    {
                        State=Leg.Threshold;legDistance=Nearest(Local);
                    }
                }
                else { State=Leg.Inside;Local=seat; }
                return true;
            }
            static Vector3 Horizontal(Vector3 p){p.y=0;return p;}
            Vector3 Aisle(Vector3 p)=>new Vector3(Mathf.Clamp(p.x,port,starboard),floor,Mathf.Clamp(p.z,lower,upper));
            bool ReadDoor(Squad s)
            {
                if(prepared&&Time.time<accessAt)return opened;
                accessAt=Time.time+.2f;
                Vector3 enter,end,ground;
                if(s.Mode==SquadMode.Boarding)
                {
                    if(!GetEntry(s.Boarding,s,Index,out enter,out end,out ground))return opened=false;
                }
                else
                {
                    var d=s.Deployment;
                    if(d==null||!d.Ready||d.AirframeClear||d.ReleaseTimes==null||d.ReleaseTimes[Index]<0||
                        (d.GroundCarrier&&Time.time<d.Started+GroundTransportHatch.OpeningSeconds))return opened=false;
                    enter=s.transform.TransformPoint(Entry(d,Index));
                    end=s.transform.TransformPoint(Lip(d,Index));
                    ground=s.transform.TransformPoint(d.FootFor(Index));
                }
                inside=Frame.InverseTransformPoint(enter);
                lip=Frame.InverseTransformPoint(end);
                step=Frame.InverseTransformPoint(ground);
                inward=Horizontal(inside-step).normalized;
                if(inward.sqrMagnitude<.1f)inward=Vector3.forward;
                join=Aisle(inside+inward*.25f);
                // Beyond an offset side hatch, allow a little of the aisle
                // without pulling the player back to the middle of the cabin.
                a=Vector3.Distance(step,lip);b=a+Vector3.Distance(lip,inside);length=b+Vector3.Distance(inside,join);
                if(length<.1f||length>16f)return opened=false;
                prepared=opened=true;return true;
            }
            float Nearest(Vector3 p)
            {
                float best=float.PositiveInfinity,distance=0;
                void Check(Vector3 start,Vector3 end,float at)
                {
                    Vector3 delta=end-start;
                    float t=Mathf.Clamp01(Vector3.Dot(delta,p-start)/Mathf.Max(.000001f,delta.sqrMagnitude));
                    float error=(start+t*delta-p).sqrMagnitude;
                    if(error<best){best=error;distance=at+delta.magnitude*t;}
                }
                Check(step,lip,0);Check(lip,inside,a);Check(inside,join,b);return distance;
            }
            Vector3 Along(float d)
            {
                if(d<a)return Vector3.Lerp(step,lip,d/Mathf.Max(.001f,a));
                if(d<b)return Vector3.Lerp(lip,inside,(d-a)/Mathf.Max(.001f,b-a));
                return Vector3.Lerp(inside,join,(d-b)/Mathf.Max(.001f,length-b));
            }
            // The final few centimetres are a seat interaction. The walk to
            // that spot remains visible and can be interrupted with WASD.
            bool Sit(Squad s,float dt)
            {
                bool lineUp=Mathf.Abs(Local.z-seat.z)>.035f;
                Vector3 to=lineUp?Aisle(seat):seat;
                if(enclosed&&lineUp)to.x=(port+starboard)*.5f;
                if((Local-to).sqrMagnitude<.0004f)to=seat;
                Local=Vector3.MoveTowards(Local,to,1.66f*dt);
                if((Local-seat).sqrMagnitude>.0003f)return true;
                var m=s.Members[Index];
                m.CabinStanding=false;
                if(s.Mode==SquadMode.Boarding&&s.Boarding!=null)
                {
                    var board=s.Boarding;
                    board.Positions[Index]=s.transform.InverseTransformPoint(Frame.TransformPoint(seat));
                    board.Yaws[Index]=Mathf.DeltaAngle(s.transform.eulerAngles.y,Frame.eulerAngles.y+facing);
                    board.Phases[Index]=4;SquadNet.Dirty=true;
                }
                if(!enclosed)m.Part.transform.SetPositionAndRotation(Frame.TransformPoint(seat),Frame.rotation*Quaternion.Euler(0,facing,0));
                return false;
            }
            internal bool Walk(Squad s,VcsInput input,bool walking,bool press,float dt)
            {
                var outwards=s.Mode==SquadMode.Deploying;
                object current=outwards?(object)s.Deployment:s.Mode==SquadMode.Boarding?s.Boarding:null;
                if(current!=Session)
                {
                    prepared=opened=false;Session=current;
                    if(outwards){beginTime=lastMove=Time.time;admitted=false;if(State==Leg.ToSeat)State=Leg.Inside;}
                }
                if(s.Mode==SquadMode.Boarding)
                {
                    if(s.Boarding==null||!SetEntry(s.Boarding,s,Index,true))return false;
                }
                else if(outwards)
                {
                    if(s.Deployment==null||!SetExit(s.Deployment,s,Index,true))return false;
                }
                else if(State<Leg.Inside)State=Leg.Inside;
                if(walking)lastMove=Time.time;
                dt=Mathf.Clamp(dt,0,.1f);
                Yaw=input.Yaw;
                Vector3 move=Frame.InverseTransformDirection(Quaternion.Euler(0,Yaw,0)*new Vector3(input.X,0,input.Y));
                move=walking?Vector3.ClampMagnitude(Horizontal(move),1f):Vector3.zero;
                float idle=Time.time-lastMove;
                if(press)
                {
                    if(!outwards&&State==Leg.Inside) { State=Leg.ToSeat; beginTime=Time.time; }
                    else if(State==Leg.ToSeat)State=Leg.Inside;
                    else return false;
                }
                if(!outwards&&State==Leg.ToSeat)
                {
                    if(walking&&Time.time-beginTime>.18f)State=Leg.Inside;
                    else return Sit(s,dt);
                }
                if(State==Leg.Inside)
                {
                    // When a pilot initiates an exit with an idle standing
                    // passenger, leave the regular unassisted drop available.
                    if(outwards&&idle>(admitted?7f:2.5f))return false;
                    if(outwards&&walking)admitted=true;
                    Vector3 stride=move*(enclosed?1.12f:1.75f)*dt;
                    if(outwards&&ReadDoor(s)&&Vector3.Dot(move,inward)<-.2f)
                    {
                        Vector3 diff=Horizontal(join-Local);
                        float ahead=Vector3.Dot(diff,-inward);
                        float across=(diff+inward*ahead).magnitude;
                        // Feed a rear or side exit from the nearest part of the
                        // aisle. Door correction only acts while moving out.
                        if(ahead<.42f&&across<1.38f)
                        {
                            Local=Vector3.MoveTowards(Local,join,1.8f*dt);
                            if((Local-join).sqrMagnitude<.001f)
                            {State=Leg.Threshold;legDistance=length;sideShift=0;}
                            return true;
                        }
                    }
                    var next=Aisle(Local+stride);
                    // Walking straight down a compact bay naturally brings
                    // the head off the bench line. Preserve deliberate strafe
                    // and the freedom to stop and look at another passenger.
                    if(enclosed&&Mathf.Abs(move.z)>.32f&&Mathf.Abs(move.x)<.24f)
                        next.x=Mathf.MoveTowards(next.x,(port+starboard)*.5f,dt*.72f);
                    Local=Vector3.MoveTowards(Local,next,1.95f*dt);
                    return true;
                }
                if(idle>6f)return false;
                if(!ReadDoor(s))return true;
                float push=Vector3.Dot(move,inward);
                if(State==Leg.Approach)
                {
                    var gap=Horizontal(Local-step);
                    float forward=Vector3.Dot(gap,inward);
                    float across=(gap-inward*forward).magnitude;
                    // Accept a diagonal approach but not a shortcut through a wall.
                    if(forward> -1.05f&&across<1.04f&&push>.1f)
                    {
                        Local=Vector3.MoveTowards(Local,step,2.4f*dt);
                        if((Local-step).sqrMagnitude<.001f)
                        {State=Leg.Threshold;legDistance=sideShift=0;}
                        return true;
                    }
                    if(!walking)return true;
                    var candidate=Local+move*2.35f*dt;
                    if(Horizontal(candidate-step).sqrMagnitude>6.5f*6.5f||
                        Vector3.Dot(candidate-step,inward)>.28f&&
                        Mathf.Abs(candidate.x)<Mathf.Max(Mathf.Abs(seat.x)+.62f,1.3f)&&
                        candidate.z<upper+.7f)return true;
                    if(WalkSurface.Step(Frame.TransformPoint(Local),Frame.TransformPoint(candidate),
                        s.Vehicle,Carrier,.04f,out var floorPoint))
                        Local=Frame.InverseTransformPoint(floorPoint);
                    return true;
                }
                Vector3 right=Vector3.Cross(Vector3.up,inward);
                sideShift=Mathf.Clamp(sideShift+Vector3.Dot(move,right)*dt,-.19f,.19f);
                legDistance=Mathf.Clamp(legDistance+push*1.94f*dt,0,length);
                Local=Along(legDistance)+right*sideShift*Mathf.Clamp01(Mathf.Min(legDistance,length-legDistance)*2.5f);
                if(legDistance>=length-.004f&&push>0)
                {State=Leg.Inside;Local=join;return true;}
                if(legDistance<.004f&&push<0)
                {
                    if(outwards)
                    {
                        // Test the actual living soldier and ground beneath the
                        // open door; no requested position is ever sent via RPC.
                        Pose(s);
                        if(StepOut(s.Deployment,s,Index,Frame.TransformPoint(step)))return false;
                    }
                    else State=Leg.Approach;
                }
                return true;
            }
            internal void Pose(Squad s)
            {
                if(s.Members==null||(uint)Index>=s.Members.Length)return;
                var m=s.Members[Index];
                if(m?.Part==null||m.Model.Dead||m.Part.hitPoints<=0)return;
                var foot=World(s.Server);
                var rotation=Frame.rotation*Quaternion.Euler(0,Mathf.DeltaAngle(Frame.eulerAngles.y,Yaw),0);
                if(s.Server&&s.Mode==SquadMode.Boarding&&s.Boarding!=null)
                {
                    var board=s.Boarding;
                    board.Positions[Index]=s.transform.InverseTransformPoint(foot);
                    board.Yaws[Index]=Mathf.DeltaAngle(s.transform.eulerAngles.y,Yaw);
                    byte phase=State==Leg.Approach?(byte)0:State==Leg.Threshold?(byte)2:(byte)4;
                    if(board.Phases[Index]!=phase){board.Phases[Index]=phase;SquadNet.Dirty=true;}
                }
                m.CabinStanding=State!=Leg.Approach;
                m.Part.transform.SetPositionAndRotation(foot,rotation);
                if(s.Mode==SquadMode.Deploying)
                {
                    Dismount.Visibility(m,!enclosed||State==Leg.Threshold);
                    m.Hitbox.enabled=false;
                }
            }
        }
    }
}
