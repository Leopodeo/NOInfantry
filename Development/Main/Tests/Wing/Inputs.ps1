#Requires -Version 7.0
# Execute the production pilot and both flight steppers on scripted devices.
# This verifies input geometry offline. WingPeers covers Unity + Mirage.
$ErrorActionPreference='Stop'
$main=Join-Path $PSScriptRoot '../..'
$shared=Get-Content -Raw -LiteralPath "$main/Tests/Fpv/Flight.ps1"
$shim=[regex]::Match($shared,'(?s)\$shim=@''\r?\n(.*?)\r?\n''@').Groups[1].Value
if(!$shim){throw 'Expected shared Unity math shim'}
$rotation=@'
        public static Quaternion RotateTowards(Quaternion a,Quaternion b,float max) {
            float angle=2f*MathF.Acos(Math.Min(1f,Math.Abs(Q.Dot(a.q,b.q))))/Mathf.Deg2Rad;
            return angle<=max?b:new(Q.Slerp(a.q,b.q,max/angle));
        }
'@
$shim=$shim.Replace('public static Vector3 up=>','public static Vector3 right=>new(1,0,0);public static Vector3 up=>')
$shim=$shim.Replace('public static Quaternion identity=>',$rotation+'public static Quaternion identity=>')
$shim=$shim.Replace('public static float Min(', 'public static float Max(float a,float b)=>Math.Max(a,b);public static float Min(')
$flight=(Get-Content -Raw -LiteralPath "$main/Core/FpvFlight.cs").Replace('using UnityEngine;','')
$manual=(Get-Content -Raw -LiteralPath "$main/Source/FpvManual.cs").Replace('using UnityEngine;','')
$source=Get-Content -Raw -LiteralPath "$main/Source/Fpv.cs"
function Get-FlightSection([string]$first,[string]$last) {
    $start=$source.IndexOf($first)
    if($start -lt 0){throw "Missing $first"}
    $end=$source.IndexOf($last,$start)
    if($end -lt 0){throw "Missing $last"}
    $source.Substring($start,$end-$start)
}
$device=@'
namespace NOInfantry.Squads
{
    enum KeyCode { A,D,W,S,X,Return,KeypadEnter }
    static class Input
    {
        public static float dx,dy;
        public static KeyCode main,secondary;
        public static bool GetKey(KeyCode k)=>main==k||secondary==k;
        public static bool GetMouseButtonDown(int b)=>false;
        public static bool GetKeyDown(KeyCode k)=>false;
        public static float GetAxisRaw(string name)=>name=="Mouse X"?dx:dy;
    }
    static class Time { public static float unscaledTime,deltaTime;public static int frameCount; }
    class Squad { public bool Server=>true; }
    static class VcsLink { public static uint token;public static uint Assignment(Squad s)=>token; }
    static class VcsFpvHands { public static bool CanLaunch=>true; }
    static class VcsScout { public static bool MouseOnMap; }
    static class FpvSquad { public const float Endurance=600; }
    static class VcsPad {
        public static bool CrewModifier=>false;public static bool Confirm=>false;
        public static Vector3 Move,Look;public static float FpvPower;
    }
    static class Vcs { public static float Yaw,Pitch;public static float LookScale=>1;public static bool LookInverted=>false; }
    public static class PilotChecks
    {
        const float Step=1f/90;
        internal enum Command { Launch,Fly,Cut }
        internal struct Controls { internal Quaternion Aim; internal Vector3 Rates; internal float Throttle; }
        internal sealed class Flight {
            public bool Active=true,Wing;
            public uint FlightId=1;
            public float Motor,Age,Battery;
            public float Pending=>0;
            public Quaternion Rotation;
            public Vector3 Velocity,AngularVelocity;
            public float ForwardSpeed=>Vector3.Dot(Velocity,Rotation*Vector3.forward);
            public Controls Input;
        }
        static Controls NextInput(Flight f,float dt,bool idle)=>idle?default:f.Input;
        static Flight running;
        static Flight Get(Squad s)=>running;
        static readonly Squad team=new();
        static void Submit(Squad s,Command cmd,Controls input) {
            if(cmd==Command.Cut)running.Active=false;
            if(cmd==Command.Fly)running.Input=input;
        }
'@
$checks=@'
        static void Check(bool state,string message){if(!state)throw new Exception(message);}
        static Flight Begin(bool wing,int fps) {
            VcsLink.token++;Time.deltaTime=1f/fps;
            VcsScout.MouseOnMap=false;
            Input.main=Input.secondary=KeyCode.Return;Input.dx=Input.dy=0;
            VcsPad.Move=VcsPad.Look=Vector3.zero;VcsPad.FpvPower=0;
            var pose=Quaternion.Euler(wing?-14:0,0,0);
            return running=new Flight{Wing=wing,Rotation=pose,Motor=wing?12:0,
                Velocity=wing?FpvFlight.WingLaunch(pose):Vector3.up*5.2f};
        }
        static void Frames(int n) {
            for(int i=0;i<n;++i){
                Time.frameCount++;Time.unscaledTime+=Time.deltaTime;Pilot(team);
                if(!running.Active)return;
                float remaining=Time.deltaTime;
                while(remaining>0){
                    float dt=Math.Min(Step,remaining);Integrate(running,dt,false);remaining-=dt;
                }
            }
        }
        static void RunCase(bool wing,int fps,int sign) {
            string label=$"{wing} / {fps} / {sign}";
            var f=Begin(wing,fps);
            Input.main=KeyCode.W;Frames(fps);
            Check(f.Motor>25&&f.Velocity.magnitude>(wing?30:10),"Power "+label);
            Input.dx=sign*100f/fps;Frames(fps/4);Input.dx=0;Frames(fps);
            var nose=f.Rotation*Vector3.forward;
            Check(-sign*(f.Rotation*Vector3.right).y>.23f,"Bank sense "+label);
            Check(wing?sign*nose.x>.09f:Math.Abs(nose.x)<.095f,"Coordinated turn "+label);
            Input.main=KeyCode.S;Frames(fps);
            Check(wing?f.Motor>=0&&f.Motor<1f&&f.ForwardSpeed>10:f.Motor<-14,"Reverse / glide "+label);
            f=Begin(wing,fps);
            Input.main=KeyCode.W;Frames(fps/2);
            var uncommanded=f.Rotation;
            f=Begin(wing,fps);
            VcsScout.MouseOnMap=true;Input.dx=65;Input.dy=54;Input.main=KeyCode.W;
            Frames(fps/2);
            Check(f.Motor>19&&((f.Rotation*Vector3.right)-(uncommanded*Vector3.right)).magnitude<.0001f&&
                ((f.Rotation*Vector3.forward)-(uncommanded*Vector3.forward)).magnitude<.0001f,"Pointer isolation "+label);
            Input.secondary=sign>0?KeyCode.D:KeyCode.A;Frames(fps/3);
            Check((f.Rotation*Vector3.forward).x*sign>.12f,"Yaw with map "+label);
            f=Begin(wing,fps);VcsPad.Move=Vector3.right*sign;VcsPad.FpvPower=1;
            Frames(fps/4);
            Check(-sign*(f.Rotation*Vector3.right).y>.14f&&f.Motor>15,"Controller "+label);
            Input.main=KeyCode.X;Frames(fps/2);Check(f.Active,"Cut tap "+label);
            Frames(fps/2);Check(!f.Active,"Hold X "+label);
            f=Begin(wing,fps);Input.dy=sign*74f/fps;Frames(fps/4);Input.dy=0;Frames(fps/2);
            Check(sign*((f.Rotation*Vector3.forward).y-(wing?.241922f:0))>.12f,"Pitch "+label);
        }
        static void CheckRates(int fps,int sign) {
            var f=Begin(false,fps);
            string label=$"{fps}fps sign {sign}";
            Input.main=KeyCode.W;Input.dx=sign*100f/fps;Input.dy=65f/fps;
            Frames(fps/3);Input.dx=Input.dy=0;Frames(fps/3);
            var start=f.Rotation;var nose=start*Vector3.forward;
            Input.secondary=sign>0?KeyCode.D:KeyCode.A;Frames(fps/3);
            Check((f.AngularVelocity.y*sign)>117f,"Spin "+label);
            var local=(Quaternion.Inverse(start)*f.Rotation)*Vector3.forward;
            Check(Math.Abs(local.y)<.06f&&sign*local.x>.38f,"Local yaw axis "+label);
            Frames((int)Math.Round(fps*360d/125)-fps/3);
            Input.secondary=KeyCode.Return;var release=f.Rotation*Vector3.forward;
            Frames(fps/3);
            var after=f.Rotation*Vector3.forward;
            var err=(after-nose).magnitude;
            Check((after-release).magnitude>.035f&&Math.Abs(f.AngularVelocity.y)<3f,"Momentum then decay "+label);
            Check(err>.003f&&err<.16f,"Full turn without orientation lock "+label+" "+err);
            Check(Math.Abs((f.Rotation*Vector3.right).y)>.29f,"Bank remains "+label);
            Frames(fps);
            var drift=((f.Rotation*Vector3.forward)-after).magnitude;
            Check(drift>.002f&&drift<.1f,"Coast drift "+label+" "+drift);
        }
        static void CheckLens(int fps) {
            var body=Quaternion.identity;var last=body*Vector3.forward;float debt=0;
            var omega=new Vector3(0,125f,0);int pauses=0,rawPauses=0;
            for(int i=0;i<fps*3;i++){
                debt+=1f/fps;
                int ticks=0;
                while(debt>=Step){body=FpvManual.AtTime(body,omega,Step);debt-=Step;ticks++;}
                var eye=FpvManual.AtTime(body,omega,debt)*Vector3.forward;
                var travel=(eye-last).magnitude;
                if(travel<.000001f)pauses++;
                if(ticks==0)rawPauses++;
                float expected=2*Mathf.Sin(125f*Mathf.Deg2Rad*.5f/fps);
                Check(Math.Abs(travel-expected)<.00001f,"Uniform lens step "+fps);
                last=eye;
            }
            Check(pauses==0&&(fps<=90||rawPauses>0),"Lens stall "+fps);
        }
        public static string Run() {
            int count=0;foreach(int hz in new[]{20,30,60,90,120,165,240})CheckLens(hz);
            foreach(var fps in new[]{20,30,60,90,120,165,240})
                foreach(bool wing in new[]{true,false})
                    foreach(var sign in new[]{1,-1}){RunCase(wing,fps,sign);count++;if(!wing){CheckRates(fps,sign);count++;}}
            return $"{count} pilot cases and 7 camera pacing checks passed. Quad and wing, 20 to 240 fps, mouse, keys, controller, map, cut, restart, body yaw, coast and drift.";
        }
    }
}
'@
$integrator=Get-FlightSection 'static void StepBody' 'static void Advance'
$inputBlock=Get-FlightSection 'static uint pilotToken' 'internal static void Leave'
Add-Type -TypeDefinition ($shim+$flight+$manual+$device+$integrator+$inputBlock+$checks)
[NOInfantry.Squads.PilotChecks]::Run()
