#Requires -Version 7.0
# Run in a fresh pwsh process. The three endpoints share a clock, never a VcsLink.
$ErrorActionPreference='Stop'
$root=(Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
function Read-SimulationSource([string]$name) {
    Get-Content -Raw -LiteralPath (Join-Path $root $name)
}
function Get-SimulationSection([string]$code,[string]$first,[string]$after='') {
    $start=$code.IndexOf($first,[StringComparison]::Ordinal)
    if($start -lt 0){throw "Simulation source marker is missing '$first'"}
    if(!$after){return $code.Substring($start)}
    $end=$code.IndexOf($after,$start+$first.Length,[StringComparison]::Ordinal)
    if($end -lt 0){throw "Simulation cannot find '$after' following '$first'"}
    $code.Substring($start,$end-$start)
}
$link=Read-SimulationSource 'Source/Link.cs'
$core=Read-SimulationSource 'Source/Vcs.cs'
$kit=Read-SimulationSource 'Source/Kit.cs'
$owner=if(Test-Path (Join-Path $root 'Core/SquadOwnership.cs')) {
    Read-SimulationSource 'Core/SquadOwnership.cs'
} else { Read-SimulationSource 'Base/SquadOwnership.cs' }
$commands=Read-SimulationSource 'Core/SquadCommands.cs'
$stance=Get-SimulationSection $commands 'internal const string Unavailable=' 'if(action==9)'
$guards=Read-SimulationSource 'Source/TransportGuards.cs'
$passengerGuard=Get-SimulationSection $guards 'internal static bool CanOrderPassengers(' 'static bool CrewPickup('
$guardClass=Get-SimulationSection $guards 'static bool PilotCommand(' '[HarmonyPatch(typeof(AircraftBoardingOrder)'
$stanceGuard=$guardClass.Substring(0,$guardClass.LastIndexOf('}')).Replace('static bool PilotCommand(', 'internal static bool PilotCommand(')
# Reproduce the exact permission substitution installed by SelectedCargo.
$stance=$stance.Replace('SquadOwnership.CanCommand(s,player)','VcsTransport.PilotCommand(s,player,action)')
$formation=Read-SimulationSource 'Source/Formation.cs'
$passengers=Read-SimulationSource 'Source/TransportPassengers.cs'
$transport=Read-SimulationSource 'Source/Transport.cs'
$selection=Read-SimulationSource 'Source/PassengerSelection.cs'
$ns='namespace NOInfantry.Squads'
$headers=Get-SimulationSection $link 'using System;' $ns
$stateMachine=Get-SimulationSection $link $ns
$rideSource=Read-SimulationSource 'Source/Transit.cs'
$rideGuard=Get-SimulationSection $rideSource 'enum Leg:byte' 'internal static void Read('
$rideWire=Get-SimulationSection $rideSource 'internal static void Release(' '[HarmonyPostfix'
$rideAdapter=Read-SimulationSource 'Tests/Simulation/Cabin.cs' 
$inputType=Get-SimulationSection $core 'internal struct VcsInput' 'internal static class VcsRules'
$rules=Get-SimulationSection $core 'internal static class VcsRules' '[BepInPlugin('
$slots=Get-SimulationSection $kit 'internal const byte Count=' 'internal static byte Slot'
$ownership=(Get-SimulationSection $owner $ns).Replace($ns,'namespace Base')
# Use the actual approval, identity and handoff predicates. Apply the real
# formation postfix explicitly in Shims.cs without loading Harmony or Unity.
$playerGuard=Get-SimulationSection $formation 'static readonly Dictionary<Squad,Player> deployed' '[HarmonyPostfix'
$checkOwner=Get-SimulationSection $formation 'static void CheckOwner(' '[HarmonyPostfix'
$holder=Get-SimulationSection $passengers 'internal static partial class VcsDeployment'
$operators=Get-SimulationSection $transport 'static bool Local(Player' 'static bool Occupied(Player'
$allowed=Get-SimulationSection $passengers 'internal static bool PilotAvailable(' 'internal static bool RequestLiveApproval('
$grants=Get-SimulationSection $passengers 'sealed class Transfer' 'internal static void WatchBoarding('
$wire=Get-SimulationSection $transport 'enum Wire:byte' 'enum Task:byte'
$join=Get-SimulationSection $passengers 'static void Join(Player' 'internal static bool CrewPlan('
$pilot=Get-SimulationSection $passengers 'internal static bool PilotOwns(' 'sealed class Transfer'
$invite=Get-SimulationSection $passengers 'internal static bool Invited(' 'static bool ClaimValid('
# Replicas wait for a matching squad and network ID through the production
# manifest. The test supplies the two notifications in a controlled order.
$waiting=Get-SimulationSection $selection 'static uint request,waiting,net;' 'internal static Unit Carrier'
$handoff=Get-SimulationSection $selection 'internal static bool Pending' 'internal static void ClearSelection()'
$cancel=Get-SimulationSection $selection 'static void ResetRequest()' 'internal static void Cycle('
$receipt=Get-SimulationSection $selection 'internal static bool Receipt(' 'internal static void Tick()'
$manifestTick=Get-SimulationSection $selection 'internal static void Tick()'
$endpoints=foreach($endpoint in 'Host','Client','Rival'){
    $stateMachine.Replace($ns,"namespace $endpoint")
    "namespace $endpoint { internal static class VcsTransit { $rideGuard $rideWire $rideAdapter } }"
    # Tick is the last method and includes both closing braces.
    # The simulation has no map selection. Keep the requested-row identity
    # separate on each endpoint just as it is in the running client.
    "namespace $endpoint { $rules internal static partial class VcsManifest { sealed class Row {} static Row Current=>null; $waiting $handoff $cancel $receipt $manifestTick"
}
$code=@"
using NOInfantry.Squads;
using H=Host.VcsLink;
using C=Client.VcsLink;
using R=Rival.VcsLink;
using Manifest=Client.VcsManifest;
using System.Linq;
$headers
$ownership
namespace NOInfantry.Squads {
    using VcsLink=Host.VcsLink;
    using VcsRules=Host.VcsRules;
    $inputType
    internal static class SquadCommands {
        $stance
            throw new InvalidOperationException("The simulation only exposes stance commands.");
        }
    }
    internal static class VcsKit { $slots }
    internal static partial class VcsTransport {
        $operators
        $allowed
        $grants
        $passengerGuard
        $stanceGuard
        $invite
        $wire
        $join
        $pilot
    }
    internal static partial class VcsDeployment {
        $playerGuard
        $checkOwner
    }
    $holder
$($endpoints -join [Environment]::NewLine)
$(Read-SimulationSource 'Tests/Simulation/Shims.cs')
$(Read-SimulationSource 'Tests/Simulation/Fixture.cs')
$(Read-SimulationSource 'Tests/Simulation/Scenarios.cs')
"@
Add-Type -TypeDefinition $code -CompilerOptions '/warn:0'
"OFFLINE host and two client endpoints with a virtual clock and in-memory queues."
"Source Link.cs SHA256 $((Get-FileHash -LiteralPath "$root/Source/Link.cs").Hash)"
"Production Link, VcsRules, control codecs, stance orders and handback, command checks, passenger invitations, transit authority and cabin pose codecs, manifest wait logic."
"Simulated engine, peer identity, replication, vehicle systems, medical state, cabin geometry, movement and inventory."
[VcsSimulation]::Run()
