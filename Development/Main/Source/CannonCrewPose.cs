using System;
using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsCannonCrew
    {
        // Start from the authored crouch. Redistribute reach through the
        // hips, spine and elbows, keeping the ankle contacts and limb lengths.
        sealed class WorkRig
        {
            internal readonly GameObject Visual;
            readonly Animation animation;
            readonly string posture;
            readonly AnimationCullingType priorCulling;
            readonly float priorSpeed;
            readonly Transform owner,pelvis,spine,head;
            readonly Transform[] upper=new Transform[2],lower=new Transform[2],palm=new Transform[2];
            readonly Transform[] thigh=new Transform[2],knee=new Transform[2],boot=new Transform[2];
            readonly Vector3[] ankle=new Vector3[2],grip=new Vector3[2];
            readonly Quaternion[] sole=new Quaternion[2];
            readonly float[] span=new float[2];
            readonly bool[] contact=new bool[2];
            readonly Transform[] joints;
            readonly Quaternion[] authored;
            Vector3 hips;
            readonly GloveFit gloves;
            readonly bool legs;
            float pickup;
            bool sampled;

            internal WorkRig(GameObject model,Animation clips)
            {
                Visual=model;animation=clips;owner=model.transform.parent;
                posture=clips["Crouch"]!=null?"Crouch":clips["CombatCrouch"]!=null?"CombatCrouch":"Idle";
                priorCulling=clips.cullingType;
                priorSpeed=clips[posture]?.speed??1f;
                var bones=model.GetComponentsInChildren<Transform>(true);
                Transform Pick(string name)=>Array.Find(bones,x=>x.name==name);
                pelvis=Pick("Pelvis");spine=Pick("Spine");head=Pick("Head");
                gloves=model.GetComponent<GloveFit>();
                for(int i=0;i<2;i++)
                {
                    string side=i==0?"_L":"_R";
                    upper[i]=Pick("Arm"+side);lower[i]=Pick("Forearm"+side);palm[i]=Pick("Palm"+side);
                    thigh[i]=Pick("Thigh"+side);knee[i]=Pick("Shin"+side);boot[i]=Pick("Foot"+side);
                }
                legs=pelvis&&thigh[0]&&thigh[1]&&knee[0]&&knee[1]&&boot[0]&&boot[1];
                joints=new[]{pelvis,spine,head,upper[0],upper[1],lower[0],lower[1],
                    thigh[0],thigh[1],knee[0],knee[1],boot[0],boot[1]};
                authored=new Quaternion[joints.Length];
            }

            void ResetBones()
            {
                if(pelvis)pelvis.localPosition=hips;
                for(int i=0;i<joints.Length;i++)
                    if(joints[i])joints[i].localRotation=authored[i];
            }

            internal void Restore()
            {
                if(!sampled)return;
                sampled=false;
                // A fatal hit can transfer the skeleton to FallenAppearance.
                // Never rotate the transferred casualty or change its clip.
                if(!Visual||!owner||Visual.transform.parent!=owner)return;
                ResetBones();
                if(animation)
                {
                    animation.cullingType=priorCulling;
                    if(animation[posture]!=null)animation[posture].speed=priorSpeed;
                }
                Visual.transform.localRotation=Quaternion.identity;
                if(gloves)gloves.Free();
            }

            static float Smooth(float a,float b,float v)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,v));
            static float Motion(float v,float a,float b,float c,float d)=>Smooth(a,b,v)*(1-Smooth(c,d,v));

            // These are the axes of the two rubber-covered vertical grips.
            static Vector3 Rail(int hand)=>hand==0?new Vector3(-.658f,.94f,-.265f):new Vector3(-.627f,.775f,-.43f);

            void Balance(Transform body,bool loader,float weight,float low,float hold,float brace,float breath,float recoil)
            {
                var up=Vector3.up;
                var front=body.forward;
                var side=body.right;
                for(int i=0;i<2;i++)
                {
                    span[i]=Vector3.Distance(upper[i].position,lower[i].position)+
                        Vector3.Distance(lower[i].position,palm[i].position);
                    if(!legs)continue;
                    ankle[i]=boot[i].position;sole[i]=boot[i].rotation;
                }
                if(spine)
                {
                    // Set a lean relative to the sampled clip, not on top of
                    // a previously solved pose. The loader squats for the
                    // case and rises as the shell leaves the ground.
                    float pitch=(loader?12+8*hold+26*low:12+4*brace)+breath*.8f-5*recoil;
                    var torso=(upper[0].position+upper[1].position)*.5f-(pelvis?pelvis.position:spine.position);
                    float previous=Mathf.Atan2(Vector3.Dot(torso,front),Vector3.Dot(torso,up))*Mathf.Rad2Deg;
                    float change=Mathf.Clamp(pitch-previous,-14,44)*weight;
                    if(legs)pelvis.rotation=Quaternion.AngleAxis(change*.32f,side)*pelvis.rotation;
                    spine.rotation=Quaternion.AngleAxis(change*(legs?.68f:1),side)*spine.rotation;
                    if(head)
                    {
                        float glance=(loader?7+5*hold-9*low:3+5*brace)+6*recoil;
                        head.rotation=Quaternion.AngleAxis(glance*weight,side)*head.rotation;
                    }
                }
                if(!legs||weight<.002f)return;
                var shoulders=.5f*(upper[0].position+upper[1].position);
                var centre=.5f*(grip[0]+grip[1]);
                float length=.5f*(span[0]+span[1]);
                var wish=centre-front*(length*(loader?.69f-.31f*low:.55f))+
                    up*(length*(loader?.45f+.35f*low:.37f));
                var delta=wish-shoulders;
                float work=weight*hold;
                var shift=(front*Mathf.Clamp(Vector3.Dot(delta,front),-.08f,.165f)+
                    side*Mathf.Clamp(Vector3.Dot(delta,side),-.095f,.095f)+
                    up*Mathf.Clamp(delta.y,-.32f,.095f))*work;
                // Preserve visible elbow flex on sloped posts. No scale
                // corrections or translations of individual arms are used.
                for(int i=0;i<2;i++)
                {
                    var reach=grip[i]-upper[i].position-shift;
                    float extra=reach.magnitude-span[i]*.90f;
                    if(extra>.001f)shift+=reach.normalized*Mathf.Min(.065f,extra)*work;
                }
                shift.y=Mathf.Max(shift.y,body.position.y+.31f-pelvis.position.y);
                // Keep both leg chains inside their reach. An uphill helper
                // bends further instead of sliding either boot across the dirt.
                for(int i=0;i<2;i++)
                {
                    float leg=Vector3.Distance(thigh[i].position,knee[i].position)+Vector3.Distance(knee[i].position,ankle[i]);
                    var from=thigh[i].position-ankle[i];
                    float limit=Mathf.Max(leg-.008f,from.magnitude);
                    if((from+shift).sqrMagnitude>limit*limit&&shift.sqrMagnitude>.000001f)
                    {
                        float p=Vector3.Dot(from,shift);
                        float c=shift.sqrMagnitude*(limit*limit-from.sqrMagnitude);
                        shift*=Mathf.Clamp01((Mathf.Sqrt(Mathf.Max(0,p*p+c))-p)/shift.sqrMagnitude);
                    }
                }
                pelvis.position+=shift;
                for(int i=0;i<2;i++)
                {
                    var pole=front+side*((i==0?-1:1)*(.33f+low*.32f));
                    var previous=knee[i].position-(thigh[i].position+ankle[i])*.5f;
                    if(previous.sqrMagnitude>.0001f)pole=Vector3.Lerp(previous.normalized,pole,weight);
                    RopeGripPose.Solve(thigh[i],knee[i],boot[i],ankle[i],pole);
                    boot[i].rotation=sole[i];
                }
            }

            Vector3 Rest(Transform body,int i)
            {
                if(!legs)return upper[i].position+body.forward*.17f-Vector3.up*.39f;
                var top=Vector3.Lerp(knee[i].position,thigh[i].position,.18f);
                return top+Vector3.up*.093f+body.right*(i==0?-.018f:.018f);
            }

            void Hands(Transform body,Frame f,bool loader,float weight,float hold,float withdraw)
            {
                for(int i=0;i<2;i++)
                {
                    var arm=upper[i].position;
                    float sign=i==0?-1:1;
                    float w=weight*hold;
                    float shortBy=(grip[i]-arm).magnitude-span[i]*.969f;
                    var rest=Rest(body,i);
                    // Enter the reach gradually. A distant or elevated post
                    // must not pop a half-raised arm to the full contact pose.
                    float blend=w*(1-Smooth(.014f,.19f,shortBy));
                    var target=Vector3.Lerp(rest,grip[i],blend);
                    if(loader)
                    {
                        // Open the fingers and back out underneath the shell,
                        // then pass around the outside of the knee to rest.
                        float arc=Mathf.Sin(Mathf.PI*withdraw);
                        target+=f.Yaw*new Vector3(.075f*arc,-.082f*arc,.028f*sign*arc);
                    }
                    var wish=Vector3.Lerp(palm[i].position,target,weight);
                    var end=arm+Vector3.ClampMagnitude(wish-arm,span[i]*.969f);
                    var pole=body.right*(sign*(loader?.86f:.65f))-Vector3.up*.85f-body.forward*.50f;
                    RopeGripPose.Solve(upper[i],lower[i],palm[i],end,pole);
                    float tolerance=contact[i]?.024f:.015f;
                    contact[i]=blend>.88f&&(palm[i].position-grip[i]).sqrMagnitude<tolerance*tolerance;
                }
                if(!gloves)return;
                var working=loader?GloveFit.Shape.Tube:GloveFit.Shape.Handle;
                gloves.Pose(contact[0]?working:GloveFit.Shape.Relaxed,contact[1]?working:GloveFit.Shape.Relaxed);
                for(int i=0;i<2;i++)
                {
                    var fingers=gloves.palm[i];
                    if(!fingers)continue;
                    if(contact[i]&&loader)
                    {
                        // The support glove is built around a longitudinal
                        // cylinder. Opposite local Z axes put both thumbs on
                        // the loader's side and the fingers under the round.
                        fingers.rotation=f.Yaw*Quaternion.Euler(0,i==0?180:0,0);
                    }
                    else if(contact[i])
                    {
                        var forward=ParaFlight.Horizontal(palm[i].position-lower[i].position);
                        fingers.rotation=Quaternion.LookRotation(forward.sqrMagnitude>.001f?forward:body.forward,Vector3.up);
                    }
                    else
                    {
                        var resting=body.rotation*Quaternion.Euler(17,0,i==0?-90:90);
                        var toward=loader?body.rotation*Quaternion.Euler(0,0,i==0?90:-90):body.rotation;
                        fingers.rotation=Quaternion.Slerp(resting,toward,hold*weight);
                    }
                }
            }

            internal bool Work(Frame f,int role,float weight,float step,bool hardware,bool loading,float recoil)
            {
                if(!animation||animation[posture]==null||!upper[0]||!upper[1]||
                   !lower[0]||!lower[1]||!palm[0]||!palm[1])return false;
                var body=Visual.transform;
                bool loader=role==0;
                var facing=ParaFlight.Horizontal(f.World(loader?Offer(step):.5f*(Rail(0)+Rail(1)))-body.position);
                if(facing.sqrMagnitude<.015f)return false;
                body.rotation=Quaternion.RotateTowards(body.rotation,Quaternion.LookRotation(facing),Time.deltaTime*320f);
                float withdraw=Smooth(2.25f,3,step);
                bool taking=hardware&&loading&&step<3;
                pickup=Mathf.MoveTowards(pickup,taking?1:0,Time.deltaTime*4.5f);
                if(taking)pickup=Mathf.Max(pickup,Smooth(0,.3f,step));
                float hold=loader?pickup*(1-withdraw):hardware?1:0;
                float low=loader?hold*(1-Rise(step)):0;
                float brace=Motion(step,-.01f,.4f,1.48f,1.97f)+Motion(step,3.84f,4.54f,5.62f,6f);
                float breath=Mathf.Sin(Time.time*1.72f+role*2.7f);
                if(!sampled)
                {
                    sampled=true;
                    animation.cullingType=AnimationCullingType.AlwaysAnimate;
                    animation.CrossFade(posture,.16f);
                }
                else ResetBones();
                var clip=animation[posture];
                clip.speed=0;
                clip.normalizedTime=(loader?.71f:.65f)+.15f*low+.045f*brace+.009f*breath;
                animation.Sample();
                // Some imported clips have no curves on the hips or head.
                // Preserve their original local pose rather than accumulating
                // procedural rotations and shifts on those joints.
                if(pelvis)hips=pelvis.localPosition;
                for(int i=0;i<joints.Length;i++)if(joints[i])authored[i]=joints[i].localRotation;
                for(int i=0;i<2;i++)
                {
                    if(loader)
                    {
                        float up=.092f*Mathf.Clamp01(step-2);
                        grip[i]=f.World(Offer(step)+new Vector3(0,up-(i==0?.046f:.041f),i==0?-.145f:.145f));
                    }
                    else grip[i]=f.World(Rail(i));
                }
                Balance(body,loader,weight,low,hold,brace,breath,recoil);
                Hands(body,f,loader,weight,hold,withdraw);
                return true;
            }
        }

        // Only the visual consumer asks for a stationary crew pose. The
        // actor stays attached to his own squad for all simulation queries.
        [HarmonyPostfix,HarmonyPatch(typeof(FieldOperators),nameof(FieldOperators.Pose))]
        static void Pose(Member __0,GameObject __1,Animation __2,ref bool __3,ref bool __result)
        {
            if(staffed==0||__result||!__1||!__2||TaskFor(__0,out var t) is not Hand h)return;
            int role=t.Hands[0]==h?0:1;
            var f=new Frame(t);
            var foot=f.Local(__0.Part.transform.position);
            var anchor=role==0?loaderPosts[0]:assistPosts[0];
            // On a peer the status packet can arrive before the last native
            // footstep. Wait for the interpolated soldier to actually arrive.
            if(!h.InPlace||(foot-anchor).sqrMagnitude>.55f*.55f)
            {
                h.Working=0;h.Rig?.Restore();h.Rig=null;
                return;
            }
            if(h.Rig==null||h.Rig.Visual!=__1)
            {
                h.Rig?.Restore();
                h.Rig=new WorkRig(__1,__2);
            }
            h.Working=Mathf.MoveTowards(h.Working,1,Time.deltaTime*3.1f);
            bool local=t.Gunner.Owner==VcsLink.Local&&t.Gunner.RuntimeIndex==VcsLink.Index&&VcsCannonLoad.Station;
            float step=CycleStep(t);
            // The close-detail rails and shell are physical local station
            // components. Without them the crew use an open, resting pose.
            // Camera blend-out can leave Active true for a few frames after
            // the chamber closes. Never reach for a second round in that tail.
            var chamber=VcsCannon.For(t.Gunner);
            bool loading=local&&chamber!=null&&(chamber.Spent||!chamber.Matches(VcsKit.Slot))&&
                (VcsCannonLoad.Active||step>0)&&VcsLink.Ammo+VcsLink.Reserve>0;
            float since=Time.time-(chamber?.ShotAt??-100);
            float recoil=Mathf.Clamp01(since/.06f)*Mathf.Clamp01((.32f-since)/.26f);
            if(h.Rig.Work(f,role,Mathf.SmoothStep(0,1,h.Working),step,local,loading,recoil))
            {
                // SoldierAppearance then uses its own OperatorVisibility to
                // stow the rifle, and restores it on the next walking frame.
                __3=true;__result=true;
            }
        }
    }
}
