using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsHowitzer
    {
        static Transform arms;
        static VcsCannonLoad.Hand left,right;
        static float graspHeld,brace;
        static bool posed;
        static Vector3 head,lookAt;
        static Vector3 P(float x,float y,float z)=>new Vector3(x,y,z);

        static void DropArms()
        {
            if(arms){arms.gameObject.SetActive(false);Object.Destroy(arms.gameObject);}
            arms=null;left=right=null;
        }
        // Share the gunner's glove skins and two-segment arm solver with the
        // 120. Only the contact paths, handle axis and camera are specific.
        static void Arms(Member m,Transform eye,float focus)
        {
            if(!arms)
            {
                arms=new GameObject("VCS / howitzer loader"){hideFlags=HideFlags.DontSave}.transform;
                bool tan=FactionUniform.For(m.Owner.Vehicle)==InfantryFactionLook.PALA;
                left=VcsCannonLoad.MakeHand(tan,false,arms);
                right=VcsCannonLoad.MakeHand(tan,true,arms);
                StationDetail.Hands(arms);
            }
            var root=Body.Root;
            bool bag=step>=3;
            var basis=root.rotation;
            float approach=Mathf.SmoothStep(0,1,Mathf.Clamp01((Time.unscaledTime-stepAt)*7.4f));
            float weight=focus*(step>=6?0:1);
            bool pushing=step==2||step==4;
            float touch=weight*(pushing?1:approach);
            graspHeld=Mathf.MoveTowards(graspHeld,pushing?1:grasp,Time.deltaTime*14);
            float slack=(1-Mathf.Max(graspHeld,grasp))*.05f;
            float curl=.23f+.58f*Mathf.Max(graspHeld,grasp);
            Vector3 a=eye.position,b=eye.position;
            Quaternion aq=basis*Quaternion.Euler(-16,0,15),bq=basis*Quaternion.Euler(-22,-7,-12);
            float aw=0,bw=0,ah=0,bh=0;
            switch(step)
            {
                case 0:case 5:
                    // Follow the grip as the arm unlocks, then track the
                    // breech block as it swings clear of the chamber.
                    a=Body.Handle+basis*P(.001f,.002f,-slack*.42f);
                    aq=Body.HandleRotation*Quaternion.Euler(0,-90,0);
                    aw=touch;ah=.72f+.27f*grasp;break;
                case 1:case 3:
                    var rot=Body.Orientation(bag);
                    float widen=Mathf.SmoothStep(0,1,visual*2f);
                    float front=bag?.034f:.060f+.045f*widen;
                    float back=bag?.055f:.067f+.091f*widen;
                    a=Body.Round(bag)+rot*P(-.016f-slack,.003f,front);
                    b=Body.Round(bag)+rot*P(.016f+slack,.003f,-back);
                    aq=rot*Quaternion.Euler(0,0,-6f);bq=rot*Quaternion.Euler(0,0,6f);
                    aw=bw=touch;ah=bh=curl;break;
                case 2:case 4:
                    b=Body.Base(bag)+basis*P(-.045f,.004f,-.009f-slack);
                    bq=basis*Quaternion.Euler(7,39,-7);
                    bw=touch;bh=.22f;
                    a=Body.Round(bag)+basis*P(-.019f-.094f*visual,-.01f,bag?.024f:.075f);
                    aq=Body.Orientation(bag);aw=touch*(1-Mathf.SmoothStep(0,1,visual*3.1f));ah=curl;
                    break;
            }
            bool firm=Dragging||waiting;
            VcsCannonLoad.Fit(left,eye,root,a,aq,aw,ah,step==0||step==5,firm);
            VcsCannonLoad.Fit(right,eye,root,b,bq,bw,bh,false,firm);
        }

        static void Stance(out Vector3 pos,out Vector3 target)
        {
            var root=Body.Root;
            switch(step)
            {
                case 1:case 3:
                    var point=root.InverseTransformPoint(Body.Round(step==3));
                    var off=Vector3.Lerp(P(-.139f,.445f,-.427f),P(-.065f,.455f,-.501f),visual);
                    pos=point+off;
                    target=point+P(-.046f,.008f,.026f);
                    break;
                case 2:case 4:
                    var push=root.InverseTransformPoint(Body.Base(step==4));
                    pos=push+P(-.105f,.435f,-.358f);
                    target=push+P(.002f,-.013f,.166f);
                    break;
                default:
                    pos=P(-.112f,.415f,-1.34f);
                    target=P(-.113f,-.011f,-.844f);break;
            }
        }
        internal static void Camera(Transform eye,Member m,ref float fov)
        {
            if(m!=operatorAt||!Station)return;
            var root=Body.Root;
            float dt=Mathf.Min(.064f,Time.deltaTime);
            var rest=root.TransformPoint(P(-.49f,.59f,-1.38f));
            float age=Time.time-lastShot;
            bool firing=VcsIndirect.Loaded(m)||age<.53f;
            brace=Mathf.MoveTowards(brace,firing?1:0,dt*(firing?6:3));
            float fix=Mathf.SmoothStep(0,1,brace);
            // Keep the eye on this side of the gun as the elevated barrel
            // rises. The cord follows that same moving block through recoil.
            var cord=Body.Cord;
            var clear=cord+root.rotation*P(-.39f,.39f,-.604f);
            var seat=Vector3.Lerp(rest,clear,fix);
            var sight=Quaternion.Slerp(eye.rotation,Quaternion.LookRotation(cord-seat,root.up),fix);
            if(age<.4f)
            {
                float kick=Mathf.Exp(-age*10f)*Mathf.Sin(age*35f);
                seat-=root.forward*(kick*.023f);
                sight*=Quaternion.Euler(-3.25f*kick,0,.8f*kick);
            }
            eye.SetPositionAndRotation(seat,sight);
            if(active)
            {
                float into=Mathf.SmoothStep(0,1,blend);
                Stance(out var next,out var focus);
                float spring=1-Mathf.Exp(-dt*(Dragging||waiting?28f:19f));
                if(!posed){head=next;lookAt=focus;posed=true;}
                head=Vector3.Lerp(head,next,spring);lookAt=Vector3.Lerp(lookAt,focus,spring);
                var working=root.TransformPoint(head);
                var look=Quaternion.LookRotation(root.TransformPoint(lookAt)-working,root.up);
                eye.SetPositionAndRotation(Vector3.Lerp(seat,working,into),Quaternion.Slerp(sight,look,into));
                fov=Mathf.Lerp(fov,Mathf.Clamp(64f*Mathf.Max(1f,1.42f*Screen.height/Screen.width),64f,78f),into);
                Project();Arms(m,eye,into);
            }
            else posed=false;
            var console=Body.Display;
            if(!console||VcsTube.Focus<=0)return;
            float ease=Mathf.SmoothStep(0,1,VcsTube.Focus);
            // FireDisplay is centred 13 x 10.5 interface units above left
            // of the camera centre. Keep its outer edge inside the bezel.
            var at=console.TransformPoint(P(.0051f,-.00412f,-.31f));
            eye.position=Vector3.Lerp(eye.position,at,ease);
            eye.rotation=Quaternion.Slerp(eye.rotation,console.rotation,ease);
            float viewHeight=Screen.height/VcsDismount.Scale;
            fov=Mathf.Lerp(fov,2*Mathf.Atan(.244f*viewHeight/(2*.31f*622))*Mathf.Rad2Deg,ease);
        }
    }
}
