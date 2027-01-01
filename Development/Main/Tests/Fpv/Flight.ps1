#Requires -Version 7.0
# Exercises the game's actual pilot and response curves offline. Only the
# Unity math operations are substituted. In-game colliders, native contacts
# and replication are covered separately in FpvAiPeers and WingAiPeers.
$ErrorActionPreference='Stop'
$shim=@'
using System;
using System.Numerics;
using UnityEngine;
using Q=System.Numerics.Quaternion;
using V=System.Numerics.Vector3;
using Quaternion=UnityEngine.Quaternion;
using Vector3=UnityEngine.Vector3;
namespace UnityEngine
{
    static class Physics { public static Vector3 gravity=>new(0,-9.81f,0); }
    static class Mathf
    {
        public const float PI=MathF.PI,Deg2Rad=PI/180;
        public static float Sin(float v)=>MathF.Sin(v);
        public static float Exp(float v)=>MathF.Exp(v);
        public static float Min(float a,float b)=>Math.Min(a,b);
        public static float Abs(float x)=>Math.Abs(x);
        public static float Clamp(float x,float low,float high)=>Math.Clamp(x,low,high);
        public static float Clamp01(float x)=>Math.Clamp(x,0f,1f);
        public static float Lerp(float a,float b,float t)=>a+Clamp01(t)*(b-a);
        public static float InverseLerp(float a,float b,float x)=>a==b?0f:Clamp01((x-a)/(b-a));
        public static float SmoothStep(float a,float b,float t)=>Lerp(a,b,t*t*(3-2*t));
    }
    struct Quaternion
    {
        Q q;
        public float x=>q.X;
        public float y=>q.Y;
        public float z=>q.Z;
        public float w=>q.W;
        public Quaternion(Q r){q=r;}
        public Quaternion(float x,float y,float z,float w){q=new Q(x,y,z,w);}
        public Quaternion normalized=>new(Q.Normalize(q));
        public static Quaternion Inverse(Quaternion q)=>new(Q.Inverse(q.q));
        public static Quaternion identity=>new(Q.Identity);
        public static Quaternion AngleAxis(float a,Vector3 d)=>new(Q.CreateFromAxisAngle(d.normalized.v,a*Mathf.Deg2Rad));
        public static Quaternion Euler(float a,float b,float c)=>new(Q.CreateFromYawPitchRoll(b*Mathf.Deg2Rad,a*Mathf.Deg2Rad,c*Mathf.Deg2Rad));
        public static Quaternion LookRotation(Vector3 f)=>LookRotation(f,Vector3.up);
        public static Quaternion LookRotation(Vector3 f,Vector3 up)
        {
            var z=f.normalized;
            var x=Vector3.Cross(up,z).normalized;
            if(x.sqrMagnitude==0f)x=Vector3.Cross(Vector3.forward,z).normalized;
            var y=Vector3.Cross(z,x);
            return new(Q.CreateFromRotationMatrix(new Matrix4x4(
                x.x,x.y,x.z,0,y.x,y.y,y.z,0,z.x,z.y,z.z,0,0,0,0,1)));
        }
        public void ToAngleAxis(out float angle,out Vector3 axis)
        {
            var v=new Vector3(x,y,z);
            angle=2f*MathF.Atan2(v.magnitude,w)/Mathf.Deg2Rad;
            axis=v.normalized;
        }
        public static Quaternion operator*(Quaternion a, Quaternion b)=>new(a.q*b.q);
        public static Vector3 operator*(Quaternion q, Vector3 v)=>new(V.Transform(v.v,q.q));
    }
    struct Vector3
    {
        public V v;
        public float x {get=>v.X;set=>v.X=value;}
        public float y {get=>v.Y;set=>v.Y=value;}
        public float z {get=>v.Z;set=>v.Z=value;}
        public Vector3(V p){v=p;}
        public Vector3(float x,float y,float z){v=new V(x,y,z);}
        public static Vector3 zero=>default;
        public static Vector3 up=>new(0,1,0);
        public static Vector3 forward=>new(0,0,1);
        public float magnitude=>v.Length();
        public float sqrMagnitude=>v.LengthSquared();
        public Vector3 normalized=>magnitude>.00001f?this/magnitude:zero;
        public static float Dot(Vector3 a,Vector3 b)=>V.Dot(a.v,b.v);
        public static Vector3 Cross(Vector3 a,Vector3 b)=>new(V.Cross(a.v,b.v));
        public static Vector3 ProjectOnPlane(Vector3 a,Vector3 b)=>a-b*(Dot(a,b)/b.sqrMagnitude);
        public static Vector3 ClampMagnitude(Vector3 a,float d)=>a.sqrMagnitude>d*d?a.normalized*d:a;
        public static Vector3 MoveTowards(Vector3 a,Vector3 b,float d)=>a+ClampMagnitude(b-a,d);
        public static Vector3 Lerp(Vector3 a,Vector3 b,float t)=>new(V.Lerp(a.v,b.v,Mathf.Clamp01(t)));
        public static Vector3 operator+(Vector3 a,Vector3 b)=>new(a.v+b.v);
        public static Vector3 operator-(Vector3 a,Vector3 b)=>new(a.v-b.v);
        public static Vector3 operator*(Vector3 a,float t)=>new(a.v*t);
        public static Vector3 operator/(Vector3 a,float t)=>new(a.v/t);
    }
}
'@
$probe=@'
namespace NOInfantry.Squads
{
    public static class FlightProbe
    {
        static void Check(bool test,string reason){if(!test)throw new Exception(reason);}
        static float Route(bool wing,float range,float dt,uint seed,out float sway)
        {
            Vector3 at=new(0,2.4f,0);
            Vector3 goal=Quaternion.Euler(0,seed*83f,0)*Vector3.forward*range+Vector3.up;
            var pilot=new FpvPilot();
            pilot.Begin(wing,FpvPilot.Facing(wing,goal-at),seed);
            sway=0f;
            var side=Vector3.Cross(Vector3.up,goal).normalized;
            string label=$"{(wing?"wing":"quad")} {range} seed {seed} step {dt}";
            var last=at;
            for(float t=0;t<range/26f+8;t+=dt)
            {
                var motion=pilot.Move(at,goal,0,dt);
                var f=pilot.Pose*Vector3.forward;
                Check(Math.Abs(f.magnitude-1)<.001f&&motion.magnitude>0&&motion.magnitude<dt*85f,"Motion or attitude invalid "+label);
                Check((pilot.Pose*Vector3.up).y>.1f,"Unexpected AI inversion "+label);
                Check(pilot.Motor>=0&&pilot.Motor<=32,"Motor outside display range "+label);
                float fraction=Mathf.Clamp01(Vector3.Dot(goal-at,motion)/motion.sqrMagnitude);
                if((at+motion*fraction-goal).magnitude<.65f)return t+dt*fraction;
                last=at;
                at+=motion;
                if(t<6)sway=Vector3.Dot(at,side);
                Check(at.y>.2f,"Contact before objective "+label+" at "+at.v);
            }
            throw new Exception("Stalled "+label+" at "+last.v);
        }
        static void Controls()
        {
            var pose=Quaternion.identity;
            var v=Vector3.zero;
            var rate=Vector3.zero;
            float motor=0;
            for(int i=0;i<60;i++)FpvFlight.StepQuad(ref pose,ref rate,ref v,ref motor,pose,1,1f/60);
            Check(v.y>9&&motor>24,"Quad lost upward response");
            for(int i=0;i<60;i++)FpvFlight.StepQuad(ref pose,ref rate,ref v,ref motor,pose,-1,1f/60);
            Check(v.y<0&&motor<0,"Quad lost reverse power");
            v=FpvFlight.WingLaunch(pose);
            motor=12;
            for(int i=0;i<240;i++)FpvFlight.StepWing(ref pose,ref rate,ref v,ref motor,pose,1,1f/60);
            Check(v.z>45&&Math.Abs(v.y)<.2f,"Wing did not accelerate level");
            float top=v.z;
            for(int i=0;i<120;i++)FpvFlight.StepWing(ref pose,ref rate,ref v,ref motor,pose,-1,1f/60);
            Check(v.z>0&&v.z<top&&motor>=0&&motor<.01f,"Wing failed to glide on cutoff");
        }
        public static string Run()
        {
            int count=0;
            float worst=0;
            Controls();
            foreach(var wing in new[]{false,true})
            {
                float min=float.MaxValue,max=float.MinValue;
                foreach(float range in new[]{65,120,300,800,1350,7000})
                foreach(uint seed in new uint[]{1,8,17,25,33,1245})
                {
                    float time=0;
                    foreach(var dt in new[]{1f/60,1f/20,1f/144,.2f})
                    {
                        var result=Route(wing,range,dt,seed,out var sway);
                        if(time==0)time=result;
                        if(range==800){min=Math.Min(min,sway);max=Math.Max(max,sway);}
                        worst=Math.Max(worst,Math.Abs(result-time)/time);
                        count++;
                    }
                }
                Check(max-min>1,"Flight variants did not diverge");
            }
            Check(worst<.06f,"Timing divergence "+worst);
            return $"{count} routes passed, worst frame-rate drift {worst:P2}. Manual power, cutoff, pose, speed, seeded variety and retirement approach checked.";
        }
    }
}
'@
$flight=(Get-Content -Raw -LiteralPath "$PSScriptRoot/../../Core/FpvFlight.cs").Replace("using UnityEngine;","")
$pilot=(Get-Content -Raw -LiteralPath "$PSScriptRoot/../../Core/FpvPilot.cs").Replace("using UnityEngine;","")
Add-Type -TypeDefinition ($shim+$flight+$pilot+$probe)
[NOInfantry.Squads.FlightProbe]::Run()
