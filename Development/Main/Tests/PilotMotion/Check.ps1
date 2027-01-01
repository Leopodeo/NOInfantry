#Requires -Version 7.0
param([switch]$HarnessOnly)
$ErrorActionPreference='Stop'
$file=Get-Content -Raw -LiteralPath "$PSScriptRoot/../../Tests/Fpv/Flight.ps1"
function Read-TestBlock([string]$name) {
    $start=$file.IndexOf('$'+$name+"=@'")
    if ($start -lt 0) {throw "Missing $name in Flight.ps1"}
    $start=$file.IndexOf([char]10,$start)+1
    $end=$file.IndexOf("'@",$start)
    if ($end -le $start) {throw "Invalid $name in Flight.ps1"}
    $file.Substring($start,$end-$start)
}
$shim=Read-TestBlock shim
$probe=Read-TestBlock probe
$flight=(Get-Content -Raw -LiteralPath "$PSScriptRoot/../../Core/FpvFlight.cs").Replace("using UnityEngine;","")
$pilot=(Get-Content -Raw -LiteralPath "$PSScriptRoot/../../Core/FpvPilot.cs").Replace("using UnityEngine;","")
$before=(Get-Content -Raw -LiteralPath "$PSScriptRoot/Baseline.cs").Replace("using UnityEngine;","").Replace("FpvPilot","BaselinePilot")
$review=if(!$HarnessOnly){Get-Content -Raw -LiteralPath "$PSScriptRoot/Compare.cs"}else{''}
Add-Type -TypeDefinition ($shim+$flight+$pilot+$probe+$before+$review)
[NOInfantry.Squads.FlightProbe]::Run()
if($HarnessOnly){return}
[NOInfantry.Squads.Compare]::Run($PSScriptRoot)
# The graph shows the first seed, never a hand-picked best result.
$series=Import-Csv "$PSScriptRoot/example.csv"
$svg=@(
    '<svg xmlns="http://www.w3.org/2000/svg" width="1160" height="670" viewBox="0 0 1160 670">'
    '<rect width="100%" height="100%" fill="#141b24"/>'
    '<g fill="#e1e9ee" font-family="Segoe UI, sans-serif" font-size="16">'
    '<text x="50" y="46" font-size="24" font-weight="600">AI pilots · bank angle in flight</text>'
    '<text x="1110" y="46" text-anchor="end" fill="#9ba9bd">Same route and seed · simulated at 60 Hz</text>'
    for($i=0;$i -lt 4;$i++){
        $air=@('quad','quad','wing','wing')[$i]
        $variant=@('earlier','0.16.0')[$i%2]
        $color=@('#b5bdcc','#73dfaf')[$i%2]
        $max=@(35,35,10,10)[$i]
        $y=140+134*$i
        "<text x='45' y='$($y-5)' fill='$color' font-weight='600'>$air</text><text x='45' y='$($y+17)'>$variant</text>"
        "<text x='176' y='$($y-47)' fill='#9ba9bd' text-anchor='end'>+$max°</text><text x='176' y='$($y+54)' fill='#9ba9bd' text-anchor='end'>−$max°</text>"
        "<path stroke='#485463' d='M190 $y h920'/>"
        for($k=0;$k -le 8;$k++){
            $x=190+$k*115
            "<path stroke='#283340' d='M$x $($y-53) v106'/>"
            if($i -eq 3){"<text x='$x' y='632' fill='#9ba9bd' text-anchor='middle'>$($k*12+12)s</text>"}
        }
        $points=foreach($p in $series){
            if($p.airframe -ne $air -or $p.version -ne $variant){continue}
            $x=190+(([double]$p.sec)-12)*920/96
            $h=$y-[double]$p.bank*53/$max
            [string]::Format([CultureInfo]::InvariantCulture,'{0:F1},{1:F1}',$x,$h)
        }
        "<polyline fill='none' stroke='$color' stroke-width='1.8' points='$($points -join ' ') '/>"
    }
    '<text x="190" y="656" font-size="13" fill="#9ba9bd">Earlier = initial 0.16 development build. Both rows in each pair use the same scale.</text>'
    '</g></svg>' 
)
$svg | Set-Content -LiteralPath "$PSScriptRoot/bank.svg" -Encoding utf8
