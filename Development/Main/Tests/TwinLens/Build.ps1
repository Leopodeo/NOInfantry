#Requires -Version 7.0
param(
    [string]$GamePath='C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option',
    [string]$Root=(Join-Path $PSScriptRoot '../..'),
    [switch]$CheckOnly
)
$ErrorActionPreference='Stop'
$Root=(Resolve-Path -LiteralPath $Root).Path
$stage=Join-Path $Root 'Build/NOInfantry'
$candidate=@(Get-ChildItem -LiteralPath $stage -Filter '*.dll' -Recurse |
    Where-Object { $_.Name -in 'VCSInfantry.dll','NOInfantry.BattleSpace.dll' })
if($candidate.Count -ne 1){throw 'Stage one BattleSpace DLL under Build/NOInfantry first.'}
# Keep Kit's player, loadout and squad. Move Atlas clear of the parked
# Ibis and its moving service crew. The rifleman looks forward and the
# last rank looks back, so neither sightline has to pass through Atlas.
$kit=Get-Content -Raw -LiteralPath "$Root/Tests/Kit/Kit.mission.json" | ConvertFrom-Json
$atlas=@($kit.vehicles | Where-Object UniqueName -eq 'Atlas')
if($atlas.Count -ne 1 -or $atlas[0].type -ne 'LEO_INF_STANDARD_SQUAD'){throw 'Expected the held Kit squad.'}
$atlas[0].globalPosition.z=-19080
$original=@($kit.vehicles | Where-Object UniqueName -eq 'Atlas Carrier')
if($original.Count -ne 1 -or $original[0].type -ne '6x6_1_APC'){throw 'Expected the held Kit APC.'}
foreach($end in -1,1){
    foreach($side in -1,1){
        $apc=$original[0] | ConvertTo-Json -Depth 40 | ConvertFrom-Json
        $row=if($end -gt 0){'North'}else{'South'}
        $flank=if($side -gt 0){'East'}else{'West'}
        $apc.UniqueName="Lens $row $flank"
        $apc.globalPosition.x=$atlas[0].globalPosition.x+52*$side
        $apc.globalPosition.z=$atlas[0].globalPosition.z+172*$end
        $apc.holdPosition=$true
        $kit.vehicles+=$apc
        $kit.noInfantryGroundTransport | Add-Member -NotePropertyName $apc.UniqueName -NotePropertyValue 'NONE'
    }
}
$kit.missionSettings.description='Private optics check with Atlas rifleman and marksman. Friendly parked vehicles are reference points. No firing.'
$mission=$kit | ConvertTo-Json -Depth 60
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
. "$Root/Reference.ps1"
$refs=[Microsoft.CodeAnalysis.MetadataReference[]]@(
    foreach($f in Get-ChildItem -LiteralPath "$GamePath\NuclearOption_Data\Managed" -Filter '*.dll'){
        [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($f.FullName)
    }
    foreach($name in 'BepInEx.dll','0Harmony.dll'){
        [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile("$GamePath\BepInEx\core\$name")
    }
    New-InfantryReference $GamePath "$stage/NOInfantry.dll"
    [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($candidate[0].FullName)
)
$trees=[Microsoft.CodeAnalysis.SyntaxTree[]]@(
    foreach($file in "$PSScriptRoot/VcsPeerTest.cs","$Root/Tests/CaptureFrame.cs","$Root/Source/AssemblyInfo.cs"){
        [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($file),
            [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default,$file)
    }
)
$options=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new(
    [Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).WithDeterministic($true)
$compile=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('VcsPeerTest',$trees,$refs,$options)
$stream=[IO.MemoryStream]::new()
try {
    $result=$compile.Emit($stream)
    $result.Diagnostics | Where-Object { $_.Severity -eq 'Error' } | ForEach-Object { $_.ToString() }
    if(!$result.Success){throw 'TwinLens probe compilation failed.'}
    if($CheckOnly){Write-Output 'TwinLens compiled in memory against staged BattleSpace.';return}
    # Exclude optional aircraft plugins sharing Blueprinter's installation folder.
    $blueprinter=@(Get-ChildItem -LiteralPath "$GamePath\BepInEx\plugins\com.nikkorap.blueprinter" -Filter 'Blueprinter*.dll')
    if($blueprinter.Count -ne 1){throw 'Expected one Blueprinter plugin DLL.'}
    [void][IO.Directory]::CreateDirectory("$PSScriptRoot/Blueprinter")
    [void][IO.Directory]::CreateDirectory("$PSScriptRoot/Probe")
    Copy-Item -LiteralPath $blueprinter[0].FullName -Destination "$PSScriptRoot/Blueprinter/Blueprinter.dll" -Force
    [IO.File]::WriteAllText("$PSScriptRoot/TwinLens.mission.json",$mission,[Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllBytes("$PSScriptRoot/Probe/VcsPeerTest.dll",$stream.ToArray())
    Write-Output 'Built Tests/TwinLens/Probe/VcsPeerTest.dll'
} finally { $stream.Dispose() }
