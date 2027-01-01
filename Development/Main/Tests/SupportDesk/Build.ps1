#Requires -Version 7.0
param([string]$GamePath='C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option',[switch]$CheckOnly,[switch]$FromSource)
$ErrorActionPreference='Stop'
$writeProbe=!$CheckOnly
if ($CheckOnly -or $FromSource) {
    . "$PSScriptRoot/../../Build-Addon.ps1" -GamePath $GamePath -CheckOnly
    $refs=[Microsoft.CodeAnalysis.MetadataReference[]]@($refs + $compile.ToMetadataReference())
} else {
    $folder="$PSScriptRoot/../../Build/Expansion"
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
    . "$PSScriptRoot/../../Reference.ps1"
    $refs=[Microsoft.CodeAnalysis.MetadataReference[]]@(
        foreach($f in Get-ChildItem -LiteralPath "$GamePath\NuclearOption_Data\Managed" -Filter '*.dll'){
            [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($f.FullName)
        }
        foreach($name in 'BepInEx.dll','0Harmony.dll'){
            [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile("$GamePath\BepInEx\core\$name")
        }
        New-InfantryReference $GamePath "$folder/NOInfantry.dll"
        [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile("$folder/VCSInfantry.dll")
    )
}
$trees=[Microsoft.CodeAnalysis.SyntaxTree[]]@(
    foreach($path in "$PSScriptRoot/SupportDeskProbe.cs","$PSScriptRoot/../../Source/AssemblyInfo.cs"){
        [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path))
    }
)
$options=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).WithDeterministic($true)
$probe=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('VcsPeerTest',$trees,$refs,$options)
$stream = [IO.MemoryStream]::new()
try {
    $result=$probe.Emit($stream)
    $result.Diagnostics | Where-Object { $_.Severity -eq 'Error' } | ForEach-Object { $_.ToString() }
    if (!$result.Success) { throw 'Air support desk probe failed to compile.' }
    if(!$writeProbe){Write-Output 'Air support desk and probe compiled in memory.';return}
    [void][IO.Directory]::CreateDirectory("$PSScriptRoot/Probe")
    [IO.File]::WriteAllBytes("$PSScriptRoot/Probe/VcsPeerTest.dll",$stream.ToArray())
    Write-Output "Built $PSScriptRoot/Probe/VcsPeerTest.dll"
} finally { $stream.Dispose() }
