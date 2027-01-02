# NOInfantry 0.9.43 with BattleSpace 0.18.2

NOInfantry adds infantry and transport operations to Nuclear Option. Enable BattleSpace to play a soldier, run a crew station or command a platoon.

## Flying to a landing zone

While aboard an AI helicopter, open **Q**, choose **Set LZ** and click a point on the map. **Approach** changes how the pilot gets there. Select **Ground** or **Fast rope** to send the order. The pilot can switch to a safer approach if the terrain calls for it. To change the default for NOInfantry AI flights, use **Transport → DefaultApproach**.

## Install or upgrade

Use Nuclear Option 0.35.4 for Windows x64, BepInEx 5 and Blueprinter 2.2.2. Install BepInEx and Blueprinter separately. The Complete ZIP includes both NOInfantry and the optional BattleSpace expansion. Close the game and replace the existing NOInfantry folder in BepInEx/plugins with the one from the Complete ZIP. Keep your configuration files.

1. Close the game. Back up your existing NOInfantry folder outside BepInEx/plugins. Keep your configuration and user missions.
2. Extract the Complete ZIP into Nuclear Option/BepInEx/plugins. Check that the result is plugins/NOInfantry/NOInfantry.dll with NOInfantry.BattleSpace.dll beside it. Avoid nesting a second NOInfantry folder.
3. Keep only one copy of each plugin. Move legacy VCSInfantry.dll, separate Map Crew Orders and duplicate MissionModChecker or AMMDD installations outside the plugins folder. This download includes AMMDD 0.6.12, mission files, audio and visuals.
4. Start the game. Activate BattleSpace from the main menu if you want direct control. Follow any restart prompt. You can turn the expansion off there and continue using the infantry simulation.

## First orders

On the tactical map, select a friendly squad and press E, or select a friendly vehicle and press J for an available station. Press Q to release the cursor, choose a command and right-click to go back. Q also closes the menu. Use the Controls tab for your current role. Keyboard and mouse are recommended. Controller coverage is partial.

In multiplayer, the squad owner can approve a transfer on the map. Pilots with just the core can reply to a BattleSpace air support call with Alt+Y to accept or Alt+N to decline. The Q menu and direct soldier control use the optional expansion.

Try Population or Extraction in Single Player. Operation Broomstick is a work in progress. See [Controls](CONTROLS.md) and the [feature checklist](FEATURE-CHECKLIST.md) for what each role can do. The [test record](TEST-RESULTS.md) lists the checks and remaining limits.

Hold middle mouse on foot to choose an order. Open Q for all actions. Ctrl + Tab changes soldier. G selects a grenade. Use Q → Support for reinforcements, transport and cargo.

For a parachute kit, open **Ground Forces**, add an eligible squad and select **+ Chutes** on its row. Optional chutes trade half the ammunition for the ability to jump. Airborne teams already carry them. Stay near a friendly supply source on the ground to heal or replace casualties.

## Playing together

Select a teammate’s deployed squad to request command. The commander can give you control on the map or decline. You decide when to enter first person. Engineers can repair damaged friendly units from the map even with BattleSpace turned off.

In BattleSpace, press **N** through binoculars for the flight list. Choose aircraft and preferred weapons, or press **N** again for automatic AI support. Pilots can accept with **Alt+Y** or **Alt+Z** and decline with **Alt+N**.

## Try a drone team

Open a compatible aircraft’s infantry cargo selector and select **FPV Drone Team** or **Kestrel Team** under **Recon & rescue**. Each team needs three free seats. The squads and their AI pilots work in NOInfantry alone. To fly yourself, activate BattleSpace and take a member of the team on foot. You can also deploy either squad through **Ground Forces → Recon**.

Use the number shown beside the drone on your loadout. Your soldier holds the quad or, for Kestrel, the transmitter. Left-click or press **Enter** to launch in open space. Hold **W** for power. Move the mouse to pitch and roll, and use **A/D** to yaw. Press **N** for thermal. **S** reverses thrust on the quad and cuts power on the fixed-wing Kestrel. Press the drone key again to leave the feed or hold **X** to discard the drone.

When Kestrel brackets an enemy, press **E** once to commit. Check for **LOCKED** before releasing the controls. Press **E** again to fly manually. A lost contact also returns control to you.

Use **Q → Missions** to check active orders. The **Purchased transports** list lets you send an empty ride home. The original buyer receives the refund once the vehicle stops at a friendly base.

## Support and rollback

If the game fails to load, close it and restore your previous folder from backup. If antivirus software blocks a file, keep it quarantined and report the detection name, file, version and ZIP hash. Do not turn protection off.

Report issues at https://github.com/Leopodeo/NOInfantry/issues or https://discord.gg/nkkTasDyQF. Include the mission, game and mod versions, host or client role, other mods and steps to reproduce. Redact personal details from logs before sharing.

Unofficial community project developed with AI assistance, including code, models, animation and UI. See GAME_ATTRIBUTION.md and Audio/CREDITS.md.
