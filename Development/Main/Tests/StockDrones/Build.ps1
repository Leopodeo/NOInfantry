#Requires -Version 7.0
param([string]$GamePath='C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option',
      [string]$InfantryPath="$PSScriptRoot/../../Core/bin/NOInfantry.dll",[switch]$CheckOnly)
$ErrorActionPreference='Stop'
# Reuse the two-player Sandrift fixture. The second launcher is independent and
# set apart from the first so that neither crew obstructs its neighbour.
$mission=Get-Content -Raw -LiteralPath "$PSScriptRoot/../Fpv/WingAiPeers.mission.json" | ConvertFrom-Json
$mission.missionSettings.description='NOInfantry QA / Autonomous dual drone dispatch'
if ($mission.vehicles.Count -ne 1 -or $mission.vehicles[0].type -ne 'LEO_INF_LANCET_TEAM' -or
    $mission.aircraft.Count -ne 2) {throw 'Expected two pilots and one Lancet squad'}
$second=$mission.vehicles[0] | ConvertTo-Json -Depth 100 | ConvertFrom-Json
$second.type='LEO_INF_FPV_TEAM'
$second.UniqueName='SecondGroundTeam'
$second.globalPosition.z-=28.0
$mission.vehicles+=@($second)
$json=$mission | ConvertTo-Json -Depth 100
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$refs=[Microsoft.CodeAnalysis.MetadataReference[]]@(
    foreach ($f in Get-ChildItem -LiteralPath "$GamePath/NuclearOption_Data/Managed" -Filter '*.dll'){
        [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($f.FullName)
    }
    [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile("$GamePath/BepInEx/core/BepInEx.dll")
)
$trees=[Microsoft.CodeAnalysis.SyntaxTree[]]@([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$PSScriptRoot/Drones.cs")))
$settings=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).WithDeterministic($true)
$compile=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('StockDronesCheck',$trees,$refs,$settings)
$stream=[IO.MemoryStream]::new()
try {
    $result=$compile.Emit($stream)
    $result.Diagnostics | Where-Object {$_.Severity -eq 'Error' -or ($_.Severity -eq 'Warning' -and $_.Id -ne 'CS1701')} | ForEach-Object {$_.ToString()}
    if (!$result.Success) { throw 'Drone probe failed to compile' }
    if ($CheckOnly) { 'Stock AI drone probe compiled in memory.'; return }
    if (!(Test-Path -LiteralPath $InfantryPath)) {throw "Need a stock build at $InfantryPath"}
    [void][IO.Directory]::CreateDirectory("$PSScriptRoot/Probe")
    [IO.File]::WriteAllBytes("$PSScriptRoot/Probe/StockDronesCheck.dll",$stream.ToArray())
    Copy-Item -LiteralPath $InfantryPath -Destination "$PSScriptRoot/Probe/NOInfantry.dll" -Force
    $json | Set-Content -LiteralPath "$PSScriptRoot/Drones.mission.json" -Encoding utf8NoBOM
} finally {$stream.Dispose()}
