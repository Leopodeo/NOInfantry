#Requires -Version 7.0
param([string]$GamePath='C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option',
      [string]$Dll="$PSScriptRoot/../Build/Expansion/VCSInfantry.dll")
$ErrorActionPreference='Stop'
$unity=Join-Path $GamePath 'NuclearOption_Data/Managed/UnityEngine.CoreModule.dll'
[void][Reflection.Assembly]::LoadFrom($unity)
$addon=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Resolve-Path $Dll).Path))
$stroke=$addon.GetType('NOInfantry.Squads.ReloadStroke',$true)
$grab=$stroke.GetMethod('CanGrab',[Reflection.BindingFlags]'Static,NonPublic')
$reach=$stroke.GetMethod('Reachable',[Reflection.BindingFlags]'Static,NonPublic')
$checks=0
foreach($resolution in @(@(1280,720),@(1474,816),@(1600,900),@(1920,1080),@(3440,1440),@(3840,2160))){
    [single]$w=$resolution[0]
    [single]$h=$resolution[1]
    $handle=[UnityEngine.Vector2]::new(.56*$w,.5*$h)
    foreach($angle in 0..15){
        $a=$angle*[Math]::PI/8
        $dir=[UnityEngine.Vector2]::new([Math]::Cos($a),[Math]::Sin($a))
        $side=[UnityEngine.Vector2]::new(-$dir.y,$dir.x)
        $path=$dir*([single]($h*.25))
        foreach($sample in @(@(0,0,$true),@(-.35,0,$true),@(.265,0,$true),@(-.045,.22,$true),@(-.045,-.22,$true),@(-.205,.106,$true),@(.28,0,$false),@(-.38,0,$false),@(0,.24,$false),@(-.29,.19,$false))){
            $point=$handle+$dir*([single]($h*$sample[0]))+$side*([single]($h*$sample[1]))
            $actual=$grab.Invoke($null,@($point,$handle,$path,$w,$h))
            if($actual -ne $sample[2]){throw "Incorrect grab region at $w x $h angle $angle sample $sample"}
            $checks++
        }
        foreach($ratio in 0,.3,.75){
            $unchanged=$reach.Invoke($null,@($handle,$path,[single]$ratio,$w,$h))
            if(($unchanged-$path).magnitude -gt .01){throw 'Centred drag shortened'}
            $checks++
        }
    }
    $edge=[UnityEngine.Vector2]::new($w-72,$h/2)
    $fit=$reach.Invoke($null,@($edge,[UnityEngine.Vector2]::new(220,0),[single]0.4,$w,$h))
    if([Math]::Abs($fit.x*.6-70) -gt .01){throw "Unreachable stroke at $w edge $($edge.x) fit $($fit.x) progress $([single]0.4)"}
    if($grab.Invoke($null,@($handle,$handle,[UnityEngine.Vector2]::zero,$w,$h))){throw 'Zero length grab'}
    $checks+=2
}
"PASS $checks reload geometry checks"
# Exercise the exact sampling lambdas against a full independent traversal.
$common=Get-Content -Raw -LiteralPath "$PSScriptRoot/../Source/SymmetricPixels.cs"
$code=@"
using System;
using UnityEngine;
using NOInfantry.Squads;
public static class VcsMaskComparison
{
    static readonly Color32 Shade=new Color32(4,8,11,255);
    static void Check(int n,Func<int,int,Color32> sample)
    {
        int calls=0;
        var pixels=SymmetricPixels.Bake(n,(x,y)=>{calls++;return sample(x,y);});
        if(calls!=n/2*(n/2+1)/2)throw new Exception("Sample count mismatch");
        for(int y=0;y<n;y++)for(int x=0;x<n;x++){
            var a=pixels[y*n+x]; var b=sample(x,y);
            if(a.r!=b.r||a.g!=b.g||a.b!=b.b||a.a!=b.a)throw new Exception("Image mismatch "+n+" at "+x+","+y);
        }
        Console.WriteLine("PASS "+n+" px / "+calls+" samples for "+pixels.Length+" matching pixels");
    }
    public static void Run(){
"@
foreach($mask in @(@('ScopeGlass',1024),@('FirePanel',1024),@('FieldDisplay',256),@('VehicleVisor',5),@('VehicleVisor',7),@('VehicleVisor',22),@('VehicleVisor',46))){
    $file=Get-Content -Raw -LiteralPath "$PSScriptRoot/../Source/$($mask[0]).cs"
    $fragment=[regex]::Match($file,'(?s)SymmetricPixels\.Bake\(.*?\n\s+\}\)(?=\)?;)').Value.Replace('SymmetricPixels.Bake(','Check(')
    if(!$fragment){throw "Missing mask in $($mask[0])"}
    $fragment+=';'
    if($mask[0] -eq 'ScopeGlass'){
        $ocular=[regex]::Match($file,'const float Ocular=[^;]+;').Value
        if(!$ocular){throw 'Missing ocular scale'}
        $fragment=$ocular+$fragment
    }
    $n=$mask[1]
    if($mask[0] -eq 'VehicleVisor'){
        $code+="{ int radius=$n,side=2*radius+8,n=side*2; bool segmented=radius>7; Color colour=new Color(.91f,.8f,.33f,1); $fragment }"
    }else{
        $fragment=$fragment.Replace('Check(size,','Check(n,')
        $code+="{ int n=$n; $fragment }"
    }
}
$hud=Get-Content -Raw -LiteralPath "$PSScriptRoot/../Source/Datalink.cs"
$grid=$hud.Substring($hud.IndexOf('static readonly Rect[] taken='),$hud.IndexOf('static Squad observer;')-$hud.IndexOf('static readonly Rect[] taken='))
$capacity=[regex]::Match($hud,'const int Capacity\s*=\s*\d+;').Value
$grid=$grid.Replace('bounds.Overlaps(', 'Compare(bounds,')
$code+=@"
        TestHud();
    }
    $capacity
    static int count,comparisons;
    static bool Compare(Rect b,Rect r){ comparisons++; return b.Overlaps(r); }
    $grid
    static void TestHud()
    {
        var random=new System.Random(903086);
        int decisions=0, linear=0, indexed=0;
        var candidates=new Rect[512];
        var expected=new bool[512];
        for(int run=0;run<2000;run++)
        {
            int w=run%3==0?1280:run%3==1?1920:3440;
            int h=run%3==0?720:run%3==1?1080:1440;
            float sizeScale=(float)(.65+random.NextDouble()*2);
            float cell=1f+Mathf.Max(22f*sizeScale,Mathf.Max(w/(float)Columns,h/(float)Rows));
            float fraction=run%4==0?.08f:run%4==1?.25f:1f;
            int num=random.Next(48,513);
            for(int i=0;i<num;i++)
            {
                float size=(9+(float)random.NextDouble()*13)*sizeScale;
                float x=(float)random.NextDouble()*fraction*(w-size);
                float y=(float)random.NextDouble()*fraction*(h-size);
                candidates[i]=new Rect(Mathf.Round(x),Mathf.Round(y),size,size);
            }
            for(int pass=0;pass<2;pass++)
            {
                count=comparisons=0; Array.Clear(first,0,first.Length);
                for(int i=0;i<num && count<Capacity;i++)
                {
                    bool hide=Occupied(candidates[i],pass==0?0:cell);
                    if(pass==0)expected[i]=hide;
                    else
                    {
                        decisions++;
                        if(hide!=expected[i])throw new Exception("HUD mismatch "+run+"/"+i);
                    }
                    if(!hide)taken[count++]=candidates[i];
                }
                if(pass==0)linear+=comparisons;else indexed+=comparisons;
            }
        }
        Console.WriteLine("PASS 2000 synthetic contact lists / "+decisions+" decisions / "+linear+" vs "+indexed+" overlap comparisons");
    }
}
"@
$code+=$common.Substring($common.IndexOf('namespace NOInfantry'))
Add-Type -TypeDefinition $code -ReferencedAssemblies @($unity,'System.Console','netstandard') -CompilerOptions '/optimize'
[VcsMaskComparison]::Run()

