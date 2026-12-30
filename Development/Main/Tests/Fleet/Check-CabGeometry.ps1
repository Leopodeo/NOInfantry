#Requires -Version 7.2
<#
.SYNOPSIS
Build and project the actual VCS crew compartments in memory, without Unity.
.DESCRIPTION
Run in pwsh. The only other dependency is Source/Models.cs from the matching
NOInfantry source, supplied as -CoreModels when the trees are separate.
Uses System.Numerics to evaluate cabin geometry. It does not evaluate textures,
lights, hardware interaction, cameras outside the cab or multiplayer behavior.
#>
param(
  [string]$SourcePath=(Join-Path $PSScriptRoot '../../Source'),
  [string]$CoreModels=(Join-Path $PSScriptRoot '../../Core/Models.cs'),
  [string]$Inventory=(Join-Path $PSScriptRoot 'Stock.tsv')
)
$ErrorActionPreference='Stop'
function Get-GeometrySection([string]$File, [string]$Begin, [string]$End='') {
  $t=Get-Content -LiteralPath $File -Raw
  $a=$t.IndexOf($Begin)
  if($a -lt 0){throw "Missing marker $Begin in $File"}
  $b=if($End){$t.IndexOf($End,$a+1)}else{$t.Length}
  if($b -lt 0){throw "Missing marker $End in $File"}
  $t.Substring($a,$b-$a)
}
function Read-CabPartial([string]$File) {
  $text=Get-GeometrySection (Join-Path $SourcePath $File) 'sealed partial class CabFrame'
  # Remove only the two enclosing braces of VcsVehicle and its namespace.
  $text -replace '\}\s*\}\s*$',''
}
function Read-CabMember([string]$Name,[string]$File) {
  $line=Get-Content -LiteralPath (Join-Path $SourcePath $File) | Where-Object { $_ -match "\b$Name\s*=" } | Select-Object -First 1
  if(!$line){ throw "Missing $Name in $File" }
  $line.Trim()
}
$common=@'
using System;
using System.Collections.Generic;
using Q=System.Numerics.Quaternion;
using V=System.Numerics.Vector3;

