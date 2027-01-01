#Requires -Version 7.0
param([string]$GamePath='C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option',[switch]$Inspection,[switch]$Ballistics)
$ErrorActionPreference='Stop'
if($Inspection -and $Ballistics){throw 'Use one private inspection profile at a time.'}
# The installed Blueprinter folder also contains optional aircraft plugins.
# Select just the framework DLL to keep this profile free of unrelated mods.
$blueprinter = Get-ChildItem -LiteralPath "$GamePath\BepInEx\plugins\com.nikkorap.blueprinter" -Filter 'Blueprinter*.dll'
if ($blueprinter.Count -ne 1) { throw 'Expected one Blueprinter plugin DLL in the installed plugin folder.' }
[void][IO.Directory]::CreateDirectory("$PSScriptRoot\Blueprinter")
Copy-Item -LiteralPath $blueprinter.FullName -Destination "$PSScriptRoot\Blueprinter\Blueprinter.dll" -Force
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
    foreach($part in 'Controls.cs','Shells.cs','../Cannon/PullCheck.cs','../CaptureFrame.cs','../../Source/AssemblyInfo.cs') {
        [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $PSScriptRoot $part)))
    }
    if($Inspection){
        [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$PSScriptRoot\Inspection.cs"))
    }
    if($Ballistics){
        [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$PSScriptRoot\Ballistics.cs"))
    }
)
$compile=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('VcsPeerTest',$trees,$refs,$options)
$stream = [IO.MemoryStream]::new()
try {
    $result=$compile.Emit($stream)
    $result.Diagnostics | Where-Object { $_.Severity -eq 'Error' } | ForEach-Object { $_.ToString() }
    if (!$result.Success) { throw 'VcsPeerTest compile failed.' }
    $folder=if($Inspection){'InspectProbe'}elseif($Ballistics){'BallisticsProbe'}else{'Probe'}
    [void][IO.Directory]::CreateDirectory("$PSScriptRoot\$folder")
    [IO.File]::WriteAllBytes("$PSScriptRoot\$folder\VcsPeerTest.dll",$stream.ToArray())
    Write-Output "Built $PSScriptRoot\$folder\VcsPeerTest.dll"
} finally { $stream.Dispose() }
