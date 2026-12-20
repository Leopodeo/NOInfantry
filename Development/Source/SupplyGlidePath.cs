using System;
using System.Collections.Generic;
using NuclearOption.SavedMission;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Both peers integrate the same profile from three global points and the
    // release speed. Terrain is checked by the host, independent of the profile.
    internal readonly struct SupplyGlidePath
    {
        internal const float ClearanceSeconds=.97f;
        private const float Step=.1f;
        private const float ChuteHeight=35f;
        private const float ChuteSink=5.1f;
        private const float FuelSeconds=55f;
        private const int CurveSegments=64;
        private readonly Vector3[] curve;
        private readonly float[] distances;
        private readonly Vector2[] glide;
        private readonly float distance, brakeStart, chuteVy, chuteStartHeight, chuteEndHeight;
        internal readonly GlobalPosition Start,Bend,Land;
        internal readonly float ReleaseSpeed,Seconds,Terminal,OpeningSeconds,JetTime;
        internal bool Valid=>Seconds>0f;
        internal static float ClearanceDistance(float speed)=>5f+speed*.61f;

        internal SupplyGlidePath(GlobalPosition start,GlobalPosition bend,GlobalPosition land,float releaseSpeed)
        {
            this=default;
            Start=start;
            Bend=bend;
            Land=land;
            ReleaseSpeed=releaseSpeed;
            var handle=Vector3.ProjectOnPlane(bend-start,Vector3.up);
            var finish=Vector3.ProjectOnPlane(land-start,Vector3.up);
            curve=new Vector3[CurveSegments+1];
            distances=new float[curve.Length];
            for(int i=1;i<curve.Length;i++)
            {
                float t=i/(float)CurveSegments;
                curve[i]=2f*t*(1f-t)*handle+t*t*finish;
                distances[i]=distances[i-1]+Vector3.Distance(curve[i-1],curve[i]);
            }
            distance=distances[CurveSegments];
            float deck=land.y-start.y+.86f;
            float traveled=0f,height=0f,speed=releaseSpeed,vertical=0f;
            var samples=new List<Vector2>(512){Vector2.zero};
            for(int i=1;i<3400;i++)
            {
                float time=(i-1)*Step;
                float remaining=distance-traveled;
                float brakeRange=speed*1.45f;
                if(time>ClearanceSeconds&&speed>3f&&remaining<=brakeRange+.45f)
                {
                    if(remaining<.7f||height-deck<12f)break;
                    Terminal=time;
                    OpeningSeconds=2f*remaining/speed;
                    brakeStart=traveled;
                    chuteVy=vertical;
                    chuteStartHeight=height;
                    chuteEndHeight=height+.5f*(vertical-ChuteSink)*OpeningSeconds;
                    if(chuteEndHeight<=deck+1.5f)break;
                    Seconds=Terminal+OpeningSeconds+(chuteEndHeight-deck)/ChuteSink;
                    if(Seconds>355f){Seconds=0f;break;}
                    JetTime=Mathf.Min(Terminal,FuelSeconds);
                    glide=samples.ToArray();
                    return;
                }

                float pitch=Mathf.Atan2(-vertical,Mathf.Max(6f,speed));
                float throttle=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.6f,3.8f,time))*
                    (1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(FuelSeconds-3f,FuelSeconds,time)));
                float drag=speed*(.014f+speed*.0004f);
                float forwardAcceleration=(4.9f*throttle+9.81f*Mathf.Sin(pitch)-drag)*Mathf.Cos(pitch);
                float nextSpeed=Mathf.Max(0f,speed+forwardAcceleration*Step);

                float slope=Mathf.Clamp((height-deck-ChuteHeight)/Mathf.Max(speed*.8f,remaining-brakeRange),0f,1.3f);
                float desiredVertical=-nextSpeed*slope;
                float nextVertical=time<ClearanceSeconds?vertical-7.7f*Step:
                    Mathf.MoveTowards(vertical,desiredVertical,(desiredVertical<vertical?6.0f:8.5f)*Step);
                traveled+=.5f*(speed+nextSpeed)*Step;
                height+=.5f*(vertical+nextVertical)*Step;
                speed=nextSpeed;
                vertical=nextVertical;
                if(traveled>=distance||height-deck<=8f)break;
                samples.Add(new Vector2(traveled,height));
            }
        }

        private Vector3 Horizontal(float traveled)
        {
            int upper=Array.BinarySearch(distances,traveled);
            if(upper>=0)return curve[upper];
            upper=~upper;
            if(upper<=0)return curve[0];
            if(upper>=curve.Length)return curve[CurveSegments];
            float fraction=Mathf.InverseLerp(distances[upper-1],distances[upper],traveled);
            return Vector3.LerpUnclamped(curve[upper-1],curve[upper],fraction);
        }

        internal Vector3 Position(float age)
        {
            var origin=Start.ToLocalPosition();
            if(!Valid)return origin;
            float seconds=Mathf.Clamp01(age)*Seconds;
            if(seconds<Terminal)
            {
                float index=seconds/Step;
                int low=Mathf.Min(glide.Length-1,(int)index);
                var sample=Vector2.LerpUnclamped(glide[low],glide[Mathf.Min(low+1,glide.Length-1)],index-low);
                return origin+Horizontal(sample.x)+Vector3.up*sample.y;
            }
            float falling=seconds-Terminal;
            if(falling<OpeningSeconds)
            {
                float t=falling/OpeningSeconds;
                // Integrate a forward speed that eases from its actual entry
                // speed to zero. The deployment distance ends at the LZ.
                float eased=t+t-t*t*t*(2f-t);
                float height=chuteStartHeight+chuteVy*falling+
                    (-ChuteSink-chuteVy)*OpeningSeconds*t*t*t*(1f-.5f*t);
                return origin+Horizontal(Mathf.LerpUnclamped(brakeStart,distance,eased))+Vector3.up*height;
            }
            float h=Mathf.Max(Land.y-Start.y+.86f,chuteEndHeight-(falling-OpeningSeconds)*ChuteSink);
            return origin+curve[CurveSegments]+Vector3.up*h;
        }
    }
}
