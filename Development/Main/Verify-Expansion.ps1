param([string]$GamePath='C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option',
    [string[]]$Cores=@("$GamePath/BepInEx/plugins/NOInfantry/NOInfantry.dll"))
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
Add-Type -Path "$GamePath/BepInEx/core/Mono.Cecil.dll"
$dll=(Resolve-Path Release/Addon/VCSInfantry.dll).Path
$asm=[Mono.Cecil.AssemblyDefinition]::ReadAssembly($dll)
try {
  $resources=@{"VCS.Eyecup"="Art/Eyecup.png";"VCS.Optics"="Art/vcs-optics";"VCS.Handling"="Build/NOInfantry/VCS/Handling.pcm"}
  foreach($i in 0..5){$resources["VCS.Radio$i"]="Build/NOInfantry/VCS/Radio$i.pcm"}
  foreach($name in 'VCS Inbound','VCS Field School','VCS Motor Pool','VCS Skyguard','VCS Gun Line','VCS Overwatch','VCS Relay'){$resources[$name]="Training/$name.mission.json"}
  if ($asm.MainModule.Resources.Count -ne $resources.Count){throw 'Unexpected resource count'}
  foreach ($resource in $asm.MainModule.Resources){
    $stream=$resource.GetResourceStream()
    try {
      if((Get-FileHash -InputStream $stream).Hash -ne (Get-FileHash -LiteralPath $resources[$resource.Name]).Hash){throw $resource.Name}
      "PASS  $($resource.Name) ($($stream.Length) bytes)"
    } finally {$stream.Dispose()}
  }
  $plugins=@($asm.MainModule.Types.CustomAttributes | Where-Object {$_.AttributeType.Name -eq 'BepInPlugin'} | ForEach-Object {$_.ConstructorArguments.Value -join ' '})
  if($plugins.Count -ne 1 -or $plugins -notcontains 'leo.vcs.infantry NOInfantry: BattleSpace 0.16.0'){throw ($plugins -join ', ')}
  $plugins
  if('NOInfantry' -notin $asm.MainModule.AssemblyReferences.Name){throw 'Missing reference to stock assembly'}
  $declared=$asm.MainModule.Types.CustomAttributes | Where-Object {$_.AttributeType.Name -eq 'BepInDependency'}
  if('leo.no.infantry' -notin $declared.ConstructorArguments.Value){throw 'Missing dependency'}
  $owned=@($asm.MainModule.Types|Where-Object Namespace -eq 'NOInfantry.Squads'|ForEach-Object FullName)
  "PASS  Only NOInfantry: BattleSpace is registered. BepInEx dependency and assembly reference point to stock NOInfantry."
  (Get-FileHash $dll).Hash
} finally {$asm.Dispose()}
$assembly=[Reflection.Assembly]::LoadFrom($dll)
$check=$assembly.GetType("NOInfantry.Squads.VcsCompatibility").GetMethod('Check')
foreach($file in $Cores){
  $file=(Resolve-Path -LiteralPath $file).Path
  $stock=[Mono.Cecil.AssemblyDefinition]::ReadAssembly($file)
  try {
    $duplicate=@($stock.MainModule.Types|Where-Object {$_.FullName -in $owned})
    if($duplicate.Count){throw "Duplicate stock classes $($duplicate.FullName)"}
    $ver=($stock.MainModule.GetType('NOInfantry.Squads.Plugin').Fields | Where-Object Name -eq Version).Constant
    $matched=$check.Invoke($null,[object[]]@([string]$dll,[string]$file))
    "PASS  NOInfantry $ver matched $matched member references, no duplicate gameplay types. Core SHA256 $((Get-FileHash $file).Hash)"
  } finally {$stock.Dispose()}
}
# Load the stock DLL only for the existing path-safety checks used by the installer.
[void][Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Cores[0]).Path)
$installer=$assembly.GetType("NOInfantry.Squads.VcsTraining",$true).GetMethod('InstallVcs',[Reflection.BindingFlags]'Static,NonPublic')
# The production installer rejects reparse ancestors. Exercise it inside
# a normal scratch directory even when this repository is a junction.
$parent=[IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath([IO.Path]::GetTempPath()))
$root=Join-Path $parent ('VCS-MissionTest-'+[Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($root)
try {
  $installer.Invoke($null,[object[]]@([string]$root,[Action[string]]{param($message) throw $message}))
  foreach($resource in 'VCS Inbound','VCS Field School','VCS Motor Pool','VCS Skyguard','VCS Gun Line','VCS Overwatch','VCS Relay'){
    $name='BattleSpace '+$resource.Substring(4)
    $target="$root/Missions/$name/$name.json"
    if((Get-FileHash $target).Hash -ne (Get-FileHash "Training/$resource.mission.json").Hash){throw 'Mission mismatch'}
    if((Get-Content "$root/Missions/$name/meta.json" -Raw | ConvertFrom-Json).FileName -ne $name){throw 'Metadata mismatch'}
    $prior="$PSScriptRoot/../Base/Training/$resource.mission.json"
    if(Test-Path -LiteralPath $prior){
      [IO.File]::Copy($prior,$target,$true)
      $installer.Invoke($null,[object[]]@([string]$root,[Action[string]]{param($message) throw $message}))
      if((Get-FileHash $target).Hash -ne (Get-FileHash "Training/$resource.mission.json").Hash){throw "Briefing refresh failed $resource"}
    }
    [IO.File]::WriteAllText($target,'local changes')
  }
  $installer.Invoke($null,[object[]]@([string]$root,[Action[string]]{param($message) throw $message}))
  foreach($resource in 'VCS Inbound','VCS Field School','VCS Motor Pool','VCS Skyguard','VCS Gun Line','VCS Overwatch','VCS Relay'){
    $name='BattleSpace '+$resource.Substring(4)
    if([IO.File]::ReadAllText("$root/Missions/$name/$name.json") -ne 'local changes'){throw 'Existing mission overwritten'}
  }
  'PASS  Training missions installed and local changes preserved on repeat launch'
} finally {
  if([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($root)) -eq $parent -and [IO.Path]::GetFileName($root) -match '^VCS-MissionTest-[a-f0-9]{32}$'){
    Remove-Item -LiteralPath $root -Recurse -Force
  }
}


