$ErrorActionPreference='Stop'
$owner=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'SquadOwnership.cs'))
$fixture=@"
$owner
namespace NuclearOption.Networking {
 public sealed class Player { public object HQ; public ulong SteamID; }
}
namespace NOInfantry.Squads {
 public sealed class Vehicle { public Ref HQ=new Ref(); }
 public sealed class Ref { public object Value; }
 public sealed class Squad { public Vehicle Vehicle=new Vehicle(); public ulong CommandOwner; public bool Server; }
 public static class SquadNet { public static bool Dirty; }
 public static class OwnershipChecks {
  static void Expect(bool value,string label) { if(!value)throw new System.Exception(label); }
  public static string Run() {
   var faction=new object(); var other=new object();
   var alice=new NuclearOption.Networking.Player { HQ=faction, SteamID=501 };
   var bob=new NuclearOption.Networking.Player { HQ=faction, SteamID=711 };
   var enemy=new NuclearOption.Networking.Player { HQ=other, SteamID=808 };
   var a=new Squad{Server=true}; a.Vehicle.HQ.Value=faction;
   var b=new Squad{Server=true}; b.Vehicle.HQ.Value=faction;
   var shared=new Squad{Server=true}; shared.Vehicle.HQ.Value=faction;
   var transient=new Squad{Server=false}; transient.Vehicle.HQ.Value=faction;
   SquadOwnership.RecordDeployment(a,alice); SquadOwnership.RecordDeployment(b,bob);
   Expect(a.CommandOwner==501&&b.CommandOwner==711&&SquadNet.Dirty,"Separate deployments create separate owners");
   Expect(SquadOwnership.CanCommand(a,alice)&&SquadOwnership.CanCommand(b,bob),"Each player can order their own squad");
   Expect(!SquadOwnership.CanCommand(a,bob)&&!SquadOwnership.CanCommand(b,alice),"Same-faction players cannot order each other's personal squads");
   Expect(SquadOwnership.CanCommand(shared,alice)&&SquadOwnership.CanCommand(shared,bob),"Mission squads are shared");
   Expect(!SquadOwnership.CanCommand(shared,enemy)&&!SquadOwnership.CanCommand(a,enemy),"Opposing faction cannot get friendly command rights");
   var reconnect=new NuclearOption.Networking.Player{HQ=faction,SteamID=501};
   Expect(SquadOwnership.CanCommand(a,reconnect),"Rejoin restores owner identity");
   reconnect.HQ=other;Expect(!SquadOwnership.CanCommand(a,reconnect),"Changing sides does not move squad control");
   SquadOwnership.RecordDeployment(a,bob);Expect(a.CommandOwner==501,"Existing ownership is not reassigned");
   SquadOwnership.RecordDeployment(transient,alice);Expect(transient.CommandOwner==0,"Client cannot assign ownership");
   Expect(SquadOwnership.CanCollect(a,alice)&&!SquadOwnership.CanCollect(a,bob)&&!SquadOwnership.CanCollect(a,null)&&SquadOwnership.CanCollect(shared,null),"Pickup respects personal ownership and keeps shared AI pickup");
   return "PASS: ten stand-alone ownership checks";
  }
 }
}
"@
Add-Type -TypeDefinition $fixture
[NOInfantry.Squads.OwnershipChecks]::Run()
$g='C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option'
Add-Type -Path "$g\BepInEx\core\Mono.Cecil.dll"
$m=[Mono.Cecil.AssemblyDefinition]::ReadAssembly((Join-Path $PSScriptRoot 'bin\NOInfantry.dll')).MainModule
function Il($type,$method) {
 ($m.Types|Where-Object Name -eq $type).Methods|Where-Object Name -eq $method|ForEach-Object {$_.Body.Instructions|ForEach-Object ToString}
}
function Check($condition,$name){if(!$condition){throw $name};"PASS: $name"}
Check (((Il SquadNet ResolvePlayer) -match 'PlayerHelper::TryGetPlayer').Count -eq 1) 'Remote requests resolve the real player from the native connection'
Check (((Il SquadNet WriteState) -match 'SquadState::CommandOwner').Count -eq 1 -and ((Il SquadNet ReadState) -match 'SquadState::CommandOwner').Count -eq 1 -and ((Il SquadState Apply) -match 'Squad::CommandOwner').Count -eq 1) 'Ownership is present in the authoritative snapshot writer, reader and client application'
foreach($pair in @('MapOrderReceipt/Apply','SquadCommands/Execute','InfantryCommandOwnership/Prefix')){
 $parts=$pair.Split('/');Check (((Il $parts[0] $parts[1])-match 'SquadOwnership::CanCommand').Count -ge 1) "$pair enforces ownership"
}
$route=$m.Types|Where-Object Name -eq MapRoutes
$routeIl=@($route.NestedTypes|ForEach-Object {$_.Methods}|Where-Object {$_.HasBody -and $_.Name -match 'Apply'}|ForEach-Object {$_.Body.Instructions|ForEach-Object ToString})
Check (($routeIl -match 'SquadOwnership::CanCommand').Count -ge 1) 'MapRoutes/Apply filters the remote move/waypoint selection by ownership'
Check (((Il SafeCargoRelease Prefix) -match 'SquadOwnership::RecordDeployment').Count -eq 1) 'Actual player cargo release establishes ownership'