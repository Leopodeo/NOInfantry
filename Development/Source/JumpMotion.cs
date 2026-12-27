using UnityEngine;

namespace NOInfantry.Squads
{
    // Per-view state. Snapshot replacement must not restart a jump or the
    // canopy opening. The flight simulation still owns all hits and landings.
    internal sealed class JumpMotion
    {
        private FlightPhase phase;
        private bool started,fromDoor;
        private Quaternion deckTilt=Quaternion.identity;
        private float pitch,bank,exitPitch,exitBank,yawRate;
        private int frame=-1;
        internal float Age {get;private set;}
        internal Quaternion Tilt {get;private set;}
        internal Vector3 Offset {get;private set;}
        internal Vector3 Interpolation {get;private set;}
        internal float Step {get;private set;}
        internal static float Ease(float a,float b,float t)=>
            Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(a,b,t));

        internal void Present(FlightMember m,Transform body,byte mode,bool server,float received,
                              bool doorJump,int index,CanopyPresentation canopy)
        {
            if(frame==Time.frameCount)return;
            frame=Time.frameCount;
            float dt=Mathf.Min(.1f,Time.deltaTime);
            float partial=server?Mathf.Clamp(Time.time-Time.fixedTime,0,Time.fixedDeltaTime):
                Mathf.Clamp(Time.time-received,0,.15f);
            float measured=m.Age+partial;
            bool falling=m.Phase==FlightPhase.Falling;
            if(!started||phase!=m.Phase)
            {
                Age=measured;
                fromDoor=falling&&doorJump&&Age<.35f;
                // Preserve bank and pitch from the last frame on the ramp.
                if(fromDoor)deckTilt=Quaternion.Inverse(Quaternion.Euler(0,body.localEulerAngles.y,0))*body.localRotation;
                exitPitch=started?pitch:0;
                exitBank=started?bank:0;
                started=true;phase=m.Phase;
            }
            else
            {
                // Allow small corrections to a client's clock without rewinding
                // the opening or replaying the last step off the ramp.
                Age=Mathf.Max(Age,Mathf.MoveTowards(Age+dt,measured,dt*.35f));
                if(measured>Age+.35f)Age=measured;
            }
            var flat=ParaFlight.Horizontal(m.Velocity);
            float horizontal=flat.magnitude;
            float slope=Mathf.Atan2(Mathf.Max(0,-m.Velocity.y),Mathf.Max(1f,horizontal))*Mathf.Rad2Deg;
            float yaw=body.localEulerAngles.y;
            float heading=horizontal>1f?Mathf.Atan2(flat.x,flat.z)*Mathf.Rad2Deg:yaw;
            if(falling&&fromDoor)
            {
                // Carry the last stride through the exit before turning into
                // the slipstream. Pick one side consistently for a 180 turn.
                float delta=Mathf.DeltaAngle(m.CabinYaw,heading);
                if(Mathf.Abs(delta)>172f)delta=((index&1)==0?1:-1)*Mathf.Abs(delta);
                heading=m.CabinYaw+delta*Ease(.10f,.73f,Age);
            }
            float next=Mathf.SmoothDampAngle(yaw,heading,ref yawRate,.17f,215f,dt);
            body.localRotation=Quaternion.Euler(0,next,0);
            if(fromDoor&&Age<.45f)
                body.localRotation*=Quaternion.Slerp(deckTilt,Quaternion.identity,Ease(0f,.45f,Age));
            float side=(index&1)==0?1f:-1f;
            Step=0;
            if(falling)
            {
                float dive=mode==0?83f:Mathf.Lerp(78f,112f,Mathf.InverseLerp(20f,70f,slope));
                float lean=Ease(.07f,.62f,Age);
                Step=fromDoor?Ease(0,.15f,Age)*(1-Ease(.16f,.48f,Age)):0f;
                pitch=Mathf.Lerp(0,dive,lean)+Step*7f;
                bank=Mathf.Lerp(bank,Mathf.Clamp(-yawRate*.095f,-19f,19f)*lean+
                    side*Step*7f,1f-Mathf.Exp(-7*dt));
            }
            else
            {
                float lift=Ease(.09f,.69f,Age);
                float swing=Mathf.Max(0f,Age-.48f);
                float pendulum=Mathf.Sin(7.7f*swing)*Mathf.Exp(-3.1f*swing);
                float glide=mode==0?0:Mathf.Clamp(4f+(slope-12f)*.35f,0f,25f);
                pitch=Mathf.Lerp(exitPitch,glide,lift)-Mathf.Min(17f,exitPitch*.2f)*pendulum;
                bank=Mathf.Lerp(exitBank,(canopy?.BankAngle??0)*.56f,lift)+side*pendulum*3f;
            }
            Tilt=Quaternion.Euler(pitch,0,bank);
            // Pivot about the harness, not the soles of the boots. Predict
            // only the unrendered fraction of a host tick on the visible rig.
            Interpolation=server?Quaternion.Inverse(body.localRotation)*(m.Velocity*partial):Vector3.zero;
            var pivot=Vector3.up*.92f;
            Offset=Interpolation+pivot-Tilt*pivot;
            if(fromDoor)
            {
                var outward=Quaternion.Euler(0,m.CabinYaw-next,0)*Vector3.forward;
                Offset-=outward*(.35f*(1-Ease(0f,.19f,Age)));
                Offset+=Vector3.up*(.27f*Step);
            }
        }
    }
}
