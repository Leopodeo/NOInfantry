# NOInfantry 0.9.39 with BattleSpace 0.16.0

NOInfantry adds infantry and transport operations to Nuclear Option. Enable BattleSpace to play a soldier, run a crew station or command a platoon.

## Install or upgrade

Use Nuclear Option 0.35.4 (build 27635720) on Windows x64 with BepInEx 5 and Blueprinter 2.2.2. Install these dependencies separately. Configuration Manager adds the optional F1 settings screen. [Download the Complete ZIP](https://github.com/Leopodeo/NOInfantry/releases/latest/download/NOInfantry.zip).

1. Close the game. Move your existing NOInfantry folder to a backup outside BepInEx/plugins. Keep your configuration and user missions.
2. Extract the Complete ZIP into Nuclear Option/BepInEx/plugins. Check that the result is plugins/NOInfantry/NOInfantry.dll with NOInfantry.BattleSpace.dll beside it. Avoid nesting a second NOInfantry folder.
3. Keep only one copy of each plugin. Move legacy VCSInfantry.dll, separate Map Crew Orders and duplicate MissionModChecker or AMMDD installations outside the plugins folder. This download includes AMMDD 0.6.12, mission files, audio and visuals.
4. Start the game. Activate BattleSpace from the main menu if you want direct control. Follow any restart prompt. You can turn the expansion off there and continue using the infantry simulation.

## First orders

On the tactical map, select a friendly squad and press E, or select a friendly vehicle and press J for an available station. Press Q to release the cursor, choose a command and right-click to go back. Q also closes the menu. Use the Controls tab for your current role. Keyboard and mouse are recommended. Controller coverage is partial.

Try Population or Extraction in Single Player. Enabling BattleSpace also installs seven training missions, including Field School for infantry and Motor Pool for vehicles. Operation Broomstick is a work in progress. See [Controls](CONTROLS.md) and the [feature checklist](FEATURE-CHECKLIST.md) for what each role can do. The [test record](TEST-RESULTS.md) lists the checks and remaining limits.

Hold middle mouse on foot to choose an order. Open Q for all actions. Ctrl + Tab changes soldier. G selects a grenade. Use Q → Orders → Support for reinforcements, transport and cargo.

## Calls and insertions

Hold middle mouse for the command wheel. Use Reinforcements to call an AI squad or purchase an air support flight. Choose Support → Cargo Delivery for supplies or vehicle drops. The flight costs 20% of the aircraft price plus the cargo.

As a passenger, press **L** and drag the map to pan. Click the destination and select a supported method to send the request. Ground, fast rope, HAHO, HALO and straight parachute drops depend on the aircraft and its load. Middle mouse pings a human pilot. During HALO or HAHO, look at clear ground and click middle mouse to redirect the squad.

## Try a drone team

Open a compatible aircraft’s infantry cargo selector and select **FPV Drone Team** or **Kestrel Team** under **Recon & rescue**. Each team needs three free seats. The squads and their AI pilots work in NOInfantry alone. To fly yourself, activate BattleSpace and take a member of the team on foot. You can also deploy either squad through **Ground Forces → Recon**.

Use the number shown beside the drone on your loadout. Your soldier holds the quad or, for Kestrel, the transmitter. Left-click or press **Enter** to launch in open space. Hold **W** for power. Move the mouse to pitch and roll, and use **A/D** to yaw. Press **N** for thermal. **S** reverses thrust on the quad and cuts power on the fixed-wing Kestrel. Press the drone key again to leave the feed or hold **X** to discard the drone.

Use **Q → Missions** to check active orders. The **Purchased transports** list lets you send an empty ride home. The original buyer receives the refund once the vehicle stops at a friendly base.

## Support and rollback

If the game fails to load, close it and restore your previous folder from backup. If antivirus software blocks a file, keep it quarantined and report the detection name, file, version and ZIP hash. Do not turn protection off.

Report issues at https://github.com/Leopodeo/NOInfantry/issues or https://discord.gg/nkkTasDyQF. Include the mission, game and mod versions, host or client role, other mods and steps to reproduce. Redact personal details from logs before sharing.

Unofficial community project developed with AI assistance, including code, models, animation and UI. See GAME_ATTRIBUTION.md and Audio/CREDITS.md.
