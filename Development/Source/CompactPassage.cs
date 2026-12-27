using System.Linq;
using UnityEngine;

namespace NOInfantry.Squads
{
    // One cached skeleton lookup per compact-cabin participant. The correction
    // starts from the actual sampled clip each frame. It never scales the body,
    // moves a gameplay root, or changes the origin used by transfer/network code.
    internal sealed class CompactPassage
    {
        private readonly Transform model,hips,spine,head,thighL,thighR,shinL,shinR,footL,footR;
        private readonly Transform primary,front,back,left,right,upperL,upperR,elbowL,elbowR,palmL,palmR;
        private readonly GloveFit hands;
        private readonly Quaternion axes;
        private readonly Vector3[] soleL,soleR;
        internal CompactPassage(GameObject view)
        {
            model=view.transform;
            var parts=view.GetComponentsInChildren<Transform>(true);
            Transform Find(string name)=>parts.FirstOrDefault(b=>b.name==name);
            hips=Find("Pelvis");spine=Find("Spine");head=Find("Head");
            thighL=Find("Thigh_L");thighR=Find("Thigh_R");
            shinL=Find("Shin_L");shinR=Find("Shin_R");
            footL=Find("Foot_L");footR=Find("Foot_R");
            BootContactShape.Get(model,footL,footR,out soleL,out soleR);
            primary=Find("Weapon");front=Find("MuzzleVisual");back=Find("BoreRear");
            left=Find("Grip_L");right=Find("Grip_R");
            upperL=Find("Arm_L");upperR=Find("Arm_R");elbowL=Find("Forearm_L");elbowR=Find("Forearm_R");
            palmL=Find("Palm_L");palmR=Find("Palm_R");hands=view.GetComponent<GloveFit>();
            if(primary&&front&&back)
            {
                Vector3 local=primary.InverseTransformDirection(front.position-back.position);
                if(local.sqrMagnitude>.01f)axes=Quaternion.Inverse(Quaternion.LookRotation(local,Vector3.forward));
            }
        }
        internal bool Matches(GameObject view)=>model&&model==view.transform;

