#Requires -Version 7.2
[CmdletBinding()]
param(
    [string]$GamePath='C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option',
    [string]$CoreModels=(Join-Path $PSScriptRoot '../../../Source/Models.cs'),
    [string]$Report='Build/Checks/Offline.txt'
)
$ErrorActionPreference='Stop'
Push-Location (Join-Path $PSScriptRoot '../..')
try {
    if(!(Test-Path -LiteralPath $CoreModels -PathType Leaf)){throw 'Use -CoreModels with the matching NOInfantry Source/Models.cs for the geometry test.'}
    $g=$GamePath
    $record=[IO.Path]::GetFullPath($Report,$PWD.Path)
    [void][IO.Directory]::CreateDirectory((Split-Path -Parent $record))
    if ((Get-FileHash ./Build/Expansion/VCSInfantry.dll).Hash -ne (Get-FileHash ./Release/Addon/VCSInfantry.dll).Hash) { throw 'Rebuild and stage the same DLL before testing.' }
    $candidate=(Get-FileHash ./Build/Expansion/VCSInfantry.dll).Hash
    "Private checks / VCS Infantry 0.10.0","Candidate   $candidate","Core        $((Get-FileHash ./Build/Expansion/NOInfantry.dll).Hash)","" |Set-Content -LiteralPath $record -Encoding utf8
    $bad=@()
    $tests=@('Check-Grenades','Charges/Check-Session','Check-ReloadAndMasks','Check-StationSupply','MP/Check-Link','Follow/Check-Waypoints','Platoon/Check-Orders','Lead/Check-Track','Tactical/Check','Tactical/CheckHands','Stride/Check-Motion','Visuals/Check-Profiles','Fleet/Check-CabGeometry','Simulation/Run')
    foreach($case in $tests) {
      $cmd=@('-NoProfile','-File',"./Tests/$case.ps1")
      if ($case -eq 'Tactical/Check'){$cmd+=@('-Dll','./Build/Expansion/VCSInfantry.dll')}
      if ($case -eq 'Fleet/Check-CabGeometry'){$cmd+=@('-CoreModels',$CoreModels)}
      if ($case -in @('Check-ReloadAndMasks','MP/Check-Link','Follow/Check-Waypoints','Platoon/Check-Orders','Lead/Check-Track','Tactical/CheckHands','Stride/Check-Motion','Visuals/Check-Profiles')){$cmd+=@('-GamePath',$GamePath)}
      if ($case -eq 'Tactical/CheckHands'){$cmd+=@('-InfantryPath',"$PWD/Build/Expansion/NOInfantry.dll")}
      $lines=& pwsh @cmd 2>&1 |ForEach-Object {([string]$_).Replace($PWD.Path, '.').Replace($g,'Game')}
      $status=$LASTEXITCODE 
      if($status -ne 0){$bad+=$case}
      if((Get-FileHash ./Build/Expansion/VCSInfantry.dll).Hash -ne $candidate){ throw "Candidate changed in the middle of offline checks."}
      Add-Content -LiteralPath $record -Value (@("Tests/$case.ps1  exit $status") + @($lines) + @(''))
      Write-Output ("$case  exit $status  "+(($lines|Select-Object -Last 1) -join "").Substring(0,[Math]::Min(138,(($lines|Select-Object -Last 1) -join "").Length)))
    }
    if($bad.Count){throw ("Failed "+($bad -join ', '))}
} finally { Pop-Location }
