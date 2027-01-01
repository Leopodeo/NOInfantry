using UnityEngine;

namespace NOInfantry.Squads
{
    // Shared by the stock AI and the optional BattleSpace pilot. These are
    // game-space response curves. This code never moves a Transform or owns
    // game time, collision checks, payloads, inventory or a network object.
    internal static class FpvFlight
    {
        internal static Vector3 WingLaunch(Quaternion attitude)=>attitude*Vector3.forward*24f;

        static void Orient(ref Quaternion pose,ref Vector3 rate,Quaternion aim,float dt,
            float gain,float limit,float response)
        {
            var error=Quaternion.Inverse(pose)*aim;
            if(error.w<0)error=new Quaternion(-error.x,-error.y,-error.z,-error.w);
            error.ToAngleAxis(out float angle,out var axis);
            var target=angle>.001f?Vector3.ClampMagnitude(axis*(angle*gain),limit):Vector3.zero;
            rate=Vector3.MoveTowards(rate,target,response*dt);
            float speed=rate.magnitude;
            if(speed>.001f)pose=(pose*Quaternion.AngleAxis(speed*dt,rate/speed)).normalized;
        }

        internal static void StepQuad(ref Quaternion attitude,ref Vector3 angularVelocity,
            ref Vector3 velocity,ref float motor,Quaternion aim,float throttle,float dt)
        {
            if(dt<=0f)return;
            Orient(ref attitude,ref angularVelocity,aim,dt,19f,420f,5600f);
            QuadForces(attitude,ref velocity,ref motor,throttle,dt);
        }

        internal static void QuadForces(Quaternion attitude,ref Vector3 velocity,ref float motor,float throttle,float dt)
        {
            float demand=Mathf.Clamp(throttle,-1f,1f)*(throttle<0?22f:32f);
            bool slowing=Mathf.Abs(demand)<Mathf.Abs(motor)||demand*motor<0;
            motor=Mathf.Lerp(motor,demand,1f-Mathf.Exp(-dt*(slowing?14f:7.8f)));
            // Rotating the quad carries its thrust axis with it. With zero
            // power there is still drag and gravity, but no hover assistance.
            var body=Quaternion.Inverse(attitude)*velocity;
            var drag=body*(.068f+.0037f*body.magnitude);
            drag.y+=.004f*body.y*Mathf.Abs(body.y);
            velocity+=(Physics.gravity+attitude*(Vector3.up*motor-drag))*dt;
        }

        internal static void StepWing(ref Quaternion attitude,ref Vector3 angularVelocity,
            ref Vector3 velocity,ref float motor,Quaternion aim,float throttle,float dt)
        {
            if(dt<=0f)return;
            // The wing trades some of its control response for momentum.
            // Pulling back the throttle lets it glide, never fly backwards.
            float airspeed=Vector3.Dot(velocity,attitude*Vector3.forward);
            float steering=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(3f,24f,airspeed));
            Orient(ref attitude,ref angularVelocity,aim,dt,8.5f,75f+140f*steering,370f+1080f*steering);
            WingForces(attitude,ref velocity,ref motor,throttle,dt);
        }

        internal static void WingForces(Quaternion attitude,ref Vector3 velocity,ref float motor,float throttle,float dt)
        {
            float demand=Mathf.Clamp01(throttle)*32f;
            motor=Mathf.Lerp(motor,demand,1f-Mathf.Exp(-dt*(demand<motor?5.8f:3.9f)));
            var body=Quaternion.Inverse(attitude)*velocity;
            float lift=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(7f,23f,body.z));
            float slip=.28f+2.35f*lift;
            var force=new Vector3(-body.x*slip,-body.y*slip-Physics.gravity.y*lift,motor*.8f);
            // Total speed contributes to drag, even when diving or sliding.
            force-=body*(.035f+.0049f*body.magnitude);
            velocity+=(Physics.gravity+attitude*force)*dt;
        }
    }
}
