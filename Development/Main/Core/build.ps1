param([string]$GamePath='C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option')
$ErrorActionPreference='Stop'
# Fail early if the plugin metadata would be rejected by BepInEx 5.
$pluginSource=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'Plugin.cs') -Raw
if ($pluginSource -notmatch 'public const string Version\s*=\s*"(\d+\.\d+\.\d+(?:\.\d+)?)"\s*;') {
  throw 'Invalid BepInEx plugin version in Plugin.cs. Use numeric Version syntax, such as 0.3.3.'
}

# Catch the pricing regression before building: source values use MILLIONS of USD.
$catalogSource=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'Catalog.cs') -Raw
if ($catalogSource -match 'info\.costPerRound\s*=\s*1\s*;' -or $catalogSource -match 'Role\.Manpads\s*\?\s*12000f' -or $catalogSource -match 'Role\.MachineGun\s*\?\s*3500f') {
  throw 'Incorrect raw-dollar infantry/cargo pricing detected in Catalog.cs. Costs must be in millions of USD.'
}
$managed=Join-Path $GamePath 'NuclearOption_Data\Managed'
$core=Join-Path $GamePath 'BepInEx\core'
if (!(Test-Path -LiteralPath "$managed\Assembly-CSharp.dll")) { throw 'Game assemblies were not found. Pass -GamePath.' }
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$sources=Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.cs'
$trees=[Microsoft.CodeAnalysis.SyntaxTree[]]@($sources | ForEach-Object {
  [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($_.FullName), [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default, $_.Name)
})
$refs=[Microsoft.CodeAnalysis.MetadataReference[]]@(
  Get-ChildItem -LiteralPath $managed -Filter '*.dll' | ForEach-Object { [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_.FullName) }
  foreach($n in @('BepInEx.dll','0Harmony.dll')) { [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile((Join-Path $core $n)) }
)
$options=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).WithOptimizationLevel([Microsoft.CodeAnalysis.OptimizationLevel]::Release).WithDeterministic($true)
$compile=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('NOInfantry',$trees,$refs,$options)
$out=Join-Path $PSScriptRoot 'bin'
New-Item -ItemType Directory -Path $out -Force | Out-Null
$dll=Join-Path $out 'NOInfantry.dll'
$temporaryDll=Join-Path $out "NOInfantry.pending.dll"
$meshPath=Join-Path $PSScriptRoot 'SF08.bin'
$resource=[Microsoft.CodeAnalysis.ResourceDescription]::new('NOInfantry.SF08',[Func[IO.Stream]]{[IO.File]::OpenRead($meshPath)},$true)
$resources=@($resource)
function New-BattleSpaceResource([string]$name,[string]$path){
    $open={ [IO.File]::OpenRead($path) }.GetNewClosure()
    [Microsoft.CodeAnalysis.ResourceDescription]::new($name,[Func[IO.Stream]]$open,$true)
}
foreach($shot in 'INFANTRY','MULTIPLAYER','ARMOR','ARTILLERY','AIRBORNE','TRANSPORT','MOTORBIKES'){
    $resources+=New-BattleSpaceResource "BattleSpace.$shot.jpg" "$PSScriptRoot/BattleSpace/$shot.jpg"
}
$stream=[IO.File]::Create($temporaryDll)
try { $result=$compile.Emit($stream, $null, $null, $null, [Microsoft.CodeAnalysis.ResourceDescription[]]$resources) } finally { $stream.Dispose() }
$result.Diagnostics | Where-Object { $_.Severity -ne 'Hidden' -and $_.Id -ne 'CS1701' } | ForEach-Object { Write-Output $_.ToString() }
if (!$result.Success) { Remove-Item -LiteralPath $temporaryDll -ErrorAction SilentlyContinue; throw 'Compilation failed; previous successful DLL preserved.' }
Move-Item -LiteralPath $temporaryDll -Destination $dll -Force
Write-Output "Built $dll"
