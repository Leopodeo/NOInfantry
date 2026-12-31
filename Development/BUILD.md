# Build NOInfantry and BattleSpace

The archive contains both source trees, seven training missions, the previous training files for the upgrade check, scope material inputs, embedded audio and the test source. It ships without the game, its assemblies, BepInEx, Blueprinter, test probes or the NO Agentic Framework.

## Local build

Use PowerShell 7 on Windows. The defaults expect Nuclear Option at `C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option`, with the game's Managed assemblies, BepInEx and an existing NOInfantry model package including `BepInEx\plugins\NOInfantry\NOInfantryVisuals_0.8.35.nobp`. The development build used Nuclear Option 0.35.4, build 27635720. Extract the archive in an ordinary project folder outside the game.

From the extracted folder run

```powershell
Set-Location Main
pwsh -NoProfile -File ./Build-Command.ps1 -Core
```

Look in **Main/Release/Command** for the pair. The build references one infantry assembly and checks the dependency, bindings, embedded assets and training mission upgrades. The core and the optional add-on are separate assemblies. The add-on's legacy internal name and existing configuration identifiers are retained. Only install it as NOInfantry.BattleSpace.dll. The copies under Build are test inputs.

For an add-on rebuild after a core build omit `-Core`. Use a separate PowerShell process for each build. To check another compatible core, run `pwsh -NoProfile -File ./Verify-Expansion.ps1 -Cores "X:\Folder\NOInfantry.dll"` in Main with the current game installed. Binding checks do not certify behavioral compatibility.

## Checks without opening the game

```powershell
pwsh -NoProfile -File ./Tests/Garrison/Check-WindowRockets.ps1
pwsh -NoProfile -File ./Tests/Garrison/Check-Loaders.ps1
pwsh -NoProfile -File ./Tests/Platoon/Check-Orders.ps1
```

## Optional isolated game tests

The game tests also require Blueprinter in BepInEx/plugins/com.nikkorap.blueprinter and the local NO Agentic Framework at %USERPROFILE%\Documents\Codex\NO-Agentic-Framework. Use an available test window and close the game before a live test. The test scripts use clean profiles. Keep every test probe and the startup guard outside the live plugin directory.

```powershell
pwsh -NoProfile -File ./Prepare-Tests.ps1
pwsh -NoProfile -File ./Test-Command.ps1 -Case TwinLens/TwinLens -Resolution 1600x900 -Rebuild -Lint
pwsh -NoProfile -File ./Test-Command.ps1 -Case TwinLens/TwinLens -Resolution 1600x900 -Rebuild
pwsh -NoProfile -File ./Test-Command.ps1 -Case TrackPeers/ManualCrew -Resolution 1600x900 -Rebuild
```

A matching game version and the same selected mods on both peers matter for multiplayer. The verification report identifies the subset exercised for this revision. Earlier scenarios in the source tree document earlier behavior and may require a different test setup or inputs.

## BattleSpace 0.12.0 FPV checks

Use the same preparation commands above. Run these cases in order, waiting for the game to close between runs. The first captures day and thermal frames. The private pair uses a graphical host and a headless client, with simulated control input on the client. The private probe injects a clipped bullet trace for the third drone. It does not go in the installed mod directory.

```powershell
pwsh -NoProfile -File ./Test-Command.ps1 -Case Fpv/Fpv -Resolution 1600x900 -Rebuild
pwsh -NoProfile -File ./Test-Command.ps1 -Case Fpv/FpvPeers -Resolution 1280x720 -Rebuild
```
