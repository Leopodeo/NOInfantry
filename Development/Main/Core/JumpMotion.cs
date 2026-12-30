using UnityEngine;

namespace NOInfantry.Squads
{
    // Per-view state. Snapshot replacement must not restart a jump or the
    // canopy opening. The flight simulation still owns all hits and landings.
    internal sealed class JumpMotion
    {
        private FlightPhase phase;
        private bool started,fromDoor;
        private bool hasDeckPose,supported;
        private Vector3 deckPose,launchCorrection;
        private Transform deck;
        private float grade,lastHip;
        internal RampSurface Hinge {get;private set;}
        internal void RememberDeck(Vector3 local,Transform frameRoot,bool onRamp,RampSurface hinge)
        {
            if(onRamp&&hasDeckPose&&deck==frameRoot)
            {
                var dz=local.z-deckPose.z;
                if(dz<-.005f)
                {
                    float measured=(local.y-deckPose.y)/dz;
                    if(measured>-.4f&&measured<.65f)
                        grade=Mathf.Lerp(grade,measured,Mathf.Clamp01(-dz*6));
                }
            }
            else grade=0;
            deck=frameRoot;deckPose=local;hasDeckPose=true;supported=onRamp;Hinge=hinge;
        }

        // The last supported plane moves with the aircraft, even between
        // network snapshots. Feet leave it independently as they pass the lip.
        internal bool Support(out Vector3 floor,out Vector3 normal,out Vector3 away)
        {
            floor=normal=away=Vector3.zero;
            if(!supported||!deck||(started&&(!fromDoor||Age>.32f)))return false;
            floor=deck.TransformPoint(deckPose);
            normal=deck.TransformDirection(new Vector3(0,1,-grade).normalized);
            if(started)away=-deck.forward;
            return true;
        }

        // Different authored stride phases end with different amounts of
        // knee bend. Blend from the actual pose, including when a queue
        // pauses with a low pelvis just before the freefall clip starts.
        internal void CarryStride(Transform rig,Transform hips)
        {
            if(!supported||!hips||started&&(!fromDoor||Age>=.24f))return;
            var up=rig.up;
            float height=Vector3.Dot(hips.position-rig.position,up);
            if(!started){lastHip=height;return;}
            if(lastHip>.4f)
                rig.position+=up*(Mathf.Clamp(lastHip-height,-.1f,.1f)*(1f-Ease(0f,.24f,Age)));
        }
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
                              bool doorJump,int index,CanopyPresentation canopy,Transform carrier=null,bool rearRamp=false)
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
                if(fromDoor)
                {
                    deckTilt=Quaternion.Inverse(Quaternion.Euler(0,body.localEulerAngles.y,0))*body.localRotation;
                    // Match the last rendered step in the moving aircraft's frame.
                    // Fixed tick and snapshot offsets differ with airspeed and FPS.
                    var outward=Quaternion.Euler(0,m.CabinYaw,0)*Vector3.forward;
                    launchCorrection=-.35f*outward;
                    if(hasDeckPose&&carrier&&Age<.12f)
                    {
                        var foot=body.parent.InverseTransformPoint(carrier.TransformPoint(deckPose));
                        var predicted=body.localPosition+(server?m.Velocity*partial:Vector3.zero);
                        var advance=ParaFlight.ExitStride(outward,rearRamp);
                        launchCorrection=Vector3.ClampMagnitude(foot+(advance-Vector3.up*(4.905f*Age))*Age-predicted,2f);
                    }
                }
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
                Step=fromDoor?Ease(0,.19f,Age)*(1-Ease(.19f,.48f,Age)):0f;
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
                Offset+=Quaternion.Inverse(body.localRotation)*launchCorrection*(1-Ease(.045f,.27f,Age));
                Offset+=Vector3.up*(.065f*Step);
            }
        }
    }
}
