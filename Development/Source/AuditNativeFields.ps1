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
Add-Type -Path (Join-Path $GamePath 'BepInEx/core/Mono.Cecil.dll')
$oldGame=Join-Path (Split-Path (Split-Path $PSScriptRoot)) '2026-12-04/referenced-chatgpt-conversation-this-is-an/work/isolated-game/NuclearOption_Data/Managed/Assembly-CSharp.dll'
function Index($types,$h){foreach($t in $types){$h[$t.FullName]=$t;if($t.HasNestedTypes){Index $t.NestedTypes $h}}}
function Lookup($idx,[string]$name,[string]$field){
 if(!$idx.ContainsKey($name)){return '#other'}
 for($t=$idx[$name];$null-ne $t;$t=$idx[[string]$t.BaseType.FullName]){
   $m=$t.Fields | Where-Object Name -CEQ $field | Select-Object -First 1
   if($m){return $m.FullName}
 }
 return '#missing'
}
$om=[Mono.Cecil.ModuleDefinition]::ReadModule($oldGame)
$nm=[Mono.Cecil.ModuleDefinition]::ReadModule((Join-Path $managed 'Assembly-CSharp.dll'))
$oi=[hashtable]::new([StringComparer]::Ordinal);$ni=[hashtable]::new([StringComparer]::Ordinal)
Index $om.Types $oi;Index $nm.Types $ni
$ct=[Threading.CancellationToken]::None
$rows=foreach($tree in $trees){
 if($tree.FilePath -match 'Checks|Test|Probe|Audit|Strike|Missile|Weapon|FireControl|Guidance|Combat|Artillery|Mortar|Howitzer|Targeting'){continue}
 $model=$compile.GetSemanticModel($tree)
 foreach($node in ([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree].GetMethod("GetRoot", [Reflection.BindingFlags]"Public, Instance, DeclaredOnly", $null, [type[]]@([Threading.CancellationToken]), $null).Invoke($tree,[object[]]@($ct))).DescendantNodes()){
  if($node -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -or $node.ArgumentList.Arguments.Count -lt 2){continue}
  if($node.Expression.ToString() -notmatch '^F\.(Get<|Set$)'){continue}
  $expr=$node.ArgumentList.Arguments[1].Expression
  if($expr -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.LiteralExpressionSyntax]){continue}
  $ft=$expr.Token.ValueText;
  $receiver=$node.ArgumentList.Arguments[0].Expression
  $ty=[Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetTypeInfo($model,$receiver,$ct).Type
  if(!$ty){continue};$tn=$ty.ToString()
  $os=Lookup $oi $tn $ft; $ns=Lookup $ni $tn $ft
  if($os -eq '#other' -and $ns -eq '#other'){continue}
  [pscustomobject]@{File=$tree.FilePath;Line=1+$node.GetLocation().GetLineSpan().StartLinePosition.Line;Type=$tn;Field=$ft;Old=$os;New=$ns}
 }
}
$rows | Export-Csv (Join-Path (Split-Path $PSScriptRoot) 'typed-native-fields.csv') -NoTypeInformation
$rows | Group-Object Old,New | Measure-Object | Select-Object Count
$rows | Where-Object {$_.Old -cne $_.New -or $_.New -eq '#missing'} | Select-Object -First 90 | Format-Table -AutoSize | Out-String -Width 200

