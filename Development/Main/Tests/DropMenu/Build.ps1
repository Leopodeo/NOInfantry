#Requires -Version 7.0
param(
    [string]$GamePath='C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option',
    [string]$Root=(Join-Path $PSScriptRoot '../..'),
    [switch]$CheckOnly
)
$ErrorActionPreference='Stop'
$Root=(Resolve-Path -LiteralPath $Root).Path
$stage=Join-Path $Root 'Build/NOInfantry'
$candidate=@(Get-ChildItem -LiteralPath $stage -Filter '*.dll' -Recurse |
    Where-Object { $_.Name -in 'VCSInfantry.dll','NOInfantry.BattleSpace.dll' })
if($candidate.Count -ne 1){throw 'Stage one BattleSpace DLL under Build/NOInfantry first.'}
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
. "$Root/Reference.ps1"
$refs=[Microsoft.CodeAnalysis.MetadataReference[]]@(
    foreach($f in Get-ChildItem -LiteralPath "$GamePath\NuclearOption_Data\Managed" -Filter '*.dll'){
        [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($f.FullName)
    }
    foreach($name in 'BepInEx.dll','0Harmony.dll'){
        [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile("$GamePath\BepInEx\core\$name")
    }
    New-InfantryReference $GamePath "$stage/NOInfantry.dll"
    [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($candidate[0].FullName)
)
$trees=[Microsoft.CodeAnalysis.SyntaxTree[]]@(
    foreach($file in "$PSScriptRoot/VcsPeerTest.cs","$Root/Tests/CaptureFrame.cs","$Root/Source/AssemblyInfo.cs"){
        [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($file),
            [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default,$file)
    }
)
$options=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new(
    [Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).WithDeterministic($true)
$compile=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('VcsPeerTest',$trees,$refs,$options)
$stream=[IO.MemoryStream]::new()
try {
    $result=$compile.Emit($stream)
    $result.Diagnostics | Where-Object { $_.Severity -eq 'Error' } | ForEach-Object { $_.ToString() }
    if(!$result.Success){throw 'DropMenu probe compilation failed.'}
    if($CheckOnly){Write-Output 'DropMenu compiled in memory against staged BattleSpace.';return}
    # Exclude optional aircraft plugins sharing Blueprinter's installation folder.
    $blueprinter=@(Get-ChildItem -LiteralPath "$GamePath\BepInEx\plugins\com.nikkorap.blueprinter" -Filter 'Blueprinter*.dll')
    if($blueprinter.Count -ne 1){throw 'Expected one Blueprinter plugin DLL.'}
    [void][IO.Directory]::CreateDirectory("$PSScriptRoot/Blueprinter")
    [void][IO.Directory]::CreateDirectory("$PSScriptRoot/Probe")
    Copy-Item -LiteralPath $blueprinter[0].FullName -Destination "$PSScriptRoot/Blueprinter/Blueprinter.dll" -Force
    [IO.File]::WriteAllBytes("$PSScriptRoot/Probe/VcsPeerTest.dll",$stream.ToArray())
    Write-Output 'Built Tests/DropMenu/Probe/VcsPeerTest.dll'
} finally { $stream.Dispose() }
