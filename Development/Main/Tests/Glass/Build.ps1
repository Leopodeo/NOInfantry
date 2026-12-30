#Requires -Version 7.0
param(
    [string]$GamePath='C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option',
    [string]$ExpansionRoot="$PSScriptRoot/../../Build/Expansion",
    [string]$TestsRoot="$PSScriptRoot/..",
    [switch]$CheckOnly
)
$ErrorActionPreference='Stop'
. "$PSScriptRoot/../../Reference.ps1"
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$refs=[Microsoft.CodeAnalysis.MetadataReference[]]@(
    foreach($f in Get-ChildItem -LiteralPath "$GamePath/NuclearOption_Data/Managed" -Filter '*.dll'){
        [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($f.FullName)
    }
    foreach($name in 'BepInEx.dll','0Harmony.dll'){
        [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile("$GamePath/BepInEx/core/$name")
    }
    New-InfantryReference $GamePath "$ExpansionRoot/NOInfantry.dll"
    [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile((Resolve-Path -LiteralPath "$ExpansionRoot/VCSInfantry.dll").Path)
)
$trees=[Microsoft.CodeAnalysis.SyntaxTree[]]@(
    foreach($path in "$PSScriptRoot/VcsPeerTest.cs","$TestsRoot/CaptureFrame.cs","$PSScriptRoot/../../Source/AssemblyInfo.cs"){
        $file=(Resolve-Path -LiteralPath $path).Path
        [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($file),[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default,$file)
    }
)
$options=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).WithDeterministic($true)
$compile=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('VcsPeerTest',$trees,$refs,$options)
$stream=[IO.MemoryStream]::new()
try{
    $result=$compile.Emit($stream)
    $result.Diagnostics | Where-Object Severity -eq Error | ForEach-Object {$_.ToString()}
    if(!$result.Success){throw 'Glass probe compile failed.'}
    if($CheckOnly){Write-Output 'Glass probe compile passed.';return}
    [void][IO.Directory]::CreateDirectory("$PSScriptRoot/Probe")
    [IO.File]::WriteAllBytes("$PSScriptRoot/Probe/VcsPeerTest.dll",$stream.ToArray())
    Write-Output "Built $PSScriptRoot/Probe/VcsPeerTest.dll"
}finally{$stream.Dispose()}
