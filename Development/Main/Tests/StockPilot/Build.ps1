#Requires -Version 7.0
param([string]$GamePath='C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option',[switch]$CheckOnly)
$ErrorActionPreference='Stop'
$main=Join-Path $PSScriptRoot '../..'
$candidate=Join-Path $main 'Build/Expansion'
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
. "$main/Reference.ps1"
$common=[Microsoft.CodeAnalysis.MetadataReference[]]@(
    foreach($f in Get-ChildItem -LiteralPath "$GamePath\NuclearOption_Data\Managed" -Filter '*.dll'){
        [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($f.FullName)
    }
    foreach($name in 'BepInEx.dll','0Harmony.dll'){
        [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile("$GamePath\BepInEx\core\$name")
    }
)
function New-StockPilotProbe([string]$Assembly,[string]$Folder,[string[]]$Files,[Microsoft.CodeAnalysis.MetadataReference[]]$References) {
    $trees=[Microsoft.CodeAnalysis.SyntaxTree[]]@(
        foreach($file in $Files){
            [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($file))
        }
    )
    $options=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).WithDeterministic($true)
    $probe=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create($Assembly,$trees,$References,$options)
    $stream=[IO.MemoryStream]::new()
    try {
        $result=$probe.Emit($stream)
        $result.Diagnostics | Where-Object { $_.Severity -eq 'Error' } | ForEach-Object { $_.ToString() }
        if (!$result.Success) {throw "$Assembly failed to compile."}
        if($CheckOnly){Write-Output "$Assembly compiled in memory.";return}
        [void][IO.Directory]::CreateDirectory("$PSScriptRoot/$Folder")
        [IO.File]::WriteAllBytes("$PSScriptRoot/$Folder/$Assembly.dll",$stream.ToArray())
    } finally { $stream.Dispose() }
}
# The client probe references only game assemblies, BepInEx and Harmony.
New-StockPilotProbe 'StockPilotCheck' 'Probe' @("$PSScriptRoot/StockPilot.cs") $common
# Compile a private host copy without touching any running SupportDesk checks.
$hostRefs=[Microsoft.CodeAnalysis.MetadataReference[]]@(
    $common
    New-InfantryReference $GamePath "$candidate/NOInfantry.dll"
    [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile("$candidate/VCSInfantry.dll")
)
New-StockPilotProbe 'VcsPeerTest' 'HostProbe' @("$PSScriptRoot/../SupportDesk/SupportDeskProbe.cs","$main/Source/AssemblyInfo.cs") $hostRefs
if($CheckOnly){return}
Copy-Item -LiteralPath "$main/Core/bin/NOInfantry.dll" -Destination "$PSScriptRoot/Probe/NOInfantry.dll" -Force
Copy-Item -LiteralPath "$candidate/NOInfantryVisuals_0.8.35.nobp" -Destination "$PSScriptRoot/Probe/NOInfantryVisuals_0.8.35.nobp" -Force
$extra=Get-ChildItem -LiteralPath "$PSScriptRoot/Probe" -Recurse -Filter *.dll |
    Where-Object Name -NotIn 'StockPilotCheck.dll','NOInfantry.dll'
if($extra){throw "Unexpected plugin in stock profile: $($extra.FullName)"}
Write-Output 'Built separate BattleSpace host and stock pilot probes.'
