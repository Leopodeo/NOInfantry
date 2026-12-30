$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -Path (Join-Path $PSScriptRoot 'Eyecup.cs')
$w=1600
$h=1000
$rect=[Drawing.Rectangle]::new(0,0,$w,$h)
$pix=[Drawing.Imaging.PixelFormat]::Format32bppArgb
$b=[Drawing.Bitmap]::new($w,$h,$pix)
try {
    $data=[VcsRubber]::Bake($w,$h)
    $bits=$b.LockBits($rect,'WriteOnly',$pix)
    try { [Runtime.InteropServices.Marshal]::Copy($data,0,$bits.Scan0,$data.Length) }
    finally { $b.UnlockBits($bits) }
    $b.Save((Join-Path $PSScriptRoot 'Eyecup.png'),[Drawing.Imaging.ImageFormat]::Png)
} finally { $b.Dispose() }
