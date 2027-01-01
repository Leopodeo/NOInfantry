using UnityEngine;
using UnityEngine.Rendering;

namespace NOInfantry.Squads
{
    // A view model only. The team's real stock, launch clearance, flight ID
    // and damage remain entirely under the existing host-authorized flight.
    internal static class VcsFpvHands
    {
        static VcsHands.LaunchRig rig;
        static int opened;
        static bool heldClick,waitForNeutral;
        static float release=-1;

        internal static bool Visible=>rig!=null&&rig.View&&rig.View.gameObject.activeInHierarchy;
        internal static bool CanLaunch=>Time.frameCount!=opened&&!heldClick&&!VcsCommand.Busy&&
            !DynamicMap.mapMaximized&&!VcsView.InMenu;

        internal static void Equip()
        {
            opened=Time.frameCount;
            heldClick=Input.GetMouseButton(0);
            waitForNeutral=false;
        }
        internal static void CheckTrigger()
        {
            if(heldClick&&!Input.GetMouseButton(0))heldClick=false;
        }
        internal static bool CanWalk(Squad s)
        {
            if(!s||GameManager.IsHeadless||VcsFpv.WingTeam(s))return false;
            var f=VcsFpv.Find(s);
            // W becomes thrust on launch. Don't walk the soldier forward
            // when the signal drops while the throttle is still held.
            if(f!=null&&(f.Active||f.Pending>Time.unscaledTime))
            {
                waitForNeutral=true;
                return false;
            }
            if(!Visible||release>=0||rig.Member.Owner!=s||VcsFpv.Stock(s)==0||s.Fpv?.InFlight==true||
                VcsLink.Pending||VcsView.Blocked||VcsVehicle.Active||VcsTransport.Menu||VcsDeployment.Open||
                Vcs.Roster||VcsPad.Wheel||VcsTactical.Blocked||TacticalInput.Alt||TacticalInput.CycleAttempt||
                VcsThermal.Pointer||VcsDismount.Pointer||!VcsTransit.OnFoot(s,VcsLink.Index))return false;
            if(waitForNeutral)
            {
                if(Input.GetKey(KeyCode.W)||Input.GetKey(KeyCode.A)||Input.GetKey(KeyCode.S)||
                    Input.GetKey(KeyCode.D)||VcsPad.Move.sqrMagnitude>.001f)return false;
                waitForNeutral=false;
            }
            return true;
        }
        internal static void Hide()
        {
            if(Visible)rig.View.gameObject.SetActive(false);
        }
        internal static void Clear()
        {
            if(rig!=null&&rig.View)
            {
                rig.View.gameObject.SetActive(false);
                Object.Destroy(rig.View.gameObject);
            }
            rig=null;release=-1;
        }

        // True keeps the operator's eye for the hand-off. Flight commands
        // and replication continue from the instant the launch is accepted.
        internal static bool AtEye(Squad s,Camera camera)
        {
            var flight=VcsFpv.Find(s);
            if(rig==null&&flight?.Active==true)return false;
            if(!camera||VcsDeath.Blocked||!VcsRules.Eligible(s,VcsLink.Index))
            {
                if(rig!=null)Clear();
                return false;
            }
            if(DynamicMap.mapMaximized||VcsView.InMenu){Hide();return false;}
            var m=s.Members[VcsLink.Index];
            bool wing=VcsFpv.WingTeam(s);
            if(rig!=null&&(!rig.View||rig.View.parent!=camera.transform||rig.Member!=m||rig.Wing!=wing))Clear();
            if(flight!=null&&flight.Active)
            {
                // Never replay the toss on reconnect, re-opening a flying
                // channel or receiving a late snapshot after the map closes.
                if(!Visible){Clear();return false;}
                if(release<0)
                {
                    if(flight.Age>.35f){Clear();return false;}
                    release=Time.time;
                    VcsSoundPack.Play("FpvRelease",Recording.Cloth,.48f,0,1.08f);
                }
                float t=Time.time-release;
                if(t>=(wing?.16f:.21f)){Clear();return false;}
                rig.Pose(camera,t);
                return true;
            }
            if(release>=0)Clear();
            // The reserve snapshot can precede the launch receipt on the
            // last store. Keep the existing prop until the host answers.
            bool waiting=rig!=null&&flight!=null&&flight.Pending>Time.unscaledTime;
            if(!waiting&&(VcsFpv.Stock(s)==0||s.Fpv?.InFlight==true))
            {
                if(rig!=null)Clear();
                return false;
            }
            if(rig==null)
            {
                rig=new VcsHands.LaunchRig(camera.transform,m,wing);
                VcsSoundPack.Play("FpvEquip",Recording.Webbing,.32f,-.08f,.96f);
            }
            else if(!rig.View.gameObject.activeSelf)rig.View.gameObject.SetActive(true);
            rig.Pose(camera,-1);
            return true;
        }
    }

    internal static partial class VcsHands
    {
        // All poses are camera-local, including the wrist and elbow solve.
        // World-origin shifts and a moving squad cannot pull a glove off the frame.
        internal sealed partial class LaunchRig
        {
            internal readonly Transform View;
            internal readonly Member Member;
            internal readonly bool Wing;
            readonly AidArm left,right;
            readonly Transform body;
            readonly Transform[] blades=new Transform[4];
            readonly Quaternion[] idle=new Quaternion[4];
            readonly float equipped;
            float yaw,pitch;
            int sampled=-1;