        // The shipping sit clip holds a gun out in front. In a narrow bay it
        // penetrates the door or the passenger across the aisle. Turn it across
        // the lap with the muzzle down. Preserve the actual mesh length and stock.
        internal void Tuck(bool vepr,float blend)
        {
            if(blend<=0||!hips||!primary||!left||!right||!front||!back||!palmL||!palmR)return;
            var bore=front.position-back.position;
            if(bore.sqrMagnitude<.01f)return;
            float length=bore.magnitude;
            float slope=Mathf.InverseLerp(.67f,1f,length);
            // The muzzle needs to clear the raised knees in the low door
            // crouch. Use the actual solved shoulders in the cabin frame,
            // not the unchanged pelvis projection of a seated character.
            float projection=upperL&&upperR?Vector3.Dot((upperL.position+upperR.position)*.5f-model.position,model.forward):0;
            float folded=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.08f,.276f,projection));
            float sideways=Mathf.Lerp(.70f,.57f,slope)+.16f*folded;
            var axis=model.rotation*new Vector3(-sideways,-Mathf.Sqrt(1f-sideways*sideways),.045f);
            var aim=Quaternion.LookRotation(axis,model.up+model.forward*.14f);
            var rotation=Quaternion.Slerp(primary.rotation,aim*axes,blend);
            float rise=Vector3.Dot(hips.position-model.position,model.up);
            var center=model.position+model.up*(Mathf.Clamp(rise+.282f,.58f,vepr?.717f:.85f)-.025f*slope)+
                model.forward*((vepr?.342f:.327f)+Mathf.Clamp(projection-.048f,0,.40f));
            center+=model.forward*(.041f*folded)-model.up*(.065f*folded);
            var original=(back.position+front.position)*.5f;
            var local=Quaternion.Inverse(primary.rotation)*(original-primary.position);
            primary.SetPositionAndRotation(Vector3.Lerp(original,center,blend)-rotation*local,rotation);
            RopeGripPose.Solve(upperL,elbowL,palmL,left.position,-model.right*.7f-model.up-model.forward*.18f);
            RopeGripPose.Solve(upperR,elbowR,palmR,right.position,model.right*.7f-model.up-model.forward*.18f);
            var gun=rotation*Quaternion.Inverse(axes);
            hands?.Equipped(gun,gun,0,0,0);
        }

        // A deep fold can put a trailing knee under the deck even when
        // the hips and the foot both clear it. Constrain the bend on the
        // circle of possible knee positions without stretching either bone.
        private void Step(Transform hip,Transform knee,Transform foot,Vector3 target,
            Quaternion rotation,Vector3[] sole,float sign,Vector3 up,float deck,float weight)
        {
            if(!hip||!knee||!foot)return;
            var pole=model.forward+model.right*(sign*.31f);
            if(weight>.001f)
            {
                float y=Vector3.Dot(target-model.position,up);
                float support=sole==null?.084f:BootContactShape.Depth(sole,rotation,up);
                // The boot vertices are transformed once more by the trim
                // bones. The metal deck has no terrain to hide that last
                // few millimetres of movement during a deep crouch.
                target+=up*(weight*Mathf.Clamp(deck+support-y+.002f,0,.165f));
                var axis=target-hip.position;
                float d=axis.magnitude;
                if(d>.001f)
                {
                    axis/=d;
                    float a=Vector3.Distance(hip.position,knee.position);
                    float b=Vector3.Distance(knee.position,foot.position);
                    float span=Mathf.Clamp(d,Mathf.Abs(a-b)+.005f,a+b-.005f);
                    float along=(a*a+span*span-b*b)/(2f*span);
                    float radius=Mathf.Sqrt(Mathf.Max(0,a*a-along*along));
                    var direction=Vector3.ProjectOnPlane(pole,axis).normalized;
                    var higher=Vector3.ProjectOnPlane(up,axis);
                    float available=radius*higher.magnitude;
                    if(available>.002f)
                    {
                        float centre=Vector3.Dot(hip.position+axis*along-model.position,up);
                        higher.Normalize();
                        // The outside of the fitted pad extends up to 133 mm
                        // below this joint when the calf folds against the floor.
                        float desired=(deck+.136f-centre)/available;
                        float now=Vector3.Dot(direction,higher);
                        if(desired>now)
                        {
                            float h=Mathf.Lerp(now,Mathf.Min(.99f,desired),weight);
                            var wing=Vector3.ProjectOnPlane(direction,higher);
                            if(wing.sqrMagnitude<.0001f)
                            {
                                wing=Vector3.Cross(axis,higher);
                                if(Vector3.Dot(wing,model.right)*sign<0)wing=-wing;
                            }
                            pole=higher*h+wing.normalized*Mathf.Sqrt(Mathf.Max(0,1f-h*h));
                        }
                    }
                }
            }
            RopeGripPose.Solve(hip,knee,foot,target,pole);
            foot.rotation=rotation;
        }

        internal void Fit(bool vepr,float blend,float threshold,float elevation,Vector3 deckUp,float edge)
        {
            if(blend<=0||!hips||!spine||!head||!footL||!footR)return;
            var up=model.up;
            // Measured usable deck-to-doorway opening. Include the helmet on
            // top of the animated head bone, and reserve room for the door edge.
            float limit=vepr?1.083f:Mathf.Lerp(1.322f,Mathf.Clamp(-.048f-elevation,.953f,1.322f),threshold);
            float helmet=vepr?.35f:.338f;
            float total=Vector3.Dot(head.position-model.position,up)+helmet;
            float needed=total-limit;
            if(needed<.002f)return;
            var lf=footL.position;var rf=footR.position;
            var lr=footL.rotation;var rr=footR.rotation;
            float bend=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.01f,.51f,needed))*blend;
            // Hinge at the hips and leave the head looking out. A moving
            // passenger crouches deeper than someone already on the bench.
            float angle=(vepr?49f:Mathf.Lerp(36f,58f,threshold))*bend;
            spine.rotation=Quaternion.AngleAxis(angle,model.right)*spine.rotation;
            head.rotation=Quaternion.AngleAxis(-.57f*angle,model.right)*head.rotation;
            float excess=Vector3.Dot(head.position-model.position,up)+helmet-limit;
            float room=Vector3.Dot(hips.position-model.position,up)-(vepr?.315f:Mathf.Lerp(.396f,.263f,threshold));
            float drop=Mathf.Clamp(excess,0,Mathf.Max(0,room));
            hips.position-=up*(drop*blend)+model.forward*(.06f*bend);
            float deck=(vepr?-.875f:-1.055f)-elevation;
            // Keep the outside leg free after stepping off the folding panel.
            float floorWeight=blend*Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.235f,.077f,deck))*
                Mathf.SmoothStep(0f,1f,vepr?Mathf.InverseLerp(1.50f,1.04f,edge):Mathf.InverseLerp(1.92f,1.49f,edge));
            Step(thighL,shinL,footL,lf,lr,soleL,-1,deckUp,deck,floorWeight);
            Step(thighR,shinR,footR,rf,rr,soleR, 1,deckUp,deck,floorWeight);
        }
    }
}