using Mesh=MeshBuild;
struct Vector2 {public float x,y; public Vector2(float x,float y){this.x=x;this.y=y;}}
static class Mathf {
    public const float PI=MathF.PI,Deg2Rad=PI/180;
    public const float Rad2Deg=180/PI;
    public static float Atan(float x)=>MathF.Atan(x);
    public static int Max(int a,int b)=>Math.Max(a,b);
    public static float Sin(float v)=>MathF.Sin(v);
    public static float Cos(float v)=>MathF.Cos(v);
    public static float Min(float a,float b)=>Math.Min(a,b);
    public static float Max(float a,float b)=>Math.Max(a,b);
    public static float Abs(float x)=>Math.Abs(x);
    public static int Abs(int x)=>Math.Abs(x);
    public static float Lerp(float a,float b,float t)=>a+t*(b-a);
}
struct Quaternion {
    Q q;
    public Quaternion(Q r){q=r;}
    public static Quaternion Inverse(Quaternion q)=>new Quaternion(Q.Inverse(q.q));
    public static Quaternion identity=>new Quaternion(Q.Identity);
    public static Quaternion AngleAxis(float a,Vector3 d)=>new Quaternion(Q.CreateFromAxisAngle(d.normalized.v,a*Mathf.Deg2Rad));
    public static Quaternion Euler(float a,float b,float c)=>new Quaternion(Q.CreateFromYawPitchRoll(b*Mathf.Deg2Rad,a*Mathf.Deg2Rad,c*Mathf.Deg2Rad));
    public static Quaternion LookRotation(Vector3 f){
        var axis=f.normalized;
        return Euler(-MathF.Asin(axis.y)/Mathf.Deg2Rad, MathF.Atan2(axis.x,axis.z)/Mathf.Deg2Rad,0);
    }
    public static Quaternion operator*(Quaternion a, Quaternion b)=>new Quaternion(a.q*b.q);
    public static Vector3 operator*(Quaternion q, Vector3 v)=>new Vector3(V.Transform(v.v,q.q));
}
struct Vector3 {
    public V v;
    public float x {get=>v.X;set=>v.X=value;}
    public float y {get=>v.Y;set=>v.Y=value;}
    public float z {get=>v.Z;set=>v.Z=value;}
    public float this[int i]{get=>i==0?x:i==1?y:z;set{if(i==0)x=value;else if(i==1)y=value;else z=value;}}
    public Vector3(V p){v=p;}
    public Vector3(float x,float y,float z){v=new V(x,y,z);}
    public static Vector3 right=>new Vector3(1,0,0);
    public static Vector3 left=>new Vector3(-1,0,0);
    public static Vector3 up=>new Vector3(0,1,0);
    public static Vector3 back=>new Vector3(0,0,-1);
    public static Vector3 forward=>new Vector3(0,0,1);
    public static Vector3 one=>new Vector3(1,1,1);
    public static Vector3 zero=>new Vector3(0,0,0);
    public float magnitude=>v.Length();
    public Vector3 normalized=>magnitude>.0000001f?new Vector3(V.Normalize(v)):zero;
    public static float Dot(Vector3 a,Vector3 b)=>V.Dot(a.v,b.v);
    public static Vector3 Cross(Vector3 a,Vector3 b)=>new Vector3(V.Cross(a.v,b.v));
    public static Vector3 Scale(Vector3 a,Vector3 b)=>new Vector3(a.v*b.v);
    public static Vector3 LerpUnclamped(Vector3 a,Vector3 b,float t)=>new Vector3(V.Lerp(a.v,b.v,t));
    public static Vector3 Lerp(Vector3 a,Vector3 b,float t)=>LerpUnclamped(a,b,t);
    public static Vector3 operator+(Vector3 a,Vector3 b)=>new Vector3(a.v+b.v);
    public static Vector3 operator-(Vector3 a,Vector3 b)=>new Vector3(a.v-b.v);
    public static Vector3 operator-(Vector3 a)=>new Vector3(-a.v);
    public static Vector3 operator*(Vector3 a,float t)=>new Vector3(a.v*t);
    public static Vector3 operator*(float t,Vector3 a)=>a*t;
    public static Vector3 operator/(Vector3 a,float t)=>new Vector3(a.v/t);
}

