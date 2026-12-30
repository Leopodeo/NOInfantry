#Requires -Version 7.0
param([Parameter(Mandatory)][string]$RunPath)
$ErrorActionPreference='Stop'
$root=(Resolve-Path -LiteralPath $RunPath).Path
$report=Get-Content -Raw -LiteralPath "$root\verdict.json"|ConvertFrom-Json
$issues=[Collections.Generic.List[string]]::new()
Write-Output $report.headline
if ($report.verdict -ne 'PASS') { $issues.Add("Framework verdict $($report.verdict)") }
$network=Test-Path -LiteralPath "$root\peers"
$profiles=if ($network) { @('host','client') } else { @('local') }
foreach($peer in $profiles) {
    $folder=if ($network) { "$root\peers\$peer" } else { $root }
    $f=Get-ChildItem -LiteralPath $folder -Recurse -Filter 'LogOutput.log' |Sort-Object {$_.FullName.Length}|Select-Object -First 1
    if (!$f) { $issues.Add("Missing $peer log");continue }
    $log=Get-Content -LiteralPath $f.FullName
    $player=Get-Content -LiteralPath "$folder\player.log"
    $evidence=@($log -match '\] (LASER|BEAMNET) ')
    $evidence|Where-Object {$_ -match ' sustained | cut stale | expired | released | complete '}
    $bursts=if ($network) { @($evidence -match 'BEAMNET sustained .*mask=True command=True visible=True') }
        else { @($evidence -match 'LASER sustained .*held=True command=True mask=True beam=True reserved=True') }
    if (@($bursts).Count -ne 2) { $issues.Add("$peer expected two distinct native beams") }
    if ($network) {
        if (!($evidence -match 'BEAMNET expired .*mask=False command=False visible=False')) { $issues.Add("$peer timeout handback") }
        if ($peer -eq 'host') {
            if (!($evidence -match 'BEAMNET host cut stale input .*mask=False command=False')) { $issues.Add('stale input cutoff') }
            if (!($evidence -match 'BEAMNET released .*grace=True expired=True owner=True')) { $issues.Add('replacement handback') }
        }
    } elseif (!($evidence -match 'LASER complete .*mask=False beam=False reserved=False .*safe=True protected=True unchanged=True')) {
        $issues.Add('final AI handback or protection laser')
    }
    # Keep launch/headless diagnostics visible separately from any new failures.
    $known='Unable to start Unity log writer|was not preloaded by menu'
    if ($peer -eq 'client') { $known+="|Kernel 'BuildCloudDepth' not found|Disconnected from AutoConnect, closing automatically" }
    $errors=@($log -match '^\[(Error|Fatal)'|Where-Object {$_ -notmatch $known})
    $errors+=@($player -match '^\S*Exception[: ]|^Crash!!!|^Fatal Error'|Where-Object {$_ -notmatch $known})
    $baseline=@($log -match '^\[(Error|Fatal)'|Where-Object {$_ -match $known})
    Write-Output "$peer standard launch/headless log lines $($baseline.Count), other errors $($errors.Count)"
    if ($errors.Count) {
        $issues.Add("Unexpected $peer log errors")
        $errors|Sort-Object -Unique|Select-Object -First 6
    }
}
if ($issues.Count) { throw ($issues -join ', ') }
