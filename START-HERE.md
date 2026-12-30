# NOInfantry 0.9.32 with BattleSpace 0.11.0

## AH-90 Super Ibis hotfix 1

Install the **Complete ZIP** with the separate SolFaith Super Ibis 1.0.0 aircraft. The aircraft is optional and is not bundled. This Windows build includes BattleSpace 0.11.0 and requires BepInEx 5 and Blueprinter. It was tested with Nuclear Option 0.35.4 and Blueprinter 2.2.2.

- Clear stock troops from the Infantry Bay and use **INF CARGO** for up to eight soldiers.
- Leave the missile bay empty for side-door pickup, dismounts and dual fast ropes. With a launcher fitted, use the rear ramp for ground operations and fast roping.
- Select **Motorbike Patrol (2)** for two riders. They use all eight spaces and require the rear ramp on the ground.

**Multiplayer** — The DLL still reports 0.9.32. Match this exact hotfix on every peer because the squad catalogue changed. Multiplayer has not been tested with this hotfix.

**Verification** — Five scripted offline scenarios passed, including both rope paths, pickup and redeployment, and mounted movement. One run logged a radar lookup exception in the game’s FireControl.SearchForRadar and FactionHQ.TryGetRadar. The same trace appeared during a 0.9.30 test. The triggering unit remains unknown. This hotfix leaves radar behavior unchanged.

For Nuclear Option 0.35.4 on Windows x64, with BepInEx 5 and Blueprinter 2.2.2.

## Install or upgrade

1. Close the game. Back up your existing NOInfantry folder outside BepInEx/plugins. Keep your configuration and user missions.
2. Extract the Complete ZIP into Nuclear Option/BepInEx/plugins. Check that the result is plugins/NOInfantry/NOInfantry.dll with NOInfantry.BattleSpace.dll beside it. Avoid nesting a second NOInfantry folder.
3. Keep only one copy of each plugin. Move legacy VCSInfantry.dll, separate Map Crew Orders and duplicate MissionModChecker or AMMDD installations outside the plugins folder. This download includes AMMDD 0.6.12, mission files, audio and visuals.
4. Start the game. Activate BattleSpace from the main menu if you want direct control. Follow any restart prompt. You can turn the expansion off there and continue using the infantry simulation.
5. For multiplayer, match the host's game, plugins, BattleSpace activation and versions. Try a private match first.

## First orders

On the tactical map, select a friendly squad and press E, or select a friendly vehicle and press J for an available station. Press Q to release the cursor, choose a command and right-click to go back. Q also closes the menu. Use the Controls tab for your current role. Keyboard and mouse are recommended. Controller coverage is partial.

Try Population or Extraction in Single Player. Operation Broomstick is a work in progress. See CONTROLS.md and PATCH-NOTES.md in this folder for the full guide.

## Support and rollback

If the game fails to load, close it and restore your previous folder from backup. All multiplayer peers should roll back together. If antivirus software blocks a file, keep it quarantined and report the detection name, file, version and ZIP hash. Do not turn protection off.

Report issues at https://github.com/Leopodeo/NOInfantry/issues or https://discord.gg/nkkTasDyQF. Include the mission, game and mod versions, host or client role, other mods and steps to reproduce. Redact personal details from logs before sharing.

Unofficial community project developed with AI assistance, including code, models, animation and UI. See GAME_ATTRIBUTION.md and Audio/CREDITS.md.
