#Requires -Version 7.0
param([string]$GamePath='C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option',[switch]$CheckOnly)
& "$PSScriptRoot/Build.ps1" -GamePath $GamePath -Evac -CheckOnly:$CheckOnly
