#Requires -Version 7.0
# Compile and exercise the real follow and waypoint handlers in memory. Uses
# simulated leases and ground movement. No game, network or file output.
param([string]$GamePath='C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option')
$ErrorActionPreference='Stop'
$scene=Join-Path $GamePath 'NuclearOption_Data\Managed\UnityEngine.CoreModule.dll'
[void][Reflection.Assembly]::LoadFrom($scene)
$namespace='NativeFollowChecks'+[Guid]::NewGuid().ToString('N')
$code=@"
using System;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
namespace $namespace {
"@
function Read-VcsWaypointSyntax([string]$relative){
    $path=Join-Path $PSScriptRoot $relative
    $source=[IO.File]::ReadAllText($path)
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source).GetRoot()
}
foreach($file in 'Follow','FollowWaypoints') {
    foreach($member in (Read-VcsWaypointSyntax "../../Source/$file.cs").Members[0].Members){
        $code+=$member.ToFullString()
    }
}
# Reuse the platoon fixture's scene objects. Only MapRoutes needs the live
# squad registry, supplied here without changing that fixture's behavior.
$fixtures=@(
    'Live','FactionHQ','INetworkPlayer','GameManager','NetworkManagerNuclearOption',
    'MissionManager','LevelInfo','Time','GlobalPosition','Coordinates','ParaFlight','PersistentID',
    'Transform','Unit','VehicleWaypoint','PathfindingAgent','UnitCommand','GroundVehicle',
    'SquadCommandUI','Vcs','VcsAudio','SquadNet','SquadMode','Member','Squad',
    'EngineeringWork','UrbanShelter','FieldOperators','Emplacements','VcsMedical','VcsMedicalEvac',
    'MortarOrders','Motorbikes','VcsMotorcycle','CombatProne','SFRescue','VcsRules','VcsLink','VcsSquadTactics','VcsTransit'
)
foreach($type in (Read-VcsWaypointSyntax '../Platoon/OrderChecks.cs').Members){
    $name=$type.Identifier.ValueText
    if($name -notin $fixtures){continue}
    $body=$type.ToFullString()
    if($name -eq 'UrbanShelter'){
        # The waypoint course contains no streets or building entrances.
        $body=$body.Replace('static class UrbanShelter {','static class UrbanShelter {internal static GlobalPosition StreetOrder(Squad team,GlobalPosition mark)=>mark;')
    }
    if($name -eq 'SquadNet'){
        # This fixture has no vehicle deployment endpoint. Reject unexpected
        # deployment messages instead of depending on the platoon simulator.
        $body=$body.Replace('if(kind==VcsDeployment.PlatoonReport&&Receiver==peer)VcsDeployment.SectionUpdate(b);','throw new InvalidOperationException("Unexpected network report in a local waypoint test");')
    }
    if($name -eq 'Squad'){
        $body=$body.Replace('internal GroundVehicle Vehicle;', 'internal static HashSet<Squad> Live=new(); internal GroundVehicle Vehicle;')
    }
    $code+=$body
}
$guard=(Read-VcsWaypointSyntax '../../Source/TransportGuards.cs').Members[0].Members[0]
$code+='static partial class VcsTransport {'
foreach($node in $guard.Members){
    if($node.Identifier.ValueText -eq 'CanOrderPassengers'){$code+=$node.ToFullString()}
}
$code+='}static class SquadOwnership {'
foreach($node in (Read-VcsWaypointSyntax '../../Core/SquadOwnership.cs').Members[0].Members[0].Members){
    if($node.Identifier.ValueText -in 'Allows','CanCommand'){$code+=$node.ToFullString()}
}
# Load the native packet parser and route planner. Replace only replication.
$code+='}static class MapRoutes {'
foreach($node in (Read-VcsWaypointSyntax '../../Core/MapRoutes.cs').Members[0].Members[0].Members) {
    if($node.Identifier.ValueText -in 'Plan','Pending','Count','Clear','ManualOrder','Issue','Restore','Encode','Finite','Apply' -or
       ($node.Declaration -and $node.Declaration.Variables[0].Identifier.ValueText -in 'plans','mirrored','issuing')){
        $code+=$node.ToFullString().Replace('private static bool Finite','internal static bool Finite')
    }
}
$code+='static void Publish(Squad s){} }'
$code+=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'WaypointChecks.cs'))+'}'
$refs=@($scene)+@(Get-ChildItem "$PSHOME/ref" -Filter '*.dll'|ForEach-Object {$_.FullName})
$types=Add-Type -TypeDefinition $code -ReferencedAssemblies $refs -PassThru -IgnoreWarnings -WarningAction SilentlyContinue
$probe=$types|Where-Object Name -eq FollowChecks
$probe::Run()
