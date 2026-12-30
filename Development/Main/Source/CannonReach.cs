using UnityEngine;
using UnityEngine.Rendering;

namespace NOInfantry.Squads
{
    internal static partial class VcsHands
    {
        internal static Transform CannonPart(Transform root,string label,Mesh mesh)=>ArmPart(label,mesh,root);
        internal static SkinnedMeshRenderer CannonSkin(Transform joint)=>GloveSkin(joint);
    }

    internal static partial class VcsCannonLoad
    {
        internal sealed class Hand
        {
            internal Transform hand,arm,upper;
            internal SkinnedMeshRenderer fingers;
            internal bool right,lever;
            internal int side;
            internal Vector3 last;
            internal Quaternion rotation;
        }
        static readonly Mesh[,] garments=new Mesh[2,4];
        static Transform arms;
        static Hand left,right;
        static Vector3 P(float x,float y,float z)=>new Vector3(x,y,z);
        static void DropArms()
        {
            if(arms){arms.gameObject.SetActive(false);Object.Destroy(arms.gameObject);}
            arms=null;left=right=null;
        }
        internal static Hand MakeHand(bool tan,bool mirror,Transform rigRoot=null)
        {
            int side=tan?1:0;
            if(!garments[side,0])
            {
                garments[side,0]=VcsFieldWeapons.BuildLoaderGlove(true,tan);
                garments[side,1]=VcsFieldWeapons.BuildArm(tan);
                garments[side,2]=VcsFieldWeapons.BuildUpperArm(tan);
                garments[side,3]=VcsFieldWeapons.LeverGlove(tan);
                for(int i=0;i<4;i++)garments[side,i].hideFlags=HideFlags.DontSave;
            }
            var h=new Hand{right=mirror,side=side};
            if(!rigRoot)rigRoot=arms;
            h.hand=VcsHands.CannonPart(rigRoot,"VCS / cartridge glove",garments[side,0]);
            h.arm=VcsHands.CannonPart(rigRoot,"VCS / loader forearm",garments[side,1]);
            h.upper=VcsHands.CannonPart(rigRoot,"VCS / loader upper arm",garments[side,2]);
            h.fingers=VcsHands.CannonSkin(h.hand);
            if(mirror)h.hand.localScale=P(-1,1,1);
            h.rotation=Quaternion.identity;
            return h;
        }
        static void Reach(Hand h,Transform camera,Vector3 anchor,Quaternion turn,float weight,float hold)
            =>Fit(h,camera,model.Root,anchor,turn,weight,hold,!h.right&&(step==0||step==5),Dragging||waiting);
        internal static void Fit(Hand h,Transform camera,Transform root,Vector3 anchor,Quaternion turn,
            float weight,float hold,bool lever,bool firm,Mesh serviceGlove=null,Vector3 serviceJoint=default,
            Vector3 serviceHeel=default)
        {
            int sign=h.right?1:-1;
            var off=camera.position+root.rotation*P(.297f*sign,-.558f,.078f);
            var desired=Vector3.Lerp(off,anchor,weight);
            // Interpolate changes of grip in carriage space. Floating-origin
            // shifts cannot pull the glove away from a moving lever.
            var target=root.InverseTransformPoint(desired);
            var grip=Quaternion.Inverse(root.rotation)*turn;
            float spring=1-Mathf.Exp(-Mathf.Min(.06f,Time.deltaTime)*(firm?96f:29f));
            if(h.last.sqrMagnitude<.00001f){h.last=target;h.rotation=grip;}
            h.last=Vector3.Lerp(h.last,target,spring);
            h.rotation=Quaternion.Slerp(h.rotation,grip,spring);
            h.hand.SetPositionAndRotation(root.TransformPoint(h.last),root.rotation*h.rotation);
            var skin=serviceGlove?serviceGlove:garments[h.side,lever?3:0];
            if(h.fingers&&h.fingers.sharedMesh!=skin)
            {
                h.lever=lever;h.fingers.sharedMesh=skin;
                var bounds=skin.bounds;
                if(serviceGlove)bounds.Expand(.091f);
                h.fingers.localBounds=bounds;
            }
            if(h.fingers)h.fingers.SetBlendShapeWeight(0,(1-Mathf.Clamp01(hold))*90);
            var wrist=h.hand.TransformPoint(serviceGlove?serviceJoint:
                lever?P(-.066f,-.044f,-.053f):VcsFieldWeapons.LoaderWrist(true));
            // Work in the torso's yaw space. Pitching the head down does
            // not push the shoulder back or suddenly double the sleeve.
            var shoulder=camera.position+root.rotation*P(.18f*sign,-.212f,-.062f);
            var delta=wrist-shoulder;
            float span=Mathf.Max(delta.magnitude,.001f);
            var line=delta/span;
            const float upper=.32f,lower=.38f,limit=.681f;
            // Small scapular advance at the end of a reach. During a focus
            // change an unreachable palm follows the torso, never a telescopic
            // upper arm. Both garment meshes always stay at authored scale.
            if(span>limit)
            {
                float advance=Mathf.Min(.087f,span-limit);
                shoulder+=line*advance;span-=advance;
                if(span>limit)
                {
                    Vector3 correction=line*(limit-span);
                    wrist+=correction;h.hand.position+=correction;span=limit;
                }
            }
            if(span<.139f){shoulder-=line*(.139f-span);span=.139f;}
            var bend=Vector3.ProjectOnPlane(root.right*(.82f*sign)-Vector3.up*.92f-root.forward*.23f,line);
            if(serviceGlove)
            {
                // Follow the heel of an overhand grip into the sleeve.
                // The arm lengths and the palm's contact stay fixed.
                var natural=Vector3.ProjectOnPlane(h.hand.TransformVector(serviceHeel),line);
                if(natural.sqrMagnitude>.015f&&Vector3.Dot(natural,bend)>0)
                    bend=Vector3.Lerp(bend.normalized,natural.normalized,.77f);
            }
            if(bend.sqrMagnitude<.001f)bend=Vector3.ProjectOnPlane(-root.forward,line);
            float joint=(upper*upper-lower*lower+span*span)/(2*span);
            var elbow=shoulder+line*joint+bend.normalized*Mathf.Sqrt(Mathf.Max(0,upper*upper-joint*joint));
            h.arm.SetPositionAndRotation(elbow,Quaternion.LookRotation(wrist-elbow,root.up));
            h.upper.SetPositionAndRotation(shoulder,Quaternion.LookRotation(elbow-shoulder,root.up));
        }
        static float graspHeld;
        static void Arms(Member m,Transform eye,float focus)
        {
            if(!arms)
            {
                arms=new GameObject("VCS / field gun loader"){hideFlags=HideFlags.DontSave}.transform;
                bool tan=FactionUniform.For(m.Owner.Vehicle)==InfantryFactionLook.PALA;
                left=MakeHand(tan,false);right=MakeHand(tan,true);
                StationDetail.Hands(arms);
            }
            var root=model.Root;
            Vector3 L(float x,float y,float z)=>root.TransformPoint(P(x,y,z));
            var basis=root.rotation;
            float approach=Mathf.SmoothStep(0,1,Mathf.Clamp01((Time.unscaledTime-stepAt)*7.4f));
            float weight=focus*(step>=6?0:1);
            float touch=weight*(step==3||step==4?1:approach);
            if(step==2||step==3||step==4)graspHeld=Mathf.MoveTowards(graspHeld,step==2?grasp:1,Time.deltaTime*14);
            else graspHeld=0;
            float slack=(1-Mathf.Max(graspHeld,grasp))*.05f;
            float curl=.28f+.70f*Mathf.Max(graspHeld,grasp);
            var a=L(-.31f,.68f,-.99f);var b=L(.12f,.58f,-1.11f);
            Quaternion aq=basis*Quaternion.Euler(-16,0,15),bq=basis*Quaternion.Euler(-22,-7,-12);
            float aw=0,bw=0,ah=0,bh=0;
            switch(step)
            {
                case 0:case 5:
                    a=model.Handle+basis*P(.001f,.002f,-slack*.42f);
                    aq=basis*Quaternion.AngleAxis(-12-23*(step==0?visual:1-visual),Vector3.right)*Quaternion.Euler(0,-90,0);
                    aw=touch;ah=.72f+.27f*grasp;break;
                case 1:
                    // Let the ejector clear the opening unassisted.
                    break;
                case 2:case 3:
                    var rot=model.RoundRotation;
                    float shift=step==3?Mathf.SmoothStep(0,1,visual*1.95f):0;
                    // Take the centre between the bearer's two palms. Only
                    // widen the grip after the outer hands have let go.
                    a=model.Round+rot*P(-slack,.003f,.048f+.047f*shift);
                    b=model.Round+rot*P(slack,.003f,-.054f-.082f*shift);
                    aq=rot*Quaternion.Euler(0,0,-6f);bq=rot*Quaternion.Euler(0,0,6f);
                    aw=bw=touch;ah=bh=curl;break;
                case 4:
                    b=model.Base+basis*P(-.045f,.004f,-.009f-slack);
                    bq=basis*Quaternion.Euler(7,39,-7);
                    bw=touch;bh=.22f;
                    a=model.Round+basis*P(-.005f-.067f*visual,-.01f,.075f);
                    aq=model.RoundRotation;aw=touch*(1-Mathf.SmoothStep(0,1,visual*2.7f));ah=curl;
                    break;
            }
            Reach(left,eye,a,aq,aw,ah);Reach(right,eye,b,bq,bw,bh);
        }
    }
}
