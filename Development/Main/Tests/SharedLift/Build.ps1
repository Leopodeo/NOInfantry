#Requires -Version 7.0
param([string]$GamePath='C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option',[switch]$CheckOnly)
$ErrorActionPreference='Stop'
if($CheckOnly){
    # Keep trial builds in memory. Private tests never replace release DLLs.
    . "$PSScriptRoot/../../Build-Addon.ps1" -GamePath $GamePath -CheckOnly
    $refs=[Microsoft.CodeAnalysis.MetadataReference[]]@($refs + $compile.ToMetadataReference())
}else{
# The installed Blueprinter folder also contains optional aircraft plugins.
# Select just the framework DLL to keep both profiles free of unrelated mods.
$blueprinter = Get-ChildItem -LiteralPath "$GamePath\BepInEx\plugins\com.nikkorap.blueprinter" -Filter 'Blueprinter*.dll'
if ($blueprinter.Count -ne 1) { throw 'Expected one Blueprinter plugin DLL in the installed plugin folder.' }
[void][IO.Directory]::CreateDirectory("$PSScriptRoot\Blueprinter")
Copy-Item -LiteralPath $blueprinter.FullName -Destination "$PSScriptRoot\Blueprinter\Blueprinter.dll" -Force
$candidate = Get-ChildItem -LiteralPath "$PSScriptRoot/../../Build/NOInfantry" -Filter '*.dll' -Recurse |
    Where-Object { $_.Name -in 'VCSInfantry.dll','NOInfantry.BattleSpace.dll' }
if ($candidate.Count -ne 1) { throw 'Stage one BattleSpace DLL under Build/NOInfantry first.' }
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
    New-InfantryReference $GamePath (Join-Path $PSScriptRoot "../../Build/NOInfantry/NOInfantry.dll")
    [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($candidate.FullName)
)
}
$probeName='VcsPeerTest.cs'
$folder='Probe'
$tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$PSScriptRoot\$probeName"))
$options=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).WithDeterministic($true)
$trees=[Microsoft.CodeAnalysis.SyntaxTree[]]@($tree,[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$PSScriptRoot/../../Source/AssemblyInfo.cs")))
$compile=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('VcsPeerTest',$trees,$refs,$options)
$stream = [IO.MemoryStream]::new()
try {
    $result=$compile.Emit($stream)
    $result.Diagnostics | Where-Object { $_.Severity -eq 'Error' } | ForEach-Object { $_.ToString() }
    if (!$result.Success) { throw 'VcsPeerTest compile failed.' }
    if($CheckOnly){Write-Output "VCS and $probeName compile passed";return}
    [void][IO.Directory]::CreateDirectory("$PSScriptRoot\$folder")
    [IO.File]::WriteAllBytes("$PSScriptRoot\$folder\VcsPeerTest.dll",$stream.ToArray())
    Write-Output "Built $PSScriptRoot\$folder\VcsPeerTest.dll"
} finally { $stream.Dispose() }
