# NOInfantry 0.9.37 with BattleSpace 0.14.1

## BattleSpace 0.14.1

- **HALO / HAHO** — Look at clear ground and click the middle mouse button (controller D-pad Up) to redirect your squad in free fall or under canopy. The center dot marks your aim. Four green ticks show the assigned landing zone when it is in view. Release steering to let the canopy turn automatically. Altitude and glide distance still limit where each jumper can land. The LZ prompt stays on during guided jumps even with the controls strip disabled.
- **120 mm field gun** — Keep using the original scope for direct fire. With the cannon selected, press **3** to open its fire control display. Click ground or a reported contact, then press **Enter** or **Fire one** to order a single shot at that position. The gun uses the normal breech and ammunition. Press **3** to stow, **R** to reload, or **X** to cancel a pending mission. The display shot needs no field spotter. It uses 20% wider dispersion than the heavy mortar, up to 3.6 m per km before normal game ballistics. The guided 155 mm has no configured dispersion to scale.
- **Controls** — Q → Controls → Interface → Available controls. Enabled by default for infantry and vehicle crew. The bottom strip follows the current equipment, seat and view. Turn it off for the earlier contextual hints. Dedicated action screens retain their own instructions.

Public release for NOInfantry 0.9.37. Use matching versions on all peers. No live gameplay or multiplayer tests for this update.

## Air support and logistics

This build was compiled without gameplay or multiplayer tests. Use the same versions and activation setting on every peer. Install both DLLs together for BattleSpace. Leave the expansion inactive or omit NOInfantry.BattleSpace.dll for stock play. Start a fresh mission when changing versions.

### BattleSpace field guide
- **Q → Orders → Support → Supplies** • On foot, choose an aircraft, cargo and departure offer. Confirm the price to dispatch a new AI flight to your position at the time of purchase. The quote includes the aircraft and its load. Only compatible loads at friendly airbases are listed. Grasshopper supplies use the guided ammunition cache. The dispatch message reports release from the aircraft, not touchdown.
- **Deployment** • Open Ground Forces at an airbase. Use R or the transport arrows to cycle to aircraft, including the Mercator and compatible modded carriers. Add squads with the same aircraft type to share seats when space permits. Each flight costs 3 additional deployment points. A matching flight letter indicates a shared aircraft. Squads stage outside and board as the doors open. Blocked staging areas use direct boarding.
- **Destination** • Once aboard, open Q → Orders → Destination and choose the map point and insertion. Fixed wings use parachute delivery. Helicopter options depend on the aircraft and equipment.
- **Air support** • With binoculars or a spotting scope, aim at visible ground within 5 km and press N. The nearest eligible AI aircraft searches for reported threats around the point. It prioritizes dangerous contacts close to your squad and can search for up to two minutes. For a restricted strike, use E to toggle up to 12 reported surface contacts before pressing N. X clears your selection. Orders are also available under Support.
- **Lean** • Hold Q while aiming on foot to lean left. Lower your sights to use Q for commands.

### Stock and BattleSpace
- **FPV Drone Team** • Three soldiers share four drones. A stationary AI team on open ground considers reported threats within 7 km. Hold fire prevents new launches. Player control suspends AI launches. An existing AI flight continues. Each flight has a 10-minute limit and a 30 km link limit.
- **Green Light Team** • Four airborne specialists with HAHO and HALO. Use the map Demolish order on a hostile structure. The team carries one non-replenishing nuclear demolition pack (SADM). Strategic escalation is required. In BattleSpace take the demolition specialist, press 2, hold LMB to place and use R to trigger. Shift with held LMB uses timed placement on a hostile wall.
- **Davy Crockett Launcher Team** • Select under Fire (Fire Support). A three-person game adaptation with a dedicated model and a single round. A strategic escalation lock applies. Order a point or ground target with the indirect-fire controls. In BattleSpace use the portable fire control display and manual loading. There is no autonomous target acquisition. Both teams use a native nuclear payload for damage and visuals. If no compatible nuclear payload loads, both are locked. Ordinary demolition charges are unchanged.

### BattleSpace
- **FPV HUD** • Reported enemies appear as datalink symbols in daylight and thermal. Overlapping markers are filtered. The feed leaves upper and lower telemetry clear.
- **Infantry platoons** • Deploy several squads and join one, or select a friendly squad on the tactical map and use Q → Platoon → Organize → Add. Choose Entire platoon → Follow my lead. Adjust formation and spacing, order movement, hold or release a squad to AI.
- **Boarding** • Near a friendly player-operated transport press E to request boarding. The crew can accept with Alt+Y or decline with Alt+N. Approval allows boarding once safe. AI transports retain the normal boarding action.

## Engineer placement

Equip the engineer kit with **6**, then scroll to choose a project. Aim at terrain to preview the model. Green indicates a potential site and red indicates a placement issue. Click to request construction. The host checks access, the site and supplies again.

### Flight controls and artillery

