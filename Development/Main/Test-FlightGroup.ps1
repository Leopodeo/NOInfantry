param([Parameter(Mandatory)][string]$Cases)
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$problems=@()
foreach ($case in $Cases.Split(',')) {
 if ($case -notmatch '^[A-Za-z0-9_-]+/[A-Za-z0-9_-]+$') {throw 'Expected suite/scenario'}
 if (Get-Process NuclearOption -ErrorAction SilentlyContinue) {throw 'External session found. No games will be touched.'}
 $log="Build/QA-"+($case.Replace('/','-'))+".txt"
 $start=Get-Date
 "Starting $case at $start"
 $options=@()
 if($case -like 'Arrival/*'){$options=@('-Speed','2')}
 if($case -in @('CargoPicker/Picker','Tracker/Tracker','Wing/KestrelSight','Hangar/Chutes','Care/Marksman','Operators/AirSymbols')){$options=@('-Resolution','1600x900')}
 if($case -like 'Transport/Jump*'){$options=@('-Resolution','1280x720','-BuildMode','Jump')}
 if($case -in @('Tube/Tracked','Battery/Shells','Wing/Wing','Fpv/FpvAcroPeers','Fortifications/PortSurvey')){$options=@('-Resolution','1280x720')}
 & pwsh -NoProfile -File ./Test-Candidate.ps1 -Case $case -Rebuild @options *> $log
 $result=$LASTEXITCODE
 $name=$case.Split('/')[1]
 $d=Get-ChildItem .agentic/runs -Filter "*QA-$name" -Directory | Where-Object LastWriteTime -ge $start | Sort-Object Name -Descending | Select-Object -First 1
 if($d -and (Test-Path "$($d.FullName)/story.md")){
   Get-Content "$($d.FullName)/story.md" -First 5
 }else{ Get-Content $log -First 6 }
 "$case result $result"
 if($result -gt 2){throw "Runner failure for $case ($result)"}
 if($result){$problems+=@($case)}
 # The runner can finish writing its report before the game process
 # has finished shutting down. Never close a separate game session.
 for ($i=0;$i -lt 15;$i++){
   Start-Sleep -Seconds 1
   if (!(Get-Process NuclearOption -ErrorAction SilentlyContinue)){break}
 }
}

if($problems.Count -gt 0){Write-Output ("Review required for "+($problems -join ", "));exit 1}
