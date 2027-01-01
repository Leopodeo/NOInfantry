using UnityEngine;
using static NOInfantry.Squads.FieldWeapons;

namespace NOInfantry.Squads
{
    internal static partial class VcsHands
    {
        // Use the same articulated palms, camouflaged cuffs, finger blend shapes
        // and two-bone sleeve solve as the first-person casualty carry pose.
        internal sealed class JumpRig
        {
            static Mesh handle,tab,cord;
            internal readonly Transform View;
            readonly Transform leftToggle,rightToggle,release,cable;
            readonly AidArm left,right;
            readonly JumpHarness harness;
            float bodyYaw;
            bool oriented;
            internal Vector3 Left=>leftToggle.position;
            internal Vector3 Right=>rightToggle.position;

            internal JumpRig(Transform camera,Member member)
            {
                View=new GameObject("BattleSpace / personal rig"){hideFlags=HideFlags.DontSave}.transform;
                View.SetParent(camera,false);
                bool tan=FactionUniform.For(member.Owner.Vehicle)==InfantryFactionLook.PALA;
                left=new AidArm(View,member,tan,false);right=new AidArm(View,member,tan,true);
                if(!handle)handle=VcsTailor.JumpGear(0);
                if(!tab)tab=VcsTailor.JumpGear(1);
                if(!cord)cord=VcsTailor.JumpGear(2);
                leftToggle=ArmPart("Left brake",handle,View);rightToggle=ArmPart("Right brake",handle,View);
                release=ArmPart("Deployment handle",tab,View);
                cable=ArmPart("Deployment webbing",cord,View);
                harness=new JumpHarness(View);
            }
            internal void Clear()=>harness.Clear();
            internal void Attach(CanopyPresentation canopy,bool guided)=>harness.Attach(canopy,guided);
            internal Transform Covered=>harness.Covered;
            static void Show(Transform at,bool show)
            {
                if(at.gameObject.activeSelf!=show)at.gameObject.SetActive(show);
            }
            static float Smooth(float a,float b,float t)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,t));
            internal void Pose(Transform body,Transform camera,float time,float age,bool falling,bool landed,
                float pull,float bank,float brake,float stretch,float crouch,bool guided)
            {
                // Preserve the view when leaving a side-facing bench. The
                // local shoulder rig follows the eye with a little turn lag.
                // The replicated body and the actual glide heading never turn
                // just because the passenger is looking around.
                float eye=camera.eulerAngles.y;
                float wanted=eye+Mathf.Clamp(Mathf.DeltaAngle(eye,body.eulerAngles.y)*.13f,-6f,6f);
                if(!oriented){bodyYaw=wanted;oriented=true;}
                bodyYaw=Mathf.LerpAngle(bodyYaw,wanted,1-Mathf.Exp(-11*Time.deltaTime));
                bodyYaw=eye+Mathf.Clamp(Mathf.DeltaAngle(eye,bodyYaw),-11f,11f);
                View.rotation=Quaternion.Euler(0,bodyYaw,-bank*3);
                float deploy=falling?0:landed?1:Smooth(.10f,.66f,age);
                float drop=landed?Smooth(.03f,.64f,age):0;
                float grasp=falling?pull:landed?0:1-Smooth(.07f,.23f,age);
                float extend=falling?Smooth(.73f,1,pull):landed?0:1;
                float reach=falling?Smooth(.03f,.81f,pull):1;
                var loop=P(.114f,-.243f,.214f);
                var held=loop+P(.139f,.084f,.139f)*extend;
                if(!falling)held+=P(.053f,-.235f,-.12f)*Smooth(.10f,.40f,age);
                bool pulling=falling||!landed&&age<.40f;
                Show(release,pulling);Show(cable,pulling);
                if(pulling)
                {
                    var attitude=Quaternion.Euler(-5f,6f+7*extend,-7f+14*extend);
                    release.SetLocalPositionAndRotation(held,attitude);
                    var attach=P(.148f,-.300f,.116f);
                    var line=(held+attitude*P(0,-.045f,0))-attach;
                    cable.SetLocalPositionAndRotation(attach,Quaternion.LookRotation(line,Vector3.up));
                    cable.localScale=P(1,1,line.magnitude);
                }
                float deployGrip=Smooth(.24f,.83f,deploy)*(1-Smooth(0,.35f,drop));
                for(int sign=-1;sign<=1;sign+=2)
                {
                    bool port=sign<0;
                    var toggle=port?leftToggle:rightToggle;
                    var hand=port?left:right;
                    float flutter=Mathf.Sin(time*5.7f+sign*.8f);
                    float drag=Mathf.Clamp01((port?-bank:bank)*.92f+brake*.93f);
                    var brakes=P(sign*(.248f+.020f*drag+.007f*flutter),.094f-.198f*drag+.006f*flutter+.056f*stretch,
                        .369f+.013f*flutter-.026f*drag);
                    var free=P(sign*(.358f+.015f*flutter),-.13f+.03f*flutter,.391f-.02f*flutter);
                    var releasePoint=Vector3.Lerp(loop,loop+P(.139f,.084f,.139f),extend);
                    if(!port)free=Vector3.Lerp(free,releasePoint,reach);
                    var end=P(sign*.31f,-.52f,.22f);
                    var center=Vector3.Lerp(Vector3.Lerp(free,brakes,deploy),end,drop);
                    center.y+=Mathf.Sin(Mathf.PI*deploy)*.088f-crouch*.064f;
                    var frame=Quaternion.Euler(3*flutter+drag*10,sign*(6+3*drag),sign*(-9+13*drag));
                    if(!port&&grasp>.01f)frame=Quaternion.Slerp(frame,release.localRotation,grasp);
                    var wrist=Quaternion.Slerp(Quaternion.Euler(-14,79,98),Quaternion.Euler(0,90,137),Mathf.Max(deployGrip,port?0:grasp));
                    float loose=(1-deployGrip)*(port?1:1-grasp);
                    hand.Hold(center,frame,wrist,.035f+.85f*loose);
                    // After releasing the toggles, let them follow the loose
                    // lines over the shoulders while the hands lower.
                    float unclip=landed?Smooth(.086f,.415f,age):0;
                    Show(toggle,guided&&deploy>.33f&&unclip<1);
                    var looseGrip=Vector3.Lerp(center,P(sign*.49f,.176f,.024f),unclip);
                    var looseFrame=frame*Quaternion.Euler(0,sign*27*unclip,sign*59*unclip);
                    toggle.SetLocalPositionAndRotation(looseGrip,looseFrame);
                }
                harness.Update(guided,!falling&&!landed,landed,age,stretch,bank,leftToggle,rightToggle);
            }
        }
    }

    internal sealed partial class VcsTailor
    {
        internal static Mesh JumpGear(int style)
        {
            var model=new VcsTailor(false);
            if(style==2)
            {
                // One metre on local z. Only its length changes when pulled.
                model.Grid(12,5,11,(u,t)=>M(7*Rounded(Mathf.Cos(Tau*u),.6f),1.9f*Rounded(Mathf.Sin(Tau*u),.6f),1000*t),true,.42f,1,true);
            }
            else model.JumpHandle(style==1);
            var mesh=model.Finish("Parachute / "+style);
            mesh.UploadMeshData(true);return mesh;
        }
        void JumpHandle(bool deploy)
        {
            // Rolled webbing around a compact stiffener, with a returned
            // stitched end and contrasting loop for the deployment handle.
            var bar=Grid(28,32,deploy?9:7,(u,t)=>{
                float a=Tau*u;
                float radius=15.8f+1.9f*Mathf.Cos(12*t)+1.2f*Mathf.Cos(28*t);
                return M(-71+142*t,Mathf.Cos(a)*radius,Mathf.Sin(a)*radius);
            },true,.74f,.79f,true);
            for(int i=0;i<2;i++)
            {
                float v=i==0?.079f:.921f;
                var collar=Panel(bar,2,.007f,v-.059f,.993f,v+.059f,1.36f,30,8,0,.03f);
                Welt(collar,11,.011f,.52f,.98f,.52f,.82f,22,.15f);
                float side=i==0?-1f:1f;
                var loop=Grid(16,18,deploy?9:7,(u,t)=>{
                    float a=Tau*u;
                    return M(side*(59-58*t)+6*Rounded(Mathf.Cos(a),.58f),
                        (deploy?-1:1)*(10+42*t),4*Rounded(Mathf.Sin(a),.58f));
                },true,.47f,.88f,true);
                Stitches(loop,11,.72f,.06f,.72f,.94f,9,.36f,.42f);
            }
        }
    }
}