FPV mouse movement controls roll and pitch. A and D yaw. Gamepad bindings are unchanged. Artillery can select known enemy buildings and other reported contacts with E. An obstructed or unavailable low shot now triggers an alternate arc check.

### Passenger insertions

**Q → Orders → Destination → Set destination** (or **Request drop-off** with a human pilot). Pin a point on the map or use a saved landing zone. Select **Ground**, **Fast rope**, **HAHO** (high opening), **HALO** (low opening), or **Airdrop** (straight parachutes). Only selecting a method sends the order. Choose **Change pin** to move the destination or right-click to cancel. A human crew retains control. Transport type, exit doors and squad equipment determine availability.

### FPV Drone Team

Deploy **Ground Forces → Recon → FPV Drone Team** with BattleSpace enabled. Three soldiers share four single-use quadcopters. Take control of any team member on foot. AI and player pilots share the same inventory. The six-person Recon Drone Team still uses its separate fixed-wing drone.

**9** opens the goggles. Press **Enter** to launch and hold **W** for power. Keep flying while using thermal. Closing the feed cuts power and the drone keeps moving under gravity.

See **CONTROLS.md** for the gamepad bindings, flight controls and safety limits.

## Compatibility

Drivers and commanders with driving authority can use WASD while focusing the cabin display with F, including during zoom transitions. Parking brake, seat ownership and text input protections still apply.

For multiplayer, install this same Complete package on the host and all clients, then restart the game. Check for **NOInfantry 0.9.37** and **BattleSpace 0.14.1**. Remove any duplicate copies of the mod before joining. 

Target environment: Nuclear Option 0.35.4 (build 27635720) on Windows x64, with BepInEx 5 and Blueprinter 2.2.2 installed separately. Other versions are not certified. The optional Configuration Manager provides the F1 configuration screen.

## Install or upgrade

1. Close the game. Back up your existing NOInfantry folder outside BepInEx/plugins. Keep your configuration and user missions.
2. Extract the Complete ZIP into Nuclear Option/BepInEx/plugins. Check that the result is plugins/NOInfantry/NOInfantry.dll with NOInfantry.BattleSpace.dll beside it. Avoid nesting a second NOInfantry folder.
3. Keep only one copy of each plugin. Move legacy VCSInfantry.dll, separate Map Crew Orders and duplicate MissionModChecker or AMMDD installations outside the plugins folder. This download includes AMMDD 0.6.12, mission files, audio and visuals.
4. Start the game. Activate BattleSpace from the main menu if you want direct control. Follow any restart prompt. You can turn the expansion off there and continue using the infantry simulation.
5. For multiplayer, match the host's game, plugins, BattleSpace activation and versions. Try a private match first.

## First orders

On the tactical map, select a friendly squad and press E, or select a friendly vehicle and press J for an available station. Press Q to release the cursor, choose a command and right-click to go back. Q also closes the menu. Use the Controls tab for your current role. Keyboard and mouse are recommended. Controller coverage is partial.

Try Population or Extraction in Single Player. Operation Broomstick is a work in progress. When the enabled expansion loads successfully, it also installs seven BattleSpace training missions: Inbound, Field School, Motor Pool, Skyguard, Gun Line, Overwatch and Relay. See [CONTROLS.md](CONTROLS.md), [PATCH-NOTES.md](PATCH-NOTES.md) and [TESTED.md](TESTED.md) for the controls, changes and verification limits.

## Aircraft, cargo and movement

- The separate SolFaith AH-90 Super Ibis 1.0.0 mod supports eight infantry. Clear stock troops from Infantry Bay first. With an empty missile bay use the side doors or dual fast ropes. With a rotary launcher use the rear ramp, including for rope deployment. Motorbike Patrol (2) uses all eight spaces and the rear ramp for ground loading and unloading.
- Use Custom Cargo for vehicles and Infantry Cargo for squads in either order. The Ibis and Tarantula keep the back of a mixed hold for vehicles, leaving side access for soldiers. The Mercator places vehicles forward and uses the rear ramp for infantry. Capacity, access and clearance still apply.
- Changing vehicles keeps compatible squads and parachute kits. Empty Custom Cargo stays editable without taking a cockpit selector slot. A recovered squad can appear in the cockpit without displacing a selected usable weapon.
- Infantry move through narrow passages with revised door traffic and step handling.
- Match NOInfantry 0.9.37 and BattleSpace 0.14.1 across the lobby. Replace older or mismatched builds rather than merging their folders. The Super Ibis aircraft itself is an optional separate download.

## Support and rollback

If the game fails to load, close it and restore your previous folder from backup. All multiplayer peers should roll back together. If antivirus software blocks a file, keep it quarantined and report the detection name, file, version and ZIP hash. Do not turn protection off.

Report issues at https://github.com/Leopodeo/NOInfantry/issues or https://discord.gg/nkkTasDyQF. Include the mission, game and mod versions, host or client role, other mods and steps to reproduce. Redact personal details from logs before sharing.

Unofficial community project developed with AI assistance, including code, models, animation and UI. See GAME_ATTRIBUTION.md and Audio/CREDITS.md.
