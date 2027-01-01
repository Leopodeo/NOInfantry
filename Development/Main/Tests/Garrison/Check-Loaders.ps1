# Run in pwsh 7. Compile the actual loader methods against a tiny simulation
# of the clock and native magazine step. No game, plugin or test DLL required.
$ErrorActionPreference='Stop'
Add-Type -Path "$PSHOME/Microsoft.CodeAnalysis.dll"
Add-Type -Path "$PSHOME/Microsoft.CodeAnalysis.CSharp.dll"
$src=Join-Path $PSScriptRoot '../../Source'
$methods=@{}
function Read-LoaderCode([string]$File,[string]$Class,[string]$Name) {
    if(!$methods.ContainsKey($File)){
        $source=[IO.File]::ReadAllText("$src/$File.cs")
        $methods[$File]=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source).GetRoot()
    }
    $match=@($methods[$File].DescendantNodes() | Where-Object {
        $_.Parent.Identifier.ValueText -eq $Class -and $_.Identifier.ValueText -eq $Name -and
        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -or
         $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax])
    })
    if($match.Count -ne 1){throw "Expected exactly one $Class.$Name in $File.cs"}
    $match[0].ToString()
}
$source=@"
#pragma warning disable 0649,0169,0414
using System;
using System.IO;
using System.Collections.Generic;
namespace LoaderCheck_$([guid]::NewGuid().ToString('N'))
{
    // Only the loader is simulated. The separate map probe exercises PlotPoint.
    struct GlobalPosition { }
    static class Time { public static float time,timeSinceLevelLoad,deltaTime=.06f,fixedDeltaTime=.02f; }
    static class Mathf
    {
        public static float Min(float a,float b)=>Math.Min(a,b);
        public static int Min(int a,int b)=>Math.Min(a,b);
        public static float Max(float a,float b)=>Math.Max(a,b);
        public static float Clamp01(float a)=>Math.Max(0,Math.Min(1,a));
        public static int Clamp(int x,int a,int b)=>Math.Max(a,Math.Min(x,b));
        public static int RoundToInt(float x)=>(int)Math.Round(x);
        public static float MoveTowards(float x,float y,float step)=>x+Math.Sign(y-x)*Min(Math.Abs(y-x),step);
    }
    struct Vector3{}
    class Sim { public static implicit operator bool(Sim x)=>x!=null; }
    class Owner:Sim { public bool IsServer=true,HoldFire; }
    class Weapon:Sim { public int ammo;public float fireInterval,lastFired; }
    class Gun:Weapon
    {
        public Owner attachedUnit=new Owner();
        public int bulletsLoaded,magazines,magazineCapacity=100;
        public float timeUntilReload;
        public bool enabled;
        public int GetAmmoLoaded()=>bulletsLoaded;
    }
    static class F
    {
        public static T Get<T>(object instance,string name)=>(T)instance.GetType().GetField(name).GetValue(instance);
        public static void Set<T>(object instance,string name,T value)=>instance.GetType().GetField(name).SetValue(instance,value);
    }
    static class SquadSupply { public static int GunAmmo(Gun g)=>g.ammo; }
    static class ShortAT { public static int Remaining(Weapon w)=>w.ammo; }
    static class CombatSafety { public static void ReleaseTrigger(Gun gun){} }
    static class VcsCannonCrew { public static int Ready(Member m)=>0; }
    class Member
    {
        public Weapon Weapon,Secondary;
        public Owner Owner=new Owner();
        public float BreechReadyAt;
    }
    struct VcsInput
    {
        public byte Slot,Handle,Stroke;public ushort Breech;
        public bool Fire,Sprint,Aim;public float X,Y;
    }
    class VcsMotor { public class Drive { public VcsInput Input; public Gun Gun; public byte Slot=2; } }
    static class VcsSupply
    {
        class Tail { public int Missing;public byte Index; }
        static readonly Dictionary<Gun,Tail> tails=new();
        static void Record(Gun gun,byte index,int missing){tails[gun]=new Tail{Missing=missing};}
        $(Read-LoaderCode StationSupply VcsSupply FinishManualLoad)
        $(Read-LoaderCode StationSupply VcsSupply Recovery)
        $(Read-LoaderCode StationSupply Finish Prefix)
        // Model the stock Gun.FixedUpdate completion branch only. The real
        // supply hook receives the full magazine before the station update.
        public static void NativeStep(Gun g,int missing=0)
        {
            if(!g.enabled||g.timeUntilReload<=0)return;
            g.timeUntilReload-=Time.fixedDeltaTime;
            if(g.timeUntilReload>0)return;
            g.bulletsLoaded=g.magazineCapacity;
            if(missing>0)Record(g,0,missing);
            Prefix(g,false);
        }
    }
    static class VcsDirect
    {
        static ushort serial=12;
        $(Read-LoaderCode DirectCycle VcsDirect Feed)
        $(Read-LoaderCode DirectCycle VcsDirect NextSerial)
        $(Read-LoaderCode DirectCycle VcsDirect Close)
        $(Read-LoaderCode DirectCycle VcsDirect Work)
        public static void Stroke(VcsMotor.Drive driver,Feed feed,int handle,ushort serial)
        {
            driver.Input=new VcsInput{Handle=(byte)handle,Stroke=255,Breech=serial};
            for(int i=0;i<7;i++)Work(driver,feed,.07f);
        }
    }
    static class VcsCannon
    {
        static bool InPlace(Member m,VcsMotor.Drive d)=>true;
        $(Read-LoaderCode CannonCycle VcsCannon Cycle)
        $(Read-LoaderCode CannonCycle VcsCannon Stock)
        $(Read-LoaderCode CannonCycle VcsCannon CanEmit)
        $(Read-LoaderCode CannonCycle VcsCannon Close)
        $(Read-LoaderCode CannonCycle VcsCannon Work)
        public static bool FireAllowed(Member m,VcsMotor.Drive d,Cycle b)=>CanEmit(m,d,b);
        public static void Stroke(Member m,VcsMotor.Drive d,Cycle b,int handle)
        {
            d.Input=new VcsInput{Handle=(byte)handle,Stroke=255,Breech=b.Serial};
            for(int i=0;i<16;i++)Work(m,d,b,.07f);
        }
    }
    static class VcsIndirect
    {
        $(Read-LoaderCode HowitzerCycle VcsIndirect HowitzerCycle)
        public class Breech { public HowitzerCycle Mechanism;public VcsMotor.Drive Driver;public Gun Gun;public float Started,Duration; }
        $(Read-LoaderCode Indirect VcsIndirect LoadComplete)
        public static bool Seated(Breech b)=>LoadComplete(b);
    }
    public static class LoaderChecks
    {
        static int passed;
        static void Check(bool ok,string name)
        {
            if(!ok)throw new InvalidOperationException(name);
            passed++;
        }
        public static int Run()
        {
            var gun=new Gun{ammo=113,bulletsLoaded=13,magazines=1};
            var driver=new VcsMotor.Drive{Gun=gun};
            var feed=new VcsDirect.Feed{Weapon=gun,Changed=true,Deployed=true,Serial=1};
            for(int handle=1;handle<=4;handle++)VcsDirect.Stroke(driver,feed,handle,1);
            Check(!feed.Open&&feed.Serial!=1&&gun.bulletsLoaded==13&&gun.ammo==113&&gun.magazines==1,"Partial belt changed");
            gun.bulletsLoaded=gun.magazines=0;gun.ammo=12;gun.timeUntilReload=4.8f;
            feed.Next();feed.Open=true;ushort cycle=feed.Serial;
            VcsDirect.Stroke(driver,feed,1,1);
            VcsDirect.Stroke(driver,feed,4,cycle);
            Check(feed.Stage==0&&gun.timeUntilReload==4.8f,"Stale or skipped handle accepted");
            for(int handle=1;handle<=3;handle++)VcsDirect.Stroke(driver,feed,handle,cycle);
            Check(feed.Stage==3&&gun.timeUntilReload==4.8f,"Incomplete gesture shortened reload");
            VcsDirect.Stroke(driver,feed,4,cycle);
            Check(feed.Stage==4&&feed.Open&&gun.enabled&&gun.timeUntilReload==Time.fixedDeltaTime&&gun.bulletsLoaded==0&&gun.ammo==12,"Last handle bypassed the magazine");
            VcsSupply.NativeStep(gun,88);VcsDirect.Stroke(driver,feed,4,cycle);
            Check(!feed.Open&&feed.Serial!=cycle&&gun.ammo==12&&gun.bulletsLoaded==12,"Final short belt was lost or padded");
            gun.bulletsLoaded=gun.ammo=0;gun.timeUntilReload=2;
            Check(!VcsSupply.FinishManualLoad(gun)&&gun.timeUntilReload==2,"Empty store loaded");
            gun.ammo=12;gun.attachedUnit.IsServer=false;
            Check(!VcsSupply.FinishManualLoad(gun)&&gun.timeUntilReload==2,"Client shortened reload");
            gun.attachedUnit.IsServer=true;gun.ammo=3;gun.magazines=2;gun.magazineCapacity=1;
            var member=new Member{Weapon=gun,Secondary=new Weapon{ammo=3},BreechReadyAt=9};
            var chamber=new VcsCannon.Cycle{Spent=true,Deployed=true};
            VcsCannon.Stroke(member,driver,chamber,1);
            Check(chamber.Stage==2&&chamber.Spent&&gun.timeUntilReload==2,"Automatic ejection failed");
            VcsCannon.Stroke(member,driver,chamber,6);
            Check(chamber.Stage==2&&gun.timeUntilReload==2,"Skipped cannon handles");
            for(int handle=3;handle<=6;handle++)VcsCannon.Stroke(member,driver,chamber,handle);
            Check(chamber.Stage==6&&chamber.Spent&&gun.timeUntilReload==Time.fixedDeltaTime,"Manual cannon closure failed");
            VcsSupply.NativeStep(gun);VcsCannon.Stroke(member,driver,chamber,0);
            Check(chamber.Stage==7&&!chamber.Spent&&gun.bulletsLoaded==1&&gun.ammo==3,"Cannon is stuck waiting after loading");
            Check(!VcsCannon.FireAllowed(member,driver,chamber)&&member.BreechReadyAt==9,"Barrel cadence lost");
            Time.time=9;
            Check(VcsCannon.FireAllowed(member,driver,chamber),"Cannon still locked after real cadence");
            member.Owner.HoldFire=true;
            Check(!VcsCannon.FireAllowed(member,driver,chamber),"Cannon ignored hold fire");
            var mech=new VcsIndirect.HowitzerCycle{Spent=true};
            var field=new VcsIndirect.Breech{Driver=driver,Gun=gun,Mechanism=mech,Duration=90};
            mech.Begin();
            driver.Input=new VcsInput{Slot=2,Handle=1,Breech=0,Stroke=255};
            Check(!VcsIndirect.Seated(field)&&mech.Stage==0,"Stale howitzer stroke");
            bool closed=false;
            for(int i=0;i<95&&!closed;i++)
            {
                driver.Input=new VcsInput{Slot=2,Handle=(byte)(mech.Stage+1),Breech=mech.Serial,Stroke=255};
                closed=VcsIndirect.Seated(field);
                if(mech.Stage==6)break;
                Time.time+=Time.deltaTime;
            }
            Check(mech.Stage==6&&closed,"Howitzer imposed a second load timer");
            gun.bulletsLoaded=0;gun.timeUntilReload=11;
            Check(!VcsIndirect.Seated(field)&&gun.timeUntilReload==Time.fixedDeltaTime,"Howitzer skipped the stock magazine step");
            VcsSupply.NativeStep(gun);
            Check(VcsIndirect.Seated(field)&&gun.bulletsLoaded==1,"Howitzer remained locked");
            var mortar=new VcsIndirect.Breech{Driver=driver,Gun=gun,Started=Time.time,Duration=2.05f};
            Check(!VcsIndirect.Seated(mortar),"Portable mortar lost its real loader");
            Time.time+=2.1f;
            Check(VcsIndirect.Seated(mortar),"Timed mortar did not load");
            gun.fireInterval=4.35f;gun.lastFired=2;Time.timeSinceLevelLoad=4;
            Check(Math.Abs(VcsSupply.Recovery(gun)-2.35f)<.001f,"Wrong rate feedback");
            Time.timeSinceLevelLoad=8;
            Check(VcsSupply.Recovery(gun)==0,"Recovery never cleared");
            return passed;
        }
    }
}
"@
$types=Add-Type -TypeDefinition $source -PassThru
$checks=$types | Where-Object Name -eq LoaderChecks
$count=$checks::Run()
Write-Output "$count manual loader checks passed"
