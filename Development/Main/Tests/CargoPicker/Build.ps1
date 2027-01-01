#Requires -Version 7.0
param([string]$GamePath='C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option',
      [string]$InfantryPath="$PSScriptRoot/../../Core/bin/NOInfantry.dll",[switch]$CheckOnly)
$ErrorActionPreference='Stop'
# Use a parked solo flier so the native gameplay canvas and aircraft selection menu exist.
$mission=Get-Content -Raw -LiteralPath "$PSScriptRoot/../IbisFit/Uniform.mission.json" | ConvertFrom-Json
$mission.missionSettings.description='NOInfantry QA / Rendered cargo selector'
$json=$mission | ConvertTo-Json -Depth 100
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$refs=[Microsoft.CodeAnalysis.MetadataReference[]]@(
    foreach ($f in Get-ChildItem -LiteralPath "$GamePath/NuclearOption_Data/Managed" -Filter '*.dll'){
        [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($f.FullName)
    }
    [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile("$GamePath/BepInEx/core/BepInEx.dll")
)
$trees=[Microsoft.CodeAnalysis.SyntaxTree[]]@([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$PSScriptRoot/Picker.cs")))
$settings=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).WithDeterministic($true)
$compile=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('StockCargoPicker',$trees,$refs,$settings)
$stream=[IO.MemoryStream]::new()
try {
    $result=$compile.Emit($stream)
    $result.Diagnostics | Where-Object {$_.Severity -eq 'Error' -or ($_.Severity -eq 'Warning' -and $_.Id -ne 'CS1701')} | ForEach-Object {$_.ToString()}
    if (!$result.Success) { throw 'Selector probe failed to compile' }
    if ($CheckOnly) { 'Rendered stock selector probe compiled in memory.'; return }
    if (!(Test-Path -LiteralPath $InfantryPath)) {throw "Need a stock build at $InfantryPath"}
    [void][IO.Directory]::CreateDirectory("$PSScriptRoot/Probe")
    [IO.File]::WriteAllBytes("$PSScriptRoot/Probe/StockCargoPicker.dll",$stream.ToArray())
    Copy-Item -LiteralPath $InfantryPath -Destination "$PSScriptRoot/Probe/NOInfantry.dll" -Force
    $json | Set-Content -LiteralPath "$PSScriptRoot/Picker.mission.json" -Encoding utf8NoBOM
} finally {$stream.Dispose()}