class MeshBuild {
    public readonly List<Vector3> vertices=new List<Vector3>();
    public readonly List<int> triangles=new List<int>();
    // Same topology as the MeshBuild primitive. UVs are irrelevant to depth.
    internal void Tri(Vector3 a,Vector3 b,Vector3 c,int color){
        int n=vertices.Count;
        vertices.Add(a);vertices.Add(b);vertices.Add(c);
        triangles.Add(n);triangles.Add(n+1);triangles.Add(n+2);
    }
'@
$core=(Get-GeometrySection $CoreModels 'internal void Quad(' 'internal Mesh Finish(')+'}'
$hardware=Join-Path $SourcePath 'VehicleCabHardware.cs'
$seat=Join-Path $SourcePath 'VehicleSeatView.cs'
$monitor=Join-Path $SourcePath 'VehicleMonitor.cs'
$seatAngles=[regex]::Match((Get-Content $seat -Raw),'head=new Vector2\(0,l\.Role==VehicleSeat\.Driver\?([.0-9]+f):([.0-9]+f)\)')
if(!$seatAngles.Success){throw 'Expected driver and operator eye angles.'}
$stationPitch=$seatAngles.Groups[2].Value
$scaleLine=(Get-Content -LiteralPath $monitor | Where-Object { $_ -like '*screen.localScale=*' } | Select-Object -First 1)
if($scaleLine -notmatch 'Vector3\.one/([.0-9]+f)'){throw 'Unexpected optic pixel density'}
$pixelDensity=$Matches[1]
$families=Get-GeometrySection (Join-Path $SourcePath 'VehicleFamilies.cs') 'internal enum CabSeries'
$families=$families -replace '\}\s*\}\s*$',''
$armored=(Get-GeometrySection $seat 'static bool IsArmored(' 'static void SetInterior(') -replace '.*?\) switch','internal static bool Armored(CabSeries series)=>series switch'
$stock=Import-Csv -LiteralPath $Inventory -Delimiter "`t"
$types=@('UGV','MBT','AFV')+$stock.vehicleType | Sort-Object -Unique
if($types | Where-Object {$_ -notmatch '^[A-Za-z_][A-Za-z_0-9]*$'}){throw 'Unexpected vehicle type'}
$logic='
    '+(Get-GeometrySection (Join-Path $SourcePath 'VehicleRules.cs') 'internal enum VehicleSeat' 'internal enum VehicleSignal')+'
enum VehicleType {'+($types -join ',')+'}
sealed class VehicleDefinition {
    public string jsonKey;
    public VehicleType vehicleType;
    public static bool operator !(VehicleDefinition v)=>v==null;
}
static class Cab {
    '+$families+$armored+'
    '+(Read-CabMember 'KeyCount' 'VehicleCabHardware.cs')+'
    '+(Read-CabMember 'CabWheelCenter' 'VehicleCabHardware.cs')+'
    '+(Get-GeometrySection (Join-Path $SourcePath 'VehicleView.cs') 'static readonly Quaternion faceTilt=' 'static bool Held(')+'
    '+(Read-CabMember 'GlassZ' 'VehicleGlass.cs')+'
    public static Vector3 WheelCenter=>CabWheelCenter;
    public static Vector3 Seated(float bounce)=>Quaternion.Inverse(faceTilt)*(Vector3.up*bounce-faceOrigin);
    public static Vector3 Focused=>Vector3.back*'
$focusLine=(Get-Content -LiteralPath $seat | Where-Object { $_ -like '*panel*Vector3.forward*' } | Select-Object -First 1)
if($focusLine -notmatch 'Vector3\.forward\*([.0-9]+f)'){throw 'Unexpected console camera distance'}
$focusDistance=$Matches[1]
$angle=(Read-CabMember 'focused' 'VehicleSeatView.cs').Replace('manager.mainCamera.aspect','aspect')
$logic+=$focusDistance+';
    public static float VerticalFocal(float aspect){
        '+$angle+'
        return .5f/MathF.Tan(focused*Mathf.Deg2Rad*.5f);
    }
    public static float ScreenZ=>GlassZ;
    public static float Width=>faceSize.x;
    public static float Height=>faceSize.y;
    public static Vector3 FromFace(Vector3 p)=>faceOrigin+faceTilt*p;
    public static Vector3 ToFace(Vector3 p)=>Quaternion.Inverse(faceTilt)*(p-faceOrigin);
    public static Vector3 Switch(int i)=>CabPivot(i);
    public static Quaternion Turn=>faceTilt;
    '+(Read-CabMember 'Pane' 'VehicleMonitor.cs')+'
    '+(Read-CabMember 'W' 'VehicleMonitor.cs')+'
    public static float TopZ=>Pane;
    public static float TopY=>Middle;
    public static float TopW=>W/'+$pixelDensity+';
    public static float TopH=>H/'+$pixelDensity+';
    public static Vector3 Cap(int i)=>KeyAt(i);
    public static Mesh Button()=>MakeKey();
    '+(Get-GeometrySection $monitor 'static bool Port(' 'return VcsFieldWeapons.CloseMesh(b,"Optic pushbutton");')+'
        return b;
    }
    '+(Get-GeometrySection $hardware 'static Vector3 CabPivot(' 'static void CabFocus(')+'
    '+(Get-GeometrySection (Join-Path $SourcePath 'VehicleCabGrips.cs') 'const float GripX' 'sealed partial class CabTerminal')+'
    '+(Read-CabMember 'SightTray' 'VehicleCabTerminal.cs')+'
    '+(Get-GeometrySection (Join-Path $SourcePath 'VehicleCabChannels.cs') 'enum CabFitting' 'sealed partial class CabTerminal')+'
    '+(Get-GeometrySection (Join-Path $SourcePath 'VehicleCabRoad.cs') 'const int RoadKeys' 'sealed partial class CabTerminal')+'
    '+((Get-GeometrySection (Join-Path $SourcePath 'VehicleCabInstrumentCase.cs') 'const int TaskKeys') -replace '\}\s*\}\s*$','')+'
    public static Vector3 FromSeat(Vector3 v)=>Quaternion.Inverse(Quaternion.Euler('+$stationPitch+',0,0))*FromFace(v);
    public static float SeatedFocal(float aspect){
        '+((Read-CabMember 'seated' 'VehicleSeatView.cs').Replace('manager.mainCamera.aspect','aspect'))+'
        return .5f/MathF.Tan(Mathf.Max(68f,seated)*Mathf.Deg2Rad*.5f);
    }
    public static Mesh Keys(bool driver,bool focusedOnly=false,bool gun=false){
        var fitting=driver?CabFitting.Driver:gun?CabFitting.Quadrant:CabFitting.Selectors;
        var b=new MeshBuild();
        int at=0;
        for(int i=0;i<ControlCount;i++){
            // F focuses the centre screen only. Match all of its original
            // keys, both levers and both dimmers. Test the complete side
            // racks, thumbs and drive pod separately from the seated eye.
            if(focusedOnly&&((i==14||i==15)||i>=TaskKeys))continue;
'+(Get-GeometrySection $hardware 'var p=ActuatorPivot(i,driver);' 'end[i]=b.vertices.Count;')+'
            for(;at<b.vertices.Count;at++)
                if(i==12||i==13)b.vertices[at]=p+Quaternion.AngleAxis(driver?28:-28,Vector3.up)*(b.vertices[at]-p);
        }
        return b;
    }
    '+(Get-GeometrySection $hardware 'sealed partial class CabFrame' 'var mesh=VcsFieldWeapons.CloseMesh(b,name);')+'
            return b;
        }
    }
    '+(Read-CabPartial 'VehicleCabRoom.cs')+'
    '+(Read-CabPartial 'VehicleCabOperator.cs')+'
    '+(Read-CabPartial 'VehicleCabSeries.cs')+'
    '+(Read-CabPartial 'VehicleCabSpecialist.cs')+'
    public static Mesh Static(CabSeries series,string key,VehicleSeat role)=>new CabFrame(series,key,role).Dashboard(role==VehicleSeat.Driver,Armored(series));
    public static Mesh Wheel(CabSeries series,string key)=>new CabFrame(series,key).Yoke();
}'
$raster=@'
public static class CabProjection {
    // One ray per square millimetre of active glass. Clip back-facing
    // triangles and the near plane before interpolating reciprocal depth.
    static readonly int mw=(int)MathF.Round(Cab.Width*1000),mh=(int)MathF.Round(Cab.Height*1000);
    static readonly int tw=(int)MathF.Round(Cab.TopW*1000)+1,th=(int)MathF.Round(Cab.TopH*1000)+1;
    const int cube=65;
    static int w=mw,h=mh;
    static readonly float[] zBuffer=new float[Math.Max(tw*th,mw*mh)];
    static Vector3 eye;
    static bool housing,optic;
    static Vector3 Project(Vector3 x){
        if(housing)return new Vector3(w*.5f+x.x*(w-1)*.5f/x.z,h*.5f-x.y*(h-1)*.5f/x.z,1/x.z);
        float t=((optic?Cab.TopZ:Cab.ScreenZ)-eye.z)/x.z;
        return new Vector3(w*.5f+(eye.x+x.x*t)*1000,h*.5f-(eye.y+x.y*t-(optic?Cab.TopY:0))*1000,1/x.z);
    }
    static void MeshDraw(Mesh b,Vector3 position,Quaternion rotation,Vector3 move){
        Vector3 ToCamera(int idx)=>rotation*(b.vertices[idx]+move)+position;
        for(int i=0;i<b.triangles.Count;i+=3){
            var v1=ToCamera(b.triangles[i]);var v2=ToCamera(b.triangles[i+1]);var v3=ToCamera(b.triangles[i+2]);
            if(Math.Min(v1.z,Math.Min(v2.z,v3.z))>=.035f)DrawTri(v1,v2,v3);
            else if(Math.Max(v1.z,Math.Max(v2.z,v3.z))>=.035f) {
                 Vector3[] source={v1,v2,v3},temp=new Vector3[5];int n=0;
                 for(int j=0;j<3;j++){
                    var a=source[j];var c=source[(j+1)%3];if(a.z>.035f)temp[n++]=a;
                    if((a.z>.035f)!=(c.z>.035f))temp[n++]=Vector3.Lerp(a,c,(.035f-a.z)/(c.z-a.z));
                 }
                 for(int j=1;j<n-1;j++)DrawTri(temp[0],temp[j],temp[j+1]);
            }
        }
        void DrawTri(Vector3 v1,Vector3 v2,Vector3 v3){
            var worldNormal=Vector3.Cross(v2-v1,v3-v1).normalized;
            if(Vector3.Dot(worldNormal,v1)>=0)return;
            var a=Project(v1);var c=Project(v2);var d=Project(v3);
            int x0=Math.Max(0,(int)Math.Min(a.x,Math.Min(c.x,d.x))),x1=Math.Min(w-1,(int)Math.Max(a.x,Math.Max(c.x,d.x)));
            int y0=Math.Max(0,(int)Math.Min(a.y,Math.Min(c.y,d.y))),y1=Math.Min(h-1,(int)Math.Max(a.y,Math.Max(c.y,d.y)));
            float area=(c.x-a.x)*(d.y-a.y)-(d.x-a.x)*(c.y-a.y);
            
            if(Math.Abs(area)<.0001f)return;
            for(int y=y0;y<=y1;y++)for(int x=x0;x<=x1;x++){
                float u=((x+.5f-a.x)*(d.y-a.y)-(y+.5f-a.y)*(d.x-a.x))/area;
                float v=((y+.5f-a.y)*(c.x-a.x)-(x+.5f-a.x)*(c.y-a.y))/area;
                if(u<0||v<0||u+v>1)continue;
                int index=x+y*w;
                float depth=(1-u-v)*a.z+u*c.z+v*d.z;
                if(depth<=zBuffer[index])continue;
                zBuffer[index]=depth;
            }
        }
    }


