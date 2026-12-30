#Requires -Version 7.0
param([string]$Baseline,[string]$Candidate)
$ErrorActionPreference='Stop'
function Read-CatalogIndex([string]$run,[string]$kind) {
    if (!$run) {
        $runs=Join-Path $PSScriptRoot '../../.agentic/runs'
        $run=(Get-ChildItem -LiteralPath $runs -Directory -Filter "*-$kind" | Sort-Object Name -Descending | Select-Object -First 1).FullName
        if (!$run){throw "Missing $kind run"}
    }
    # A reader holding BepInEx's profile log can race the runner's cleanup.
    # Only open an archived run after its own verdict was written.
    if (!(Test-Path -LiteralPath (Join-Path $run 'verdict.json'))) {
        throw "The runner has not finished $run. Wait for its verdict."
    }
    $path=if(Test-Path -LiteralPath (Join-Path $run 'LogOutput.log')){Join-Path $run 'LogOutput.log'}else{Join-Path $run 'profile/BepInEx/LogOutput.log'}
    $lines=Get-Content -LiteralPath $path | Where-Object {$_ -like '*INF-INDEX|*'} | ForEach-Object {$_.Substring($_.IndexOf('INF-INDEX|')+10)}
    $defs=@($lines | Where-Object {$_ -like 'D|*'})
    $sets=@($lines | Where-Object {$_ -like 'H|*'})
    if (!$lines -or $lines[-1] -notlike "END|$($defs.Length)|$($sets.Length)|*"){throw "Incomplete snapshot at $path"}
    [pscustomobject]@{Run=$run;Definitions=$defs;Sets=$sets}
}
$a=Read-CatalogIndex $Baseline 'IndexBaseline'
$b=Read-CatalogIndex $Candidate 'IndexRifle'
$n=$a.Definitions.Length
$differences=[System.Collections.Generic.List[string]]::new()
if($b.Definitions.Length -ne $n+5){throw "Expected exactly five new entries. Core $n candidate $($b.Definitions.Length)"}
for($i=0;$i -lt $n;$i++){
    if($a.Definitions[$i] -cne $b.Definitions[$i]){$differences.Add("$($a.Definitions[$i]) -> $($b.Definitions[$i])")}
}
if($a.Sets.Length -ne $b.Sets.Length){throw "Hardpoint set count changed"}
$slots=0
$added=0
for($i=0;$i -lt $a.Sets.Length;$i++){
    $before=$a.Sets[$i]
    $after=$b.Sets[$i]
    if($before -ceq $after){continue}
    if(!$after.StartsWith($before, [StringComparison]::Ordinal)){$differences.Add("Changed hardpoint: $before -> $after");continue}
    $extra=$after.Substring($before.Length).TrimStart(',') -split ','
    foreach ($row in $extra) {
        if([int]$row -lt $n -or [int]$row -ge $n+5){$differences.Add("Changed existing option: $before -> $after");break}
    }
    $slots++;$added+=$extra.Length
}
if($differences.Count){
    $differences | Select-Object -First 12
    throw "$($differences.Count) differences"
}
if($slots -eq 0){throw "No new VR-96 cargo options"}
"PASS $n stock definitions, hashes and lookup indices. $($a.Sets.Length) hardpoint sets. $added new VR-96 cargo options appended to $slots rows."
$b.Definitions[$n..($n+4)]
