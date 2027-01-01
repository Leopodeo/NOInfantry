#Requires -Version 7.0
# Compile the production key and eligibility logic with virtual keyboard edges.
$ErrorActionPreference='Stop'
$root=(Resolve-Path "$PSScriptRoot/../..").Path
$kit=Get-Content "$root/Source/Kit.cs" -Raw
$first=$kit.IndexOf("internal static bool Available(Member m,byte slot)")
$last=$kit.IndexOf("internal static string Name(Member m,byte slot)")
$count=[regex]::Match($kit,'internal const byte Count=\d+;').Value
if($first -lt 0 -or $last -le $first -or !$count){throw "Missing kit source marker"}
$availability=$kit.Substring($first,$last-$first)
$numbers=Get-Content "$root/Source/KitNumbers.cs" -Raw
$doubles=Get-Content "$PSScriptRoot/Fixtures.cs" -Raw
$tests=Get-Content "$PSScriptRoot/Tests.cs" -Raw
$code=@"
using System;
using NOInfantry.Squads;
$numbers
$doubles
namespace NOInfantry.Squads
{
    internal static partial class VcsKit
    {
        $count
        $availability
    }
}
$tests
"@
Add-Type -TypeDefinition $code
[NumberingChecks]::Run()