    static void VerifyMesh(Mesh b){
        if(b.triangles.Count==0||b.triangles.Count%3!=0)throw new Exception("Invalid index count");
        for(int i=0;i<b.triangles.Count;i+=3){
            var a=b.vertices[b.triangles[i]]; var c=b.vertices[b.triangles[i+1]]; var d=b.vertices[b.triangles[i+2]];
            float area=Vector3.Cross(c-a,d-a).magnitude;
            if(!float.IsFinite(area)||area<1e-9f)throw new Exception("Invalid triangle at "+i/3);
        }
    }
    static void CheckKeys(Mesh keys,bool seated=false){
        foreach(float ratio in new[]{4f/3,1.6f,16f/9,43f/18,32f/9}){
            float f=seated?Cab.SeatedFocal(ratio):Cab.VerticalFocal(ratio);
            float margin=100;Vector3 worst=default;
            foreach(var v in keys.vertices){
                var p=seated?Cab.FromSeat(v):v-Cab.Focused;
                float border=MathF.Min(ratio*.5f-MathF.Abs(p.x*f/p.z),.5f-MathF.Abs(p.y*f/p.z));
                if(border<margin){margin=border;worst=p;}
            }
            if(!(margin>0))throw new Exception($"Controls cropped at {ratio} seated={seated} margin={margin}, pos={worst.x}, {worst.y}, {worst.z}");
            Console.WriteLine((seated?"Seated":"Focused")+" aspect {0:0.000}, minimum control margin {1:0.00}% of viewport height",ratio,margin*100);
        }
    }
    static int passes,views,faces,buttons;
    // Test the static mesh independently of its live keys. A side instrument
    // could obstruct a switch while leaving the active display unobscured.
    static void CheckHardware(Mesh frame,Vector3 position,string key,bool driver){
        void Clear(Vector3 point,string name){
            var ray=point-position;
            for(int i=0;i<frame.triangles.Count;i+=3){
                var a=frame.vertices[frame.triangles[i]];
                var b=frame.vertices[frame.triangles[i+1]];
                var c=frame.vertices[frame.triangles[i+2]];
                if(a.z>=point.z&&b.z>=point.z&&c.z>=point.z)continue;
                var e=b-a;var f=c-a;
                var cross=Vector3.Cross(ray,f);
                var determinant=Vector3.Dot(e,cross);
                if(determinant<1e-10f)continue;
                var d=position-a;
                var u=Vector3.Dot(d,cross);
                if(u<0||u>determinant)continue;
                var q=Vector3.Cross(d,e);
                var v=Vector3.Dot(ray,q);
                if(v<0||u+v>determinant)continue;
                float depth=Vector3.Dot(f,q)/determinant;
                if(depth>.05f&&depth<.999995f)
                    throw new Exception($"{key} static triangle {i/3} covers {name} depth {depth}, eye Y {position.y} Z {position.z}");
            }
            buttons++;
        }
        for(int i=0;i<12;i++)Clear(Cab.Switch(i),"MFD key "+i);
        for(int i=12;i<14;i++)foreach(int turn in new[]{-28,28})
            Clear(Cab.Switch(i)+Quaternion.AngleAxis(turn,Vector3.up)*(Vector3.back*.022f),"lever "+i);
        for(int i=16;i<18;i++)Clear(Cab.Switch(i),"dimmer "+i);
        if(!driver)for(int i=0;i<6;i++)Clear(Cab.ToFace(Cab.Cap(i)),"optic key "+i);
    }
    static float gap=float.MaxValue;
    static void CheckGlass(Mesh frame,Mesh keys,Mesh wheel,Vector3 position,string key){
        CheckHardware(frame,position,key,wheel!=null);
        w=mw;h=mh;housing=optic=false;
        eye=position;
        Array.Clear(zBuffer,0,zBuffer.Length);
        MeshDraw(frame,-eye,Quaternion.identity,Vector3.zero);
        MeshDraw(keys,-eye,Quaternion.identity,Vector3.zero);
        var backdrop=(float[])zBuffer.Clone();
        if(wheel!=null){
            // Bound every intermediate wheel rotation, not just sampled angles.
            foreach(var v in wheel.vertices){
                float maxY=Cab.WheelCenter.y+MathF.Sqrt(v.x*v.x+v.y*v.y);
                var p=Project(new Vector3(0,maxY,Cab.WheelCenter.z+v.z)-eye);
                gap=MathF.Min(gap,p.y-h);
            }
        }
        foreach(int angle in new[]{0,-94,-62,62,94}){
            if(wheel!=null){
                Array.Copy(backdrop,zBuffer,zBuffer.Length);
                MeshDraw(wheel,Cab.WheelCenter-eye,Quaternion.Euler(0,0,angle),Vector3.zero);
            }
            float target=1f/(Cab.ScreenZ-eye.z);
            for(int i=0;i<w*h;i++)
                if(!(zBuffer[i]>0)||zBuffer[i]>target+.00001f)
                    throw new Exception($"{key} glass obstruction or missing backing at {i%w},{i/w}, angle {angle}, eye Y {eye.y}, Z {eye.z}");
            passes++;
            if(wheel==null)break;
        }
    }
    static readonly Quaternion[] directions={
        Quaternion.identity,Quaternion.Euler(0,90,0),Quaternion.Euler(0,-90,0),
        Quaternion.Euler(0,180,0),Quaternion.Euler(90,0,0),Quaternion.Euler(-90,0,0)
    };
    static void CheckCrew(Mesh frame,Mesh keys,Mesh button,Vector3 position,string key){
        CheckGlass(frame,keys,null,position,key);
        eye=Cab.FromFace(position);
        var faceCenter=Cab.FromFace(Vector3.zero)-eye;
        // The upper display is chassis-aligned. Trace its complete outline,
        // backing and key caps independently of the tilted instrument display.
        w=tw;h=th;optic=true;
        Array.Clear(zBuffer,0,w*h);
        MeshDraw(frame,faceCenter,Cab.Turn,Vector3.zero);
        MeshDraw(keys,faceCenter,Cab.Turn,Vector3.zero);
        for(int i=0;i<6;i++)MeshDraw(button,Cab.Cap(i)-eye,Quaternion.identity,Vector3.zero);
        for(int i=0;i<w*h;i++){
            float z=1/zBuffer[i]+eye.z;
            if(!(z>=Cab.TopZ-.00001f&&z<=Cab.TopZ+.012f))
                throw new Exception($"{key} sight at {i%w},{i/w}, expected plate just behind {Cab.TopZ}, got {z}");
        }
        views++;
        // Inspect the bare static enclosure. No dynamic screen, yoke or
        // controls can hide a hole. Each cube face samples its four edges.
        w=h=cube;optic=false;housing=true;
        for(int n=0;n<directions.Length;n++){
            Array.Clear(zBuffer,0,w*h);
            var rotation=Quaternion.Inverse(directions[n]);
            MeshDraw(frame,rotation*faceCenter,rotation*Cab.Turn,Vector3.zero);
            for(int i=0;i<w*h;i++)
                if(!float.IsFinite(zBuffer[i])||zBuffer[i]<=0)
                    throw new Exception($"{key} external gap on cube face {n} at {i%w},{i/w}");
            faces++;
        }
    }
    public static void Check(string[] keys,string[] types,string[] expected){
        var sample=new Dictionary<string,(Cab.CabSeries family,string key)>();
        for(int i=0;i<keys.Length;i++){
            string key=keys[i];
            var def=new VehicleDefinition{jsonKey=key,vehicleType=Enum.Parse<VehicleType>(types[i])};
            var family=Cab.Series(def);
            if(family.ToString()!=expected[i])throw new Exception($"{key} expected {expected[i]}, got {family}");
            // Utility is the stationary baseline. Mobile variants may now
            // differ within a single chassis, so visit each key independently.
            if(family!=Cab.CabSeries.Utility)sample.Add(family+"/"+key,(family,key));
        }
        Console.WriteLine("Matched all {0} entries in the fleet inventory",keys.Length);
        sample.TryAdd("Armor",(Cab.CabSeries.Armor,"modded armor"));
        sample.TryAdd("Utility",(Cab.CabSeries.Utility,"modded utility"));
        const int required=44+2;
        if(sample.Count!=required)throw new Exception($"Missing geometry case, expected {required} found {sample.Count}");
        var driving=Cab.Keys(true);var operatorKeys=Cab.Keys(false);var button=Cab.Button();
        VerifyMesh(driving);VerifyMesh(operatorKeys);VerifyMesh(button);CheckKeys(Cab.Keys(false,true));CheckKeys(operatorKeys,true);CheckKeys(Cab.Keys(false,false,true),true);
        foreach(var item in sample){
            var pair=item.Value;
            var wheel=Cab.Wheel(pair.family,pair.key);
            var driver=Cab.Static(pair.family,pair.key,VehicleSeat.Driver);
            var gun=Cab.Static(pair.family,pair.key,VehicleSeat.Gunner);
            var command=Cab.Static(pair.family,pair.key,VehicleSeat.Commander);
            VerifyMesh(wheel);VerifyMesh(driver);VerifyMesh(gun);VerifyMesh(command);
            foreach(var origin in new[]{Cab.Focused,Cab.Seated(-.004f),Cab.Seated(.004f)}){
                CheckGlass(driver,driving,wheel,origin,item.Key);
                CheckCrew(gun,operatorKeys,button,origin,item.Key+" gunner");
                CheckCrew(command,operatorKeys,button,origin,item.Key+" commander");
            }
            Console.WriteLine("{0} triangles. Driver {1}, gunner {2}, commander {3}, steering {4}",item.Key,driver.triangles.Count/3,gun.triangles.Count/3,command.triangles.Count/3,wheel.triangles.Count/3);
        }
        if(!(gap>0))throw new Exception("Steering envelope reaches the active screen");
        Console.WriteLine("MFD. {0} projections, {1} samples. Minimum projected wheel margin {2:0.00} mm",passes,(long)passes*mw*mh,gap);
        Console.WriteLine("Crew monitor. {0} projections, {1} samples across glass and edges",views,(long)views*tw*th);
        Console.WriteLine("Controls. {0} unobstructed rays to MFD keys, levers, dimmers and crew optic switches",buttons);
        Console.WriteLine("PASS. {0} configurations. {1} cube faces, {2} enclosure rays",sample.Count,faces,(long)faces*cube*cube);
    }
}
'@
# A separate namespace avoids collisions with other in-memory checks in the same pwsh process.
$fixture="CabFixture_$([Guid]::NewGuid().ToString('N'))"
$source="namespace $fixture {`n"+$common+$core+$logic+$raster+"`n}"
$types=Add-Type -TypeDefinition $source -PassThru -CompilerOptions '/optimize+'
$tester=$types | Where-Object Name -eq 'CabProjection'
$tester::Check([string[]]$stock.jsonKey,[string[]]$stock.vehicleType,[string[]]$stock.series)
