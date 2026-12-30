# Reproduce the garrison test's reported range with the production game
# methods, without starting Unity. The collision stub records sampled
# positions and can place a low ridge or wall across the simulated path.
$ErrorActionPreference='Stop'
Add-Type -Path "$PSHOME/Microsoft.CodeAnalysis.dll"
Add-Type -Path "$PSHOME/Microsoft.CodeAnalysis.CSharp.dll"
function Read-WindowMethod([string]$File, [string]$Type, [string]$Method) {
    $text=[IO.File]::ReadAllText("$PSScriptRoot/../../Core/$File.cs")
    $root=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
    $nodes=@($root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
        $_.Parent.Identifier.ValueText -eq $Type -and $_.Identifier.ValueText -eq $Method
    })
    if($nodes.Count -ne 1){throw "Expected one method $Type.$Method"}
    $nodes[0].ToString()
}
$source=@"
using System;
namespace WindowTest_$([Guid]::NewGuid().ToString('N'))
{
    struct Vector3
    {
        public float x,y,z;
        public Vector3(float x,float y,float z){this.x=x;this.y=y;this.z=z;}
        public static Vector3 up=>new Vector3(0,1,0);
        public static Vector3 down=>new Vector3(0,-1,0);
        public static Vector3 forward=>new Vector3(0,0,1);
        public float sqrMagnitude=>x*x+y*y+z*z;
        public float magnitude=>MathF.Sqrt(sqrMagnitude);
        public Vector3 normalized=>this*(1/magnitude);
        public static Vector3 operator +(Vector3 a,Vector3 b)=>new Vector3(a.x+b.x,a.y+b.y,a.z+b.z);
        public static Vector3 operator -(Vector3 a,Vector3 b)=>new Vector3(a.x-b.x,a.y-b.y,a.z-b.z);
        public static Vector3 operator *(Vector3 a,float t)=>new Vector3(a.x*t,a.y*t,a.z*t);
    }
    struct Vector2
    {
        public float magnitude;
        public Vector2(float x,float y){magnitude=MathF.Sqrt(x*x+y*y);}
    }
    static class Mathf
    {
        public static float Clamp(float x,float low,float high)=>Math.Clamp(x,low,high);
        public static int Clamp(int x,int low,int high)=>Math.Clamp(x,low,high);
        public static float Max(float x,float y)=>MathF.Max(x,y);
        public static int CeilToInt(float x)=>(int)MathF.Ceiling(x);
    }
    class Unit
    {
        public Unit transform=>this;
        public Vector3 position;
    }
    static class ShotPath
    {
        public static Vector3 last;
        public static float wall=float.PositiveInfinity;
        public static bool ridge;
        internal static bool Segment(Vector3 from,Vector3 to,Unit owner,Unit target)
        {
            last=to;
            if(from.z<=wall&&to.z>=wall)return false;
            return !ridge||to.z<target.position.z-.2f||to.y>target.position.y-.75f;
        }
        $(Read-WindowMethod ShotTrajectories ShotPath Ballistic)
    }
    static class RocketFireControl
    {
        $(Read-WindowMethod RocketFireControl RocketFireControl AxialDistance)
        $(Read-WindowMethod RocketFireControl RocketFireControl InterceptError)
        $(Read-WindowMethod RocketFireControl RocketFireControl DirectLead)
        $(Read-WindowMethod RocketFireControl RocketFireControl DirectSolution)
        $(Read-WindowMethod RocketFireControl RocketFireControl ClearFlight)
    }
    public static class WindowTests
    {
        static int count;
        static void Check(bool success,string label)
        {if(!success)throw new InvalidOperationException(label);count++;}
        public static string Run()
        {
            var owner=new Unit();
            // The guided and RPG apertures occupy different slots. The RPG
            // probe logged 595.2 m, with about 25 m of elevation gain.
            var target=new Unit{position=new Vector3(0,25.2f,MathF.Sqrt(595.2f*595.2f-25.2f*25.2f))};
            const float speed=230f;
            var at=new Vector3();
            Check(RocketFireControl.DirectSolution(target.position,at,speed,out var dir,out float t),"No static solution");
            ShotPath.ridge=true;
            Check(!ShotPath.Ballistic(at,dir,speed,9.81f,owner,target),"Baseline did not reproduce the low path");
            float miss=target.position.y-ShotPath.last.y;
            Check(miss>1.15f&&miss<1.19f,"Unexpected baseline error");
            Check(RocketFireControl.ClearFlight(at,dir,speed,t,owner,target),"False terrain rejection");
            Check((ShotPath.last-target.position).magnitude<.002f,"Static endpoint mismatch");
            ShotPath.wall=38;
            Check(!RocketFireControl.ClearFlight(at,dir,speed,t,owner,target),"Solid obstruction ignored");
            ShotPath.wall=float.PositiveInfinity;ShotPath.ridge=false;
            var v=new Vector3(12,0,7);
            Check(RocketFireControl.DirectSolution(target.position,v,speed,out dir,out t),"No moving solution");
            Check(RocketFireControl.DirectLead(target.position,v,speed,out var old)&&(dir-old).sqrMagnitude<1e-8f,
                "Firing direction changed");
            Check(RocketFireControl.ClearFlight(at,dir,speed,t,owner,target)&&
                (ShotPath.last-(target.position+v*t)).magnitude<.002f,"Moving intercept mismatch");
            ShotPath.wall=target.position.z+4;
            Check(!RocketFireControl.ClearFlight(at,dir,speed,t,owner,target),"Missed wall beyond current target");
            Check(!RocketFireControl.ClearFlight(at,dir,speed,float.NaN,owner,target),"Non-finite time accepted");
            ShotPath.wall=float.PositiveInfinity;
            foreach(float range in new[]{30.1f,449.9f,799.9f})
            {
                target.position=new Vector3(0,-range*.08f,range*MathF.Sqrt(1-.08f*.08f));
                Check(RocketFireControl.DirectSolution(target.position,at,speed,out dir,out t)&&
                      RocketFireControl.ClearFlight(at,dir,speed,t,owner,target)&&
                      (ShotPath.last-target.position).magnitude<.002f,"Downhill endpoint mismatch");
            }
            return count+" window checks passed. Baseline below the aim point by "+miss.ToString("F3")+" m";
        }
    }
}
"@
$checks=Add-Type -TypeDefinition $source -PassThru | Where-Object Name -eq WindowTests
$checks::Run()
