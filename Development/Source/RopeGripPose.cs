using UnityEngine;
namespace NOInfantry.Squads
{
    // Presentation-only two-bone solves. Native hitboxes, ammo and authoritative
    // root position remain owned by AirDrop; only hands/knees/boots seek cable.
    internal sealed class RopeGripPose
    {
        private readonly Transform[] palms=new Transform[2];
        private readonly Transform[] arms=new Transform[2],forearms=new Transform[2],hands=new Transform[2],thighs=new Transform[2],shins=new Transform[2],feet=new Transform[2];
        private readonly GloveFit gloves;
        internal RopeGripPose(GameObject model) : this(model,null) { }
        internal RopeGripPose(GameObject model, SoldierRigIndex shared)
        {
            gloves=model.GetComponent<GloveFit>();
            using var owned=shared==null?SoldierRigIndex.Open(model):null;
            var bones=shared??owned;
            for(int i=0;i<2;i++)
            {
                string side=i==0?"L":"R";
                palms[i]=bones[i==0?"Palm_L":"Palm_R"];
                arms[i]=bones[i==0?"Arm_L":"Arm_R"];
                forearms[i]=bones[i==0?"Forearm_L":"Forearm_R"];
                thighs[i]=bones[i==0?"Thigh_L":"Thigh_R"];
                shins[i]=bones[i==0?"Shin_L":"Shin_R"];
                feet[i]=bones[i==0?"Foot_L":"Foot_R"];
                if(forearms[i]!=null){var tip=new GameObject("Rope hand grip "+side).transform;tip.SetParent(forearms[i],false);// Calibrate to the authored glove centre in the neutral pose.
                    // Imported bone axes are not reliable hand endpoints.
                    float sideSign=arms[i]==null?(i==0?-1:1):Mathf.Sign(Vector3.Dot(arms[i].position-model.transform.position,model.transform.right));tip.position=model.transform.TransformPoint(new Vector3(sideSign*.084f,1.26f,.34f));hands[i]=tip;}
            }
        }
        private static void Align(Transform bone,Transform end,Vector3 desired)
        {var current=end.position-bone.position;if(current.sqrMagnitude>.000001f&&desired.sqrMagnitude>.000001f)bone.rotation=Quaternion.FromToRotation(current,desired)*bone.rotation;}
        internal static void Solve(Transform upper,Transform lower,Transform end,Vector3 target,Vector3 pole)
        {
            if(upper==null||lower==null||end==null)return;var origin=upper.position;float a=Vector3.Distance(origin,lower.position),b=Vector3.Distance(lower.position,end.position);if(a<.01f||b<.01f)return;
            var aim=target-origin;float raw=aim.magnitude;if(raw<.001f)return;var axis=aim/raw;float d=Mathf.Clamp(raw,Mathf.Abs(a-b)+.005f,a+b-.005f);float along=(a*a+d*d-b*b)/(2*d);var bend=Vector3.ProjectOnPlane(pole,axis).normalized;if(bend.sqrMagnitude<.01f)bend=Vector3.Cross(axis,Vector3.right).normalized;
            var elbow=origin+axis*along+bend*Mathf.Sqrt(Mathf.Max(0,a*a-along*along));Align(upper,lower,elbow-origin);Align(lower,end,origin+axis*d-lower.position);
        }
        internal void Parachute(CanopyPresentation canopy,Transform torso)
        {
            var left=ControlHand(0,canopy,torso);
            var right=ControlHand(1,canopy,torso);
            if(canopy.GripWeight>.6f)gloves?.Handles(torso.rotation);
            canopy.Controls(left,right,arms[0],arms[1]);
        }

        private Vector3 ControlHand(int i,CanopyPresentation canopy,Transform torso)
        {
            float side=i==0?-1f:1f;
            var fallback=torso.TransformPoint(new Vector3(side*.33f,1.62f,.14f));
            if(arms[i]==null||forearms[i]==null||palms[i]==null)return fallback;
            float pull=Mathf.Clamp01(canopy.BankAngle*side/22f);
            var grip=arms[i].position+torso.right*(side*.18f)+torso.forward*.17f+torso.up*Mathf.Lerp(.34f,.15f,pull);
            Solve(arms[i],forearms[i],palms[i],Vector3.Lerp(palms[i].position,grip,canopy.GripWeight),torso.right*side-torso.up*.65f);
            return palms[i].position;
        }

        internal void Apply(Vector3 grip,Vector3 tangent,Vector3 forward,Vector3 right)
        {
            for(int i=0;i<2;i++)
            {
                float side=i==0?-1:1;
                Solve(arms[i],forearms[i],palms[i]??hands[i],grip+right*(side*.004f)-tangent*(i==0?.18f:.02f),right*side+forward*.4f);
                var foot=grip+tangent*(i==0?1.15f:1.08f)+right*(side*.045f)+forward*(i==0?.035f:-.025f);
                Solve(thighs[i],shins[i],feet[i],foot,forward+right*side*.5f);
            }
            gloves?.Rope(tangent,forward);
        }
    }
}
