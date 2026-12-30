# NOInfantry 0.9.33 with BattleSpace 0.11.1

## BattleSpace 0.11.1

Drivers and commanders with driving authority can use WASD while focusing the cabin display with F, including during zoom transitions. Parking brake, seat ownership and text input protections still apply.

For multiplayer, install this same Complete package on the host and all clients, then restart the game. Check for **NOInfantry 0.9.33** and **BattleSpace 0.11.1**. If the lobby asks for 0.9.32, check the host's loaded core and remove duplicate or old installations. The 0.9.33 core is unchanged.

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

## Aircraft, cargo and movement

- The separate SolFaith AH-90 Super Ibis 1.0.0 mod supports eight infantry. Clear stock troops from Infantry Bay first. With an empty missile bay use the side doors or dual fast ropes. With a rotary launcher use the rear ramp, including for rope deployment. Motorbike Patrol (2) uses all eight spaces and the rear ramp for ground loading and unloading.
- Use Custom Cargo for vehicles and Infantry Cargo for squads in either order. The Ibis and Tarantula keep the back of a mixed hold for vehicles, leaving side access for soldiers. The Mercator places vehicles forward and uses the rear ramp for infantry. Capacity, access and clearance still apply.
- Changing vehicles keeps compatible squads and parachute kits. Empty Custom Cargo stays editable without taking a cockpit selector slot. A recovered squad can appear in the cockpit without displacing a selected usable weapon.
- Infantry move through narrow passages with revised door traffic and step handling.
- Match NOInfantry 0.9.33 and BattleSpace 0.11.1 across the lobby. Replace earlier 0.9.32 builds, including Hotfix 1. The Super Ibis aircraft itself is an optional separate download.

## Support and rollback

If the game fails to load, close it and restore your previous folder from backup. All multiplayer peers should roll back together. If antivirus software blocks a file, keep it quarantined and report the detection name, file, version and ZIP hash. Do not turn protection off.

Report issues at https://github.com/Leopodeo/NOInfantry/issues or https://discord.gg/nkkTasDyQF. Include the mission, game and mod versions, host or client role, other mods and steps to reproduce. Redact personal details from logs before sharing.

Unofficial community project developed with AI assistance, including code, models, animation and UI. See GAME_ATTRIBUTION.md and Audio/CREDITS.md.
