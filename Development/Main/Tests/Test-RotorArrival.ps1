# Run in PowerShell 7. Uses the production guidance and a simple lagged
# hover model. This checks relative timing, not Unity airframe performance.
$ErrorActionPreference='Stop'
$core=Join-Path $PSScriptRoot '../Core'
$profile=Get-Content -LiteralPath "$core/RotorArrival.cs" -Raw
$policy=Get-Content -LiteralPath "$core/AITransportApproach.cs" -Raw
$begin=$policy.IndexOf('private const float ArrivalEase')
$finish=$policy.IndexOf('internal static bool LightRotor(')
if($begin -lt 0 -or $finish -le $begin){throw 'Missing straight approach or hover inverse'}
$source='using System; using System.Numerics; using static System.MathF;'+$profile+@'
namespace UnityEngine
{
    static class Mathf
    {
        public static float Min(float a,float b)=>MathF.Min(a,b);
        public static float Max(float a,float b)=>MathF.Max(a,b);
        public static float Sqrt(float n)=>MathF.Sqrt(n);
        public static float Abs(float n)=>MathF.Abs(n);
        public static float Sign(float n)=>n<0?-1f:1f;
        public static float Clamp(float n,float a,float b)=>Math.Clamp(n,a,b);
        public static float Clamp01(float n)=>Clamp(n,0,1);
        public static float InverseLerp(float a,float b,float n)=>Clamp01((n-a)/(b-a));
        public static float Lerp(float a,float b,float t)=>a+(b-a)*Clamp01(t);
        public static float MoveTowards(float a,float b,float d)=>a+Clamp(b-a,-d,d);
    }
}
namespace NOInfantry.Squads
{
    public static class RotorChecks
    {
'@+$policy.Substring($begin,$finish-$begin)+@'
        static void Check(bool ok,string message)
        {
            if(!ok)throw new InvalidOperationException(message);
        }
        static Vector2 Limit(Vector2 v,float max)=>v.Length()>max?Vector2.Normalize(v)*max:v;
        static float NativeAxis(float d,float v,ref float offset)
        {
            float prior=offset;
            offset=ArrivalOffset(d,prior,v,.02f);
            float achieved=1.5f*Mathf.Sign(d+offset)*Sqrt(Abs(d+offset))+(offset-prior)/.02f;
            Check(Abs(achieved-v)<.04f,"Discontinuous hover demand");
            return achieved;
        }

        static float Flight(string name,bool light,int side,bool previous=false,bool rope=false,float mass=1f,bool assisted=true)
        {
            float contact=light?2.2f:4.7f;
            var profile=new RotorArrival(light,90f,false,rope?0:contact);
            var position=new Vector2(0,-1554);
            var velocity=new Vector2(0,38);
            var acceleration=Vector2.Zero;
            float y=161,command=y,vy=0,end=rope?18f:-.65f;
            float ox=0,oz=0,hook=0,lateral=0,at600=-1,at280=-1,at10=-1;
            const float dt=.02f;
            for(int i=0;i<5000;i++)
            {
                float d=position.Length(),v=velocity.Length();
                if(at600<0&&d<=600)at600=v;
                if(at280<0&&d<=280)at280=y;
                if(at10<0&&d<=10)at10=y;
                if(side!=0&&hook==0&&d<=905)hook=d;
                lateral=Max(lateral,side==0?Abs(position.X):side*position.X);
                var dir=Vector2.Normalize(-position);
                var right=new Vector2(dir.Y,-dir.X);
                float clearance=previous?ArrivalClearance(d,v,95,end):profile.Clearance(d,v,60,end);
                bool direct=assisted&&!previous&&d<510f;
                float cap=previous?ArrivalSpeed(d,y-end,y-clearance,0):profile.Speed(d,v,y-end,y-clearance,0,direct);
                if(previous)
                    command=Max(Mathf.MoveTowards(command,clearance,(clearance>command?14f:3.45f)*dt),
                        y-Mathf.Lerp(.75f,3.55f,Mathf.InverseLerp(2,14,y))+Mathf.Clamp(-vy-3.6f,0,7));
                else command=profile.TrackHeight(command,clearance,y,y,v,vy,dt);
                float bend=RotorArrival.Bend(d,hook,side,Vector2.Dot(velocity,right));
                var wanted=previous?dir*Min(1.5f*Sqrt(d),cap):Vector2.Normalize(dir+right*bend)*cap;
                if(!previous&&d<9)
                    wanted=Vector2.Lerp(Limit(-.38f*position-.15f*velocity,2.4f),wanted,Mathf.InverseLerp(6,9,d));
                var demand=new Vector2(NativeAxis(-position.X,wanted.X,ref ox),NativeAxis(-position.Y,wanted.Y,ref oz));
                float capture=Mathf.InverseLerp(30,6,d);
                var target=direct?Limit((wanted-velocity)*Mathf.Lerp(.122f,.092f,capture),Mathf.Lerp(light?.79f:.59f,.42f,capture))*9.81f:
                    Limit((demand-velocity)*.98f,4.5f);
                acceleration=Vector2.Lerp(acceleration,target,dt/(mass>1f?.72f:.42f));
                velocity+=(acceleration-.00045f*v*velocity)*dt/mass;
                position+=velocity*dt;
                if(!previous&&(d>40||v>12||y>end+16))
                {
                    float throttle=RotorArrival.Collective(.5f,command-y,vy);
                    vy+=((2*throttle-1)*9.81f-.05f*acceleration.LengthSquared()-.076f*vy)*dt/mass;
                }
                else
                {
                    // AutoHover treats collective as a second rate demand.
                    // Model its dead band and nominal climb sensitivity.
                    float throttle=Mathf.Clamp01(.5f+Mathf.Clamp(.25f*(command-y),-1f,1f)-Mathf.Clamp(.25f*vy,-1f,.5f));
                    float rate=Abs(throttle-.5f)<.1f?0:8f*(throttle-.5f);
                    vy+=(rate-vy)*4f*dt/mass;
                }
                y+=vy*dt;
                Check(vy>-(y>35f?13f:y>16f?11f:8.1f),"Excessive sink");
                if(y<=contact+2f)Check(vy>-2.6f,"Excessive sink near touchdown");
                if(rope?d<4&&v<1&&Abs(y-end)<1&&Abs(vy)<1:y<contact&&vy<0)
                {
                    if(!previous)
                    {
                        Check(d<4&&v<1.6f&&Abs(vy)<1.7f,name+" missed the flare");
                        Check(at600>40&&at280<end+78&&at10<end+16,name+" slow or high");
                        Check(side==0?lateral<.1f:lateral>85&&lateral<156,name+" unexpected turn");
                    }
                    Console.WriteLine($"{name,-18} {i*dt,5:F1}s  v600 {at600,4:F1}  h280 {at280,4:F1}  h10 {at10,4:F1}  side {lateral,4:F1}");
                    return i*dt;
                }
            }
            throw new InvalidOperationException(name+" failed to settle");
        }

