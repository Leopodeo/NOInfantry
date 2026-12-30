#Requires -Version 7.0
param([string]$GamePath='C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option')
$ErrorActionPreference='Stop'
# The installed Blueprinter folder also contains optional aircraft plugins.
# Select just the framework DLL to keep this profile free of unrelated mods.
$blueprinter = Get-ChildItem -LiteralPath "$GamePath\BepInEx\plugins\com.nikkorap.blueprinter" -Filter 'Blueprinter*.dll'
if ($blueprinter.Count -ne 1) { throw 'Expected one Blueprinter plugin DLL in the installed plugin folder.' }
[void][IO.Directory]::CreateDirectory("$PSScriptRoot\Blueprinter")
Copy-Item -LiteralPath $blueprinter.FullName -Destination "$PSScriptRoot\Blueprinter\Blueprinter.dll" -Force
$candidate = Join-Path $PSScriptRoot '../../Build/Expansion/VCSInfantry.dll'
if (!(Test-Path -LiteralPath $candidate)) { throw 'No local VCS/Build/Expansion candidate. Supply the paired binaries before compiling this test.' }
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
. "$PSScriptRoot/../../Reference.ps1"
$refs=[Microsoft.CodeAnalysis.MetadataReference[]]@(
    foreach($f in Get-ChildItem -LiteralPath "$GamePath\NuclearOption_Data\Managed" -Filter '*.dll'){
        [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($f.FullName)
    }
    foreach($name in 'BepInEx.dll','0Harmony.dll'){
        [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile("$GamePath\BepInEx\core\$name")
    }
    New-InfantryReference $GamePath (Join-Path $PSScriptRoot "../../Build/Expansion/NOInfantry.dll")
    [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($candidate)
)
$stock = [IO.File]::ReadAllText("$PSScriptRoot\Stock.tsv").Trim()
$rows = @($stock | ConvertFrom-Csv -Delimiter "`t")
if ($rows.Count -ne 49 -or ($rows.jsonKey | Sort-Object -Unique).Count -ne 49 -or $stock.Contains('"')) {
    throw 'Unexpected stock catalogue. Check the installed native definitions before updating the baseline.'
}
$code=[IO.File]::ReadAllText("$PSScriptRoot\VcsPeerTest.cs").Replace('__STOCK__',$stock)
$tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($code)
$options=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).WithDeterministic($true)
$trees=[Microsoft.CodeAnalysis.SyntaxTree[]]@($tree,[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$PSScriptRoot/../../Source/AssemblyInfo.cs")))
$compile=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('VcsPeerTest',$trees,$refs,$options)
$stream = [IO.MemoryStream]::new()
try {
    $result=$compile.Emit($stream)
    $result.Diagnostics | Where-Object { $_.Severity -eq 'Error' } | ForEach-Object { $_.ToString() }
    if (!$result.Success) { throw 'VcsPeerTest compile failed.' }
    [void][IO.Directory]::CreateDirectory("$PSScriptRoot\Probe")
    [IO.File]::WriteAllBytes("$PSScriptRoot\Probe\VcsPeerTest.dll",$stream.ToArray())
    Write-Output "Built $PSScriptRoot\Probe\VcsPeerTest.dll"
} finally { $stream.Dispose() }

# The probe and the framework consume the same ordered list of native keys.
# Ack holds a rendered page steady while Agentic captures the next real frame.
function Export-SystemsScenario([string]$Name,[int]$Mode) {
    $guid='leo.vcs.systems'
    $prefix="mods.$guid"
    $steps=[Collections.Generic.List[object]]::new()
    $steps.Add(@{label='Friendly parked host and vehicle catalogue ready';wait=@{path="$prefix.ready";eq=$true};timeout=65})
    $steps.Add(@{config=@{guid=$guid;section='Probe';key='Ack';value=0}})
    $steps.Add(@{config=@{guid=$guid;section='Probe';key='Mode';value=$Mode}})
    $suffix=@{O='Overview';M='Mobility';P='Mission';R='Rear'}
    $ack=0
    if ($Mode -eq 1) {
        foreach ($row in $rows) {
            if ($row.shots -eq '-') { continue }
            if ($row.shots -notmatch '^O?M?P?R?$') { throw "Invalid shot list for $($row.jsonKey)" }
            foreach ($code in $row.shots.ToCharArray()) {
                $ack++
                $stem=$row.jsonKey+'-'+$suffix[[string]$code]
                $steps.Add(@{label=$stem;wait=@{path="$prefix.capture";eq=$stem};timeout=95})
                $steps.Add(@{screenshot=@{name=('{0:00}-{1}' -f $ack,$stem);hide_chat=$true}})
                $steps.Add(@{config=@{guid=$guid;section='Probe';key='Ack';value=$ack}})
            }
        }
    }
    $steps.Add(@{label='All driver displays and installed Mission pages checked';wait=@{path="$prefix.done";eq=$true};timeout=330})
    $checks=[ordered]@{
        errors=0;faults=0;catalog=$rows.Count;mobile=44;skipped=5;hulls=44;drivers=44
        overview=44;mobility=44;mission=44;limiter=44;holdChecked=44;rearChecked=44;passiveGlass=132
        cycles=44;condition=44
        released=44;removed=44;captured=$ack;issues=0;complete=$true
        clean=$true;parked=$true;unchanged=$true;noShots=$true
    }
    foreach($check in $checks.GetEnumerator()) {
        $steps.Add(@{label=$check.Key;check=@{path="$prefix.$($check.Key)";eq=$check.Value}})
    }
    foreach($field in 'secondaryGlass','manifests','pickups','stores','tracks','service','storesBrowsed','storeSteps','conditionShortcuts') {
        $steps.Add(@{label=$field;check=@{path="$prefix.$field";gt=0}})
    }
    $steps.Add(@{label='Mission includes secondary pages';check=@{path="$prefix.missionPages";gt=44}})
    $scenario=[ordered]@{
        mission='Systems.mission.json';mods='clean';plugins=@('Blueprinter','../../Build/Expansion','Probe')
        timeout=480;steps=$steps
    }
    $scenario | ConvertTo-Json -Depth 8 | Set-Content -Encoding utf8 -LiteralPath "$PSScriptRoot\$Name.scenario.jsonc"
    Write-Output "Prepared $Name ($($steps.Count) steps and $ack captures)."
}
Export-SystemsScenario Systems 1
Export-SystemsScenario SystemsSweep 2
