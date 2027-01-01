#Requires -Version 7.0
# Exercise catalogue order and immutable save/replication identities in memory.
# The runtime probe covers Unity prefabs, both players and the native codecs.
$ErrorActionPreference='Stop'
$src=Join-Path $PSScriptRoot '../../Core'
function Read-CoreFile([string]$name) {
    Get-Content -Raw -LiteralPath (Join-Path $src "$name.cs")
}
function Get-CoreBlock([string]$name,[string]$from,[string]$to='') {
    $text=Read-CoreFile $name
    $first=$text.IndexOf($from,[StringComparison]::Ordinal)
    if ($first -lt 0) {throw "Missing $from in $name"}
    if (!$to) {return $text.Substring($first)}
    $last=$text.IndexOf($to,$first+$from.Length,[StringComparison]::Ordinal)
    if ($last -lt 0) {throw "Missing $to in $name"}
    $text.Substring($first,$last-$first)
}
function Get-CoreLine([string]$name,[string]$start) {
    $line=@((Read-CoreFile $name) -split '\r?\n' | Where-Object {$_.TrimStart().StartsWith($start)})
    if ($line.Count -ne 1) {throw "Expected one $start line in $name"}
    $line[0]
}
$capable=Get-CoreLine 'ParachutePlan' 'internal static bool Capable(TeamSpec'
$code=@"
using System;
using System.Linq;
using NOInfantry.Squads;
$(Get-CoreBlock 'Plugin' 'namespace NOInfantry.Squads' '    [BepInPlugin')
$(Get-CoreBlock 'Plugin' 'public enum Role')
$(Get-CoreBlock 'CargoRosterOrder' 'namespace NOInfantry.Squads')
namespace NOInfantry.Squads {
static class Crockett { $(Get-CoreLine 'Crockett' 'internal const string Key=') }
static class GroundDroneLauncher { $(Get-CoreLine 'GroundDroneLauncher' 'internal const string TeamKey=') }
static class GroundTransportEditor {
    $(Get-CoreLine 'GroundTransportEditor' 'internal const string MechanizedSquad')
    $(Get-CoreLine 'GroundTransportEditor' 'internal const string MechanizedTeam')
}
static class ParachutePlan { $capable }
static class FpvSquad {
    $(Get-CoreBlock 'FpvSquad' 'internal const string Key=' 'internal bool Wing')
    $(Get-CoreLine 'FpvSquad' 'internal const int Capacity=')
}
static class Catalog {
    $((Get-CoreBlock 'Catalog' 'internal static readonly TeamSpec[] Specs' 'internal static readonly List<VehicleDefinition>').Replace('readonly TeamSpec[]','TeamSpec[]'))
    $(Get-CoreBlock 'Catalog' 'internal static int SquadHash' 'private static WeaponMount BuildCargo')
}
public static class CargoTest {
    static int checks;
    static void Check(bool success,string what) {if(!success)throw new Exception(what);checks++;}
    static class Economy { $(Get-CoreLine 'Compatibility' 'internal static readonly int[] Prices=') }
    static class Balance {
        $(Get-CoreLine 'CombatBalance' 'internal static readonly int[] Prices=')
        $(Get-CoreLine 'CombatBalance' 'internal static readonly int[] Draft051Prices=')
    }
    static void Menu() {
        CargoRosterOrder.Refresh();
        int[] menu=CargoRosterOrder.Indices;
        var all=Enumerable.Range(0,Catalog.Specs.Length).Where(i=>Catalog.Specs[i].Members.Length>1);
        Check(menu.OrderBy(i=>i).SequenceEqual(all),"All squads must appear exactly once");
        foreach(var i in menu) Check(CargoRosterOrder.Category(i)>=1&&CargoRosterOrder.Category(i)<=5,Catalog.Specs[i].Key);
    }
    public static string Run() {
        var teams=Catalog.Specs; Menu();
        Check(teams.Select(s=>s.Key).Distinct().Count()==teams.Length,"Duplicate key");
        var hashes=teams.Select((s,i)=>Catalog.SquadHash(s.Key,i)).ToArray();
        Check(hashes.Distinct().Count()==teams.Length,"Duplicate network identity");
        for(int i=0;i<42;i++)Check(hashes[i]==(i==40?1280399604:1280198240+i),"Original identity "+i);
        Check(hashes[42]==1280399605,"Lancet identity");
        foreach(var prices in new[]{Economy.Prices,Balance.Prices,Balance.Draft051Prices})
            Check(prices.Length==teams.Length&&prices.All(p=>p>0),"Price table length");
        string[] names={"DAVY_CROCKETT","FPV_TEAM","GREEN_LIGHT","LANCET_TEAM"};
        int[] groups={2,4,5,4};
        for(int i=0;i<names.Length;i++) {
            Check(teams[39+i].Key==names[i],names[i]+" identity");
            Check(CargoRosterOrder.Category(39+i)==groups[i],names[i]+" filter");
        }
        foreach(int i in new[]{40,42}) {
            var s=teams[i];
            Check(s.Members.SequenceEqual(new[]{Role.Recon,Role.Rifle,Role.Manpads}),s.Key+" members");
            Check(FpvSquad.Supports(s.Key)&&FpvSquad.MaxFor(s.Key)==(i==40?4:2),s.Key+" drone count");
        }
        int stock=CargoRosterOrder.Indices.Length;
        Catalog.Specs=teams.Concat(new[]{new TeamSpec("RCL_TEAM","RCL","",Role.Rifle,Role.Recon),
            new TeamSpec("FUTURE_TEAM","Unknown","",Role.Rifle,Role.Rifle)}).ToArray();
        Menu();
        Check(CargoRosterOrder.Category(teams.Length)==2&&CargoRosterOrder.Indices.Length==stock+2,
            "Optional or future team omitted");
        Catalog.Specs=teams; Menu();
        return "PASS   "+checks+" checks, "+stock+" multi-person team rows, "+teams.Length+" definitions";
    }
}
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/warn:0'
[NOInfantry.Squads.CargoTest]::Run()
