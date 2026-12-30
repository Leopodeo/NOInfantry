# Check pure gameplay rules on the exact player assembly, without loading Unity.
param([string]$Dll="$PSScriptRoot/../Release/Addon/VCSInfantry.dll")
$ErrorActionPreference='Stop'
$assembly=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Resolve-Path $Dll).Path))
$rules=$assembly.GetType("NOInfantry.Squads.VcsGrenadeRules",$true)
function Test-GrenadeRule($Name,$Expected,[object[]]$Values,$Description) {
    $method=$rules.GetMethod($Name,[Reflection.BindingFlags]'Static,NonPublic')
    $value=$method.Invoke($null,$Values)
    if($value -ne $Expected){throw "$Description expected $Expected got $value"}
    "PASS  $Description ($value)"
}
(Get-FileHash $Dll).Hash
Test-GrenadeRule Frags 3 @($false,$false,$false) "Regular soldier"
Test-GrenadeRule Frags 4 @($true,$false,$false) "Assault soldier"
Test-GrenadeRule Frags 5 @($false,$false,$true) "RPG or demolition"
Test-GrenadeRule Frags 6 @($true,$true,$false) "Assault grenadier"
Test-GrenadeRule Screens 2 @($false,$false,$false) "Standard smoke"
Test-GrenadeRule Screens 3 @($false,$true,$false) "Recon smoke"
Test-GrenadeRule Radius 8 @([single]3) "Full radius after 3 seconds"
Test-GrenadeRule Opacity 1 @([single]22) "Full opacity before fade"
Test-GrenadeRule Opacity 0 @([single]26) "Expired cloud"
Test-GrenadeRule Occludes $true @([single]50,[single]25,[single]0,[single]8,[single]1) "Sightline through cloud"
Test-GrenadeRule Occludes $false @([single]50,[single]25,[single]64,[single]8,[single]1) "Tangent"
Test-GrenadeRule Occludes $false @([single]50,[single]25,[single]81,[single]8,[single]1) "Passing outside"
Test-GrenadeRule Occludes $false @([single]10,[single]25,[single]0,[single]8,[single]1) "Cloud past target"
Test-GrenadeRule Occludes $false @([single]50,[single]-10,[single]0,[single]8,[single]1) "Behind observer"
Test-GrenadeRule Occludes $true @([single]50,[single]0,[single]0,[single]8,[single]1) "Observer inside"
Test-GrenadeRule Occludes $true @([single]50,[single]50,[single]0,[single]8,[single]1) "Target inside"
Test-GrenadeRule Occludes $false @([single]50,[single]25,[single]0,[single]8,[single]0) "Visibility restored"

Test-GrenadeRule ScreenNeeded $true @($true,$false,$false,$false) "Withdrawal"
Test-GrenadeRule ScreenNeeded $true @($false,$true,$true,$true) "Exposed advance under fire"
Test-GrenadeRule ScreenNeeded $false @($false,$true,$false,$true) "Quiet advance"
Test-GrenadeRule ScreenNeeded $false @($false,$true,$true,$false) "Already screened by cover"
Test-GrenadeRule FragCandidate $true @($false,[single]26) "Exposed or covered within range"
Test-GrenadeRule FragCandidate $false @($true,[single]26) "Hidden by smoke"
Test-GrenadeRule FragCandidate $false @($false,[single]13) "Too close"
Test-GrenadeRule FragCandidate $false @($false,[single]37) "Beyond range"
Test-GrenadeRule FriendlyClear $false @([single]324) "Friendly inside exclusion zone"
Test-GrenadeRule FriendlyClear $true @([single]441) "Friendly outside exclusion zone"
Test-GrenadeRule Priority 4 @(2,$false) "Exposed pair"
Test-GrenadeRule Priority 3 @(1,$true) "Covered single below exposed pair"
Test-GrenadeRule Lead ([single]6.6) @([single]2,[single]0) "Movement through fuse"
Test-GrenadeRule Lead 0 @([single]2,[single]1) "Stale movement"
Test-GrenadeRule Lead 12 @([single]8,[single]0) "Bound prediction"
