#Requires -Version 7.0
param([string]$GamePath='C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option',[switch]$CheckOnly)
$ErrorActionPreference='Stop'
if (!$CheckOnly) {
    # The installed Blueprinter folder also contains optional aircraft plugins.
    # Select just the framework DLL to keep both profiles free of unrelated mods.
    $blueprinter = Get-ChildItem -LiteralPath "$GamePath\BepInEx\plugins\com.nikkorap.blueprinter" -Filter 'Blueprinter*.dll'
    if ($blueprinter.Count -ne 1) { throw 'Expected one Blueprinter plugin DLL in the installed plugin folder.' }
    [void][IO.Directory]::CreateDirectory("$PSScriptRoot\Blueprinter")
    Copy-Item -LiteralPath $blueprinter.FullName -Destination "$PSScriptRoot\Blueprinter\Blueprinter.dll" -Force
}
$candidate = Join-Path $PSScriptRoot '../../Build/Expansion/VCSInfantry.dll'
if (!(Test-Path -LiteralPath $candidate)) { throw 'Build VCS/Build.ps1 first.' }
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
    New-InfantryReference $GamePath (Join-Path $PSScriptRoot "../../Build/Expansion/NOInfantry.dll")
    [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($candidate)
)
$tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$PSScriptRoot\VcsPeerTest.cs"))
$options=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).WithDeterministic($true)
$trees=[Microsoft.CodeAnalysis.SyntaxTree[]]@(
    $tree
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$PSScriptRoot/FpvInterception.cs"))
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$PSScriptRoot/FpvAcro.cs"))
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$PSScriptRoot/../../Source/AssemblyInfo.cs"))
)
$compile=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('VcsPeerTest',$trees,$refs,$options)
$stream = [IO.MemoryStream]::new()
try {
    $result=$compile.Emit($stream)
    $result.Diagnostics | Where-Object { $_.Severity -eq 'Error' } | ForEach-Object { $_.ToString() }
    if (!$result.Success) { throw 'VcsPeerTest compile failed.' }
    if($CheckOnly){"FPV probe compiled.";return}
    [void][IO.Directory]::CreateDirectory("$PSScriptRoot\Probe")
    [IO.File]::WriteAllBytes("$PSScriptRoot\Probe\VcsPeerTest.dll",$stream.ToArray())
    Write-Output "Built $PSScriptRoot\Probe\VcsPeerTest.dll"
} finally { $stream.Dispose() }
