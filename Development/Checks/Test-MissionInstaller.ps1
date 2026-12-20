$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
Add-Type -Path (Join-Path $root 'Source\BundledMissionInstaller.cs')
$fixture=Join-Path $PSScriptRoot ('fixture-'+[Guid]::NewGuid().ToString('N'))
$plugin=Join-Path $fixture 'NOInfantry'
$player=Join-Path $fixture 'UserData'
$messages=[Collections.Generic.List[string]]::new()
$warn=[Collections.Generic.List[string]]::new()
$log=[Action[string]]{param($s) $messages.Add($s)}
$warning=[Action[string]]{param($s) $warn.Add($s)}
function Check([bool]$condition,[string]$name) { if(!$condition){throw "FAIL: $name"}; "PASS: $name" }
function RunInstall([string]$p=$plugin,[string]$d=$player){ [NOInfantry.Squads.BundledMissionInstaller]::Install($p,$d,$log,$warning) }
function Mission([string]$name,[string]$base=(Join-Path $plugin 'Missions')) {
  $dir=Join-Path $base $name
  New-Item -ItemType Directory -Path $dir -Force | Out-Null
  Set-Content -LiteralPath (Join-Path $dir ($name+'.json')) -Value '{"fixture":true}' -Encoding utf8 -NoNewline
  Set-Content -LiteralPath (Join-Path $dir 'meta.json') -Value ('{"FileName":"'+$name+'"}') -Encoding utf8 -NoNewline
  $dir
}
New-Item -ItemType Directory -Path $plugin -Force | Out-Null
Check ((RunInstall) -eq 0 -and !(Test-Path -LiteralPath $player)) 'Missing bundle is no-op; does not create user data'
$good=Mission 'Fixture A'
$other=Mission 'Fixture B'
$dest=Join-Path $player 'Missions'
Check ((RunInstall) -eq 2) 'Install two native mission folders into fresh user data'
Check ((Get-FileHash -LiteralPath (Join-Path $good 'Fixture A.json')).Hash -eq (Get-FileHash -LiteralPath (Join-Path $dest 'Fixture A\Fixture A.json')).Hash) 'Mission bytes identical'
Check ((Get-FileHash -LiteralPath (Join-Path $good 'meta.json')).Hash -eq (Get-FileHash -LiteralPath (Join-Path $dest 'Fixture A\meta.json')).Hash) 'Metadata bytes identical'
Check ((RunInstall) -eq 0) 'Repeated startup does not overwrite existing copy'
Set-Content -LiteralPath (Join-Path $dest 'Fixture A\Fixture A.json') -Value '{"userEdited":true}' -NoNewline
Set-Content -LiteralPath (Join-Path $good 'Fixture A.json') -Value '{"bundleV2":true}' -NoNewline
Check ((RunInstall) -eq 0 -and (Get-Content -LiteralPath (Join-Path $dest 'Fixture A\Fixture A.json') -Raw) -eq '{"userEdited":true}') 'Preserve user edits even when bundled mission changes'
$partial=Mission 'Fixture partial'
New-Item -ItemType Directory -Path (Join-Path $dest 'Fixture partial') | Out-Null
Set-Content -LiteralPath (Join-Path $dest 'Fixture partial\user.txt') -Value 'preserve' -NoNewline
Check ((RunInstall) -eq 0 -and !(Test-Path -LiteralPath (Join-Path $dest 'Fixture partial\meta.json'))) 'Do not populate pre-existing partial player folders'
$extra=Mission 'Fixture extra'
Set-Content -LiteralPath (Join-Path $extra 'extra.exe') -Value 'synthetic data only'
Check ((RunInstall) -eq 0 -and !(Test-Path -LiteralPath (Join-Path $dest 'Fixture extra'))) 'Reject extra files such as executable extensions'
$nested=Mission 'Fixture nested'
New-Item -ItemType Directory -Path (Join-Path $nested 'nested') | Out-Null
Check ((RunInstall) -eq 0 -and !(Test-Path -LiteralPath (Join-Path $dest 'Fixture nested'))) 'Reject nested directories'
$missingMeta=Join-Path (Join-Path $plugin 'Missions') 'Fixture missing'
New-Item -ItemType Directory -Path $missingMeta | Out-Null
Set-Content -LiteralPath (Join-Path $missingMeta 'Fixture missing.json') -Value '{}'
Check ((RunInstall) -eq 0 -and !(Test-Path -LiteralPath (Join-Path $dest 'Fixture missing'))) 'Reject incomplete native mission data'
$colliding=Mission 'Fixture collision'
Set-Content -LiteralPath (Join-Path $dest 'Fixture collision') -Value 'user-file'
Check ((RunInstall) -eq 0 -and (Get-Content -LiteralPath (Join-Path $dest 'Fixture collision') -Raw).Trim() -eq 'user-file') 'Do not replace an existing file at destination folder name'
Check ((RunInstall $player $player) -eq 0) 'Source and target identical: no-op'
$external=Mission 'Fixture linked' (Join-Path $fixture 'Outside')
$linked=Join-Path (Join-Path $plugin 'Missions') 'Fixture linked'
$junctionCreated=$false
try { New-Item -ItemType Junction -Path $linked -Target $external | Out-Null; $junctionCreated=$true } catch { "SKIP: Source junction creation unavailable ($($_.Exception.Message))" }
if($junctionCreated){Check ((RunInstall) -eq 0 -and !(Test-Path -LiteralPath (Join-Path $dest 'Fixture linked'))) 'Reject source junction'}
$junctionPlayer=Join-Path $fixture 'JunctionPlayer'
$externalDest=Join-Path $fixture 'OutsideDestination'
New-Item -ItemType Directory -Path $junctionPlayer,$externalDest | Out-Null
$junctionCreated=$false
try { New-Item -ItemType Junction -Path (Join-Path $junctionPlayer 'Missions') -Target $externalDest | Out-Null; $junctionCreated=$true } catch { "SKIP: Destination junction creation unavailable ($($_.Exception.Message))" }
if($junctionCreated){Check ((RunInstall $plugin $junctionPlayer) -eq 0 -and @(Get-ChildItem -LiteralPath $externalDest).Count -eq 0) 'Reject destination junction without writing outside user root'}
Check (@(Get-ChildItem -LiteralPath $player -Filter 'NOInfantry-MissionInstall-*').Count -eq 0) 'No temporary install folders left behind'
Check ($warn.Count -ge 3) 'Skipped malformed paths and files are logged'
"Completed available synthetic file-install checks; skipped cases explicitly listed."
"Fixture path: $fixture"

