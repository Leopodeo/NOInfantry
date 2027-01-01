#Requires -Version 7.0
param([string]$GamePath='C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option',
      [string]$InfantryPath="$PSScriptRoot/../../Core/bin/NOInfantry.dll",[switch]$CheckOnly)
$ErrorActionPreference='Stop'
# Use the existing two-player Ibis mission and replace only the cabin manifests.
$mission=Get-Content -Raw -LiteralPath "$PSScriptRoot/../Concurrent/Concurrent.mission.json" | ConvertFrom-Json
$mission.missionSettings.description='NOInfantry QA / Stock aircraft squad assignment'
$air=@($mission.aircraft | Where-Object type -eq 'UtilityHelo1')
if ($air.Count -ne 2) { throw 'Expected two Ibis aircraft' }
$teams=@('FPV_TEAM_CARGO_CHUTES','LANCET_TEAM_CARGO','GREEN_LIGHT_CARGO','DAVY_CROCKETT_CARGO')
for ($i=0;$i -lt 2;$i++) {
    $slots=$air[$i].savedLoadout.Selected
    for ($j=0;$j -lt $slots.Count;$j++) {
        if ($slots[$j].Key -like 'LEO_INF_*') { $slots[$j]=@{Type='Empty';Key=''} }
    }
    foreach ($n in 0,1) {
        $j=$slots.Count-2+$n
        if ($slots[$j].Type -ne 'Empty') { throw 'Last two cargo slots are in use' }
        $slots[$j]=@{Type='Weapon';Key='LEO_INF_'+$teams[2*$i+$n]}
    }
}
$json=$mission | ConvertTo-Json -Depth 100
$saved=$json | ConvertFrom-Json
if (@($saved.aircraft.savedLoadout.Selected | Where-Object Key -like 'LEO_INF_*').Count -ne 4) {throw 'Mission lost a squad'}
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$refs=[Microsoft.CodeAnalysis.MetadataReference[]]@(
    foreach ($f in Get-ChildItem -LiteralPath "$GamePath/NuclearOption_Data/Managed" -Filter '*.dll'){
        [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($f.FullName)
    }
    [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile("$GamePath/BepInEx/core/BepInEx.dll")
    [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile("$GamePath/BepInEx/core/0Harmony.dll")
)
$trees=[Microsoft.CodeAnalysis.SyntaxTree[]]@([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$PSScriptRoot/StockCargo.cs")))
$settings=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).WithDeterministic($true)
$compile=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('StockCargoCheck',$trees,$refs,$settings)
$stream=[IO.MemoryStream]::new()
try {
    $result=$compile.Emit($stream)
    $result.Diagnostics | Where-Object Severity -eq Error | ForEach-Object {$_.ToString()}
    if (!$result.Success) { throw 'Stock cargo probe failed to compile' }
    if ($CheckOnly) { 'Stock cargo probe compiled in memory. Four saved passenger mounts verified.'; return }
    if (!(Test-Path -LiteralPath $InfantryPath)) {throw "Need a stock build at $InfantryPath"}
    [void][IO.Directory]::CreateDirectory("$PSScriptRoot/Probe")
    [IO.File]::WriteAllBytes("$PSScriptRoot/Probe/StockCargoCheck.dll",$stream.ToArray())
    Copy-Item -LiteralPath $InfantryPath -Destination "$PSScriptRoot/Probe/NOInfantry.dll" -Force
    $json | Set-Content -LiteralPath "$PSScriptRoot/StockCargo.mission.json" -Encoding utf8NoBOM
} finally {$stream.Dispose()}
