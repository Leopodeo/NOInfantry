using UnityEngine;

namespace NOInfantry.Squads
{
    // All motion is authored in the moving deck's coordinate frame. Time and
    // distance are absolute so distant crew don't drift or skip a destination.
    internal sealed partial class DeckHand
    {
        private Transform belt,tool,caseHandle;
        private Transform[] thighs,shins,boots;
        private float pathLength,travelTime,accel,cruise,heading,dwell;
        private void MakeWorkGear()
        {
            var line=Post.End-Post.Local;
            pathLength=line.magnitude;
            heading=Mathf.Atan2(line.x,line.z)*Mathf.Rad2Deg;
            cruise=Post.Driving?2.36f:Post.Job==DeckJob.Mechanic?1.18f:Post.Job==DeckJob.Safety?1.03f:1.41f;
            accel=Mathf.Min(Post.Driving?1.7f:.52f,.45f*pathLength/cruise);
            travelTime=pathLength/cruise+accel;
            dwell=Post.Driving?6.6f:Post.Job==DeckJob.Mechanic?7.2f:Post.Job==DeckJob.Handler?4.4f:5.7f;
            belt=Part("work belt",Root,Vector3.zero,b=>
            {
                b.Ellipsoid(P(0,-.02f,0),P(.215f,.138f,.152f),1);
                b.BevelBox(P(0,.044f,0),P(.39f,.058f,.284f),2,.024f);
                b.Box(P(0,.044f,.15f),P(.076f,.05f,.012f),6);
                b.BevelBox(P(-.184f,.02f,-.04f),P(.093f,.122f,.146f),2,.012f);
            });
            thighs=new Transform[2];shins=new Transform[2];boots=new Transform[2];
            for(int i=0;i<2;i++)
            {
                int s=i==0?-1:1;
                thighs[i]=Part("work thigh "+s,Root,Vector3.zero,b=>
                {
                    b.Frustum(Vector3.zero,P(0,-.41f,0),.119f,.084f,1,10);
                    b.BevelBox(P(s*.102f,-.195f,0),P(.055f,.152f,.136f),1,.018f);
                    b.Box(P(s*.11f,-.149f,0),P(.06f,.031f,.149f),2);
                    b.Ellipsoid(P(0,-.406f,.003f),P(.087f,.098f,.094f),1,9,5);
                });
                shins[i]=Part("work shin",Root,Vector3.zero,b=>
                {
                    b.Frustum(Vector3.zero,P(0,-.41f,0),.091f,.061f,1,10);
                    b.BevelBox(P(0,-.037f,.075f),P(.143f,.136f,.043f),2,.018f);
                    b.Cylinder(P(0,-.23f,0),P(0,-.263f,0),.078f,9,10);
                    b.Cylinder(P(0,-.285f,0),P(0,-.41f,0),.081f,2,9);
                });
                boots[i]=Part("work boot",Root,Vector3.zero,b=>
                {
                    b.BevelBox(P(0,-.029f,.045f),P(.148f,.122f,.275f),2,.032f);
                    b.BevelBox(P(0,-.092f,.045f),P(.151f,.056f,.289f),15,.02f);
                    b.Ellipsoid(Vector3.zero,P(.078f,.081f,.086f),2,8,4);
                });
            }
            if(Post.Driving){MakeTractor();return;}
            if(Post.Cart||Post.Job==DeckJob.Rescue){Equipment();return;}
            if(Post.Job==DeckJob.Handler)
            {
                tool=Part("linked wheel chocks",Root,Vector3.zero,b=>
                {
                    foreach(int s in new[]{-1,1})
                    {
                        b.BevelBox(P(0,-.185f,s*.093f),P(.246f,.115f,.135f),8,.022f);
                        b.Box(P(0,-.232f,s*.093f),P(.252f,.024f,.14f),15);
                        b.Box(P(0,-.122f,s*.114f),P(.243f,.043f,.068f),8);
                        b.Beam(P(0,-.131f,s*.093f),P(0,0,s*.053f),.016f,2);
                        b.Box(P(0,-.183f,s*.163f),P(.037f,.079f,.012f),15,Quaternion.Euler(0,0,-28));
                    }
                    b.Cylinder(P(0,0,-.064f),P(0,0,.064f),.019f,2,9);
                });
            }
            else if(Post.Job==DeckJob.Mechanic)
            {
                caseHandle=Part("maintenance case",Root,Vector3.zero,b=>
                {
                    b.BevelBox(P(0,-.185f,0),P(.17f,.211f,.352f),0,.017f);
                    b.Box(P(0,-.147f,0),P(.178f,.031f,.357f),2);
                    for(int s=-1;s<=1;s+=2)
                    {
                        b.Box(P(-.092f,-.14f,s*.109f),P(.019f,.062f,.033f),6);
                        b.Beam(P(0,-.095f,s*.074f),P(0,0,s*.074f),.022f,2);
                    }
                    b.Beam(P(0,0,-.082f),P(0,0,.082f),.031f,2);
                    b.Box(P(-.092f,-.219f,0),P(.01f,.044f,.143f),8);
                });
                tool=Part("socket wrench",Root,Vector3.zero,b=>
                {
                    b.Cylinder(P(0,0,-.085f),P(0,0,.192f),.014f,6,9);
                    b.Cylinder(P(0,0,-.095f),P(0,0,.078f),.026f,2,9);
                    b.Cylinder(P(0,-.045f,.192f),P(0,.023f,.192f),.033f,6,9);
                });
            }
            else tool=Part("deck checklist",Root,Vector3.zero,b=>
            {
                b.BevelBox(P(.076f,0,0),P(.197f,.024f,.253f),2,.011f);
                b.Box(P(.076f,.014f,0),P(.168f,.006f,.217f),14);
                b.Box(P(.076f,.025f,.105f),P(.094f,.016f,.035f),6);
                for(int n=0;n<6;n++)b.Box(P(.062f,.018f,.063f-.026f*n),P(.115f,.003f,.006f),4);
            });
        }

