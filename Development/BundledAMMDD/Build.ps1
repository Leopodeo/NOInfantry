param([string]$GamePath='C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option')
$ErrorActionPreference='Stop'
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$managed=Join-Path $GamePath 'NuclearOption_Data\Managed'
$core=Join-Path $GamePath 'BepInEx\core'
function Compile([string]$name,[string[]]$paths,[string[]]$referencePaths,[string]$dest) {
    $trees=[Microsoft.CodeAnalysis.SyntaxTree[]]@($paths | ForEach-Object {
        [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($_), [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default, $_)
    })
    $refs=[Microsoft.CodeAnalysis.MetadataReference[]]@($referencePaths | ForEach-Object {
        [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_)
    })
    $options=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new(
      [Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).WithDeterministic($true).WithOptimizationLevel([Microsoft.CodeAnalysis.OptimizationLevel]::Release)
    $result=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create($name,$trees,$refs,$options)
    $out=[IO.MemoryStream]::new()
    $emit=$result.Emit($out)
    $emit.Diagnostics | Where-Object { $_.Severity -ne 'Hidden' -and $_.Id -ne 'CS1701' } | ForEach-Object ToString
    if(!$emit.Success){ throw "Build failed: $name" }
    [IO.File]::WriteAllBytes($dest,$out.ToArray())
}
$base=@('mscorlib.dll','System.dll','System.Core.dll','netstandard.dll','Newtonsoft.Json.dll' | ForEach-Object {Join-Path $managed $_})
$refs=@(Get-ChildItem -LiteralPath $managed -Filter '*.dll'|ForEach-Object FullName)
$refs+=@('BepInEx.dll','0Harmony.dll','Mono.Cecil.dll' | ForEach-Object {Join-Path $core $_})
$root=$PSScriptRoot
$dist=Join-Path $root 'dist\BepInEx\plugins\MissionModChecker'
New-Item -ItemType Directory -Path $dist -Force | Out-Null
Compile 'MissionModChecker' @("$root\Manifest.cs","$root\MissionRequirementProbe.cs","$root\NommCatalog.cs","$root\MissionFiles.cs","$root\Checker.cs","$root\EditorDraft.cs","$root\CheckerPanel.cs","$root\ParametersButton.cs","$root\InstallAndPlay.cs","$root\StandardPackage.cs","$root\AudioPackage.cs","$root\KnownUpgrade.cs","$root\NativeAuthor.cs","$root\PickerLock.cs","$root\NativePlayer.cs") $refs "$dist\MissionModChecker.dll"
Compile 'ManifestTests' @("$root\Manifest.cs","$root\MissionRequirementProbe.cs","$root\NommCatalog.cs","$root\MissionFiles.cs","$root\Tests.cs","$root\EditorDraft.cs") $base "$root\ManifestTests.dll"
$test=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes("$root\ManifestTests.dll"))
$test.GetType('ManifestTests').GetMethod('Run').Invoke($null,@())
$cecil = Join-Path $core 'Mono.Cecil.dll'
Add-Type -Path $cecil
Compile 'PackageTests' @("$root\Manifest.cs","$root\MissionRequirementProbe.cs","$root\NommCatalog.cs","$root\StandardPackage.cs","$root\AudioPackage.cs","$root\KnownUpgrade.cs","$root\PackageTests.cs") ($base+@(Join-Path $managed 'System.IO.Compression.dll')+@($cecil)) "$root\PackageTests.dll"
$pkg=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes("$root\PackageTests.dll"))
$release=Join-Path (Split-Path $root) 'NO-Mod-Release-2026-12-09'
$pkg.GetType('PackageTests').GetMethod('Run').Invoke($null,[object[]]@([string]$release))

if(Test-Path -LiteralPath "$root\VerifyHooks.ps1"){ & "$root\VerifyHooks.ps1" -GamePath $GamePath }

$csc = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $csc /nologo /target:winexe /optimize+ "/out:$dist\RestartNuclearOption.exe" "$root\RestartNuclearOption.cs" "$root\KnownUpgrade.cs"
if ($LASTEXITCODE -ne 0) { throw 'Steam restart helper compilation failed.' }