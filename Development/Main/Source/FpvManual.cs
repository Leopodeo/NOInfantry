using UnityEngine;

namespace NOInfantry.Squads
{
    // Game-space manual flight model. A device requests local angular velocity,
    // never an attitude or a position. Every disturbance goes through the body,
    // including the tilt of the thrust vector. The camera has no separate shake.
    internal static class FpvManual
    {
        internal static Quaternion AtTime(Quaternion pose,Vector3 omega,float seconds)
        {
            if(seconds<=0||omega.sqrMagnitude<.000001f)return pose;
            float rate=omega.magnitude;
            return (pose*Quaternion.AngleAxis(rate*seconds,omega/rate)).normalized;
        }

        internal static void Step(bool wing,uint flightId,float age,ref Quaternion pose,
            ref Vector3 omega,ref Vector3 velocity,ref float motor,Vector3 command,float power,float dt)
        {
            if(dt<=0)return;
            var inverse=Quaternion.Inverse(pose);
            var flow=inverse*velocity;
            float speed=flow.magnitude;
            // Phase is reproducible when correcting a predicted flight. Avoid
            // sampling wall time, a shared random generator or any camera data.
            float t=age+(flightId%307)*.739f;
            float gust=Mathf.Sin(t*1.74f+.54f*Mathf.Sin(t*.71f));
            float eddy=Mathf.Sin(t*3.13f+1.6f)+.41f*Mathf.Sin(t*6.67f);
            float scale=.48f+.6f*Mathf.Clamp01(speed/32f);
            float response;
            if(wing)
            {
                float airflow=Mathf.InverseLerp(6,24,flow.z);
                float turn=-(pose*Vector3.right).y*airflow*32;
                command=command*(.39f+.61f*airflow)+inverse*Vector3.up*turn;
                command+=new Vector3(.69f*gust-.08f*flow.y,.31f*flow.x,1.08f*eddy)*scale;
                response=6.9f+6.6f*airflow;
            }
            else
            {
                float load=Mathf.Clamp01(Mathf.Abs(motor)/32f);
                float change=power-motor/(motor<0?22f:32f);
                float yaw=Mathf.Clamp(omega.y/125f,-1,1);
                // Changing throttle, sideslip and counter-torque during yaw
                // disturb pitch and bank. Releasing yaw does not undo the turn.
                float pitch=scale*(2.1f*gust+.59f*eddy)+yaw*(1.9f+.075f*flow.x)+2.3f*change;
                float roll=scale*(1.68f*eddy-.53f*gust)-yaw*(2.6f+.062f*flow.z)-1.4f*change;
                command+=new Vector3(pitch,.45f*gust+.78f*eddy+change,roll);
                response=14f+10f*load;
            }
            // Exact response of the rate damper over this tick. Integrate the
            // turn under the curve to avoid changing sensitivity with frame rate.
            float blend=1f-Mathf.Exp(-response*dt);
            var turnVector=command*dt+(omega-command)*(blend/response);
            omega+=(command-omega)*blend;
            float angle=turnVector.magnitude;
            if(angle>.000001f)pose=(pose*Quaternion.AngleAxis(angle,turnVector/angle)).normalized;
            if(wing)FpvFlight.WingForces(pose,ref velocity,ref motor,power,dt);
            else FpvFlight.QuadForces(pose,ref velocity,ref motor,power,dt);
            velocity+=new Vector3(.57f*gust,.20f*eddy,.23f*(eddy-gust))*(dt*scale);
        }
    }
}
