using UnityEngine;

namespace NOInfantry.Squads
{
    // Shared aircraft-independent exit geometry for ground dismount and airdrop.
    // Every offset is derived from stable identifiers once, never from per-frame Random.
    // The small centerline change is intentionally independent of user/client settings
    // so a remote client can reconstruct a ground dismount with protocol 12.
    internal static class ExitFlow
    {
        private static uint Mix(uint value)
        {
            value^=value>>16;value*=0x7feb352du;
            value^=value>>15;value*=0x846ca68bu;
            return value^(value>>16);
        }
        internal static float GroundOffset(uint squadId,uint batchId,int member,float maxVariation,float rampClearance)
        {
            // Stable for the entire aircraft-wide unload. Zero really means no
            // variation. Never push boots outside the actual ramp half-width.
            float available=Mathf.Max(0f,Mathf.Min(maxVariation,rampClearance));
            uint hash=Mix(squadId*33u+batchId*17u+(uint)(member+1)*0x9e3779b9u);
            float magnitude=available*(.5f+(hash%1001u)/1000f*.5f);
            return ((member+(int)(squadId&1))&1)==0?-magnitude:magnitude;
        }
        // Server-side seed changes once per deployment, not per update.
        // Hashing is deterministic for this entire drop and requires no Unity Random state.
        internal static float AirOffset(uint dropSeed,int member,float maximum)
        {
            uint hash=Mix(dropSeed*71u+(uint)(member+1)*0x9e3779b9u);
            return ((hash&1u)==0?-1f:1f)*maximum*(.45f+((hash>>4)%1001u)/1000f*.55f);
        }
        internal static float AirForwardKick(uint dropSeed,int member)
        {
            // Small initial forward-speed variation gives staggered trajectories
            // even when the transport is hovering. Applied only ONCE at release.
            uint hash=Mix(dropSeed*19u+(uint)(member+1)*0x27d4eb2du);
            return (((hash%2001u)/1000f)-1f)*.30f;
        }
        internal static float AirWaveShift(uint dropSeed,int wave,float maximum)
        {
            uint hash=Mix(dropSeed*43u+(uint)(wave+1)*0x85ebca6bu);
            return (((hash%2001u)/1000f)-1f)*maximum;
        }
        internal static float AirPartnerDelay(uint dropSeed,int wave,float baseDelay)
        {
            uint hash=Mix(dropSeed*101u+(uint)(wave+1)*0xc2b2ae35u);
            // +/- 15% of the chosen offset, always noticeably non-simultaneous.
            return baseDelay*(.85f+(hash%1001u)/1000f*.30f);
        }
        private static float Smooth(float t)
        {t=Mathf.Clamp01(t);return t*t*(3f-2f*t);}
        private static Vector3 RampRight(Vector3 entry,Vector3 exit)
        {
            Vector3 travel=exit-entry;travel.y=0;
            // Aftward travel (-carrier forward) must map a positive lateral
            // offset to aircraft RIGHT (+carrier right). The previous cross
            // product was reversed, swapping guard lanes at the ramp.
            return travel.sqrMagnitude>.0001f?Vector3.Cross(travel.normalized,Vector3.up):Vector3.right;
        }
        internal static Vector3 RampPoint(Vector3 entry,Vector3 exit,float distance,Vector3 exitOffset,out Vector3 direction)
        {
            float length=Mathf.Max(.001f,Vector3.Distance(entry,exit));
            float t=Mathf.Clamp01(distance/length);
            Vector3 travel=exit-entry;
            var position=Vector3.Lerp(entry,exit,t)+exitOffset*Smooth(t);
            // The facing follows the actual curved route, not the old centerline.
            direction=travel+exitOffset*(6f*t*(1f-t));
            if(direction.sqrMagnitude>.0001f)direction.Normalize();
            return position;
        }
        private static Vector3 GroundPosition(Vector3 entry,Vector3 exit,Vector3 stepOff,Vector3 destination,float distance,float offset,bool startInLane)
        {
            float ramp=Vector3.Distance(entry,exit),step=Vector3.Distance(exit,stepOff),last=Vector3.Distance(stepOff,destination);
            float s=Mathf.Max(0,distance);
            Vector3 axis=RampRight(entry,exit);
            if(s<ramp)
            {
                if(startInLane)return Vector3.Lerp(entry,exit,Mathf.Clamp01(s/Mathf.Max(.001f,ramp)))+axis*offset;
                return RampPoint(entry,exit,s,axis*offset,out _);
            }
            if(s<ramp+step)
            {
                float t=Mathf.Clamp01((s-ramp)/Mathf.Max(.001f,step));
                return Vector3.Lerp(exit,stepOff,t)+axis*offset*Mathf.Lerp(1f,1.8f,Smooth(t));
            }
            float tail=Mathf.Clamp01((s-ramp-step)/Mathf.Max(.001f,last));
            return Vector3.Lerp(stepOff,destination,tail)+axis*offset*1.8f*(1f-Smooth(tail));
        }
        internal static Vector3 GroundPoint(Vector3 entry,Vector3 exit,Vector3 stepOff,Vector3 destination,float distance,float signedOffset,out Vector3 direction,bool startInLane=false)
        {
            float total=Vector3.Distance(entry,exit)+Vector3.Distance(exit,stepOff)+Vector3.Distance(stepOff,destination);
            float d=Mathf.Clamp(distance,0,total);
            Vector3 point=GroundPosition(entry,exit,stepOff,destination,d,signedOffset,startInLane);
            // Finite-difference tangent is continuous through the exit/step-off
            // transitions, including the part of the path where it fans outward.
            var before=GroundPosition(entry,exit,stepOff,destination,Mathf.Max(0,d-.04f),signedOffset,startInLane);
            var after=GroundPosition(entry,exit,stepOff,destination,Mathf.Min(total,d+.04f),signedOffset,startInLane);
            direction=after-before;
            if(direction.sqrMagnitude>.0001f)direction.Normalize();
            else direction=(destination-stepOff).normalized;
            return point;
        }
    }
}