            internal LaunchRig(Transform camera,Member member,bool wing)
            {
                Wing=wing;
                View=new GameObject(wing?"BattleSpace / Kestrel operator":"BattleSpace / hand launch"){hideFlags=HideFlags.DontSave}.transform;
                View.SetParent(camera,false);
                Member=member;
                bool tan=FactionUniform.For(member.Owner.Vehicle)==InfantryFactionLook.PALA;
                left=new AidArm(View,member,tan,false);
                right=new AidArm(View,member,tan,true);
                body=wing?CannonModel.KestrelTerminal(View,out pressure,out lamp):FpvQuadArt.Create(View);
                for(int i=0;!wing&&i<blades.Length;i++)
                {
                    blades[i]=body.Find("Rotor "+i);
                    if(blades[i])idle[i]=blades[i].localRotation;
                }
                foreach(var renderer in body.GetComponentsInChildren<Renderer>(true))
                {
                    renderer.shadowCastingMode=ShadowCastingMode.Off;
                    renderer.motionVectorGenerationMode=MotionVectorGenerationMode.ForceNoMotion;
                }
                equipped=Time.time;
                yaw=Vcs.Yaw;pitch=Vcs.Pitch;
            }

            internal void Pose(Camera eye,float toss)
            {
                float age=Time.time-equipped;
                if(sampled!=Time.frameCount)
                {
                    sampled=Time.frameCount;
                    float follow=1-Mathf.Exp(-16*Time.deltaTime);
                    yaw=Mathf.LerpAngle(yaw,Vcs.Yaw,follow);
                    pitch=Mathf.Lerp(pitch,Vcs.Pitch,follow);
                }
                float dx=Mathf.Clamp(Mathf.DeltaAngle(Vcs.Yaw,yaw)*.12f,-1,1);
                float dy=Mathf.Clamp((pitch-Vcs.Pitch)*.14f,-1,1);
                float breath=Mathf.Sin(2.42f*age);
                float step=Vcs.Travel*Mathf.Sin(Vcs.Stride);
                float heel=Vcs.Travel*Mathf.Cos(Vcs.Stride*2);
                float draw=1-Ease(.0f,.30f,age);
                float seat=Ease(.14f,.29f,age)*(1-Ease(.29f,.42f,age));
                float lens=Mathf.Clamp(Mathf.Tan(eye.fieldOfView*Mathf.Deg2Rad*.5f),.5f,.92f);
                if(Wing){TerminalPose(lens,breath,draw,seat,dx,dy,toss);return;}
                // The aft rotor tips are nearest the eye. Reach a little
                // farther on narrow displays and cant up to show the deck.
                float depth=.506f+Mathf.Clamp((1.19f-lens*eye.aspect)*.24f,0,.082f);
                var grip=new Vector3(.002f+.010f*dx+.102f*draw+.007f*step,
                    -.164f*lens*depth-.302f*draw+.013f*seat+.0034f*breath-.007f*dy+.005f*heel,
                    depth-.084f*draw+.004f*breath+.003f*step);
                var frame=Quaternion.Euler(-14+2*dy+17*draw+.55f*breath-.51f*heel,
                    -14+2*dx-19*draw+.6f*step,-5-3*dx+21*draw-.42f*breath-1.08f*step);

                // A short dip, lift, then finger extension as the quad climbs
                // away. Both palms follow the same rigid datum up to release.
                float dip=Ease(0,.034f,toss)*(1-Ease(.034f,.076f,toss));
                float press=Ease(.025f,.145f,toss);
                float open=Ease(.086f,.154f,toss);
                float back=Ease(.133f,.21f,toss);
                var lift=Vector3.Lerp(grip,new Vector3(0,.051f,.554f),press);
                lift+=new Vector3(0,-.021f,-.012f)*dip;
                var flat=Quaternion.Slerp(frame,Quaternion.identity,press);
                float away=Mathf.Max(0,toss-.115f);
                var center=lift+new Vector3(0,away*(3.25f+31*away),away*1.86f);
                body.SetLocalPositionAndRotation(center,flat);
                if(toss>=0)
                {
                    float spin=Mathf.Max(0,toss-.04f);
                    for(int i=0;i<blades.Length;i++)
                        if(blades[i])blades[i].localRotation=idle[i]*
                            Quaternion.Euler(0,(i==0||i==3?1:-1)*26000*spin*spin,0);
                }
                for(int sign=-1;sign<=1;sign+=2)
                {
                    // Offset the hands along the two rubber bands under the
                    // case. The fingers curl under it without crossing.
                    var palm=new Vector3(sign*(.021f+.044f*open+.077f*back),
                        -.083f-.019f*open-.161f*back,-.008f-sign*.050f-.071f*back);
                    var wrist=Quaternion.Euler(-2-12*open,5+9*back,-7+31*open);
                    (sign<0?left:right).Hold(lift+flat*palm,flat,wrist,.62f+.37f*open);
                }
            }
        }
    }
}