        // Two fixed-length segments. The planted foot moves opposite the
        // travel of the root. Only the returning foot follows the raised arc.
        void Foot(int i,float phase01,float gait,float crouch)
        {
            float s=i==0?-1:1;
            var hip=belt.localPosition+P(s*.106f,0,0);
            float cycle=Mathf.Repeat(phase01+i*.5f,1f);
            float lift=cycle<.5f?0:Mathf.Sin((cycle-.5f)*Mathf.PI*2);
            float fore=cycle<.5f?.31f-1.24f*cycle:Mathf.Lerp(-.31f,.31f,Blend(.5f,1,cycle));
            var ankle=Post.Driving?P(s*.165f,.451f,.387f):
                P(s*(.139f+.04f*crouch),.12f+.128f*lift*gait,Mathf.Lerp(s*(.075f+.17f*crouch),fore,gait));
            Vector3 axis=ankle-hip;
            float reach=axis.magnitude;
            axis/=Mathf.Max(.001f,reach);
            var pole=Vector3.ProjectOnPlane(P(s*.105f,0,1),axis).normalized;
            var knee=(hip+ankle)*.5f+pole*Mathf.Sqrt(Mathf.Max(0,.41f*.41f-reach*reach*.25f));
            var thigh=thighs[i];var shin=shins[i];
            thigh.localPosition=hip;thigh.localRotation=Quaternion.FromToRotation(Vector3.down,knee-hip);
            shin.localPosition=knee;shin.localRotation=Quaternion.FromToRotation(Vector3.down,ankle-knee);
            boots[i].localPosition=ankle;
            boots[i].localRotation=Quaternion.Euler(14*lift*gait,5*s,0);
        }

