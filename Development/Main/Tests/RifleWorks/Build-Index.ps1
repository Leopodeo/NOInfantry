#Requires -Version 7.0
param([string]$GamePath='C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option',[switch]$CheckOnly)
$ErrorActionPreference='Stop'
# The installed Blueprinter folder also contains optional aircraft plugins.
# Select just the framework DLL to keep both profiles free of unrelated mods.
$blueprinter = Get-ChildItem -LiteralPath "$GamePath\BepInEx\plugins\com.nikkorap.blueprinter" -Filter 'Blueprinter*.dll'
if ($blueprinter.Count -ne 1) { throw 'Expected one Blueprinter plugin DLL in the installed plugin folder.' }
[void][IO.Directory]::CreateDirectory("$PSScriptRoot\Blueprinter")
Copy-Item -LiteralPath $blueprinter.FullName -Destination "$PSScriptRoot\Blueprinter\Blueprinter.dll" -Force
$stage=Join-Path $PSScriptRoot '../../Build/Expansion'
[void][IO.Directory]::CreateDirectory("$PSScriptRoot\Stock")
foreach($core in Get-ChildItem -LiteralPath $stage -File | Where-Object Name -Match '^NOInfantry(\.dll|Visuals.*\.nobp)$'){
    Copy-Item -LiteralPath $core.FullName -Destination "$PSScriptRoot\Stock" -Force
}
if (!(Test-Path -LiteralPath "$PSScriptRoot\Stock\NOInfantry.dll")){throw 'Stage the NOInfantry core first.'}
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

)
$tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$PSScriptRoot\CatalogSnapshot.cs"))
$options=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).WithDeterministic($true)
$trees=[Microsoft.CodeAnalysis.SyntaxTree[]]@($tree,[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$PSScriptRoot/../../Source/AssemblyInfo.cs")))
$compile=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('CatalogSnapshot',$trees,$refs,$options)
$stream = [IO.MemoryStream]::new()
try {
    $result=$compile.Emit($stream)
    $result.Diagnostics | Where-Object { $_.Severity -eq 'Error' } | ForEach-Object { $_.ToString() }
    if (!$result.Success) { throw 'CatalogSnapshot compile failed.' }
    if($CheckOnly){"Native definition probe compiled.";return}
    [void][IO.Directory]::CreateDirectory("$PSScriptRoot\Snapshot")
    [IO.File]::WriteAllBytes("$PSScriptRoot\Snapshot\CatalogSnapshot.dll",$stream.ToArray())
    Write-Output "Built $PSScriptRoot\Snapshot\CatalogSnapshot.dll"
} finally { $stream.Dispose() }
