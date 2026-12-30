using UnityEngine;

namespace NOInfantry.Squads
{
    internal sealed partial class DeckHand
    {
        internal CrewDuty Request,Duty;
        internal Vector3 Focus;
        Vector3 requestedFocus;
        float holdThrough,clock=-1,previous=-1,alongNow,velocity,steps,effort,turn,brace,retreat;
        bool routing;
        Transform rescueBottle;
        Transform[] hose;
        void FuelLine()
        {
            if(Post.Job!=DeckJob.Fuel)return;
            bool extended=tool.gameObject.activeSelf&&Duty!=CrewDuty.Shelter;
            if(hose==null)
            {
                if(!extended)return;
                hose=new Transform[7];
                for(int i=0;i<hose.Length;i++)
                    hose[i]=Part("flexible fuel hose",Root.parent,Vector3.zero,b=>
                        b.Cylinder(Vector3.zero,Vector3.forward,.024f,2,7));
            }
            Vector3 from=Post.Gear+Quaternion.Euler(0,Post.Yaw,0)*P(.16f,.72f,-.41f);
            Vector3 to=Root.parent.InverseTransformPoint(tool.TransformPoint(P(0,-.235f,-.165f)));
            Vector3 start=from;
            for(int i=0;i<hose.Length;i++)
            {
                var joint=hose[i];
                if(joint.gameObject.activeSelf!=extended)joint.gameObject.SetActive(extended);
                if(!extended)continue;
                float f=(i+1f)/hose.Length;
                Vector3 end=Vector3.Lerp(from,to,f);
                end.y=Mathf.Max(Post.Local.y+.032f,end.y-3.1f*f*(1-f));
                joint.localPosition=start;
                joint.localRotation=Quaternion.FromToRotation(Vector3.forward,(end-start).normalized);
                joint.localScale=P(1,1,(end-start).magnitude+.008f);
                start=end;
            }
        }
        internal void Assign(CrewDuty task,Vector3 point)
        {
            if(task<=Request)return;
            Request=task;requestedFocus=point;
        }
        internal void EndResponse(){holdThrough=0;}
        internal void Commit(float now,float linger=.65f)
        {
            if(Request<Duty&&now<holdThrough)return;
            if(Request!=CrewDuty.Routine)holdThrough=now+linger;
            if(Duty!=Request){effort=0;Duty=Request;}
            if(Request!=CrewDuty.Routine)Focus=requestedFocus;
        }
        void Equipment()
        {
            if(Post.Job==DeckJob.Rescue)
            {
                rescueBottle=Part("fire bottle",Root,Vector3.zero,b=>{
                    b.Cylinder(P(0,-.045f,0),P(0,-.46f,0),.097f,11,12);
                    b.Cylinder(P(0,-.18f,0),P(0,-.27f,0),.099f,14,12);
                    b.Cylinder(P(0,-.42f,0),P(0,-.47f,0),.1f,2,12);
                    b.Cylinder(P(0,-.055f,0),P(0,.01f,0),.036f,6);
                    b.Box(Vector3.zero,P(.04f,.035f,.19f),2);
                    b.Beam(P(0,0,.074f),P(0,-.031f,.23f),.031f,2);
                    b.Frustum(P(0,-.031f,.21f),P(0,-.05f,.32f),.023f,.047f,2,10);
                });
                tool=rescueBottle;
            }
            else if(Post.Job==DeckJob.Fuel)
                tool=Part("service nozzle",Root,Vector3.zero,b=>{
                    b.Box(Vector3.zero,P(.072f,.117f,.146f),12);
                    b.Cylinder(Vector3.zero,P(0,0,.235f),.033f,6,9);
                    b.Cylinder(P(0,0,.194f),P(0,0,.245f),.045f,2,9);
                    b.Beam(P(0,0,-.04f),P(0,-.255f,-.175f),.036f,2);
                });
            else if(Post.Job==DeckJob.Ordnance)
                tool=Part("ordnance case",Root,Vector3.zero,b=>{
                    b.BevelBox(P(0,-.162f,0),P(.171f,.222f,.4f),0,.025f);
                    b.Box(P(0,-.092f,0),P(.183f,.033f,.41f),11);
                    b.Box(P(0,-.032f,0),P(.022f,.071f,.12f),2);
                    b.Box(P(.09f,-.18f,0),P(.008f,.061f,.13f),8);
                });
        }
        // While assigned, move only along the verified lane. Blend back into
        // the routine at the same point on the return leg, never jump home.
        void Work(float now)
        {
            float dt=previous<0?0:Mathf.Clamp(now-previous,0,.22f);
            previous=now;
            if(clock<0)clock=now;
            bool waiting=Post.Cart||Post.Job==DeckJob.Rescue||Post.Driving;
            if(!routing&&Duty==CrewDuty.Routine&&!waiting){clock+=dt;Travel(clock);return;}
            var axis=(Post.End-Post.Local).normalized;
            if(!routing)
            {
                alongNow=Mathf.Clamp(Vector3.Dot(Root.localPosition-Post.Local,axis),0,pathLength);
                turn=Root.localEulerAngles.y;
                routing=true;
            }
            bool idle=Duty==CrewDuty.Routine;
            bool withdraw=Duty==CrewDuty.Clear||Duty==CrewDuty.Shelter||Duty==CrewDuty.Brace;
            float target=idle?0:Mathf.Clamp(Vector3.Dot(Focus-Post.Local,axis),0,pathLength);
            if(withdraw)target=target>pathLength*.5f?0:pathLength;
            if(Post.Driving&&!idle&&!withdraw)target=pathLength;
            if(Post.Cart&&!idle&&!withdraw)target=Mathf.Max(.45f,target);
            // Once inside an aircraft wash, stay low instead of swapping ends
            // as it moves through the middle of the work lane.
            if(withdraw&&brace>.2f)target=retreat;
            else retreat=target;
            float remaining=target-alongNow;
            float speed=withdraw||Duty==CrewDuty.Respond?2.45f:cruise;
            float wanted=Mathf.Sign(remaining)*Mathf.Min(speed,Mathf.Sqrt(4.7f*Mathf.Abs(remaining)));
            if(Mathf.Abs(remaining)<.035f)wanted=0;
            velocity=Mathf.MoveTowards(velocity,wanted,dt*3.8f);
            float old=alongNow;
            alongNow=Mathf.Clamp(alongNow+velocity*dt,0,pathLength);
            if((target-old)*(target-alongNow)<=0){alongNow=target;velocity=0;}
            steps+=Mathf.Abs(alongNow-old);
            float gait=Mathf.Clamp01(Mathf.Abs(velocity)/1.1f);
            bool arrived=Mathf.Abs(remaining)<.14f&&gait<.25f;
            float use=arrived&&!withdraw&&!idle?1:0;
            effort=Mathf.MoveTowards(effort,use,dt*2);
            brace=Mathf.MoveTowards(brace,withdraw?1:0,dt*3.8f);
            Root.localPosition=Post.Local+axis*alongNow;
            var face=Focus-Root.localPosition;
            float look=Mathf.Atan2(face.x,face.z)*Mathf.Rad2Deg;
            float yaw=Post.Driving?heading:arrived?(idle?Post.Yaw:withdraw?look+165:look):
                heading+(remaining<0?180:0);
            turn=Mathf.MoveTowardsAngle(turn,yaw,dt*270);
            Root.localRotation=Quaternion.Euler(0,turn,0);
            if(idle&&arrived&&!waiting)
            {
                routing=false;clock=Mathf.Repeat(2*travelTime+dwell+.15f-phase,2*(travelTime+dwell));
                return;
            }
            float swing=gait*Mathf.Cos(steps*5.067f);
            float crouch=Mathf.Max(brace*(1-.65f*gait),effort*(Duty==CrewDuty.Marshall||Duty==CrewDuty.Recover?.12f:.82f));
            belt.localPosition=P(0,Post.Driving?.91f:.874f-.37f*crouch-.024f*swing*swing,-.09f*crouch);
            Chest.localPosition=belt.localPosition;
            Foot(0,steps/1.24f,gait,crouch);Foot(1,steps/1.24f,gait,crouch);
            float pulse=Mathf.Sin(now*3.1f+phase);
            if(Post.Driving){Drive(alongNow,velocity<0,0,effort,pulse);return;}
            Chest.localRotation=Quaternion.Euler(4+33*crouch+3*gait,6*swing,brace*6);
            Head.localRotation=Quaternion.Euler(7*crouch-16*effort,8*pulse,0);
            if(tool&&Post.Cart)
            {
                bool carry=alongNow>.15f||effort>.1f;
                if(tool.gameObject.activeSelf!=carry)tool.gameObject.SetActive(carry);
            }
            if(Post.Cart&&idle&&arrived&&brace<.02f)
            {
                Chest.localRotation=Quaternion.Euler(Post.Job==DeckJob.Fuel?30:40,0,0);
                Grip(Left,LeftWrist,-1,now*.14f);Grip(Right,RightWrist,1,now*.14f);FuelLine();
                return;
            }
            float y=belt.localPosition.y;
            bool point=Duty==CrewDuty.Marshall||Duty==CrewDuty.Recover;
            var right=Vector3.Lerp(P(.333f,y,.13f-.18f*swing),
                point?P(.48f,1.56f+.13f*pulse,.52f):P(.287f,y+.06f+.083f*pulse,.62f),effort);
            var left=Vector3.Lerp(P(-.35f,y,.12f+.17f*swing),P(-.17f,y+.43f,.39f),effort);
            Reach(Left,LeftWrist,-1,Vector3.Lerp(left,P(-.122f,y+.58f,.33f),brace));
            Reach(Right,RightWrist,1,right);
            if(tool)
            {
                var grip=Post.Job==DeckJob.Safety?LeftWrist:RightWrist;
                tool.position=grip.TransformPoint(P(0,-.292f,0));
                tool.localRotation=Quaternion.Euler(rescueBottle?-12*effort:Post.Job==DeckJob.Safety?-35:8*effort*pulse,0,0);
            }
            FuelLine();
            if(caseHandle)caseHandle.position=LeftWrist.TransformPoint(P(0,-.292f,0));
        }

        void StandBy(float now)
        {
            bool duck=Duty==CrewDuty.Shelter||Duty==CrewDuty.Clear||Duty==CrewDuty.Brace;
            float t=now+phase;
            float a=duck?1:0;
            Chest.localRotation=Quaternion.Euler(duck?49:Post.Cart?29:6,Mathf.Sin(t)*6,0);
            Head.localRotation=Quaternion.Euler(duck?17:-6,Mathf.Sin(t*2)*16,0);
            if(Post.Cart&&!duck)
            {
                Grip(Left,LeftWrist,-1,now*1.6f);Grip(Right,RightWrist,1,now);return;
            }
            Reach(Left,LeftWrist,-1,P(-.17f,1.44f-a*.28f,.43f));
            Reach(Right,RightWrist,1,P(.18f,1.47f-a*.25f,.53f));
        }
    }
}