        void Travel(float now)
        {
            float legTime=travelTime+dwell;
            float cycle=Mathf.Repeat(now+phase,legTime*2);
            bool back=cycle>=legTime;
            float t=back?cycle-legTime:cycle;
            float toStop=Mathf.Max(0,travelTime-t);
            float elapsed=t<accel?t*t/(2*accel):toStop<accel?travelTime-accel*.5f-toStop*toStop/(2*accel):t-accel*.5f;
            float distance=Mathf.Clamp(elapsed*cruise,0,pathLength);
            float along=back?pathLength-distance:distance;
            float gait=Mathf.Clamp01(Mathf.Min(t,toStop)/accel);
            float finished=t-travelTime;
            float work=Blend(.65f,1.48f,finished)*(1-Blend(dwell-1.46f,dwell-.75f,finished));
            float yaw=heading;
            if(!Post.Driving)
            {
                float approach=heading+(back?180:0);
                float face=back?heading+160:Post.Yaw;
                yaw=Mathf.LerpAngle(approach,face,Blend(-.08f,.65f,finished));
                yaw=Mathf.LerpAngle(yaw,approach+180,Blend(dwell-.7f,dwell,finished));
            }
            Root.localPosition=Vector3.Lerp(Post.Local,Post.End,along/pathLength);
            Root.localRotation=Quaternion.Euler(0,yaw,0);
            float stride=distance/1.24f;
            float swing=gait*Mathf.Cos(stride*Mathf.PI*2);
            float look=Mathf.Sin(now*1.6f+phase);
            bool low=Post.Job==DeckJob.Handler||Post.Job==DeckJob.Mechanic;
            float crouch=low?work:0;
            float turn=Blend(dwell-.72f,dwell-.35f,finished)*(1-Blend(dwell-.35f,dwell,finished));
            float hipY=Post.Driving?.91f:.874f-.39f*crouch-.024f*swing*swing-.024f*turn;
            belt.localPosition=P(0,hipY,-.091f*crouch);
            Chest.localPosition=belt.localPosition;
            Foot(0,stride,gait,crouch);Foot(1,stride,gait,crouch);
            if(Post.Driving){Drive(along,back,finished,work,look);return;}
            float bend=3+gait*3+crouch*(51+3*look);
            Chest.localRotation=Quaternion.Euler(bend,6*swing+(low?0:work*6*look),-2.6f*swing);
            Head.localRotation=Quaternion.Euler(-2+work*(low?12:21),13*look-6*swing,1.3f*swing);
            if(Post.Job==DeckJob.Safety)
            {
                var clip=Vector3.Lerp(P(-.21f,1.025f,.29f),P(-.12f,1.24f,.39f),work);
                tool.localRotation=Quaternion.Euler(-37-9*work,0,0);
                tool.localPosition=clip;
                Reach(Left,LeftWrist,-1,clip);
                var tick=clip+P(.132f,.075f+.04f*look,.022f*look);
                var point=P(.44f,1.5f,.5f);
                float check=Blend(2.42f,2.95f,finished)*(1-Blend(3.61f,4.14f,finished));
                Reach(Right,RightWrist,1,Vector3.Lerp(P(.302f,.9f,.11f-.21f*swing),Vector3.Lerp(tick,point,check),work));
                Head.localRotation=Quaternion.Euler(23*work-24*check,12*look+35*check,0);
            }
            else
            {
                if(caseHandle)
                {
                    var carry=Vector3.Lerp(P(-.352f,.876f,.04f+.086f*swing),P(-.388f,.291f,.362f),work);
                    Reach(Left,LeftWrist,-1,carry);
                    caseHandle.position=LeftWrist.TransformPoint(P(0,-.292f,0));
                }
                else
                {
                    Left.localRotation=Quaternion.Euler(-10-23*swing-38*work,0,-12);
                    LeftWrist.localRotation=Quaternion.Euler(-19-32*work,0,5);
                }
                var grip=P(.342f,.872f,.095f-.101f*swing);
                var use=caseHandle?P(.292f,.46f+.046f*look,.613f):P(.342f,.244f,.38f);
                Reach(Right,RightWrist,1,Vector3.Lerp(grip,use,work));
                tool.position=RightWrist.TransformPoint(P(0,-.292f,0));
                if(caseHandle)tool.localRotation=Quaternion.Euler(38-38*work+6*work*look,work*21*Mathf.Sin(3.6f*now),0);
            }
        }
    }
}
