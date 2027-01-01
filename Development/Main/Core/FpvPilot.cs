using UnityEngine;

namespace NOInfantry.Squads
{
    // The host drives one pilot per sortie. A seeded rhythm varies the
    // animation without touching Unity's shared random stream. The aircraft
    // snapshot carries the resulting pose to observers and late joiners.
    internal struct FpvPilot
    {
        internal Quaternion Pose;
        internal Vector3 Velocity;
        internal float Motor;
        Vector3 rates;
        float age,pace,heightBias;
        uint sequence;
        const float PulseScale=35f/16f, CorrectionStart=.35f, CorrectionSpan=1f-CorrectionStart;
        float elapsed,duration,rest,turn,correction;
        Vector3 from,to;
        bool wing;

        internal static Quaternion Facing(bool wing,Vector3 offset)
        {
            offset.y=0f;
            var facing=offset.sqrMagnitude>.001f?Quaternion.LookRotation(offset):Quaternion.identity;
            return wing?facing*Quaternion.Euler(-14f,0f,0f):facing;
        }

        internal void Begin(bool fixedWing,Quaternion pose,uint id)
        {
            wing=fixedWing;
            Pose=pose;
            Velocity=wing?FpvFlight.WingLaunch(pose):Vector3.up*5f;
            Motor=wing?12f:0f;
            age=0f;rates=Vector3.zero;
            sequence=id;
            // Mix adjacent aircraft IDs before choosing the cadence.
            Sample();Sample();
            pace=.88f+.24f*Sample();
            heightBias=10f*Sample()-5f;
            elapsed=0f;
            to=Vector3.zero;
            NextInput();
        }

        // Per-sortie values, only advanced at the start of a new input.
        // An observer joining mid-flight receives the host's existing pose.
        float Sample()
        {
            sequence=unchecked(sequence*1664525u+1013904223u);
            return (sequence>>8)*(1f/16777216f);
        }

        void NextInput()
        {
            from=to;
            duration=(4f+1.9f*Sample())/pace;
            rest=(.35f+4.05f*Sample())/pace;
            // x is a lateral offset expressed in seconds of forward travel,
            // y is the bob and z is a small fractional change in speed.
            to=new Vector3(.54f*(Sample()-.5f),5.6f*(Sample()-.5f),.021f*(Sample()-.5f));
            // Account for the shorter correction and clamping when carrying
            // the offset forward. Independent turns could drift indefinitely.
            correction=.028f*(Sample()-.5f);
            turn=Mathf.Clamp((to.x-from.x)*PulseScale/duration-CorrectionSpan*correction,-.095f,.095f);
            to.x=from.x+(turn+CorrectionSpan*correction)*duration/PulseScale;
        }

        static float Pulse(float t)
        {
            // Zero slope and curvature at both ends. Integral is 16/35.
            float w=4f*t*(1f-t);
            return w*w*w;
        }

        static float Blend(float a,float b,float value)=>
            Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(a,b,value));

        // Same flight response and gravity as the player, with a damped
        // steering input. Native airframe sweeps remain the only contact test.
        internal Vector3 Move(Vector3 at,Vector3 destination,float ground,float seconds)
        {
            var motion=Vector3.zero;
            while(seconds>0f)
            {
                var dt=Mathf.Min(seconds,1f/60f);
                Step(at+motion,destination,ground,dt);
                motion+=Velocity*dt;
                seconds-=dt;
            }
            return motion;
        }

        void Step(Vector3 at,Vector3 destination,float ground,float dt)
        {
            age+=dt;
            Vector3 offset=destination-at,flat=offset;
            flat.y=0;
            float distance=flat.magnitude;
            var heading=distance>.001f?flat/distance:Pose*Vector3.forward;
            var right=Vector3.Cross(Vector3.up,heading);
            float cruise=Blend(20f,wing?235f:160f,distance);
            float ease=Blend(.6f,2.6f,age)*Blend(120f,375f,distance);
            elapsed+=dt;
            if(elapsed>=duration+rest)
            {
                elapsed-=duration+rest;
                NextInput();
            }
            float u=Mathf.Clamp01(elapsed/duration);
            float tail=Mathf.Clamp01((u-CorrectionStart)/CorrectionSpan);
            float curve=ease*(turn*Pulse(u)+correction*Pulse(tail));
            // Hold the final input through the quiet interval.
            Vector3 trim=Vector3.Lerp(from,to,u*u*u*(10f+u*(6f*u-15f)));
            float bob=ease*(heightBias+trim.y);
            float paceChange=ease*trim.z;
            float climb=ground+Mathf.Min(wing?62f:42f,distance*.32f)+bob-at.y;
            float rise=Mathf.Clamp(climb*.9f,-19f,wing?17f:23f);
            float speed=wing?54f:46f;
            float forward=(wing?speed:Mathf.Lerp(5f,speed,Blend(.4f,2.1f,age)))*(1f+paceChange);
            var line=offset.normalized*speed;
            var route=(heading+right*curve)*forward+Vector3.up*rise;
            var demand=Vector3.Lerp(line,route,cruise);
            var previous=Velocity;

            if(wing)
            {
                // Roll through heading changes. A wing always leaves the
                // launch point moving forward and carries speed into turns.
                float roll=Mathf.Clamp(-Vector3.Dot(demand-Velocity,right)*3f,-32f,32f);
                var aim=demand.sqrMagnitude>.1f?Quaternion.LookRotation(demand)*Quaternion.Euler(0,0,roll):Pose;
                float throttle=Mathf.Clamp01(.64f+paceChange+.018f*(speed-Velocity.magnitude)+.007f*rise);
                FpvFlight.StepWing(ref Pose,ref rates,ref Velocity,ref Motor,aim,throttle,dt);
            }
            else
            {
                // Tilt the quad into its changing acceleration. It levels
                // naturally as the requested climb or turn settles.
                var push=(demand-Velocity)*2.1f+Velocity*(.068f+.0037f*Velocity.magnitude)-Physics.gravity;
                var up=push.sqrMagnitude>.01f?push.normalized:Vector3.up;
                // Near vertical, projecting the nose onto the rotor plane can
                // flip its direction in a frame. AI eases off instead, using
                // only the power along the available axis. Pilots remain free
                // to invert in the manual controls.
                if(up.y<.33f){up.y=.33f;up=up.normalized;}
                var look=Vector3.ProjectOnPlane(heading+right*(curve*1.4f),up);
                var aim=look.sqrMagnitude>.001f?Quaternion.LookRotation(look,up):Pose;
                FpvFlight.StepQuad(ref Pose,ref rates,ref Velocity,ref Motor,aim,Mathf.Clamp01(Vector3.Dot(push,up)/32f),dt);
            }
            // Preserve the original game's short-range contact behavior.
            float close=1f-Blend(32f,115f,distance);
            if(close>0f)Velocity=Vector3.Lerp(Velocity,Vector3.MoveTowards(previous,line,92f*dt),close);
        }
    }
}
