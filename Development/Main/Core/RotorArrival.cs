using UnityEngine;

namespace NOInfantry.Squads
{
    // AI ground and rope approaches. Speeds are m/s, distances relative to
    // the accepted site. The native pilot still owns attitude and lift.
    internal readonly struct RotorArrival
    {
        private readonly float cruise,braking,glide,maxSink,wheelHeight;
        private const float Ease=7f;
        internal bool Enabled=>cruise>0f;

        internal RotorArrival(bool light,float maxSpeed,bool protectedLeg,float groundOffset)
        {
            // Hold a fast level run until the braking envelope. Accelerating
            // past it makes the subsequent pitch-up gain height even at idle.
            cruise=Mathf.Clamp(maxSpeed*.83f,36f,protectedLeg?45f:light?55f:54f);
            braking=light?2.75f:2.45f;
            glide=light?4.5f:4.3f;
            maxSink=light?7.25f:6.25f;
            wheelHeight=Mathf.Clamp(groundOffset,1.8f,8f);
        }

        // Invert the cruise + constant braking time law. A high entry needs
        // more descent room, a fast one more stopping room. Neither requires
        // slowing all the way down to the stock sqrt(range) hover speed.
        internal float Entry(float speed,float height,float end)
        {
            float seconds=Mathf.Max(0f,height-end)/glide+Ease;
            float peak=Mathf.Min(cruise,braking*seconds);
            float descent=peak*(seconds-.5f*peak/braking);
            float stop=speed*(1.6f+.5f*speed/braking);
            return Mathf.Max(stop,Mathf.Clamp(descent+85f,840f,2200f));
        }

        internal float Clearance(float range,float speed,float height,float end)
        {
            float t=range<=cruise*cruise/(2f*braking)?Mathf.Sqrt(2f*range/braking):
                range/cruise+.5f*cruise/braking;
            float span=Mathf.Max(Ease+1f,(height-end)/glide+Ease);
            t=Mathf.Min(span,t);
            float rest=span-t;
            float area=t<Ease?t*t/(2f*Ease):
                rest<Ease?span-Ease-rest*rest/(2f*Ease):t-.5f*Ease;
            float path=Mathf.Lerp(end,height,area/(span-Ease));
            // Hold the original overflight clearance when we cannot stop
            // short. On a controlled final we can flare as we decelerate.
            float guard=Mathf.Max(Mathf.InverseLerp(6f,85f,range),Mathf.InverseLerp(3.2f,22f,speed));
            guard=Mathf.Max(guard,Mathf.InverseLerp(9f,81f,speed*speed-6f*range));
            if(end<0f)
            {
                // A tall airframe touches down higher above the surface.
                // Keep its wheels clear until sideways drift is arrested.
                float moving=Mathf.Max(Mathf.InverseLerp(.7f,2.45f,speed),Mathf.InverseLerp(2f,7f,range));
                path=Mathf.Max(path,Mathf.Lerp(end,wheelHeight+1.9f,moving));
            }
            return Mathf.Max(path,Mathf.Lerp(end,Mathf.Max(22f,end),guard));
        }

        internal float Speed(float range,float speed,float heightToLose,float excess,float ground)
        {
            float lag=1.6f*braking;
            float demand=Mathf.Min(cruise,Mathf.Sqrt(2f*braking*range+lag*lag)-lag);
            // A ridge or a late diversion can leave too much height. Account
            // for the slower last 23 m and keep moving off elevated shelves.
            float seconds=Mathf.Max(0f,heightToLose-23f)/maxSink+
                Mathf.Clamp(heightToLose,0f,23f)/3.4f+1.6f*Mathf.InverseLerp(0f,14f,heightToLose);
            float late=Mathf.InverseLerp(6f,30f,excess)*(1f-Mathf.InverseLerp(180f,750f,range));
            float pace=Mathf.Lerp(2f,1.08f,late)*range/Mathf.Max(1f,seconds);
            float shelf=Mathf.Min(8f,range*.4f)*Mathf.InverseLerp(5f,35f,ground);
            // A loaded or turning helicopter may lag the intended schedule.
            // Use measured kinetic energy to reserve room for the flare.
            float brake=Mathf.InverseLerp(4f+4.25f*range,18f+5.55f*range,speed*speed);
            return Mathf.Min(demand,Mathf.Max(shelf,pace))*(1f-brake);
        }

        internal float TrackHeight(float command,float target,float above,float available,
            float speed,float verticalSpeed,float dt)
        {
            // Keep the faster descent in translational flight with a clear
            // escape margin. Below that, taper to the original landing sink.
            available-=Mathf.Max(0f,wheelHeight-2f);
            float fast=Mathf.InverseLerp(15f,26f,speed)*Mathf.InverseLerp(16f,38f,available);
            float sink=Mathf.Lerp(.75f,3.55f,Mathf.InverseLerp(2f,14f,available))+
                .4f*Mathf.InverseLerp(15f,25f,available)+(maxSink-3.95f)*fast;
            float recovery=Mathf.Clamp(-verticalSpeed-sink-.1f,0f,7f);
            command=Mathf.MoveTowards(command,target,(target>command?14f:maxSink+1f)*dt);
            return Mathf.Max(command,above-sink+recovery);
        }

        // Autopilot.Hover clamps both height and vertical velocity feedback
        // at -4. Restore only the missing difference outside that range. No
        // extra down collective on a slow approach or in the landing flare.
        internal static float CollectiveTrim(float heightError,float verticalSpeed)
        {
            float missing=Mathf.Min(0f,heightError+4f)-Mathf.Min(0f,verticalSpeed+4f);
            return Mathf.Clamp(.22f*missing,-.35f,.30f);
        }

        // The native attitude and nacelle/propulsor controller must stay
        // active. Reconstruct only Hover's pre-filter collective from its
        // own per-airframe neutral and preserve its normal output limits.
        internal static float Collective(float neutral,float heightError,float verticalSpeed)
        {
            float raw=Mathf.Clamp01(neutral+Mathf.Clamp(.25f*heightError,-1f,1f)-
                Mathf.Clamp(.25f*verticalSpeed,-1f,.5f));
            return Mathf.Clamp01(raw+CollectiveTrim(heightError,verticalSpeed));
        }

        // Tangential / radial speed. Its integral over log(range) gives
        // the angle swept around the LZ, used by the clearance survey.
        internal static float Bend(float range,float hookRange,float side,float slip)
        {
            float fraction=hookRange>0f?Mathf.Clamp01(range/hookRange):0f;
            float u=1f-fraction;
            // Correct transverse drift to unwind the bank on final.
            return side*4.5f*fraction*u*u*u-Mathf.Clamp(.95f*slip/Mathf.Max(12f,range),-.45f,.45f);
        }

        internal static float HookAngle(float fraction)
        {
            float u=1f-fraction;
            return 1.125f*u*u*u*u;
        }
    }
}
