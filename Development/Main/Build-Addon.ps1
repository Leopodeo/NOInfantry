param([string]$GamePath='C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option',
    [string]$InfantryPath="$PSScriptRoot/Core/bin/NOInfantry.dll",[switch]$CheckOnly)
$ErrorActionPreference="Stop"
. "$PSScriptRoot/Reference.ps1"
$managed=Join-Path $GamePath 'NuclearOption_Data\Managed'
$core=Join-Path $GamePath 'BepInEx\core'
if (!(Test-Path -LiteralPath "$managed\Assembly-CSharp.dll")) { throw 'Game assemblies were not found. Pass -GamePath.' }
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$sources=Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'Source') -Filter '*.cs'
$trees=[Microsoft.CodeAnalysis.SyntaxTree[]]@($sources | ForEach-Object {
  [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($_.FullName), [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default, $_.Name)
})
$refs=[Microsoft.CodeAnalysis.MetadataReference[]]@(
  Get-ChildItem -LiteralPath $managed -Filter '*.dll' | ForEach-Object { [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_.FullName) }
  New-InfantryReference $GamePath $InfantryPath
  foreach($n in @('BepInEx.dll','0Harmony.dll','Mono.Cecil.dll')) { [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile((Join-Path $core $n)) }
)
$options=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).WithOptimizationLevel([Microsoft.CodeAnalysis.OptimizationLevel]::Release).WithDeterministic($true)
$compile=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('VCSInfantry',$trees,$refs,$options)
$out=Join-Path $PSScriptRoot 'Build/NOInfantry'
New-Item -ItemType Directory -Path $out -Force | Out-Null
if ($CheckOnly) {
    $errors=@($compile.GetDiagnostics() | Where-Object Severity -eq Error)
    $errors|ForEach-Object {$_.ToString()}
    if($errors.Count){throw "$($errors.Count) errors"}
    return
}
$dll=Join-Path $PSScriptRoot 'Build/VCSInfantry.dll'
$temporaryDll="$dll.tmp"
$stream=[IO.File]::Create($temporaryDll)
$resources=@()
function New-VcsResource($name,$file) {
    $reader={ [IO.File]::OpenRead($file) }.GetNewClosure()
    [Microsoft.CodeAnalysis.ResourceDescription]::new($name,[Func[IO.Stream]]$reader,$true)
}
$resources+=New-VcsResource "VCS.Eyecup" "$PSScriptRoot/Art/Eyecup.png"
$resources+=New-VcsResource "VCS.Optics" "$PSScriptRoot/Art/vcs-optics"
$resources+=New-VcsResource "VCS.Handling" "$out/VCS/Handling.pcm"
foreach($i in 0..5){$resources+=New-VcsResource "VCS.Radio$i" "$out/VCS/Radio$i.pcm"}
foreach($name in 'VCS Inbound','VCS Field School','VCS Motor Pool','VCS Skyguard','VCS Gun Line','VCS Overwatch','VCS Relay'){$resources+=New-VcsResource $name "$PSScriptRoot/Training/$name.mission.json"}
try { $result=$compile.Emit($stream, $null, $null, $null, [Microsoft.CodeAnalysis.ResourceDescription[]]$resources) } finally { $stream.Dispose() }
$result.Diagnostics | Where-Object { $_.Severity -ne 'Hidden' -and $_.Id -ne 'CS1701' } | ForEach-Object { Write-Output $_.ToString() }
if (!$result.Success) { Remove-Item -LiteralPath $temporaryDll -ErrorAction SilentlyContinue; throw 'Compilation failed; previous successful DLL preserved.' }
Move-Item -LiteralPath $temporaryDll -Destination $dll -Force
[void][IO.Directory]::CreateDirectory("$PSScriptRoot/Release/Addon")
Copy-Item -LiteralPath $dll -Destination "$PSScriptRoot/Release/Addon/VCSInfantry.dll" -Force
[void][IO.Directory]::CreateDirectory("$PSScriptRoot/Release/Command")
Copy-Item -LiteralPath $dll -Destination "$PSScriptRoot/Release/Command/NOInfantry.BattleSpace.dll" -Force
Write-Output "Built $PSScriptRoot/Release/Command/NOInfantry.BattleSpace.dll" 

