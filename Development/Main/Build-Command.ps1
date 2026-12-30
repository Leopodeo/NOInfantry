param([switch]$Core,[switch]$Quick)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
$steam='C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option'
$models=Join-Path $steam 'BepInEx\plugins\NOInfantry\NOInfantryVisuals_0.8.35.nobp'
if($Core -or !(Test-Path Core/bin/NOInfantry.dll)){
  & ./Core/build.ps1 |Tee-Object -FilePath ./Build/corebuild.log | Where-Object {$_ -notmatch 'warning CS'}
}
& ./Build-Addon.ps1 |Tee-Object -FilePath ./Build/addonbuild.log
foreach ($d in @('Build/Expansion','Build/NOInfantry','Build/JoinFix/Pair')) {
  $null=New-Item $d -ItemType Directory -Force
  Copy-Item -LiteralPath Core/bin/NOInfantry.dll -Destination $d -Force
  Copy-Item -LiteralPath Build/VCSInfantry.dll -Destination $d -Force
  if(!(Test-Path "$d/NOInfantryVisuals_0.8.35.nobp")){Copy-Item -LiteralPath $models -Destination $d}
}
Copy-Item -LiteralPath Core/bin/NOInfantry.dll -Destination Release/Command -Force
if(!$Quick){& ./Verify-Expansion.ps1 -Cores @("$PSScriptRoot/Core/bin/NOInfantry.dll")}
Get-ChildItem Release/Command -Filter *.dll| Get-FileHash|ForEach-Object {"$([IO.Path]::GetFileName($_.Path)) $($_.Hash)"}
