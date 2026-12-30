#Requires -Version 7.0
# Run the production view-model method in memory. A centered lens, generated
# time/input values and three weapon profiles isolate the motion from rendering,
# network state and camera effects. Use Stride.scenario.jsonc for the full rig.
param([string]$GamePath='C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option')
$ErrorActionPreference='Stop'
$core=Join-Path $GamePath 'NuclearOption_Data/Managed/UnityEngine.CoreModule.dll'
[void][Reflection.Assembly]::LoadFrom($core)
$file=Join-Path $PSScriptRoot '../../Source/VisualRifleMotion.cs'
$tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($file))
$model=@($tree.GetRoot().Members.Members|Where-Object {$_.Identifier.ValueText -eq 'VcsHands'})
if ($model.Count -ne 1) {throw 'Expected one VcsHands declaration in VisualRifleMotion.cs'}
$body=($model.Members|ForEach-Object {$_.ToFullString()}) -join [Environment]::NewLine
$code=@'
using System;
using UnityEngine;
public static class RifleCheck
{
    static Vector3 P(float x,float y,float z)=>new Vector3(x,y,z);
    enum Role {Rifle,Sniper,MG}
    static Role role;
    static float run;
    static bool belt;
    sealed class Camera
    {
        public Camera transform=>this;
        public Camera ViewportPointToRay(Vector3 uv)=>this;
        public Vector3 direction=>Vector3.forward;
        public Vector3 InverseTransformDirection(Vector3 d)=>d;
    }
    static class Time{public static float deltaTime;}
    static class Vcs{public static float Travel,Stride,Kick;public static class Current{public static float X,Y;public static bool Fire;}}
'@
$code+=$body
$code+=@'
    public static string Run()
    {
        int n=0,idles=0;
        float maxMiss=0,maxChange=0;
        var lens=new Camera();
        foreach(var fps in new[]{24,30,45,60,90,120,165})
        for(int profile=0;profile<3;profile++)
        {
            role=(Role)profile;belt=profile==2;
            Vcs.Current.X=0;Vcs.Kick=0;run=0;Vcs.Stride=0;Vcs.Travel=0;
            Time.deltaTime=1f/fps;carryDirection=Vector2.zero;firingGrip=0;
            float prior=0,min1=100,max1=-100,min2=100,max2=-100;
            for(int i=0;i<fps*9;i++)
            {
                float t=i*Time.deltaTime;
                Vcs.Current.Y=t>1&&t<7?1:0;
                Vcs.Current.Fire=t>=5&&t<6;
                bool sprint=t>=3&&t<4.7f;
                Vcs.Stride+=Time.deltaTime*(sprint?13:9);
                Vcs.Travel=Mathf.MoveTowards(Vcs.Travel,sprint?1.45f:Vcs.Current.Y,Time.deltaTime*6);
                run=Mathf.MoveTowards(run,sprint?1:0,Time.deltaTime*4.8f);
                var b=P(.005f*(float)Math.Cos(t*1.53),.002f*(float)Math.Sin(t*1.76),0);
                var pos=Vector3.zero;var bearing=Vector3.zero;
                RifleCarry(lens,b,1,ref pos,ref bearing);
                pos+=b;
                var p=bearing.x*Mathf.Deg2Rad;var y=bearing.y*Mathf.Deg2Rad;
                var axis=P((float)(Math.Cos(p)*Math.Sin(y)),-(float)Math.Sin(p),(float)(Math.Cos(p)*Math.Cos(y)));
                bool point=t<.95||t>7.23||t>=5.1&&t<5.96;
                if(point)
                {
                    var q=pos+axis*(-pos.x/axis.x);
                    if(q.z<1.6f||Math.Abs(q.y)>.00001f)throw new Exception("Stray bore");
                    maxMiss=Math.Max(maxMiss,Math.Abs(q.y));
                    idles++;
                }
                if(t>1.3&&t<3){max1=Math.Max(max1,bearing.y);min1=Math.Min(min1,bearing.y);}
                if(t>3.32&&t<4.67){max2=Math.Max(max2,bearing.y);min2=Math.Min(min2,bearing.y);}
                if(i>0)maxChange=Mathf.Max(maxChange,Math.Abs(bearing.y-prior));
                prior=bearing.y;n++;
            }
            if(min1<-24||max1>-16||max1-min1<2||min2<-49||max2>-37||max2-min2<4)throw new Exception("Carry failed "+min1+" "+max1+" "+min2+" "+max2);
        }
        return "PASS  RifleCarry on centered lens, "+n+" samples, "+idles+" ready or shooting samples. Max projected bore-plane miss at centre "+maxMiss+" m. Largest per-frame yaw change "+maxChange+" deg from 24 to 165 fps.";
    }
}
'@
$code=$code.Replace('public static class RifleCheck',"namespace Motion$([Guid]::NewGuid().ToString('N')) { public static class RifleCheck") + "}"
$refs=@($core)+@(Get-ChildItem "$PSHOME/ref" -Filter '*.dll'|ForEach-Object {$_.FullName})
$types=Add-Type -TypeDefinition $code -ReferencedAssemblies $refs -PassThru -IgnoreWarnings -WarningAction SilentlyContinue
$probe=$types|Where-Object Name -eq RifleCheck
$probe::Run()
