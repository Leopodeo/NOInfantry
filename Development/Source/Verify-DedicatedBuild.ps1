param([string]$GamePath = 'C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option')
$ErrorActionPreference='Stop'
Add-Type -Path (Join-Path $GamePath 'BepInEx\core\Mono.Cecil.dll')
$native=[Mono.Cecil.AssemblyDefinition]::ReadAssembly((Join-Path $GamePath 'NuclearOption_Data\Managed\Assembly-CSharp.dll'))
$mod=[Mono.Cecil.AssemblyDefinition]::ReadAssembly((Join-Path $PSScriptRoot 'bin\NOInfantry.dll'))
function Require($condition,$name){if(!$condition){throw $name};"PASS: $name"}
function Body($method){($method.Body.Instructions|ForEach-Object ToString) -join [Environment]::NewLine}
$mgr=$native.MainModule.GetType('NuclearOption.Networking.NetworkManagerNuclearOption')
$nativeHook=$mgr.Methods|Where-Object Name -eq 'OnServerDisconnect'
Require ($nativeHook.Parameters.Count -eq 1 -and $nativeHook.Parameters[0].ParameterType.FullName -eq 'Mirage.INetworkPlayer') 'Native disconnect callback matches the patch signature'
$plugin=$mod.MainModule.Types|Where-Object Name -eq 'Plugin'
$game=$native.MainModule.GetType('GameManager')
$setup=Body ($game.Methods|Where-Object Name -eq 'PreSetupGame')
$awake=Body ($plugin.Methods|Where-Object Name -eq 'Awake')
Require ($setup -match 'get_graphicsDeviceType\(\)' -and $setup -match 'ldc.i4.4' -and $awake -match 'get_graphicsDeviceType\(\)' -and $awake -match 'ldc.i4.4') 'NOInfantry uses the same no-graphics criterion as native startup'
Require ($awake -match 'ldfld[^\n]*hasLocalPresentation\s*\n[^\n]*brfalse' -and $awake -match 'AddComponent.*TransportUI') 'Local presentation is guarded at initialization'
$frame=Body ($plugin.Methods|Where-Object Name -eq 'Update')
Require ($frame -match 'SquadNet::Tick' -and $frame -match 'GroundTransport::Tick' -and $frame -match 'GroundTransportEditor::Tick' -and $frame -match 'CSAR::Tick') 'Headless startup still has the core simulation and networking tick'
$net=$mod.MainModule.Types|Where-Object Name -eq 'SquadNet'
$patch=$net.NestedTypes|Where-Object Name -eq 'DisconnectPatch'
$cleanup=Body ($patch.Methods|Where-Object Name -eq 'Postfix')
Require ($cleanup -match 'peers' -and $cleanup -match 'requestTimes' -and ([regex]::Matches($cleanup,'::Remove\(')).Count -eq 2) 'Disconnect removes both the peer and its command throttle entry'
$attr=$patch.CustomAttributes|Where-Object AttributeType -match HarmonyPatch
Require ($attr.ConstructorArguments.Count -eq 2 -and $attr.ConstructorArguments[1].Value -eq 'OnServerDisconnect') 'Cleanup is attached to the native dedicated/listen disconnect callback'
$netTick=Body ($net.Methods|Where-Object Name -eq 'Tick')
Require ($netTick -match 'RegisterHandler<[^>]*InfantryPacket>' -and $netTick -match 'SetModdedServer' -and $netTick -match 'dedicated server packet handler ready') 'Dedicated server registers and reports the native packet handler'