using UnityEngine;
using static NOInfantry.Squads.FieldWeapons;
using Item=NOInfantry.Squads.VcsTailor.RescueItem;

namespace NOInfantry.Squads
{
    internal static partial class VcsHands
    {
        static AidRig aid;
        static readonly Mesh[] aidMeshes=new Mesh[3];

        static void ForgetAid()
        {
            if(aid?.View)
            {
                aid.View.gameObject.SetActive(false);
                Object.Destroy(aid.View.gameObject);
            }
            aid=null;
        }

        // A nearby casualty alone never changes the weapon. Only this
        // player's aid request, assigned treatment or active drag can do so.
        // Observe existing state, without sending inputs or advancing care.
        static bool AidPose(Member m,Camera cam,bool show)
        {
            VcsMedical.Wound wound=null;
            if(show&&cam&&!VcsKit.Optical&&!VcsKit.Zoomed&&m!=null&&m.Owner&&m.Owner.Mode==SquadMode.Ground&&
               !VcsVehicle.Active&&!VcsMedical.Down(m)&&VcsMedical.Assisting(m))
            {
                foreach(var buddy in m.Owner.Members)
                {
                    var w=VcsMedical.Patient(buddy);
                    if(w!=null&&(w.Dragger==m||!w.AI&&w.Helper==m)){wound=w;break;}
                }
                if(wound==null&&VcsTactical.Helping)VcsMedical.Nearby(m.Owner,m.RuntimeIndex,out wound);
            }
            if(wound==null)
            {
                if(aid!=null)ForgetAid();
                return false;
            }
            bool dragging=wound.Dragger==m;
            if(aid==null||!aid.View||aid.View.parent!=cam.transform||aid.Rescuer!=m||
               aid.Patient!=wound.Patient||aid.Dragging!=dragging)
            {
                ForgetAid();
                aid=new AidRig(m,wound.Patient,cam.transform,dragging);
            }
            aid.Pose(wound,cam);
            return true;
        }

        sealed class AidRig
        {
            internal readonly Member Rescuer,Patient;
            internal readonly bool Dragging;
            internal readonly Transform View;
            readonly Transform bag,pack;
            readonly AidArm left,right;
            float elapsed,progress;

            internal AidRig(Member from,Member to,Transform camera,bool dragging)
            {
                Rescuer=from;Patient=to;Dragging=dragging;
                View=new GameObject("VCS / rescue"){hideFlags=HideFlags.DontSave}.transform;
                View.SetParent(camera,false);
                var tan=FactionUniform.For(from.Owner.Vehicle)==InfantryFactionLook.PALA;
                left=new AidArm(View,from,tan,false);right=new AidArm(View,from,tan,true);
                bag=Cloth(dragging?Item.Handle:Item.Pouch);
                if(!dragging)pack=Cloth(Item.Dressing);
            }
            Transform Cloth(Item id)
            {
                int i=(int)id;
                if(!aidMeshes[i])aidMeshes[i]=VcsTailor.RescueGear(id);
                return ArmPart("VCS / "+id,aidMeshes[i],View);
            }
            internal void Pose(VcsMedical.Wound w,Camera camera)
            {
                elapsed+=Time.deltaTime;
                // Keep the hands below the existing progress strip across
                // camera FOVs. The arms still reach from shoulder space.
                float lens=Mathf.Clamp(Mathf.Tan(camera.fieldOfView*Mathf.Deg2Rad*.5f),.51f,.83f);
                if(Dragging)Carry(lens);
                else
                {
                    // Remote snapshots are slower than video. Interpolate the
                    // visual movement between receipts, never the health state.
                    float confirmed=w.Helper==Rescuer?w.Progress:0;
                    progress=w.Remote?Mathf.Clamp(progress+Time.deltaTime/TacticalRules.ReviveSeconds,
                        confirmed,Mathf.Min(.99f,confirmed+.17f)):confirmed;
                    Treat(lens,progress);
                }
            }

