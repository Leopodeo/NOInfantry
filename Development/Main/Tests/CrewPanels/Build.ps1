#Requires -Version 7.0
param(
    [string]$GamePath='C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option',
    [string]$FleetRoot="$PSScriptRoot/../Fleet",
    [switch]$CheckOnly
)
$ErrorActionPreference='Stop'
$root=(Resolve-Path "$PSScriptRoot/../..").Path
$candidate=Join-Path $root "Build/Expansion/VCSInfantry.dll"
$core=Join-Path $root 'Build/Expansion/NOInfantry.dll'
if($CheckOnly -and !(Test-Path -LiteralPath $candidate)){
    $candidate=Join-Path $root 'Build/VCSInfantry.dll'
    $core=Join-Path $root 'Core/bin/NOInfantry.dll'
}
if(!(Test-Path -LiteralPath $candidate)){throw 'Build the candidate before running CrewPanels.'}
. "$root/Reference.ps1"
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$refs=[Microsoft.CodeAnalysis.MetadataReference[]]@(
    foreach($f in Get-ChildItem -LiteralPath "$GamePath\NuclearOption_Data\Managed" -Filter '*.dll'){
        [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($f.FullName)
    }
    foreach($name in 'BepInEx.dll','0Harmony.dll'){
        [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile("$GamePath\BepInEx\core\$name")
    }
    New-InfantryReference $GamePath $core
    [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($candidate)
)

# Reuse Fleet's parked-host setup, private input adapters, native spawner,
# camera capture handshake, ownership, disarm and teardown checks. Redirect
# just its mode-3 sample list and exercise in this independent probe assembly.
# This leaves Fleet itself and both shipped assemblies untouched.
$code=[IO.File]::ReadAllText("$FleetRoot/VcsPeerTest.cs").Replace('__STOCK__',[IO.File]::ReadAllText("$FleetRoot/Stock.tsv").Trim())
$list='else if(modeId==3)selected=SeatKeys.Select'
$exercise='else if(modeId==3)yield return WideSeat(sample);'
if(!$code.Contains($list) -or !$code.Contains($exercise)){throw "Fleet Seats harness changed. Check CrewPanels hooks."}
$code=$code.Replace($list,'else if(modeId==3)selected=PanelVehicles.Select').Replace($exercise,'else if(modeId==3)yield return ProbePanels(sample);')
$trees=[Microsoft.CodeAnalysis.SyntaxTree[]]@(
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($code)
    foreach($name in 'Lens','Optics','Authority','VideoTest','Crew','Controller','Budget','Skyguard','Overwatch'){
        [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$FleetRoot/$name.cs"))
    }
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$PSScriptRoot/Panels.cs"))
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$root/Source/AssemblyInfo.cs"))
)
$options=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).WithDeterministic($true)
$compile=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('VcsPeerTest',$trees,$refs,$options)
$stream=[IO.MemoryStream]::new()
try {
    $result=$compile.Emit($stream)
    $result.Diagnostics | Where-Object { $_.Severity -eq 'Error' } | ForEach-Object { $_.ToString() }
    if(!$result.Success){throw 'CrewPanels compile failed.'}
    if($CheckOnly){Write-Output 'CrewPanels in-memory check clear';return}
    if(!(Test-Path -LiteralPath "$FleetRoot/Blueprinter/Blueprinter.dll")){
        throw 'Prepare the Fleet fixture once before running CrewPanels.'
    }
    [void][IO.Directory]::CreateDirectory("$PSScriptRoot/Probe")
    [IO.File]::WriteAllBytes("$PSScriptRoot/Probe/VcsPeerTest.dll",$stream.ToArray())
} finally { $stream.Dispose() }
