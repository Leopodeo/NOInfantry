#Requires -Version 7.0
param([string]$GamePath='C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option',[switch]$CheckOnly)
$ErrorActionPreference='Stop'
$source='MenuGuard.cs'
$folder='MenuGuard'
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$refs=[Microsoft.CodeAnalysis.MetadataReference[]]@(
    foreach($f in Get-ChildItem -LiteralPath "$GamePath\NuclearOption_Data\Managed" -Filter '*.dll'){
        [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($f.FullName)
    }
    foreach($name in 'BepInEx.dll','0Harmony.dll'){
        [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile("$GamePath\BepInEx\core\$name")
    }
)
$tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$PSScriptRoot\$source"))
$options=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).WithDeterministic($true)
$trees=[Microsoft.CodeAnalysis.SyntaxTree[]]@($tree)
$compile=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('VcsMenuGuard',$trees,$refs,$options)
$stream = [IO.MemoryStream]::new()
try {
    $result=$compile.Emit($stream)
    $result.Diagnostics | Where-Object { $_.Severity -eq 'Error' } | ForEach-Object { $_.ToString() }
    if (!$result.Success) { throw 'VcsMenuGuard compile failed.' }
    if ($CheckOnly) { Write-Output "Compiled $source in memory"; return }
    [void][IO.Directory]::CreateDirectory("$PSScriptRoot\$folder")
    [IO.File]::WriteAllBytes("$PSScriptRoot\$folder\VcsMenuGuard.dll",$stream.ToArray())
    Write-Output "Built $PSScriptRoot\$folder\VcsMenuGuard.dll"
} finally { $stream.Dispose() }
