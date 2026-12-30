param([Parameter(Mandatory=$true)][string]$Case,[switch]$Rebuild,[string]$Resolution,[string]$Speed='',[string]$BuildMode='',[switch]$Lint)
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$af="$env:USERPROFILE\Documents\Codex\NO-Agentic-Framework"
$tool="$af/.cache/tools/no-agentic.exe"
$scenario=(Resolve-Path "./Tests/$Case.scenario.jsonc").Path
$dir=Split-Path $scenario
$build="$dir/Build.ps1"
if($Rebuild -and (Test-Path $build)){
 if($BuildMode -eq 'Jump'){& $build -Jump}else{& $build}
}
$name=Split-Path $scenario -Leaf
$prefix=Split-Path $dir -Leaf
$active="$dir/QA-$name"
$data=Get-Content $scenario -Raw|ConvertFrom-Json -AsHashtable -Depth 100
$profiles=if($data.peers){$data.peers.Values}else{$data}
foreach($entry in $profiles){
 if($entry.mods -ne 'clean'){throw "Expected a clean game profile"}
 # The first selected stock menu item can steal the clean runner's mission while it loads.
 if(!($entry.plugins -match "MenuGuard")){$entry.plugins=@("../Bootstrap/MenuGuard") + @($entry.plugins)}
 if(!$entry.config){$entry.config=@{}}
 if(!$entry.config['leo.vcs.infantry']){$entry.config['leo.vcs.infantry']=@{}}
 $entry.config['leo.vcs.infantry']['General']=@{BattleSpaceEnabled=$true}
}
$data|ConvertTo-Json -Depth 100|Set-Content -LiteralPath $active -Encoding utf8NoBOM
& $tool lint $active
if($LASTEXITCODE){throw "Scenario lint failed"}
if($Lint){return}
if(Get-Process NuclearOption -ErrorAction SilentlyContinue){throw 'Another game is running. Leave it untouched.'}
$args0=@('run',$active,'--no-activate')
if($Speed){$args0+=@('--speed',$Speed)}else{$args0+='--realtime'}
if($Resolution){$args0+=@('--resolution',$Resolution)}
$stamp=(Get-Date).ToUniversalTime().ToString('HHmmss')
$log="Build/$stamp-$prefix-$name.log"
& $tool @args0 2>&1 |Tee-Object -FilePath $log |Select-Object -Last 9
$status=$LASTEXITCODE
"EXIT $status  LOG $log"
if($status){exit $status}
