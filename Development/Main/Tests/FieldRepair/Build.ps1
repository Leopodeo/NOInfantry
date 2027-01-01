#Requires -Version 7.0
param([string]$GamePath='C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option',
      [string]$InfantryPath="$PSScriptRoot/../../Core/bin/NOInfantry.dll",[switch]$CheckOnly)
$ErrorActionPreference='Stop'
$mission=Get-Content -Raw -LiteralPath "$PSScriptRoot/../Fpv/WingAiPeers.mission.json" | ConvertFrom-Json
if ($mission.aircraft.Count -ne 2 -or $mission.vehicles.Count -ne 1) {throw 'Expected two pilots and one ground team'}
$mission.missionSettings.description='NOInfantry QA / Engineer field repairs'
$engineers=$mission.vehicles[0]
$engineers.type='LEO_INF_ENGINEER'
$engineers.UniqueName='Engineers'
# The runway-side insertion fixture uses this flat patch away from the
# parked players and terminal rearming points. Do not mask a stock debit.
$engineers.globalPosition.x=27877.0
$engineers.globalPosition.z=-18860.0
$tank=$engineers | ConvertTo-Json -Depth 100 | ConvertFrom-Json
$tank.type='MBT1'
$tank.UniqueName='Repair recipient'
$tank.globalPosition.z+=13.0
$mission.vehicles+=@($tank)
$json=$mission | ConvertTo-Json -Depth 100
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$refs=[Microsoft.CodeAnalysis.MetadataReference[]]@(
    foreach ($f in Get-ChildItem -LiteralPath "$GamePath/NuclearOption_Data/Managed" -Filter '*.dll'){
        [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($f.FullName)
    }
    [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile("$GamePath/BepInEx/core/BepInEx.dll")
)
$trees=[Microsoft.CodeAnalysis.SyntaxTree[]]@([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$PSScriptRoot/FieldRepair.cs")))
$settings=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).WithDeterministic($true)
$compile=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('StockFieldRepairCheck',$trees,$refs,$settings)
$stream=[IO.MemoryStream]::new()
try {
    $result=$compile.Emit($stream)
    $result.Diagnostics | Where-Object {$_.Severity -eq 'Error' -or ($_.Severity -eq 'Warning' -and $_.Id -ne 'CS1701')} | ForEach-Object {$_.ToString()}
    if (!$result.Success) { throw 'Field repair probe failed to compile' }
    if ($CheckOnly) { 'Field repair probe compiled in memory.'; return }
    if (!(Test-Path -LiteralPath $InfantryPath)) {throw "Need a stock build at $InfantryPath"}
    [void][IO.Directory]::CreateDirectory("$PSScriptRoot/Probe")
    [IO.File]::WriteAllBytes("$PSScriptRoot/Probe/StockFieldRepairCheck.dll",$stream.ToArray())
    Copy-Item -LiteralPath $InfantryPath -Destination "$PSScriptRoot/Probe/NOInfantry.dll" -Force
    $json | Set-Content -LiteralPath "$PSScriptRoot/Repair.mission.json" -Encoding utf8NoBOM
    $mission.aircraft=@($mission.aircraft[0])
    $mission | ConvertTo-Json -Depth 100 | Set-Content -LiteralPath "$PSScriptRoot/RepairSolo.mission.json" -Encoding utf8NoBOM
} finally {$stream.Dispose()}
