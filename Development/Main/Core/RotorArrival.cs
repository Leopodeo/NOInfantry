using UnityEngine;

namespace NOInfantry.Squads
{
    // AI ground and rope approaches. Speeds are m/s, distances relative to
    // the accepted site. The native pilot still owns attitude and lift.
    internal readonly struct RotorArrival
    {
        private readonly float cruise,braking,glide,maxSink,wheelHeight;
        private readonly float intake,extraBrake;
        private const float Turn=1.27f;
        internal bool Enabled=>cruise>0f;

        internal RotorArrival(bool light,float maxSpeed,bool protectedLeg,float groundOffset)
        {
            // Hold a fast level run until the braking envelope. Accelerating
            // past it makes the subsequent pitch-up gain height even at idle.
            cruise=Mathf.Clamp(maxSpeed*.89f,36f,protectedLeg?47f:light?70f:58f);
            braking=light?3.03f:2.72f;
            extraBrake=light?1.32f:.35f;
            intake=protectedLeg?1200f:light?1780f:1520f;
            glide=light?6.8f:5.5f;
            maxSink=light?11.2f:8.5f;
            wheelHeight=Mathf.Clamp(groundOffset,1.8f,8f);
        }

        // Invert the cruise + constant braking time law. A high entry needs
        // more descent room, a fast one more stopping room. Neither requires
        // slowing all the way down to the stock sqrt(range) hover speed.
        internal float Entry(float speed,float height,float end)
        {
            float seconds=Mathf.Max(0f,height-end)/glide+6f;
            float peak=Mathf.Min(cruise,braking*seconds);
            float descent=peak*(seconds-.5f*peak/braking);
            // Include the transition from forward flight. An inbound above
            // the cruise cap needs extra space to unload the propulsor.
            float stop=speed*(2.6f+.5f*speed/braking)+6f*Mathf.Max(0f,speed-cruise);
            // Enter before the cruise-to-hover handoff becomes a single
            // large pitch-up. This is separate from the terminal flare.
            if(cruise>=65f)
                stop=Mathf.Max(stop,Mathf.Lerp(intake,3240f,Mathf.InverseLerp(71f,89f,speed)));
            return Mathf.Max(stop,Mathf.Clamp(descent+220f,intake,2800f));
        }

        internal float Clearance(float range,float speed,float height,float end)
        {
            // Fly a descending leg before the flare. A short continuous
            // slope brings the nose to the hover plane as the aircraft slows.
            float path=Mathf.Min(height,end+range*(end<0f?.064f:.052f));
            float energy=speed*speed-2.45f*braking*range;
            float guard=Mathf.Max(Mathf.InverseLerp(6f,118f,range),Mathf.InverseLerp(4f,30f,speed));
            guard=Mathf.Max(guard,Mathf.InverseLerp(12f,95f,energy));
            if(end<0f)
            {
                // A tall airframe touches down higher above the surface.
                // Keep its wheels clear until sideways drift is arrested.
                float moving=Mathf.Max(Mathf.InverseLerp(.7f,2.45f,speed),Mathf.InverseLerp(2f,7f,range));
                path=Mathf.Max(path,Mathf.Lerp(end,wheelHeight+1.9f,moving));
            }
            return Mathf.Max(path,Mathf.Lerp(end,Mathf.Max(22f,end),guard));
        }

        internal float Speed(float range,float speed,float heightToLose,float excess,float ground,bool direct=false,float flare=0f)
        {
            // Reserve the extra braking authority for a surveyed final.
            float blend=direct?Mathf.InverseLerp(490f,175f,range):0f;
            float decel=braking+blend*(extraBrake+flare);
            float lag=Mathf.Lerp(1.14f,.94f,blend)*decel;
            float limit=cruise;
            if(cruise>=65f&&range>1270f&&speed>cruise)
            {
                // Coast down along a 1.65 m/s² speed envelope. Never
                // accelerate back to cruise while shedding excess energy.
                limit=Mathf.Min(speed,Mathf.Sqrt(cruise*cruise+3.3f*(range-1270f)));
            }
            float demand=Mathf.Min(limit,Mathf.Sqrt(2f*decel*range+lag*lag)-lag);
            // Bleed off extra altitude on the way in, without pausing over
            // a ridge. Reserve the last few seconds for the hover capture.
            float seconds=Mathf.Max(0f,heightToLose-12f)/(maxSink*.84f)+
                Mathf.Clamp(heightToLose,0f,12f)/4.3f;
            float late=Mathf.InverseLerp(10f,40f,excess);
            float pace=Mathf.Lerp(2.35f,1.3f,late)*range/Mathf.Max(1f,seconds);
            float shelf=Mathf.Min(12f,range*.62f)*Mathf.InverseLerp(5f,35f,ground);
            float brake=Mathf.InverseLerp(5f+1.79f*decel*range,24f+2.18f*decel*range,speed*speed);
            return Mathf.Min(demand,Mathf.Max(shelf,pace))*(1f-brake);
        }

        internal float TrackHeight(float command,float target,float above,float available,
            float speed,float verticalSpeed,float dt)
        {
            // Clearance sets the recovery margin even in a slow vertical
            // approach. A late stop high above a clear site can still descend.
            available-=Mathf.Max(0f,wheelHeight-2f);
            float fast=Mathf.Lerp(.54f,1f,Mathf.InverseLerp(8f,27f,speed));
            float sink=Mathf.Lerp(.75f,4.2f,Mathf.InverseLerp(2f,11f,available))+
                (maxSink-4.2f)*fast*Mathf.InverseLerp(11f,40f,available);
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
        internal static float Bend(float range,float hookRange,float side,float slip,bool tight=false)
        {
            float fraction=hookRange>0f?Mathf.Clamp01(range/hookRange):0f;
            float u=1f-fraction;
            // Correct transverse drift to unwind the bank on final.
            return side*((tight?1.98f:Turn)*2f)*fraction*u-Mathf.Clamp(2.4f*slip/Mathf.Max(11f,range),-.72f,.72f);
        }

        internal static float HookAngle(float fraction,bool tight=false)
        {
            float u=1f-fraction;
            return (tight?1.98f:Turn)*u*u;
        }
    }
}
