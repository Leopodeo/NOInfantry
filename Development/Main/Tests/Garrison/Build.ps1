param(
    [string]$GamePath='C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option',
    [string]$InfantryPath="$PSScriptRoot/../../Core/bin/NOInfantry.dll",
    [switch]$CheckOnly
)
$ErrorActionPreference='Stop'
. "$PSScriptRoot/../../Reference.ps1"
Add-Type -Path "$PSHOME/Microsoft.CodeAnalysis.dll"
Add-Type -Path "$PSHOME/Microsoft.CodeAnalysis.CSharp.dll"
$trees=[Microsoft.CodeAnalysis.SyntaxTree[]]@(
    foreach($name in 'GarrisonProbe.cs','../../Source/AssemblyInfo.cs'){
        [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
            [IO.File]::ReadAllText((Join-Path $PSScriptRoot $name)),
            [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default,$name)
    }
)
$refs=[Microsoft.CodeAnalysis.MetadataReference[]]@(
    Get-ChildItem -LiteralPath "$GamePath/NuclearOption_Data/Managed" -Filter '*.dll' |
        ForEach-Object { [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_.FullName) }
    New-InfantryReference $GamePath $InfantryPath
    foreach($name in '0Harmony.dll','BepInEx.dll'){
        [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile("$GamePath/BepInEx/core/$name")
    }
)
$options=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new(
    [Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).WithDeterministic($true)
$assembly=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('GarrisonProbe',$trees,$refs,$options)
$buffer=[IO.MemoryStream]::new()
try {
    $result=$assembly.Emit($buffer)
    if(!$result.Success) {
        $result.Diagnostics | Where-Object Severity -eq Error | ForEach-Object { $_.ToString() }
        throw 'Garrison probe compilation failed'
    }
    if($CheckOnly){ Write-Output 'Garrison probe compiled in memory'; return }
    [void][IO.Directory]::CreateDirectory("$PSScriptRoot/Probe")
    [IO.File]::WriteAllBytes("$PSScriptRoot/Probe/GarrisonProbe.dll",$buffer.ToArray())
    Write-Output "Built $PSScriptRoot/Probe/GarrisonProbe.dll"
} finally { $buffer.Dispose() }
