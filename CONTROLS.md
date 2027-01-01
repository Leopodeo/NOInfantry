# NOInfantry: BattleSpace | Quick reference

These are BattleSpace direct-control instructions, not core F6/F7 aircraft controls. Activate the optional expansion first. The default bindings are context-dependent and configurable where indicated. Core transport and squad-command instructions are in the [README player guide](README.md#player-guide).

## BattleSpace 0.14.1

- **HALO / HAHO** — Look at clear ground and click the middle mouse button (controller D-pad Up) to redirect your squad in free fall or under canopy. On the tactical map, right-click valid terrain instead. The center dot marks your aim. Four green ticks show the assigned landing zone when it is in view. Release steering to let the canopy turn automatically. Altitude and glide distance still limit where each jumper can land. The LZ prompt stays on during guided jumps even with the controls strip disabled.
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

| Keyboard and mouse | Controller | Action |
| --- | --- | --- |
| 9 | Right stick click | Open the receiver or leave it. Reopen to reconnect if still airborne. |
| Enter | A | Launch one drone in open space. |
| W / S | RT / LT | Positive / reverse thrust along the drone's vertical axis. Release both for zero power. |
| Mouse left/right | Left stick X | Roll |
| Mouse up/down | Right stick Y | Pitch |
| A / D | Right stick X | Yaw left / right |
| N | Y | Switch between daylight and white-hot thermal |
| Hold X | Hold RB | Discard the active drone without a blast. This still spends it. |

The camera moves with the frame. Letting go of roll keeps the bank angle. There is no auto-level, brake or altitude hold. Reverse thrust is a reversible-motor game mode. It is not a command to fly backwards.

**Goggle display** — LQ shows simulated link quality, FLY is time airborne, ALT is height over terrain, THR shows signed motor power. H points home and gives distance to the team. Battery life is ten minutes. Video breaks up at low signal. Loss of signal beyond 30 km, battery depletion, loss of the operator or a shootdown ends the flight. A crash in the first 0.65 seconds or within 6 m of the squad consumes the drone without a blast. Beyond that safety check, contact uses the stock AGM-48 effect and damage. Friendly fire applies. The close-to-team warning does not prevent damage.

## Compatibility

Drivers and commanders with driving authority can use WASD while focusing the cabin display with F, including during zoom transitions. Parking brake, seat ownership and text input protections still apply.

For multiplayer, install this same Complete package on the host and all clients, then restart the game. Check for **NOInfantry 0.9.37** and **BattleSpace 0.14.1**. Remove any duplicate copies of the mod before joining. 

## Start with Q

Open **Q** (lower your sights first) on foot, in a vehicle, aboard a transport, or on the tactical map. Q releases the mouse until the menu closes. Hover over or click a category, then click a command. You do not need Alt. Hovering briefly explains unfamiliar or disabled choices. **Right click** or **Q** closes the menu or cancels a point order. **Tab** cycles Orders, Platoon and Controls inside it. Use arrows to move between columns and entries, then **Enter** to choose. The wheel browses long lists.

**Q → Controls → Interface** saves a local HUD layout, palette, context hints and rifle sight preference. Field shows the standard map, health and a compact weapon strip. Minimal cuts back the display and can retain the map. Section shows the squad and more loadout detail. These are infantry layouts. Vehicle sights keep their own instruments.

### Deploy a tank platoon

1. Open the **Infantry** tab in the native aircraft selector or open the map and press **I**. Choose **Armour**. Browse with the wheel. Choose a chassis or variant with the visible controls.
2. Add the lead vehicle first and choose **Join Alpha**. Press **Space** or click to add each follower, up to four elements total. Confirm the price and deploy with **Enter**. Eligible AI vehicles start following the lead.
3. Press **Q → Platoon**. Choose the entire group or a named element. Set the formation and gap, or choose **Move to point** and click the destination. A player already driving another vehicle keeps control of it.
4. To change vehicles, click the named element and **Take control**. **Select on map** selects the native icon without taking a seat or redirecting the driver. **Return to AI** hands control back. Use **Re-form on me** or **Follow my lead** to bring detached vehicles back when eligible.

On the deployment page **Tab** changes category, **R** cycles transport or variant, and the arrows choose a seat. Remove a row with its cross. Use **E** on a selected squad or **J** on a selected vehicle in the tactical map. **T** stays available for game chat.

## Infantry

| Input | Action |
| --- | --- |
| WASD, Shift | Move. Hold Shift to sprint or tap to toggle. |
| C, Y or Z | Step down or up through standing, crouch and prone. |
| Left and right arrows | Lean. Hold Q while aiming to lean left. The configured mouse side buttons also lean outside their assigned aiming context. |
| RMB, LMB | Aim, fire or operate the selected item. |
| Wheel while aiming | Rifle 4×, 6×, 8×. Sniper 4–20×. Binoculars 4×, 8×, 16×. Scrolling does not change weapons. |
| Mouse 4 while aiming | Switch the rifle between the upper 1× sight and the previous prism magnification. Also available in Q → Orders → Equipment. |
| 1–8, R | Choose an available loadout slot and reload. The engineer tool uses the wheel to select a plan. |
| B, V | Binoculars and spotting scope, if carried. L marks a target. E toggles air support targets and X clears them. N requests support on the selection or the ground under your sights. LMB through binoculars requests three rounds at a contact or the terrain. |
| Tab | Open the squad roster. Click, use the number keys or wheel, then Enter or middle click to confirm. |
| G, H | Follow or resume the previous order, or hold. Tap middle mouse to designate. Hold it for the quick-order wheel. |
| E, F | Board or use a nearby interaction. Operate an emplacement, stand or sit. |
| Hold J, K | Treat a casualty, or start and stop dragging. Request evacuation in Q → Orders → Support. |
| 7 or 8 | Select a carried grenade. Hold LMB to prepare and release to throw. RMB makes a short toss and X cancels. |
| Demolition kit | Hold LMB to place. Shift with LMB places a timed charge. Release the placement input before pressing R to trigger your remote charges. |
| 9 | Recon drone receiver. Enter prepares launch and X cancels. A/D turn, W/S change speed, up/down adjust height. Mouse and wheel operate the camera. E tracks, LMB orbits, C circles, N toggles thermal and R recalls. |
| R on motorcycle | Turn the key. WASD rides, Space brakes and E dismounts when stopped. |
| Q → Return to AI | Hand back the soldier or crew seat. The configurable direct release defaults to F9. |

The side display reads the centre ray in metres. Dashes mean there is no usable return. Numbered marks on the glass indicate weapon-specific distances. Unlabelled marks can fall between printed distances. The sniper's horizontal scale is angular.

Routine sight hints appear briefly the first time you use each sight. Equipment, construction, medical aid, ammunition warnings and the active steps of a reload stay visible while relevant. Lower your sights and open Q → Controls at any time for the full input list.

## Transport and crew

| Input | Action |
| --- | --- |
| U | Request a transport or check an active pickup. |
| Q → Orders → Destination | Pin the LZ or stop, then select an insertion method to send. Right click cancels. A human crew receives a request. |
| Map, with another squad selected | Right click a compatible landed friendly transport to request boarding. Check free seats and ownership. |
| E as passenger | Request a stop. Use the context prompt when it is safe to leave. |
| F, WASD, Alt | Sit or stand, walk where supported, reach the passenger handset. |
| P as passenger | Open a parachute plan if available. |
| Alt + Y or Z, Alt + N | Crew accepts or declines a transport request. |
| Tab in a crew station | Change seats when free, or weapons in a sight or while slewing. Shift reverses the order. Numbers select stores directly. |
| Hold LMB | Slew from the cabin or roof view. Release for free look. RMB enters or leaves the sight. |
| E, R, X | Acquire, transfer or release a lock, mark terrain with a compatible gun, or clear selections and stop a salvo. |
| Space | Fire subject to crew authority, weapon readiness and valid launch conditions. No separate arming step. |
| V | In a sight or during cabin slew, set the gun zero. Otherwise switch between cabin and roof. C toggles chase and L selects the target view. |
| N, P, wheel | Thermal, polarity and camera zoom in supported views. |
| F, Alt | Focus the panel or reach the physical buttons from the seat. Alt and drag pans the plot. Click a point on the navigation page to send the AI driver. Manual input takes the wheel back. |
| G, H | Toggle AI gunner or driver when permitted. |
| 3 on an indirect-fire team | Deploy, open or stow fire control. Pick a contact or point, Shift-click ground under a contact, drag to pan, scroll to zoom. Mortars and applicable artillery use − / + to choose salvo size; the 120 mm field gun display orders one shot. Enter confirms. X cancels or ceases fire. |
| R at a serviced gun | Follow the displayed instructions. Drag the highlighted parts in the arrow direction. Right click steps back. |

The Q guide shows the current binding for configurable actions. A crew seat, an occupied station or a specialist item changes which commands are available.