        public static void Run()
        {
            var p=new RotorArrival(true,90f,false,2.2f);
            Check(p.Entry(35,200,0)>p.Entry(35,95,0),"High approach needs an earlier descent");
            Check(p.Entry(95,95,0)>p.Entry(35,95,0),"Fast approach needs braking room");
            Check(p.Clearance(4,26,95,-.65f)>=21.99f&&p.Speed(4,26,20,0,0)==0,"Overflight");
            Check(new RotorArrival(false,90f,false,4.7f).Clearance(1,3,95,-.65f)>6f,"Tall airframe drift");
            Check(p.Speed(140,12,100,60,0)<p.Speed(140,12,30,0,0),"Late descent");
            Check(p.Speed(40,2,160,40,120)>=7.9f,"Stalled on a shelf");
            float high=p.TrackHeight(0,0,100,80,8,-2,.02f);
            Check(high>90&&high<94,"High and slow arrival should descend promptly");
            Check(p.TrackHeight(0,0,100,5,8,-2,.02f)>97,"Slow flight sink near ground");
            Check(p.TrackHeight(0,0,100,9,38,-6,.02f)>99,"Ridge recovery");
            Check(RotorArrival.CollectiveTrim(-3.55f,-2)==0&&RotorArrival.CollectiveTrim(-6,-8)>0,"Flare trim");
            Check(RotorArrival.CollectiveTrim(-20,0)>=-.35f,"Unbounded collective");
            Check(Abs(RotorArrival.Collective(.6f,-6,-6)-.6f)<.001f,"Lost airframe neutral");
            Check(RotorArrival.Collective(.6f,-6,-3)<.2f&&RotorArrival.Collective(.6f,-5,-8)>.8f,"Vertical correction");
            Check(RotorArrival.HookAngle(0,true)>RotorArrival.HookAngle(0)&&RotorArrival.HookAngle(1,true)==0,"Tight hook survey incorrect");
            Check(RotorArrival.Bend(360,720,1,0,true)>RotorArrival.Bend(360,720,1,0),"Tight profile missing");
            Check(Abs(RotorArrival.Bend(180,720,1,2,true)+RotorArrival.Bend(180,720,-1,-2,true))<.001f,"Handedness");
            Check(RotorArrival.Bend(140,0,1,0)==0&&RotorArrival.Bend(780,780,1,0)==0,"Turn reset");
            Check(p.Speed(100,20,5,0,0,true)>p.Speed(100,20,5,0,0),"No braking reserve");
            Check(p.Speed(4,26,20,0,0,true)==0,"Excessive energy on final");
            Check(p.Speed(650,45,20,0,0,true)==p.Speed(650,45,20,0,0),"Distant approach changed");
            Check(p.Entry(95,150,18)>=3200,"High-speed handoff is late");
            Check(p.Speed(3000,95,120,80,0)>94&&p.Speed(3000,95,120,80,0)<=95,"Instant pitch-up on handoff");
            Check(p.Speed(1270,95,120,80,0)<=70&&p.Speed(2000,95,120,80,0)<90,"Late cruise braking");
            float old=Flight("Straight reference",true,0,true);
            Check(Flight("Ibis left",true,1)<old*.85f,"No appreciable improvement");
            Flight("Ibis right loaded",true,-1,mass:1.28f);
            Flight("Direct fallback",true,0,assisted:false);
            Flight("Heavy straight",false,0);
            Flight("Rope hover",true,1,rope:true);
        }
    }
}
'@
Add-Type -TypeDefinition $source
[NOInfantry.Squads.RotorChecks]::Run()
