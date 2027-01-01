using UnityEngine;
using Object=UnityEngine.Object;

namespace NOInfantry.Squads
{
    // One instance per local eye. Flight phases, world canopy and physics still
    // belong to AirDrop. Snapshot replacement never restarts the local pose.
    internal sealed class VcsCanopyView
    {
        VcsHands.JumpRig rig;
        CanopyPresentation canopy;
        RamAirSuspension suspension,adjusted;
        Vector3 oldLeft,oldRight;
        Member owner;
        FlightPhase phase;
        bool started;
        float age,roll,brake,bank,previousPull,clock,previousSpeed;
        int poseFrame=-1;
        VcsJumpWind wind;
        static float Smooth(float a,float b,float x)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,x));

        internal void Tick(Transform camera,Squad squad,int index,Member person,ref float fov)
        {
            var flight=squad?squad.Flight:null;
            if(!squad||person==null||!person.Part||person.Model.Dead||squad.Mode!=SquadMode.Paradropping||
                flight?.Members==null||flight.RopeMode||(uint)index>=flight.Members.Length||
                flight.Members[index]==null||VcsVehicle.Active||VcsDeath.Blocked)
            {
                if(rig!=null)Release();
                return;
            }
            var m=flight.Members[index];
            bool falling=m.Phase==FlightPhase.Falling,opening=m.Phase==FlightPhase.Chute;
            bool landed=m.Phase==FlightPhase.Landing;
            if(!falling&&!opening&&!landed||VcsTransit.OnFoot(squad,index))
            {
                if(rig!=null)Release();
                return;
            }
            if(owner!=person||rig==null||!rig.View||rig.View.parent!=camera)
            {
                Release();
                owner=person;
                rig=new VcsHands.JumpRig(camera,person);
                wind=new VcsJumpWind(rig.View.gameObject);
            }
            if(DynamicMap.mapMaximized||VcsView.InMenu){Hide();return;}
            if(!rig.View.gameObject.activeSelf)rig.View.gameObject.SetActive(true);
            float dt=Time.frameCount==poseFrame?0:Mathf.Min(.10f,Time.deltaTime);
            poseFrame=Time.frameCount;
            clock+=dt;
            float sample=m.Age+Mathf.Clamp(Time.time-(squad.Server?Time.fixedTime:flight.ReceivedAt),0,squad.Server?Time.fixedDeltaTime:.15f);
            var v=squad.transform.TransformDirection(m.Velocity);
            if(!started||m.Phase!=phase)
            {
                // A late join or changing to a different jumper shouldn't replay
                // line stretch or touchdown when it happened several seconds ago.
                if(started&&sample<.45f)
                {
                    if(opening)VcsSoundPack.Play("HarnessTension",Recording.RigShift,.49f,0,.79f);
                    if(landed)VcsSoundPack.Play("HarnessRelease",Recording.Unclip,.45f,.13f,.91f);
                }
                age=sample;phase=m.Phase;started=true;
                previousPull=0;
            }
            else age=Mathf.Max(age,Mathf.MoveTowards(age+dt,sample,dt*.35f));
            bool guided=flight.JumpMode!=0&&!flight.VerticalSpawnDescent;
            var shape=opening?flight.CanopyFor(index):null;
            if(canopy!=shape)
            {
                RestoreLines();canopy=shape;
                suspension=canopy?canopy.GetComponent<RamAirSuspension>():null;
                if(canopy)rig.Attach(canopy,guided);
            }
            float height=VcsDropEstimate.Clearance(squad,index,person.Part.transform.position);
            float pull=0;
            if(falling)
            {
                float remaining=VcsDropEstimate.UntilOpen(flight.JumpMode,age,height,-v.y);
                pull=1-Smooth(.12f,.58f,remaining);
                if(previousPull<.8f&&pull>=.8f)VcsSoundPack.Play("DeploymentHandle",Recording.Webbing,.32f,.21f,1.12f);
                previousPull=pull;
            }
            float flare=opening?1-Smooth(2,13,height):0;
            float steer=guided&&opening&&age>1.8f&&height>32f&&!VcsView.Blocked?1:0;
            float input=Mathf.Clamp(Vcs.Current.X,-1,1)*steer;
            float turn=canopy?Mathf.Clamp(-canopy.BankAngle/20f,-1,1):0;
            float both=steer*Mathf.Clamp01(-Vcs.Current.Y);
            bank=Mathf.Lerp(bank,Mathf.Clamp(turn*.68f+input*.58f,-1,1),1-Mathf.Exp(-7*dt));
            brake=Mathf.Lerp(brake,Mathf.Max(both,flare),1-Mathf.Exp(-9*dt));
            float speed=landed?0:v.magnitude;
            previousSpeed=Mathf.Lerp(previousSpeed,speed,1-Mathf.Exp(-5*dt));
            wind.Tick(previousSpeed,clock,landed);
            float stretch=opening?Smooth(.03f,.20f,age)*(1-Smooth(.20f,.66f,age)):0;
            float rebound=opening&&age>.20f?Mathf.Sin((age-.20f)*11)*Mathf.Exp(-4*(age-.20f)):0;
            float crouch=landed?Smooth(0,.15f,age)*(1-Smooth(.15f,.64f,age)):0;
            float rush=falling?Smooth(0,.65f,age):opening?1-Smooth(0,.66f,age):0;
            float drift=Mathf.Sin(clock*2.35f);
            roll=Mathf.Lerp(roll,opening?-2.65f*bank+.25f*drift:0,1-Mathf.Exp(-7f*dt));
            // No accumulation. View has already restored the head pose this frame.
            camera.position+=Vector3.up*(.065f*stretch-.044f*rebound-.23f*crouch);
            camera.rotation*=Quaternion.Euler(-3.2f*stretch+1.4f*rebound+4.3f*crouch,0,roll+.7f*crouch);
            fov+=rush*Mathf.Lerp(1.1f,4f,Smooth(10,65,speed))-2.3f*stretch;
            rig.Pose(person.Part.transform,camera,clock,age,falling,landed,pull,bank,brake,stretch,crouch,guided);
        }

        // Mask only the external yoke and lines when we have their exact
        // canopy attachments. Preserve the old grip correction as a fallback
        // for aircraft packs with an unfamiliar canopy hierarchy.
        internal bool Visible(Renderer r)
        {
            if(!canopy||rig==null||!rig.View||!rig.View.gameObject.activeInHierarchy||
                age<.10f||!r.transform.IsChildOf(canopy.transform))return false;
            var covered=rig.Covered;
            if(covered)return r.transform!=covered;
            if(suspension&&!adjusted&&age>.19f)
            {
                oldLeft=suspension.LeftHand;oldRight=suspension.RightHand;
                adjusted=suspension;
                float grip=Smooth(.19f,.60f,age);
                suspension.UpdateLines(Vector3.Lerp(oldLeft,rig.Left,grip),Vector3.Lerp(oldRight,rig.Right,grip));
            }
            return true;
        }
        internal void RestoreLines()
        {
            var live=adjusted;adjusted=null;
            if(live&&live.transform.parent)live.UpdateLines(oldLeft,oldRight);
        }
        internal void Hide()
        {
            RestoreLines();
            if(rig!=null&&rig.View&&rig.View.gameObject.activeSelf)rig.View.gameObject.SetActive(false);
        }
        internal void Release()
        {
            Hide();
            wind?.Clear();wind=null;
            rig?.Clear();
            if(rig!=null&&rig.View)Object.Destroy(rig.View.gameObject);
            rig=null;canopy=null;suspension=null;owner=null;started=false;
            clock=age=roll=brake=bank=previousPull=previousSpeed=0;poseFrame=-1;
        }
    }
}
