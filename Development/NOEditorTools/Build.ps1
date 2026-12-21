$ErrorActionPreference='Stop'
$root='C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option'
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$paths=Get-ChildItem (Join-Path $PSScriptRoot 'Source') -Recurse -Filter *.cs
$trees=[Microsoft.CodeAnalysis.SyntaxTree[]]@($paths | ForEach-Object {[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($_.FullName), [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default,$_.FullName)})
$refs=[Microsoft.CodeAnalysis.MetadataReference[]]@(Get-ChildItem "$root\NuclearOption_Data\Managed" -Filter '*.dll' | ForEach-Object {[Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_.FullName)}; foreach($f in 'BepInEx.dll','0Harmony.dll'){[Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile("$root\BepInEx\core\$f")})
$options=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).WithOptimizationLevel([Microsoft.CodeAnalysis.OptimizationLevel]::Release).WithDeterministic($true)
$comp=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('NOEditorTools',$trees,$refs,$options)
$path=Join-Path $PSScriptRoot 'NOEditorTools-pending.dll'
$stream=[IO.File]::Create($path);try{$res=$comp.Emit($stream)}finally{$stream.Dispose()}; $res.Diagnostics | Where-Object Severity -eq Error | ForEach-Object {$_.ToString()}; if(!$res.Success){throw 'Compile failed'}; Move-Item -LiteralPath $path -Destination (Join-Path $PSScriptRoot 'NOEditorTools.dll') -Force