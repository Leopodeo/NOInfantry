using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsDirectLoad
    {
        static Transform arms;
        static VcsCannonLoad.Hand left,right;
        static float hold,serviceAngle;
        static int serviceStage=-1;
        static void DropArms()
        {
            if(arms){arms.gameObject.SetActive(false);Object.Destroy(arms.gameObject);}
            arms=null;left=right=null;hold=serviceAngle=0;serviceStage=-1;
        }
        static void Arms(Member m,Transform eye,float work)
        {
            if(!arms)
            {
                arms=new GameObject("VCS / crew station hands"){hideFlags=HideFlags.DontSave}.transform;
                bool tan=FactionUniform.For(m.Owner.Vehicle)==InfantryFactionLook.PALA;
                left=VcsCannonLoad.MakeHand(tan,false,arms);right=VcsCannonLoad.MakeHand(tan,true,arms);
                StationDetail.Hands(arms);
            }
            var root=rig.Root;
            bool firm=Dragging||waiting;
            hold=Mathf.MoveTowards(hold,firm?1:0,Time.deltaTime*14);
            float approach=active?work*Mathf.SmoothStep(0,1,(Time.unscaledTime-started)*8):0;
            int k=Mathf.Clamp(step,0,3);
            if(!active||k!=serviceStage)
            {
                serviceAngle=0;serviceStage=active?k:-1;
            }
            // The camera is shared with the actual sight. Keep gloves behind
            // the lens when close to it, and out of view during a seat change.
            float rest=(1-work)*(1-Mathf.SmoothStep(0,1,Vcs.Aim*1.5f));
            void Pose(VcsCannonLoad.Hand h,bool useLeft)
            {
                int sign=useLeft?-1:1;
                Vector3 p=useLeft?rig.Left:rig.Right;
                var rot=rig.ControlFrame*Quaternion.Euler(-87,0,6*sign);
                float weight=rest,curl=.94f;
                if(active&&rig.Kind==VcsRecoilless.FeedKind&&(step==1||step==2))
                {
                    // Hold the cylindrical round in two palms. As it enters
                    // the chamber the support hand falls clear of the collar.
                    var pad=root.rotation;
                    float gap=(1-hold)*.033f;
                    var contact=rig.Contact(k);
                    if(k==1)
                    {
                        contact+=pad*new Vector3(sign*(.007f+gap),.003f,useLeft?.139f:-.036f);
                        rot=pad*Quaternion.Euler(0,0,sign*6f);
                    }
                    else if(useLeft)
                    {
                        contact+=pad*new Vector3(-.003f-.042f*visual,.01f,.211f);
                        rot=pad;
                        weight=approach*(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.16f,.48f,visual)));
                    }
                    else
                    {
                        contact+=pad*new Vector3(-.04f,.002f,-.006f-gap);
                        rot=pad*Quaternion.Euler(7,39,-7);
                    }
                    VcsCannonLoad.Fit(h,eye,root,contact,rot,k==2&&useLeft?weight:approach,k==2&&!useLeft?.24f:.29f+.64f*hold,false,firm);
                    return;
                }
                if(active&&step<4&&rig.UseLeft(k)==useLeft)
                {
                    var working=rig.Contact(k);
                    bool belt=(rig.Kind==4||rig.Kind==1)&&k==2;
                    bool latch=((rig.Kind==2||rig.Kind==VcsRecoilless.FeedKind)&&(k==0||k==3))||(rig.Kind==1&&k==1);
                    var pose=belt?VcsTailor.ServicePose.Link:
                        latch?VcsTailor.ServicePose.Collar:VcsTailor.ServicePose.Carry;
                    var mesh=VcsTailor.StationGlove(h.side,pose);
                    var wrist=VcsTailor.StationWrist(pose);
                    var heel=VcsTailor.StationHeel(pose);
                    float open=1-hold;
                    // Reach from behind the belt with the fingers along
                    // the brass. Horizontal bails receive a proper overhand
                    // grip with opposing thumb and the knuckles on top.
                    var offset=new Vector3(.009f*sign,.022f,-.016f)*open;
                    if(belt)offset+=new Vector3(0,.002f,rig.Kind==4?-.027f:-.005f);
                    // Roll around the physical grip, retaining the centre
                    // in the hand as the elbow reverses during the lift.
                    // Use the previous solved forearm for a damped fit.
                    var axis=latch?Vector3.forward:Vector3.right;
                    if(approach>.55f&&h.arm)
                    {
                        var back=Vector3.Scale(heel,h.hand.localScale);
                        var arm=root.InverseTransformDirection(-h.arm.forward);
                        var desired=Vector3.ProjectOnPlane(arm,axis);
                        if(desired.sqrMagnitude>.12f)
                        {
                            float angle=Vector3.SignedAngle(Vector3.ProjectOnPlane(back,axis),desired,axis);
                            // The flat belt permits less roll than a bail.
                            float limit=belt?8:latch?23:34;
                            float target=Mathf.Clamp(angle,-limit,limit);
                            serviceAngle=Mathf.Lerp(serviceAngle,target,1-Mathf.Exp(-Time.deltaTime*23));
                        }
                    }
                    var tilt=Quaternion.AngleAxis(serviceAngle,axis)*Quaternion.Euler(-4f*open,0,sign*open*3);
                    VcsCannonLoad.Fit(h,eye,root,working+root.rotation*offset,root.rotation*tilt,
                        Mathf.Max(rest,approach),.26f+.74f*hold,true,firm,mesh,wrist,heel);
                    return;
                }
                VcsCannonLoad.Fit(h,eye,root,p,rot,weight,curl,true,firm);
            }
            Pose(left,true);Pose(right,false);
        }
    }

    internal static partial class VcsHud
    {
        static void DirectHud(float scale)
        {
            int k=Mathf.Clamp(VcsDirectLoad.Step,0,4);
            bool pad=VcsDirectLoad.Gamepad;
            if(VcsDirectLoad.Focused)
                ReloadGesture(scale,VcsDirectLoad.Control,VcsDirectLoad.To,VcsDirectLoad.Pointer,VcsDirectLoad.Dragging,pad);
            string type=VcsDirectLoad.Kind switch {0=>"23 mm",1=>"PIVADS",2=>"AT-145",VcsRecoilless.FeedKind=>"VR-96",_=>".50 cal"};
            ReloadStrip(type,VcsDirectLoad.Label,null,k,4,VcsDirectLoad.Progress,pad,k>=4?"Returning to sight":null);
        }
    }
}
