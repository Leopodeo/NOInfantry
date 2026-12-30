using System.Linq;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal sealed partial class DroneRailArt
    {
        private Squad squad;
        private Transform equipment,rail,body,leftWing,rightWing;
        private Transform[] legs;
        private Grip[] grips;
        private float spentAt=-1;
        private static readonly Vector3[] carrySlots={
            P(0,0,2.1f),P(-1.75f,0,.51f),P(1.75f,0,.51f),
            P(0,0,-2.1f),P(1.75f,0,-.51f),P(-1.75f,0,-.51f)
        };
        internal static Vector3 CarrySlot(int i)=>carrySlots[i];
        private static readonly Vector3[] stations={
            P(0,0,1.03f),P(-1.04f,0,.50f),P(1.04f,0,.50f),
            P(0,0,-1.15f),P(1.04f,0,-.43f),P(-1.04f,0,-.43f)
        };
        private static readonly Vector3[] clear={
            P(-2.2f,0,1.5f),P(-2.45f,0,.35f),P(2.15f,0,.9f),
            P(1.32f,0,-1.84f),P(2.32f,0,-.48f),P(-2.04f,0,-.95f)
        };
        private static float Phase(float t,float a,float b)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,t));
        private static void Place(Transform item,Vector3 position,Quaternion rotation)
            =>item.SetPositionAndRotation(position,rotation);

        internal Vector3 Station(int i)
        {
            float t=owner.Elapsed;
            float leave=i==0?Phase(t,7.8f,9.4f):i==3?Phase(t,9.4f,11.2f):Phase(t,10.5f,12.2f);
            return root.TransformPoint(Vector3.Lerp(stations[i],clear[i],leave));
        }

        private void BuildKit()
        {
            squad=root.GetComponent<Squad>();
            equipment=new GameObject("Recon flight kit").transform;
            equipment.SetParent(root,false);
            grips=new Grip[6];
            rail=DroneModel.Part("Folding launch rail",equipment,Vector3.zero,"scout rail",m=>{
                for(int s=-1;s<=1;s+=2)
                {
                    m.BevelBox(P(.113f*s,0,0),P(.044f,.054f,1.77f),Dark,.006f);
                    m.Box(P(.113f*s,.033f,0),P(.025f,.012f,1.73f),Steel);
                    for(int i=0;i<4;i++)m.Box(P(.139f*s,0,-.798f+i*.054f),P(.008f,.041f,.029f),Amber);
                }
                for(int i=0;i<5;i++)m.Box(P(0,-.037f,-.79f+i*.396f),P(.32f,.048f,.041f),Shade);
                m.BevelBox(P(0,-.075f,-.53f),P(.18f,.12f,.29f),Paint,.02f);
                m.Box(P(0,-.068f,-.687f),P(.104f,.048f,.02f),Mint);
            });
            legs=new Transform[4];
            for(int i=0;i<4;i++)
            {
                bool front=i<2;
                float length=front?1.07f:.84f;
                legs[i]=DroneModel.Part("Hinged foot "+i,rail,P(i%2==0?-.11f:.11f,-.042f,front?.52f:-.52f),
                    front?"front leg":"aft leg",m=>{
                        m.Cylinder(Vector3.zero,Vector3.down*.5f,.031f,Shade,10);
                        m.Cylinder(Vector3.down*.42f,Vector3.down*length,.024f,Steel,10);
                        m.Box(Vector3.down*length,P(.12f,.044f,.105f),Dark);
                        m.Cylinder(Vector3.left*.043f,Vector3.right*.043f,.054f,Paint,10);
                    });
            }
            body=new DronePresentation(0,equipment,true).Root;
            body.name="Back-carried fuselage";
            rounds[0]=body;
            leftWing=body.Find("Port wing");
            rightWing=body.Find("Starboard wing");
            leftWing.SetParent(equipment,false);
            rightWing.SetParent(equipment,false);
            equipment.gameObject.SetActive(false);
        }

        private Transform Person(int index)=>squad.Members[index].Part.transform;
        private static bool Alive(Member member)=>member?.Part!=null&&member.Part.hitPoints>0&&member.Model!=null&&!member.Model.Dead;

        private void PresentKit()
        {
            bool ground=squad!=null&&squad.Initialized&&squad.Mode==SquadMode.Ground&&squad.Members?.Length==6;
            if(owner.Gone(0)&&spentAt<0)spentAt=Time.time;
            bool show=ground&&(spentAt<0||Time.time-spentAt<2f);
            if(equipment.gameObject.activeSelf!=show)equipment.gameObject.SetActive(show);
            if(!show)return;
            bool spent=owner.Gone(0);
            float t=spent?owner.SetupTime:owner.Elapsed;
            float setup=Phase(t,2.7f,5.25f),extend=Phase(t,3.8f,5.6f);
            var team=root.rotation;
            var tilt=team*Quaternion.Euler(-13,0,0);
            var anchor=root.TransformPoint(P(0,.962f,0));
            var operatorBody=Person(3);
            rail.gameObject.SetActive(spent||Alive(squad.Members[3]));
            var stowed=operatorBody.TransformPoint(P(.04f,1.07f,-.385f));
            var over=operatorBody.TransformPoint(P(.23f,1.34f,.38f));
            var lifted=Vector3.Lerp(stowed,over,Phase(t,2.7f,3.92f));
            lifted+=root.right*(Mathf.Sin(Mathf.PI*Phase(t,2.7f,3.92f))*.48f);
            Place(rail,Vector3.Lerp(lifted,anchor,Phase(t,3.92f,5.25f)),
                Quaternion.Slerp(operatorBody.rotation*Quaternion.Euler(-90,0,0),tilt,setup));
            for(int i=0;i<4;i++)
                legs[i].localRotation=Quaternion.Slerp(Quaternion.Euler(i<2?90:-90,0,0),
                    Quaternion.Euler(13,0,i%2==0?-23:23),extend);
            body.gameObject.SetActive(!spent&&Alive(squad.Members[0]));
            leftWing.gameObject.SetActive(!spent&&Alive(squad.Members[1])&&Alive(squad.Members[5]));
            rightWing.gameObject.SetActive(!spent&&Alive(squad.Members[2])&&Alive(squad.Members[4]));
            if(spent)return;
            var bearer=Person(0);
            var carry=bearer.TransformPoint(P(0,1.14f,-.426f));
            var shift=Phase(t,5.28f,6.45f);
            var overShoulder=Vector3.Lerp(carry,bearer.TransformPoint(P(.16f,1.48f,.44f)),shift)
                +bearer.right*(.54f*Mathf.Sin(shift*Mathf.PI));
            var cradle=rail.TransformPoint(P(0,.218f,0));
            Place(body,Vector3.Lerp(overShoulder,cradle,Phase(t,6.45f,7.82f)),
                Quaternion.Slerp(bearer.rotation*Quaternion.Euler(-90,0,0),tilt,Phase(t,5.36f,7.62f)));
            Wing(leftWing,-1,1,5,Phase(t,7.82f,9.92f));
            Wing(rightWing,1,2,4,Phase(t,8.19f,10.29f));
        }

        private void Wing(Transform wing,int side,int front,int rear,float join)
        {
            var a=Person(front);var b=Person(rear);
            var axis=Vector3.ProjectOnPlane(a.position-b.position,Vector3.up).normalized;
            if(axis.sqrMagnitude<.01f)axis=root.forward;
            var rot=Quaternion.LookRotation(axis)*Quaternion.Euler(0,-side*90f,0);
            var middle=(a.position+b.position)*.5f+root.up*1.14f-root.right*(side*.27f);
            var hold=middle-axis*.342f;
            var socket=body.TransformPoint(P(side*.128f,.014f,.158f));
            var arc=root.up*(.21f*Mathf.Sin(Mathf.PI*join));
            Place(wing,Vector3.Lerp(hold,socket,join)+arc,Quaternion.Slerp(rot,body.rotation,join));
        }

        private sealed class Grip
        {
            internal Transform Model,Spine;
            internal readonly Transform[] Upper=new Transform[2],Elbow=new Transform[2],Hand=new Transform[2];
            internal Grip(Transform model)
            {
                Model=model;
                var bones=model.GetComponentsInChildren<Transform>(true);
                Spine=bones.FirstOrDefault(b=>b.name=="Spine");
                for(int i=0;i<2;i++)
                {
                    string side=i==0?"_L":"_R";
                    Upper[i]=bones.FirstOrDefault(b=>b.name=="Arm"+side);
                    Elbow[i]=bones.FirstOrDefault(b=>b.name=="Forearm"+side);
                    Hand[i]=bones.FirstOrDefault(b=>b.name=="Palm"+side);
                }
            }
        }

        internal void Pose(int index,Transform model,WeaponAimPose weapon,Animation animation)
        {
            if(!owner.Team||model==null||animation==null||index<0||index>=6||!Alive(squad.Members[index])||
               owner.Gone(0)||squad.Mode!=SquadMode.Ground)return;
            float t=owner.Elapsed;
            bool wingCarrier=index!=0&&index!=3;
            float begin=index==0?5.2f:index==3?2.45f:0;
            float end=index==0?7.95f:index==3?9.5f:10.59f;
            float weight=(wingCarrier?1:Phase(t,begin,begin+.53f))*(1-Phase(t,end-.42f,end));
            if(weight<=0)return;
            var grip=grips[index];
            if(grip==null||grip.Model!=model)grip=grips[index]=new Grip(model);
            var inward=Vector3.ProjectOnPlane(root.position-Person(index).position,Vector3.up);
            float attending=wingCarrier?Phase(t,2.4f,3.3f):weight;
            if(inward.sqrMagnitude>.05f&&attending>0)
                model.rotation=Quaternion.Slerp(model.rotation,Quaternion.LookRotation(inward),attending);
            animation.Sample();
            weapon?.SlingPrimary(weight);
            if(grip.Spine!=null)grip.Spine.localRotation*=Quaternion.Euler(attending*(15f+5f*Mathf.Sin(t*4f)),0,0);
            Vector3 point;
            if(index==0)point=body.TransformPoint(P(0,0,.47f));
            else if(index==3)point=rail.TransformPoint(P(0,.045f,-.664f));
            else
            {
                int side=index==1||index==5?-1:1;
                var wing=side<0?leftWing:rightWing;
                point=wing.TransformPoint(P(side*(index<3?.564f:.146f),0,index<3?.02f:-.15f));
            }
            for(int i=0;i<2;i++)
            {
                if(grip.Hand[i]==null)continue;
                int sign=i==0?-1:1;
                var aim=point+model.right*(sign*.104f)+root.up*(.023f*Mathf.Sin(8*t+i));
                RopeGripPose.Solve(grip.Upper[i],grip.Elbow[i],grip.Hand[i],Vector3.Lerp(grip.Hand[i].position,aim,weight),
                    model.right*sign-model.up*.6f);
            }
        }
    }
}
