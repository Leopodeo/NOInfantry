#Requires -Version 7.0
param([string]$GamePath='C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option')
$ErrorActionPreference='Stop'
$publisher=Join-Path $GamePath 'BepInEx\plugins\com.nikkorap.blueprinter'
$dlls=@(Get-ChildItem -LiteralPath $publisher -File -Filter 'Blueprinter*.dll')
if ($dlls.Count -ne 1) {throw 'Expected one installed Blueprinter DLL.'}
& "$PSScriptRoot/Tests/Bootstrap/Build.ps1" -GamePath $GamePath
# Some scenarios share a dependency folder with another fixture. Never copy
# an entire plugin folder. Optional aircraft in it can alter a clean profile.
foreach ($fixture in 'Cannon','Charges','Deployment','DropMenu','Fleet','Hangar','Kit','LaunchChecks','Platoon','Scout','SharedLift','TrackPeers','Transport','TwinLens',
                    'Battery','CargoDelivery','CargoVehicle','Concurrent','Follow','Fortifications','Fpv','InputRoute',
                    'MedPurchase','Reinforcements','Resupply','RifleWorks','SeatMotion','Shells','SupportOrders','Tracker','Wing'){
    $leaf=if ($fixture -eq 'TrackPeers') {'NetBlueprinter'} else {'Blueprinter'}
    $path=Join-Path $PSScriptRoot "Tests/$fixture/$leaf"
    [void][IO.Directory]::CreateDirectory($path)
    Copy-Item -LiteralPath $dlls[0].FullName -Destination "$path/Blueprinter.dll" -Force
}
Write-Output 'Prepared the private menu guard and test copies of Blueprinter. No game files were changed.'
