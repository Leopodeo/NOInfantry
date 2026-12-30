#Requires -Version 7.0
param([string]$GamePath='C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option',[switch]$Death,[switch]$CheckOnly,[switch]$Integrity,[switch]$PilotShift,[switch]$Mixed,[switch]$Diversion)
$ErrorActionPreference='Stop'
if (@($Mixed,$Death,$Integrity,$PilotShift,$Diversion | Where-Object { $_.IsPresent }).Count -gt 1) { throw 'Choose only one medical fixture.' }
$source=if($Integrity -or $Mixed -or $Diversion){'IntegrityProbe.cs'}elseif($Death){'DeathProbe.cs'}else{'RescueProbe.cs'}
$folder=if($Diversion){'DiversionProbe'}elseif($Mixed){'MixedProbe'}elseif($PilotShift){'PilotShiftProbe'}elseif($Integrity){'IntegrityProbe'}elseif($Death){'DeathProbe'}else{'RescueProbe'}
# The installed Blueprinter folder also contains optional aircraft plugins.
# Select just the framework DLL to keep both profiles free of unrelated mods.
$blueprinter = Get-ChildItem -LiteralPath "$GamePath\BepInEx\plugins\com.nikkorap.blueprinter" -Filter 'Blueprinter*.dll'
if ($blueprinter.Count -ne 1) { throw 'Expected one Blueprinter plugin DLL in the installed plugin folder.' }
if (!$CheckOnly) {
    $target="$PSScriptRoot\Blueprinter\Blueprinter.dll"
    if (!(Test-Path -LiteralPath $target) -or (Get-FileHash $target).Hash -ne (Get-FileHash $blueprinter.FullName).Hash) {
        [void][IO.Directory]::CreateDirectory("$PSScriptRoot\Blueprinter")
        Copy-Item -LiteralPath $blueprinter.FullName -Destination $target -Force
    }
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
$tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$PSScriptRoot\$source"))
$options=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).WithDeterministic($true)
$trees=[Microsoft.CodeAnalysis.SyntaxTree[]]@($tree,[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$PSScriptRoot/../../Source/AssemblyInfo.cs")))
if ($Integrity -or $Mixed -or $Diversion) {
    $trees=[Microsoft.CodeAnalysis.SyntaxTree[]]($trees+[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$PSScriptRoot/EquipmentProbe.cs")))
    $source+=' + EquipmentProbe.cs'
}
if ($PilotShift) {
    $trees=[Microsoft.CodeAnalysis.SyntaxTree[]]($trees+[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$PSScriptRoot/PilotShiftProbe.cs")))
    $source+=' + PilotShiftProbe.cs'
}
if ($Mixed) {
    $trees=[Microsoft.CodeAnalysis.SyntaxTree[]]($trees+[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$PSScriptRoot/MixedProbe.cs")))
    $source+=' + MixedProbe.cs'
}
if ($Diversion) {
    $trees=[Microsoft.CodeAnalysis.SyntaxTree[]]($trees+[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$PSScriptRoot/DiversionProbe.cs")))
    $source+=' + DiversionProbe.cs'
}
$compile=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('VcsPeerTest',$trees,$refs,$options)
$stream = [IO.MemoryStream]::new()
try {
    $result=$compile.Emit($stream)
    $result.Diagnostics | Where-Object { $_.Severity -eq 'Error' } | ForEach-Object { $_.ToString() }
    if (!$result.Success) { throw 'VcsPeerTest compile failed.' }
    if ($CheckOnly) { Write-Output "Compiled $source in memory"; return }
    [void][IO.Directory]::CreateDirectory("$PSScriptRoot\$folder")
    [IO.File]::WriteAllBytes("$PSScriptRoot\$folder\VcsPeerTest.dll",$stream.ToArray())
    Write-Output "Built $PSScriptRoot\$folder\VcsPeerTest.dll"
} finally { $stream.Dispose() }
