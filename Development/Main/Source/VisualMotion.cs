using UnityEngine;

namespace NOInfantry.Squads
{
    // Movement never steers gameplay aim. The one change to pitch/yaw happens
    // on a confirmed shot, before Vcs.ReadInput submits the next sight line.
    internal static partial class VcsVisualMotion
    {
        static Member subject;
        static Vector2 previousInput,acceleration;
        static float pulse,lastShot=-100,impulse,roll,gait;
        static uint count;
        static int doorShots=-1;
        internal static bool Heavy(Member m)=>m!=null&&m.Role==Role.Sniper&&
            (m.Owner.Spec.Key=="SNIPER_TEAM"||m.Owner.Spec.Key=="SOLO_SNIPER");
        internal static bool Iron(Member m)=>VcsSettings.Irons&&m!=null&&
            (VcsKit.Slot==0&&m.Role!=Role.Sniper||VcsKit.Slot==2&&m.Owner.Spec.Key=="MG_TEAM");
        internal static Vector2 Acceleration=>acceleration;
        internal static float Pulse=>pulse;
        internal static float Roll=>roll;
        internal static float Impulse=>impulse;
        static void SetSubject(Member m)
        {
            if(subject==m)return;
            Stow();
            subject=m;previousInput=acceleration=Vector2.zero;
            ResetImpulse();doorShots=-1;
        }
        static void ResetImpulse()
        {
            pulse=impulse=roll=gait=0;lastShot=-100;count=0;shotFrame=-1;burst=0;
        }
        internal static void Release(){SetSubject(null);Stow();}
        internal static void Shot(Member m,int fired,ref float pitch,ref float yaw)
        {
            if(m==null||fired<=0)return;
            SetSubject(m);
            if(m.Role==Role.Mortar&&VcsKit.Slot==2)return;
            var kick=WeaponImpulse(m,fired,Vcs.Current.Aim);
            pitch=Mathf.Max(-84,pitch-kick.x);
            yaw=Mathf.Repeat(yaw+kick.y,360);
        }
        static Vector2 WeaponImpulse(Member m,int fired,bool aiming)
        {
            float weight=Heavy(m)?2.7f:m.Role==Role.Sniper?1.84f:
                VcsKit.Slot==1?1.14f:VcsKit.Slot==2?.70f:m.Role==Role.LightMachineGun?.94f:1;
            float support=Vcs.Current.Prone?.59f:Vcs.Current.Crouch?.79f:1;
            float raise=(aiming?.28f:.62f)*weight*support;
            if(Time.time-lastShot>.35f)count=0;
            count+=(uint)fired;
            int n=Mathf.Min(fired,3);
            shotFrame=Time.frameCount;burst=n;
            // Separate asymmetric impulses keep sustained fire readable. Avoid
            // changing Unity's shared pseudo-random stream or network state.
            float drift=Mathf.Sin(count*2.39f+.9f)*.24f+Mathf.Sin(count*.63f)*.09f;
            lastShot=Time.time;impulse=Mathf.Min(1.86f,weight*(1+.11f*(n-1)));
            roll=impulse*(.35f+drift)*support;
            return new Vector2(raise*n,raise*n*drift);
        }
        // The vehicle already owns camera kick and shot direction. Animate
        // just the weapon from replicated confirmations, including a burst
        // reported in a single frame, without applying a second yaw or pitch.
        internal static void DoorWeapon(Member m)
        {
            if(!VcsVehicle.Door)
            {
                if(doorShots>=0){doorShots=-1;ResetImpulse();}
                return;
            }
            SetSubject(m);
            int now=VcsVehicle.ShotCount;
            if(doorShots<0||now<doorShots)
            {
                ResetImpulse();
                previousInput=acceleration=Vector2.zero;
            }
            else if(now>doorShots)WeaponImpulse(m,now-doorShots,VcsVehicle.Aiming);
            doorShots=now;
            RefreshPulse();
        }
        static void RefreshPulse()
        {
            float age=Time.time-lastShot;
            pulse=age>=0&&age<.44f?Mathf.Exp(-19*age)*Mathf.Cos(29*age):0;
        }
        // Called with a fresh, authoritative camera pose from the native view.
        internal static void Camera(Transform pivot,Member m)
        {
            SetSubject(m);
            SetStation(m);
            if(!pivot||operatorAtTube==m)return;
            float dt=Mathf.Clamp(Time.deltaTime,0,.1f);
            float a=Mathf.SmoothStep(0,1,Vcs.Aim);
            float weight=1-.965f*a;
            var input=new Vector2(Vcs.Current.X,Vcs.Current.Y);
            if(dt>0)
            {
                acceleration=Vector2.ClampMagnitude((acceleration+(input-previousInput)*.71f)*Mathf.Exp(-9*dt),1f);
                previousInput=input;
            }
            gait=Mathf.Lerp(gait,Vcs.Travel,1-Mathf.Exp(-13*dt));
            RefreshPulse();
            var step=Vcs.Stride;
            float heel=Mathf.Sin(step*2+.32f);
            float lateral=Mathf.Sin(step-.32f);
            float inhale=Mathf.Sin(Time.time*1.76f);
            var view=pivot.rotation;
            var offset=new Vector3(
                lateral*.009f*gait-acceleration.x*.014f,
                (.003f*heel-.0028f*Mathf.Abs(heel))*gait+.0018f*inhale-.01f*Mathf.Abs(acceleration.y),
                acceleration.y*.008f-.001f*inhale);
            pivot.position+=view*(offset*weight);
            float tilt=(.28f*lateral*gait-.31f*input.x-.36f*acceleration.x)*weight+roll*pulse*(.93f-.5f*a);
            pivot.rotation=view*Quaternion.AngleAxis(tilt,Vector3.forward);
        }
    }
}
