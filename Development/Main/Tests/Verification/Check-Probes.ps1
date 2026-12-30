#Requires -Version 7.2
# Compile private probes and validate the run plan. This script never starts the game.
[CmdletBinding()]
param(
    [string]$GamePath='C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option',
    [string]$Framework='no-agentic',
    [string]$Report='Build/Checks/ProbeChecks.txt',
    [string[]]$Case,
    [switch]$BuildOnly,
    [switch]$LintOnly
)
$ErrorActionPreference='Stop'
if ($BuildOnly -and $LintOnly) {throw 'Choose one stage or omit both switches for a full check.'}
Push-Location (Join-Path $PSScriptRoot '../..')
try {
    $record=[IO.Path]::GetFullPath($Report,$PWD.Path)
    [void][IO.Directory]::CreateDirectory((Split-Path -Parent $record))
    $candidate=(Get-FileHash ./Build/Expansion/VCSInfantry.dll).Hash
    $base=(Get-FileHash ./Build/Expansion/NOInfantry.dll).Hash
    $all=Get-Content -Raw -LiteralPath "$PSScriptRoot/Plan.json" | ConvertFrom-Json -AsHashtable
    $wanted=if ($Case) {$Case} else {$all.Keys}
    $probes=[ordered]@{'Bootstrap'=@('Bootstrap','')}
    $files=@()
    foreach ($name in $wanted) {
        if (!$all.Contains($name)) {throw "Unknown case $name"}
        $item=$all[$name]
        $suite=[string]$item.suite
        $probe=[string]$item.probe
        if ($suite -notmatch '^\w+$' -or $name -notmatch '^\w+$' -or $probe -notmatch '^\w*$') {throw "Check entry $name"}
        $probes["$suite $probe".Trim()]=@($suite,$probe)
        $files+="Tests/$suite/$name.scenario.jsonc"
    }
    $banner=@('Private probes / VCS Infantry 0.10.0',"Candidate   $candidate","Core        $base",'')
    if ($LintOnly -and (Test-Path -LiteralPath $record)) {
        $prior=Get-Content -LiteralPath $record -First 4
        if($prior[1] -ne $banner[1] -or $prior[2] -ne $banner[2]) {throw 'Recompile probes for the current DLL pair first.'}
    } else {
        Set-Content -LiteralPath $record -Value $banner -Encoding utf8
    }
    $bad=@()
    if (!$LintOnly) {
        foreach ($variant in $probes.Keys) {
            $suite,$probe=$probes[$variant]
            $build=if($probe -eq 'NetBuild'){'Build-Net.ps1'}elseif($probe -eq 'IndexBuild'){'Build-Index.ps1'}else{'Build.ps1'}
            $cmd=@('-NoProfile','-File',"./Tests/$suite/$build",'-GamePath',$GamePath)
            if ($probe -and $probe -notin @('NetBuild','IndexBuild')) {$cmd+="-$probe"}
            $lines=& pwsh @cmd 2>&1 |ForEach-Object {([string]$_).Replace($PWD.Path, '.').Replace($GamePath,'Game')}
            $status=$LASTEXITCODE
            Add-Content -LiteralPath $record -Value (@("Tests/$variant  exit $status") + @($lines) + @(''))
            if ($status -ne 0) {$bad+=$variant; Write-Warning ("Probe $variant failed " + ($lines -join ' '))}
        }
        Write-Output ("Built "+$probes.Count+" probe variants, "+$bad.Count+" failed.")
    }
    foreach ($file in $files) {
        $name=[IO.Path]::GetFileName($file).Split('.')[0]
        if (!(Test-Path -LiteralPath $file)) {$bad+=$name; Write-Warning "Missing scenario $file"; continue}
        $definition=Get-Content -Raw -LiteralPath $file | ConvertFrom-Json -AsHashtable
        if ([bool]$definition.peers -ne [bool]$all[$name].multiplayer) {$bad+=$name; Write-Warning "Wrong peer profile in plan for $name"}
        if ($BuildOnly) {continue}
        $lines=& $Framework lint "./$file" 2>&1 |ForEach-Object {([string]$_).Replace($PWD.Path, '.').Replace($GamePath,'Game')}
        $status=$LASTEXITCODE
        Add-Content -LiteralPath $record -Value @($lines)
        if ($status -ne 0) {$bad+=$file; Write-Warning ("Lint $name failed " + ($lines -join ' '))}
    }
    if ($candidate -ne (Get-FileHash ./Build/Expansion/VCSInfantry.dll).Hash -or $base -ne (Get-FileHash ./Build/Expansion/NOInfantry.dll).Hash) {throw 'Staged pair changed during verification.'}
    if ($bad.Count) {throw ('Failed '+($bad -join ', '))}
    if (!$BuildOnly) {Write-Output ("Linted "+$files.Count+" scenarios.")}
} finally {Pop-Location}
