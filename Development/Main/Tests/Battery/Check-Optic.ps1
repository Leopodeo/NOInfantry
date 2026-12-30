#Requires -Version 7.0
param([Parameter(Mandatory)][string]$Shots)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
function Measure-SightFrame([string]$name) {
    $file=(Resolve-Path -LiteralPath (Join-Path $Shots ($name+'.png'))).ProviderPath
    $bmp=[System.Drawing.Bitmap]::new($file)
    try{
        $w=$bmp.Width
        $h=$bmp.Height
        $sum=0.0
        $squared=0.0
        $n=0
        $chroma=0.0
        $detail=0.0
        for($i=0;$i -lt 2;$i++){
            $y0=[int]($h*(0.255+0.38*$i))
            for($y=$y0;$y -lt ($y0+0.10*$h);$y+=3){
                for($x=[int](0.36*$w);$x -lt (0.64*$w);$x+=5){
                    $c=$bmp.GetPixel($x,$y)
                    $sum+=$c.G
                    $squared+=$c.G*$c.G
                    $chroma+=[Math]::Max([int]$c.R,[Math]::Max([int]$c.G,[int]$c.B))-[Math]::Min([int]$c.R,[Math]::Min([int]$c.G,[int]$c.B))
                    $detail+=[Math]::Abs([int]$c.G-[int]$bmp.GetPixel($x,$y+1).G)
                    $n++
                }
            }
        }
        # The test tank's turret sits just above the horizontal index.
        # Sample the turret cheeks clear of the vertical stadia line.
        $signal=0.0
        $samples=0
        foreach($side in -1,1) {
            for($px=6;$px -le 15;$px++){
                for($py=7;$py -le 10;$py++){
                    $signal+=$bmp.GetPixel([int]($w*.5+$side*$px*$h/900),[int]($h*.5-$py*$h/900)).G
                    $samples++
                }
            }
        }
        [pscustomobject]@{
            Turret=[Math]::Round($signal/$samples,2)
            Shot=$name
            Green=[Math]::Round($sum/$n,2)
            Contrast=[Math]::Round([Math]::Sqrt([Math]::Max(0.0,$squared/$n-($sum/$n)*($sum/$n))),2)
            ChannelSpread=[Math]::Round($chroma/$n,2)
            RowDelta=[Math]::Round($detail/$n,2)
        }
    }finally{$bmp.Dispose()}
}
$a=Measure-SightFrame '05-AT-145-Station'
$b=Measure-SightFrame '05-AT-145-CLU-Gain'
$c=Measure-SightFrame '05-AT-145-After-RMB'
$d=Measure-SightFrame '05-AT-145-Negative'
@($a,$b,$d,$c)|Format-Table -AutoSize|Out-String|Write-Output
foreach($f in $a,$b) {
    if($f.ChannelSpread -gt 14 -or $f.RowDelta -lt 2 -or $f.Contrast -lt 4 -or $f.Green -lt 10 -or $f.Green -gt 243) {
        throw "Expected a working monochrome sensor with a textured signal in $($f.Shot). Check color, static, orientation and heat by eye."
    }
}
if($d.ChannelSpread -gt 14 -or $a.Turret -lt ($a.Green+25) -or $d.Turret -gt ($d.Green-25)){
    throw 'The target did not change from brighter to darker than its background.'
}
if($c.ChannelSpread -le ($a.ChannelSpread+5)){throw 'Daylight colors did not return after releasing RMB.'}
"PASS  Sensor channel, both polarities, line detail and return to normal color in the AT-145 daytime fixture."

