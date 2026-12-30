#Requires -Version 7.0
# For an archive you built locally. The extracted build script runs with your credentials.
[CmdletBinding()]
param(
  [string]$GamePath='C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option',
  [string]$Core=(Join-Path $GamePath 'BepInEx/plugins/NOInfantry/NOInfantry.dll'),
  [switch]$Preflight,
  [switch]$Playtest
)
$ErrorActionPreference='Stop'
$root=(Get-Item -LiteralPath (Join-Path $PSScriptRoot '../..')).FullName
if($Playtest -and $Preflight){ throw 'Choose either Playtest or Preflight.' }
$stage=if($Playtest){'Release/VCS-0.10.0-Playtest'}elseif($Preflight){'Build/SourceCheck'}else{'Release/VCS-0.10.0'}
$package=Join-Path $root "$stage/Source.zip"
$dll=Join-Path $root "$stage/VCSInfantry.dll"
$hash=(Get-FileHash -LiteralPath $dll).Hash
$zip=[IO.Compression.ZipFile]::OpenRead($package)
try {
    $members=$zip.Entries.Count
    $seen=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach($part in $zip.Entries) {
        $path=$part.FullName.Replace('\','/')
        if (!$seen.Add($path) -or $path -match '(^/|:|(^|/)\.\.(/|$)|\.(dll|exe|sys)$)') {throw "Unexpected archive member: $path"}
        if($path -eq 'BUILD-SHA256.txt'){continue}
        $file=Join-Path $root $path
        if(!(Test-Path -LiteralPath $file -PathType Leaf)){throw "No matching input: $path"}
        $s=$part.Open()
        try{$copy=(Get-FileHash -InputStream $s).Hash}finally{$s.Dispose()}
        if($copy -ne (Get-FileHash -LiteralPath $file).Hash){throw "Different input: $path"}
    }
}finally{$zip.Dispose()}
$work=Join-Path $root ('Build/Rebuilds/'+[DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss-fff'))
[IO.Compression.ZipFile]::ExtractToDirectory($package,$work)
if(((Get-Content -LiteralPath "$work/BUILD-SHA256.txt" -Raw).Trim()) -ne "$hash  VCSInfantry.dll"){throw 'Source/package version mismatch'}
$output=& pwsh -NoLogo -NoProfile -File "$work/Build-Addon.ps1" -GamePath $GamePath -InfantryPath $Core 2>&1
if($LASTEXITCODE -ne 0){throw ($output -join [Environment]::NewLine)}
$rebuilt=(Get-FileHash -LiteralPath "$work/Release/Addon/VCSInfantry.dll").Hash
if($hash -ne $rebuilt){throw "Rebuilt plug-in differs. Expected $hash, received $rebuilt"}
"PowerShell $($PSVersionTable.PSVersion)"
"Source archive    $members files. Every supplied input matches the local tree."
"No compiled game or test DLLs in the source archive."
"Core SHA-256      $((Get-FileHash -LiteralPath $Core).Hash)"
"Packaged SHA-256  $hash"
"Rebuilt SHA-256   $rebuilt"
$output|Where-Object {$_ -match 'warning CS'}
"PASS  Independent build from the extracted source matched the supplied VCSInfantry.dll byte for byte."
