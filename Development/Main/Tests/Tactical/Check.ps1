#Requires -Version 7.0
param([string]$Dll)
$ErrorActionPreference='Stop'
if ($Dll) {
    $assembly=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Resolve-Path $Dll).Path))
    $type=$assembly.GetType("NOInfantry.Squads.TacticalRules",$true)
    (Get-FileHash $Dll).Hash
} else {
    $types=Add-Type -Path "$PSScriptRoot/../../Source/TacticalRules.cs" -PassThru
    $type=$types|Where-Object Name -eq TacticalRules
    "Source rules only (compiled in memory)"
}
$passed=0
function Test-Rule($Method,$Expected,[object[]]$Values,$Description) {
    $call=$type.GetMethod($Method,[Reflection.BindingFlags]'Static,NonPublic')
    $actual=$call.Invoke($null,$Values)
    if($actual -ne $Expected){throw "$Description expected $Expected got $actual"}
    $script:passed++
    "PASS  $Description ($actual)"
}
foreach($index in 0..7) {
    $angle=$index*[Math]::PI/4
    Test-Rule Sector $index @([single][Math]::Sin($angle),[single](-[Math]::Cos($angle))) "Wheel direction $index"
}
Test-Rule Sector -1 @([single].05,[single].05) 'Neutral release cancels'
Test-Rule Sector -1 @([single]::NaN,[single]0) 'Invalid stick cancels'
Test-Rule Bearing 359 @([single](-1)) 'Wrap bearing north'
Test-Rule Bearing 180 @([single]180) 'South'
$packet=[byte[]]::new(39)
$packet[0]=1;$packet[4]=100;$packet[5]=20;$packet[18]=3
Test-Rule ValidOrder $true (,$packet) 'Complete order accepted for host validation'
Test-Rule ValidOrder $false (,[byte[]]::new(30)) 'Truncated packet'
$packet[5]=0
Test-Rule ValidOrder $false (,$packet) 'Missing assignment token'
$packet[5]=20;$packet[18]=255
Test-Rule ValidOrder $false (,$packet) 'Unrecognized instruction'
$packet[18]=3
foreach($at in 27,31,35) {
    [BitConverter]::GetBytes([single]::NaN).CopyTo($packet,$at)
    Test-Rule ValidOrder $false (,$packet) "Invalid coordinate offset $at"
    [BitConverter]::GetBytes([single]0).CopyTo($packet,$at)
}
Test-Rule Recoverable $true @([single]100,[single]101,[single]0,$false,$true) 'First lethal hit can incapacitate'
Test-Rule Recoverable $false @([single]100,[single]15,[single]0,$false,$true) 'Nonlethal hits stay native'
Test-Rule Recoverable $false @([single]100,[single]245,[single]0,$false,$true) 'Catastrophic damage remains lethal'
Test-Rule Recoverable $false @([single]100,[single]105,[single]19,$false,$true) 'Severe fire damage'
Test-Rule Recoverable $false @([single]42,[single]60,[single]0,$true,$true) 'No revive loop'
Test-Rule Recoverable $false @([single]55,[single]60,[single]0,$false,$false) 'No rescuers left'
Test-Rule MayTreat $true @([single]6.5,$true,$false,$false) 'Stationary rescuer in reach'
Test-Rule MayTreat $false @([single]8.5,$true,$false,$false) 'Out of reach'
Test-Rule MayTreat $false @([single]1,$false,$false,$false) 'Obstruction prevents treatment'
Test-Rule MayTreat $false @([single]1,$true,$true,$false) 'Movement interrupts treatment'
Test-Rule MayTreat $false @([single]1,$true,$false,$true) 'Cannot fire while reviving'
Test-Rule Expired $false @([single]5,[single]4.4) 'Treatment heartbeat present'
Test-Rule Expired $true @([single]5,[single]3.8) 'Lost input stops treatment'
Test-Rule EvacGrace ([single]27) @($true,[single]27,[single]12) 'Inbound preserves the remaining rescue time'
Test-Rule EvacGrace ([single]0) @($false,[single]27,[single]12) 'Clock runs again after recall'
Test-Rule EvacGrace ([single]9) @($true,[single]27,[single]521) 'Remaining hold budget carries over to another flight'
Test-Rule EvacGrace ([single]0) @($true,[single]1,[single]530) 'Repeated requests cannot stop the clock forever'
Test-Rule EvacGrace ([single]0) @($true,[single](-1),[single]0) 'Clock reset never removes remaining time'
Test-Rule InSector $true @([single]0,[single]1,[single]32) 'Area watch includes the 32 m boundary'
Test-Rule InSector $false @([single]23,[single]0,[single]23) 'Exclude corners outside the watch circle'
Test-Rule InSector $false @([single]0,[single]26,[single]0) 'Exclude a contact well above the marked ground'
Test-Rule InSector $false @([single]0,[single]0,[single]::NaN) 'Reject corrupt watch coordinates'
"PASS  $passed tactical rule checks"
