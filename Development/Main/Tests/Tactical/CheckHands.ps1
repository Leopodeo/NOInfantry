#Requires -Version 7.0
# In-memory source check. Does not launch Unity or install a plugin.
param(
    [string]$GamePath='C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option',
    [string]$InfantryPath="$GamePath/BepInEx/plugins/NOInfantry/NOInfantry.dll"
)
$ErrorActionPreference='Stop'
$source=Join-Path $PSScriptRoot '../../Source'
$core=Join-Path $GamePath 'NuclearOption_Data/Managed/UnityEngine.CoreModule.dll'
[void][Reflection.Assembly]::LoadFrom($core)
Add-Type -Path (Join-Path $GamePath 'BepInEx/core/Mono.Cecil.dll')
# Get the installed core's rope radius without loading Unity game code.
$dll=[Mono.Cecil.AssemblyDefinition]::ReadAssembly((Resolve-Path -LiteralPath $InfantryPath).Path)
try {
    $radius=$dll.MainModule.GetType('NOInfantry.Squads.PhysicalRopes').Fields | Where-Object Name -eq Radius
    if(!$radius.HasConstant -or !($radius.Constant -gt 0)){throw "No cable radius in $InfantryPath"}
    $metres=$radius.Constant.ToString('R',[Globalization.CultureInfo]::InvariantCulture)
} finally { $dll.Dispose() }

$code=[Text.StringBuilder]::new()
$namespace='VcsTest'+[Guid]::NewGuid().ToString('N')
[void]$code.AppendLine("using System; using System.Collections.Generic; using UnityEngine; using UnityEngine.Rendering;")
[void]$code.AppendLine("namespace $namespace { internal static class PhysicalRopes { internal const float Radius=$($metres)f; }")
# Isolate actual model code from camera, input and rendering dependencies.
foreach($file in 'VisualHandsLoft','VisualGloves','VisualHandsDigits','VisualArms','VisualAidCloth'){
    $text=[IO.File]::ReadAllText((Join-Path $source "$file.cs"))
    $tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text)
    $model=@($tree.GetRoot().Members.Members | Where-Object {$_.Identifier.ValueText -eq 'VcsTailor'})
    if($model.Count -ne 1){throw "Missing or ambiguous VcsTailor declaration in $file.cs"}
    [void]$code.AppendLine($model[0].ToFullString())
}
[void]$code.AppendLine(@'
internal sealed partial class VcsTailor
{
    static void Require(bool ok,string reason)
    {
        if(!ok)throw new InvalidOperationException(reason);
    }
    void Inspect(string part)
    {
        int n=position.Count;
        Require(n>0&&n==normal.Count&&n==uv.Count,part+" incomplete vertex channels");
        Require(faces.Count>0&&faces.Count%3==0,part+" invalid triangle count");
        for(int i=0;i<n;i++)
        {
            var p=position[i];var map=uv[i];float sq=normal[i].sqrMagnitude;
            if(!(Mathf.Abs(p.x)<1000&&Mathf.Abs(p.y)<1000&&Mathf.Abs(p.z)<1000&&
                 sq>.996f&&sq<1.005f&&map.x>0&&map.x<1&&map.y>0&&map.y<1))
                throw new InvalidOperationException(part+" invalid vertex, normal or UV at "+i);
        }
        for(int i=0;i<faces.Count;i+=3)
        {
            int a=faces[i],b=faces[i+1],c=faces[i+2];
            if((uint)a>=(uint)n||(uint)b>=(uint)n||(uint)c>=(uint)n)
                throw new InvalidOperationException(part+" index out of bounds at "+i);
            var cross=Vector3.Cross(position[b]-position[a],position[c]-position[a]);
            if(cross.sqrMagnitude<1e-7f)
                throw new InvalidOperationException(part+" degenerate triangle at "+i);
            if(Vector3.Dot(cross.normalized,normal[a]+normal[b]+normal[c])<-.3f)
                throw new InvalidOperationException(part+" divergent winding at "+i);
        }
    }
    internal static string[] Verify()
    {
        var report=new List<string>();
        foreach(bool sand in new[]{false,true})
        {
            int[] topology=null;
            foreach(Grip pose in Enum.GetValues(typeof(Grip)))
            {
                var mesh=new VcsTailor(sand,pose);mesh.Hand();
                mesh.Inspect(pose.ToString());
                // Trigger-side knuckle pads use transposed grids. Compare
                // only the poses that animate the same underlying mesh.
                if(topology==null||pose==Grip.Trigger||pose==Grip.Loader)topology=mesh.faces.ToArray();
                Require(topology.Length==mesh.faces.Count,pose+" changed blend-shape triangle count");
                for(int i=0;i<topology.Length;i++)
                    if(topology[i]!=mesh.faces[i])throw new InvalidOperationException(pose+" topology at "+i);
                var frame=new VcsTailor(sand,pose,true);frame.Hand();
                Require(frame.VertexCount==mesh.VertexCount,pose+" changed blend-shape vertex count");
                for(int i=0;i<mesh.VertexCount;i++)
                    if(!frame.position[i].Equals(mesh.position[i])||!frame.normal[i].Equals(mesh.normal[i]))
                        throw new InvalidOperationException(pose+" blend frame differs at "+i);
                if(pose==Grip.Loader||pose==Grip.Breech||pose==Grip.Cable)
                {
                    float nearest=float.MaxValue;
                    foreach(var p in mesh.position)nearest=Mathf.Min(nearest,Mathf.Sqrt(p.x*p.x+p.y*p.y));
                    // Allow soft leather compression of a few millimetres.
                    Require(nearest>=mesh.Round-3.5f&&nearest<=mesh.Round+.5f,pose+" lost contact");
                    var reflected=new VcsTailor(sand);
                    reflected.Place(mesh,Vector3.zero,Quaternion.identity,1,true);
                    reflected.Inspect(pose+" mirrored");
                }
            }
            foreach(bool upper in new[]{false,true})
            {
                var sleeve=new VcsTailor(sand);sleeve.Sleeve(upper);
                sleeve.Inspect(upper?"upper sleeve":"cuff and forearm");
            }
            report.Add("PASS  "+Enum.GetValues(typeof(Grip)).Length+" grips, contact, mirrored winding and both sleeves ("+
                (sand?"sand":"green")+")");
        }
        foreach(RescueItem shape in Enum.GetValues(typeof(RescueItem)))
        {
            var mesh=new VcsTailor(false);
            switch(shape)
            {
                case RescueItem.Handle:mesh.Handle();break;
                case RescueItem.Dressing:mesh.Dressing();break;
                case RescueItem.Pouch:mesh.Pouch();break;
            }
            mesh.Inspect(shape.ToString());
            report.Add("PASS  "+shape+"  "+mesh.VertexCount+" vertices  "+mesh.faces.Count/3+" triangles");
        }
        return report.ToArray();
    }
}
public static class ShapeCheck
{
    public static string[] Run(){return VcsTailor.Verify();}
}
}
'@)
$refs=@($core)+@(Get-ChildItem "$PSHOME/ref" -Filter '*.dll'|ForEach-Object {$_.FullName})
$types=Add-Type -TypeDefinition $code.ToString() -ReferencedAssemblies $refs -PassThru -IgnoreWarnings -WarningAction SilentlyContinue
$probe=$types|Where-Object Name -eq ShapeCheck
"Source geometry only, using cable radius $metres m"
$probe::Run()
