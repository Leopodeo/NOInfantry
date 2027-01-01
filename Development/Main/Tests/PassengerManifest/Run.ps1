#Requires -Version 7.0
# Production pointer handling with simulated cursor, inputs and carrier changes.
$ErrorActionPreference='Stop'
$src=Join-Path $PSScriptRoot '../../Source'
function Get-ManifestFragment([string]$file,[string]$from,[string]$to) {
    $text=Get-Content -Raw -LiteralPath (Join-Path $src $file)
    $start=$text.IndexOf($from,[StringComparison]::Ordinal)
    if ($start -lt 0) { throw "Missing $from" }
    $end=$text.IndexOf($to,$start+$from.Length,[StringComparison]::Ordinal)
    if ($end -lt 0) { throw "Missing $to" }
    $text.Substring($start,$end-$start)
}
$layout=Get-ManifestFragment 'PassengerMap.cs' 'internal const float Head' 'internal static bool ShowList'
$handlers=Get-ManifestFragment 'PassengerMap.cs' 'internal static Rect Window' 'internal static partial class VcsHud'
$handlers=$handlers -replace '(?m)^\s*\[HarmonyPrefix,[^\n]+',''
$cycle=Get-ManifestFragment 'PassengerSelection.cs' 'internal static void Cycle(' 'internal static void Scan('
$label=Get-ManifestFragment 'PassengerAvailability.cs' 'internal static string ShortLabel' 'internal static string VehicleName'
$probe=(Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'Probe.cs')).TrimEnd().TrimEnd('}')
Add-Type -TypeDefinition "$probe`n$layout`n$cycle`n$label`n$handlers" -CompilerOptions '/warn:0'
[PassengerProbe]::Run()