            void Treat(float lens,float t)
            {
                float open=Ease(.005f,.146f,t);
                float tug=Ease(.175f,.235f,t)*(1-Ease(.235f,.301f,t));
                float pull=Ease(.239f,.501f,t);
                float lower=Ease(.477f,.695f,t);
                float reach=Ease(.555f,.764f,t);
                float press=Ease(.65f,.7f,t)*(1-Ease(.862f,.934f,t));
                float stow=Ease(.847f,.997f,t);
                float sway=Mathf.Sin(t*10);
                var center=P(-.042f-.013f*tug-.045f*lower,
                    -.314f*lens-.185f*(1-open)-.136f*lower+.005f*sway,
                    .446f+.026f*lower+.006f*sway);
                var face=Quaternion.Euler(-14+6*tug+12*lower,9-17*tug-19*lower,-7-9*tug-14*lower);
                bag.SetLocalPositionAndRotation(center,face);
                // Lift the wrapped packet clear of its pouch before it crosses
                // the body. Stow the pouch as the free hand reaches forward.
                var packet=center+face*P(.094f+.013f*tug,.001f,.0f);
                var clear=P(.163f,-.265f*lens,.371f);
                packet=Vector3.Lerp(packet,clear,pull)+P(.026f,-.002f,-.023f)*Mathf.Sin(pull*Mathf.PI);
                var work=P(.039f,-.413f*lens,.505f);
                packet=Vector3.Lerp(packet,work,reach);
                packet+=P(.005f*sway,-.014f*(1+.45f*Mathf.Sin(48*t)),-.009f)*press;
                packet+=P(.089f,-.143f,-.085f)*stow;
                var turn=Quaternion.Slerp(face,Quaternion.Euler(-12,-19,-27),pull);
                turn=Quaternion.Slerp(turn,Quaternion.Euler(-41,-8,-76+5*Mathf.Sin(34*t)),reach);
                pack.SetLocalPositionAndRotation(packet,turn);
                left.Hold(center+face*P(-.047f,-.004f,-.006f),face,
                    Quaternion.Euler(-90,-52,0),.08f+.25f*lower);
                right.Hold(packet,turn,Quaternion.Euler(-90,-67,0),
                    .21f*(1-open)+.04f*(1-tug)+.56f*stow);
            }

            void Carry(float lens)
            {
                float lift=Ease(0,.27f,elapsed);
                float pull=Mathf.Min(1,Vcs.Travel)*Mathf.Sin(Vcs.Stride);
                float sway=Mathf.Sin(elapsed*2.7f);
                var center=P(.008f*sway+.009f*pull,
                    -.334f*lens-.135f*(1-lift)-.011f*Mathf.Abs(pull),
                    .411f+.009f*pull-.004f*sway);
                var turn=Quaternion.Euler(9+3*sway,3*pull,-3*sway-5*pull);
                bag.SetLocalPositionAndRotation(center,turn);
                var grip=Quaternion.Euler(0,90,137);
                float loosen=.35f*(1-lift)+.026f*(1-Mathf.Abs(pull));
                left.Hold(center+turn*P(-.077f,0,0),turn,grip,loosen);
                right.Hold(center+turn*P(.077f,0,0),turn,grip,loosen);
            }
        }

        sealed class AidArm
        {
            readonly Transform upper,sleeve,hand;
            readonly SkinnedMeshRenderer skin;
            readonly bool right;
            internal AidArm(Transform parent,Member m,bool tan,bool mirror)
            {
                right=mirror;
                upper=ArmPart("VCS / rescue elbow",UpperShape(tan),parent);
                sleeve=ArmPart("VCS / rescue sleeve",Shape(m,5,tan),parent);
                hand=ArmPart("VCS / rescue grip",Shape(m,3,tan),parent);
                if(right)hand.localScale=P(-1,1,1);
                skin=GloveSkin(hand);
            }
            internal void Hold(Vector3 center,Quaternion frame,Quaternion grip,float loose)
            {
                var point=VcsFieldWeapons.Palm;
                if(right)
                {
                    // Reflect the contact and the rotation together. Mirroring
                    // the offset alone would displace the wrist under roll.
                    point.x=-point.x;
                    grip=new Quaternion(grip.x,-grip.y,-grip.z,grip.w);
                }
                var rotation=frame*grip;
                hand.SetLocalPositionAndRotation(center-rotation*point,rotation);
                if(skin)skin.SetBlendShapeWeight(0,Mathf.Clamp01(loose)*100);
                Bend(!right,upper,sleeve,hand,right);
            }
        }
    }
}
