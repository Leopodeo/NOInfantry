#Requires -Version 7.0
# Read-only postflight audit. Keep the framework verdict and both engine logs.
param([Parameter(Mandatory)][string]$RunPath)
$ErrorActionPreference='Stop'
$root=(Resolve-Path -LiteralPath $RunPath).Path
$report=Get-Content -Raw -LiteralPath "$root\verdict.json"|ConvertFrom-Json
$logFile=Get-ChildItem -LiteralPath $root -Recurse -Filter 'LogOutput.log' | Sort-Object {$_.FullName.Length} | Select-Object -First 1
if (!$logFile) { throw "No game log available. $($report.headline)" }
$log=Get-Content -LiteralPath $logFile.FullName
$events=Get-Content -LiteralPath "$root\player.log"
$problems=[Collections.Generic.List[string]]::new()
$stock=@(Import-Csv -LiteralPath "$PSScriptRoot\Stock.tsv" -Delimiter ([char]9))
$fixed=@('CRAMTrailer1','LaserTrailer1','RadarContainer1','SAMTrailer1','SAMTurret1')
$beamAdapter=(@($log -match 'FLEET catalogue .* beamAdapter=True').Count -eq 1)
Write-Output $report.headline
if ($report.verdict -ne 'PASS') { $problems.Add("Framework verdict $($report.verdict) $($report.reason)") }
foreach ($row in $stock) {
    $id=[regex]::Escape($row.jsonKey)
    $prefix="\] FLEET $id "
    $definition=@($log -match "\] CATALOG $id \|")
    if ($definition.Count -ne 1) { $problems.Add("Missing/duplicate catalogue row $id") }
    $driver=@($log -match ($prefix+'Driver '))
    if ($row.jsonKey -in $fixed) {
        if ($driver.Count) { $problems.Add("Unexpected drive of fixed unit $id") }
        continue
    }
    if ($driver.Count -ne 1) { $problems.Add("Driver $id");continue }
    $armed=$driver[0] -notmatch ' mounts= speed='
    if ($definition.Count -and $definition[0] -match 'guns=(\d+) launchers=(\d+) lasers=(\d+)') {
        # A Spearhead protection laser is never a manual station. Strategic
        # launchers are inaccessible. The two conventional TBM HE racks
        # are ordinary non-strategic mounts on the tested stock build.
        # Only the MSV can opt into a beam seat.
        $laserCount=[int]$Matches[3]
        $expected=([int]$Matches[1]+[int]$Matches[2] -gt 0) -and $row.jsonKey -notmatch '-TBM-N$'
        if ($row.jsonKey -match '-TBM$' -and $driver[0] -notmatch ' mounts=TBM HE speed=') {
            $problems.Add("Conventional TBM rack changed on $id")
        }
        if ($row.jsonKey -eq 'Truck2-LADS') {
            $expected=$beamAdapter
            if ($laserCount -ne 1) { $problems.Add("MSV laser prefab changed") }
        }
        if ($row.jsonKey -eq 'MBT1' -and ($laserCount -ne 1 -or $driver[0] -notmatch 'beam=False')) {
            $problems.Add("Spearhead protection laser was not kept separate")
        }
        if ($expected -ne $armed) { $problems.Add("Check available mounted weapons on $id") }
    }
    foreach($seat in 'Commander','Gunner') {
        if (@($log -match ($prefix+$seat+' ')).Count -ne [int]$armed) { $problems.Add("$id $seat count") }
    }
    if (@($log -match "\] FLEET release $id .* pass ").Count -ne 1) { $problems.Add("Missing/duplicate handback $id") }
}
$end=@($log -match '\] FLEET complete=')
if ($end.Count -ne 1 -or $end[0] -notmatch 'complete=True catalog=49 fixed=5 drivers=44 ') { $problems.Add("Unexpected totals") }
$end|ForEach-Object { Write-Output $_ }
$failures=@($log -match '^\[(Error|Fatal)'|Where-Object {$_ -notmatch 'Unable to start Unity log writer|was not preloaded by menu'})
$failures+=@($events -match '^\w+(?:\.\w+)*Exception[: ]|^\w*Exception:|^Crash!!!|^Fatal Error')
if ($failures.Count) {
    $problems.Add("$($failures.Count) unexpected engine errors")
    $failures | Sort-Object -Unique |Select-Object -First 8
}
if ($report.headline -match '^\S+\s+Fleet\b' -or ($end.Count -and $end[0] -match 'captured=[1-9]')) {
    $scenario=Get-Content -Raw -LiteralPath "$PSScriptRoot\Fleet.scenario.jsonc"|ConvertFrom-Json
    $shots=@($scenario.steps|Where-Object {$_.screenshot}|ForEach-Object {$_.screenshot.name})
    foreach ($name in $shots) {
        $path="$root\shots\$name"
        if (!(Test-Path -LiteralPath "$path.png") -or !(Test-Path -LiteralPath "$path.json")) {
            $problems.Add("Missing $name")
            continue
        }
        $state=(Get-Content -Raw -LiteralPath "$path.json"|ConvertFrom-Json).mods.'leo.vcs.fleet'
        if (!$state -or $state.capture -ne ($name -replace '^\d+-','') -or !$state.parked -or !$state.noShots -or !$state.unchanged) {
            $problems.Add("Wrong frame state $name")
        }
    }
    Write-Output "Expected shots $($shots.Count)"
}
if ($problems.Count) { throw ($problems -join ', ') }
Write-Output "Catalogue, crew stations, native handback and run logs verified."
