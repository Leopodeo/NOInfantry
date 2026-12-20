$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$dist=Join-Path $root 'Distribution\NOInfantry'
$dll=Join-Path $dist 'NOInfantry.dll'
$asm=[Reflection.Assembly]::LoadFrom($dll)
$type=$asm.GetType('NOInfantry.Squads.BundledMissionInstaller',$true)
$method=$type.GetMethod('Install',[Reflection.BindingFlags]'Public,Static')
$player=Join-Path $PSScriptRoot ('approved-fixture-'+[Guid]::NewGuid().ToString('N'))
$missionRoot=Join-Path $player 'Missions'
$messages=[Collections.Generic.List[string]]::new()
$warnings=[Collections.Generic.List[string]]::new()
$log=[Action[string]]{param($s) $messages.Add($s)}
$warning=[Action[string]]{param($s) $warnings.Add($s)}
function RunInstall { $method.Invoke($null,[object[]]@([string]$dist,[string]$player,[Action[string]]$log,[Action[string]]$warning)) }
function Check([bool]$condition,[string]$name) { if(!$condition){throw "FAIL: $name"}; "PASS: $name" }
"Candidate DLL SHA256: "+(Get-FileHash -LiteralPath $dll).Hash
Check ((RunInstall) -eq 2) 'Actual compiled DLL copied both approved missions into fresh isolated directory'
Check ((@(Get-ChildItem -LiteralPath $missionRoot -Directory).Name | Sort-Object) -join ',' -eq 'Extraction,Population') 'Exactly the two approved missions only'
foreach($name in 'Population','Extraction'){
 foreach($f in "$name.json",'meta.json'){
  $s=Join-Path $dist "Missions\$name\$f"
  $d=Join-Path $missionRoot "$name\$f"
  Check ((Get-FileHash -LiteralPath $s).Hash -eq (Get-FileHash -LiteralPath $d).Hash) "$name/$f byte-identical"
 }
 $meta=Get-Content -LiteralPath (Join-Path $missionRoot "$name\meta.json") -Raw | ConvertFrom-Json
 Check ($meta.FileName -eq $name) "$name native meta.FileName matches"
 $j=Get-Content -LiteralPath (Join-Path $missionRoot "$name\$name.json") -Raw | ConvertFrom-Json -Depth 100
 Check ($j.JsonVersion -eq 6 -and $j.MapKey.Path -eq 'Terrain1') "$name JSON parses, same native map/version"
}
Check ((RunInstall) -eq 0) 'Repeated startup does not overwrite existing mission folders'
$edited=Join-Path $missionRoot 'Population\Population.json'
[IO.File]::AppendAllText($edited,"`r`n ")
$editedHash=(Get-FileHash -LiteralPath $edited).Hash
Check ((RunInstall) -eq 0 -and (Get-FileHash -LiteralPath $edited).Hash -eq $editedHash) 'Edited player copy stays unchanged'
Check ($warnings.Count -eq 0) 'No installer warnings on approved files'
Check (@(Get-ChildItem -LiteralPath $player -Filter 'NOInfantry-MissionInstall-*').Count -eq 0) 'No staging folders left behind'
"All 14 approved-mission package checks passed."

