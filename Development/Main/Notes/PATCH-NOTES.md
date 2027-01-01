# NOInfantry 0.9.37 and BattleSpace 0.14.1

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

- Added a player-operated FPV team, an animated quadcopter model, motor audio, a bank indicator, telemetry, signal breakup and a white-hot channel.
- Added manual thrust, reverse, inertia and drag. Mouse controls pitch and roll. A/D control yaw.
- The host validates the operator, tracks shared inventory, checks physical contact and creates the stock AGM-48 effect. The client predicts rotation. Shots can break the link.
-  The cabin WASD fix and Super Ibis support are included.

## Compatibility

Drivers and commanders with driving authority can use WASD while focusing the cabin display with F, including during zoom transitions. Parking brake, seat ownership and text input protections still apply.

For multiplayer, install this same Complete package on the host and all clients, then restart the game. Check for **NOInfantry 0.9.37** and **BattleSpace 0.14.1**. Remove any duplicate copies of the mod before joining. 

## Aircraft, cargo and movement

- The separate SolFaith AH-90 Super Ibis 1.0.0 mod supports eight infantry. Clear stock troops from Infantry Bay first. With an empty missile bay use the side doors or dual fast ropes. With a rotary launcher use the rear ramp, including for rope deployment. Motorbike Patrol (2) uses all eight spaces and the rear ramp for ground loading and unloading.
- Use Custom Cargo for vehicles and Infantry Cargo for squads in either order. The Ibis and Tarantula keep the back of a mixed hold for vehicles, leaving side access for soldiers. The Mercator places vehicles forward and uses the rear ramp for infantry. Capacity, access and clearance still apply.
- Changing vehicles keeps compatible squads and parachute kits. Empty Custom Cargo stays editable without taking a cockpit selector slot. A recovered squad can appear in the cockpit without displacing a selected usable weapon.
- Infantry move through narrow passages with revised door traffic and step handling.
- Match NOInfantry 0.9.37 and BattleSpace 0.14.1 across the lobby. Replace older or mismatched builds rather than merging their folders. The Super Ibis aircraft itself is an optional separate download.

## Command menu and platoons

Press **Q** once for a cursor. Hover over a category, then click an action. **Right click** backs out. **Q** also closes the menu. Use **Tab** for Orders, Platoon and Controls, the arrows and Enter for menu navigation, or scroll long lists. The game continues while the menu is open.

- The Platoon tab lets you select the group or a named element, change formation and spacing, give orders, select a unit on the tactical map, take an available seat, or return command to AI. A map selection alone leaves the driver and gunner in place.
- An airbase purchase now puts eligible AI followers in formation immediately. If the lead seat is temporarily unavailable during deployment, the handoff waits briefly instead of silently abandoning it. Player drivers retain their own vehicles.
- Orders include your current crew equipment, squad actions and transport options. Select Destination, pin a point and choose an available insertion method to send a request. Right click cancels. **T** stays free for chat.
- The deployment page keeps its existing layout with revised tones. You can scroll and click the list. The Ground Forces launcher stays clear of the command menu.

## Infantry and sights

- **Field**, **Minimal** and **Section** offer different levels of map, status and loadout detail. Choose one in **Q → Controls → Interface**. Compact information groups use soft, darker backing under the text and a feathered edge. The palette and information density are separate choices.
- The HUD uses the game's own datalink symbols where available, including their transparency. Vehicle sights retain their existing layout.
- Rifle optics start at 4×. Scroll to 6× or 8× and use Mouse 4 for the 1× top dot. Switching back restores the previous power. The sniper reaches 20×. The surroundings keep a normal field of view while the lens magnifies the target.
- Each scope has a mounted range display, cable and battery. The display measures the surface under the sight. Marks inside the glass are weapon-specific aiming references and change spacing with magnification. The glass has edge distortion and shading. There is no floating zoom strip inside either lens.
- Sight controls appear briefly the first time you use each sight. Routine reminders expire. Specialist instructions, nearby interactions, critical warnings, reload steps and the available parachute action remain contextual.
- Squads in buildings can fire supported launchers through usable windows. Obstructions beyond the window still block the shot. Unguided window shots use the motor's trajectory for the clearance check.
- Engineers see build progress from the active job. Completing the physical service steps on supported emplacements now ends the artificial wait. Feed, ammunition and genuine firing-cycle limits still apply.

## Vehicles

- Vehicle weapons no longer have an extra arming step. A valid station, ammunition, crew authority and the weapon's physical firing conditions still matter.
- A reload bar follows the active weapon. The FCS explains denied launches. R9 checks the low-altitude envelope at the actual target distance. A vertical launcher such as Boltstrike no longer waits for an impossible forward-barrel alignment.
- The cabin has a separate role-specific instrument, working bezel controls, driver controls and equipment-specific switches. Air defence emphasizes contacts and engagement conditions, artillery emphasizes the firing solution, and direct-fire stations offer store and sight controls. Use Alt to reach controls, or F for a closer view.
- The main vehicle scope and crew instruments remain separate from the infantry HUD settings.

## Transport

- An air pickup can search up to 750 m, including usable uneven ground. The ground pickup search is unchanged. Terrain, obstacles, water and landing clearance can still rule out an area.
- The Ibis begins its descent earlier and can turn through a curved final when conditions permit. A Tarantula uses its tiltwing controller and a direct final.
- From the map, select another squad and right-click a compatible friendly transport on the ground. Boarding uses the existing capacity, faction, ownership and mission checks. Lowering the gear alone no longer stages a controlled squad at the doors.

## Compatibility

Use the paired core and add-on on all participating machines. BattleSpace remains optional and uses the installed NOInfantry assembly. It includes no second infantry core. An earlier 0.9.31 core passed a separate assembly reference check only; that is not gameplay compatibility certification for this release. Features that require changed core behavior, including the transport flight profile, garrison firing and building progress, need 0.9.37.
