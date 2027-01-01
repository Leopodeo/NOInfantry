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
        float age,phase,pace,heightBias;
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
            phase=(id%37u)*(2f*Mathf.PI/37f);
            pace=.9f+.014f*(id%16u);
            heightBias=(int)(id%11u)-5;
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
            float time=age*pace;
            float curve=ease*(Mathf.Sin(time*.82f+phase)*.078f+Mathf.Sin(time*1.52f+phase*2f)*.037f);
            float bob=ease*(heightBias+3.1f*Mathf.Sin(time*.73f+phase));
            float climb=ground+Mathf.Min(wing?62f:42f,distance*.32f)+bob-at.y;
            float rise=Mathf.Clamp(climb*.9f,-19f,wing?17f:23f);
            float speed=wing?54f:46f;
            float forward=wing?speed:Mathf.Lerp(5f,speed,Blend(.4f,2.1f,age));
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
                float throttle=Mathf.Clamp01(.64f+.018f*(speed-Velocity.magnitude)+.007f*rise);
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
