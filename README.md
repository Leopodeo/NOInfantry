# NOInfantry: BattleSpace

Fly an infantry squad into a contested airfield, take the lead on foot, then call for a pickup when the fighting ends. **NOInfantry** adds squads, transports and ground operations to Nuclear Option. **BattleSpace** lets you join those same units as a soldier or vehicle crew member. When you step away, the AI takes over.

![Vehicle commander displays, an IFV through a rifle sight, and a field gun reload in BattleSpace](images/BattleSpace-Gameplay.jpg)

## Getting started

**NOInfantry 0.9.43 + optional BattleSpace 0.18.2** runs on Nuclear Option 0.35.4 (build 27635720) for Windows x64 with BepInEx 5 and Blueprinter 2.2.2.

Install the Complete package first (see [Installation](#installation)). Choose **Activate** in the startup gallery and restart Nuclear Option to play BattleSpace. Choose **Not now** to keep flying with AI infantry. You can reopen the gallery above **Singleplayer**.

| Action | Control |
| --- | --- |
| Join a friendly squad or vehicle on the tactical map | **E** for a squad, **J** for a vehicle |
| Give orders or find controls for your role | **Q** with sights lowered |
| Change the controls strip | **Q → Controls → Interface → Available controls** |
| See your squad on foot or move to the next soldier | **Tab** for the roster, **Ctrl+Tab** to switch |
| Mark a position or share an enemy with friendlies | Tap **middle mouse** on terrain or a contact |
| Return control to the AI | **F9** |

| Infantry and optics | Artillery station |
| --- | --- |
| ![Rifle sight](images/Optics-02-Prism-4x.png) | ![Artillery controls](images/Crew-06-HLT-MART-Director.png) |
| **First-person command** | **Platoon orders** |
| ![Infantry view](images/Infantry-01-Field.png) | ![Vehicle spacing](images/Orders-05-Spacing.png) |

Form a platoon in **Ground Forces → Armour** (open Ground Forces from the aircraft selector or press I on the map). Choose the lead, select **Join Alpha** and add the followers. Use **Q → Platoon** to change formation and spacing or take another seat. Keyboard and mouse recommended while controller coverage is partial.

## Download and guides

**[Download the complete mod](https://github.com/Leopodeo/NOInfantry/releases/latest/download/NOInfantry.zip)** · [Installation](#installation) · [Player guide](#player-guide) · [Quick start](START-HERE.md) · [Controls](CONTROLS.md) · [Release notes](PATCH-NOTES.md) · [Test status](TESTED.md) · [Multiplayer](#multiplayer) · [Source code](#source-code) · [Discord](https://discord.gg/nkkTasDyQF)

## From the landing zone to the objective

**Plan the insertion.** Choose **+ Chutes** on an eligible squad in Ground Forces or **+ Parachutes** in Reinforcements. The optional kit trades half the squad’s ammunition for a standard parachute. As a helicopter passenger, press **L** or select **Set LZ** from the **Q** menu. Click a map point, open **Approach** and choose a flight profile. Select **Ground** or **Fast rope** to send the order. Leave it on **Auto** for a terrain and aircraft check. The pilot can change the approach if the site is obstructed.

| Approach | What you will see |
| --- | --- |
| Straight or Flare | Direct arrival with progressive braking or a more pronounced nose-up stop. |
| J-hook or Tight hook | A wide or late sweeping turn on a clear approach in a compatible Ibis. |
| Low level | A lower run toward the LZ with terrain checks ahead of the helicopter. |
| Confined | A stop above obstacles before the pilot lowers the helicopter over the pin. |
| Rolling | On a suitable strip, a wheeled Ibis touches down moving forward and brakes before disembarkation. Ground landings only. |

[Compare the flight paths measured in game](images/ibis-profiles.png). For AI flights without BattleSpace, set **Transport → DefaultApproach** in NOInfantry. The configuration names for J-hook, Tight hook and Low level are `Hook`, `Tight` and `Combat`. A human pilot always flies their own approach.

**Riding in your own Ibis.** With passenger autopilot active, choose **Fast rope** at the marked destination for automatic deployment. To stop nearby instead, press **Shift + E** in flight and wait for the crew signal before pressing **E**.

| Ground Forces • optional parachutes | Aerosentry • tracking an Ibis |
| --- | --- |
| ![Ground Forces with Chutes enabled for Alpha](images/ground-forces-chutes.png) | ![Vehicle air defence display with a selected Ibis](images/aerosentry-track.png) |

**Share a target.** A tap of **middle mouse** on a hostile unit puts a focus marker on the friendly network. In binoculars, press **N** to call air support. Pick the pilots and optionally a weapon, or press **N** again to send the request to AI. A player pilot can accept or decline. Use **Shift + left click** for a separate artillery mark.

**Read the map.** The minimap and vehicle fire-control displays use Nuclear Option’s unit symbols. A live aircraft icon turns with its heading relative to the chart. A last known position carries no live heading. The map can report a contact even when the selected weapon cannot engage it.

**On foot.** Use **Q → Equipment** to choose gray, red, green, purple or yellow smoke. The [7.62 marksman sight](images/marksman.png) has range marks through 2,500 m. In a firefight, **DOWNED** means a soldier can still be revived. A red cross and **KILL CONFIRMED** tell the shooter when a soldier dies, even if the rest of the squad is still active.

**Keep the squad in the field.** Move a surviving member to friendly supplies. Each missing health point costs 0.1 kg, up to 10 kg for full health. With 1,000 kg available after treatment and a clear spot nearby, a dead squadmate can return. Engineers can spend construction supplies to repair damaged friendly equipment and structures.

## Aircraft, cargo and movement

A pilot can load specialist squads through **INF CARGO**. The FPV and Kestrel teams each use three seats. In BattleSpace, select the numbered drone slot and left-click in a clear area to launch. Both teams also fly under AI control.

The **FPV quad** is flown manually. In the **Kestrel**, put a target inside the bracket and press **E** when the lock prompt appears. Press **E** again to resume manual flight. The drone can still collide with terrain or lose a target. Guns can shoot down either drone, while infrared and radar missiles cannot lock them.

On foot, hold **middle mouse** to request reinforcements or open **Support → Cargo Delivery**. Choose a compatible load and a destination. To send a purchased passenger transport home, empty it and open **Q → Missions → Purchased transports**. The buyer receives the refund when it parks at a friendly base.

- The separate SolFaith AH-90 Super Ibis 1.0.0 mod supports eight infantry. Clear stock troops from Infantry Bay first. With an empty missile bay use the side doors or dual fast ropes. With a rotary launcher use the rear ramp, including for rope deployment. Motorbike Patrol (2) uses all eight spaces and the rear ramp for ground loading and unloading.
- Use Custom Cargo for vehicles and Infantry Cargo for squads in either order. The Ibis and Tarantula keep the back of a mixed hold for vehicles, leaving side access for soldiers. The Mercator places vehicles forward and uses the rear ramp for infantry. Capacity, access and clearance still apply.
- Changing vehicles keeps compatible squads and parachute kits. Empty Custom Cargo stays editable without taking a cockpit selector slot. A recovered squad can appear in the cockpit without displacing a selected usable weapon.
- Infantry move through narrow passages with revised door traffic and step handling.

## GREEN SMOKE | NOInfantry cinematic trailer

[![Play GREEN SMOKE on YouTube](images/green-smoke-video-preview.svg)](https://youtu.be/ccVhKjzPO_8)

[Watch GREEN SMOKE](https://youtu.be/ccVhKjzPO_8)

## Features

![Infantry and armored vehicles in an in-game combined-arms scene](images/combined-arms.jpg)

### Infantry and ground transport

- Choose from rifle, assault, mechanized, airborne and specialist teams. Scouts, Field Spotters, engineers, weapon crews and rescue teams each have distinct roles.
- Individual soldiers navigate around obstacles, take cover and occupy buildings. The squad retains its surviving members and equipment when it boards a transport.
- Supported APCs and IFVs can carry squads, dismount them and pick up survivors. This includes [compatible KAR vehicles](#kar-compatibility).
- The SF08 RHIB can turn in place and cross clear water directly. It uses the game's routing near shore or when the direct path is blocked.

| Infantry in motion | Vehicle dismount |
| --- | --- |
| ![Dismounted infantry squad](images/infantry-detail.jpg) | ![Infantry exiting the rear ramp of an APC](images/apc-dismount.jpg) |

### Aircraft transport and deployment

Troops follow the moving cabin floor, round corners between seats and aisles, and keep the aircraft’s bank briefly as they jump.

Load troops through **INF CARGO**. Soldiers board, take their seats and leave through the available doors or ramp. Depending on the aircraft and squad, you can land and unload, fast-rope from a hover or deliver troops by parachute. Airborne teams support HALO and HAHO jumps.

| Aircraft | Passenger arrangements |
| --- | --- |
| UH-90 Ibis and VL-49 Tarantula | Available seats and exits depend on the stores fitted in the cargo bays. |
| C-75 Mercator | Up to 120 passengers by default, including configurations of up to 60 two-person teams. Equipment and other cargo share the available space. |
| SAH-24 Wild Vepr | Up to eight soldiers use the port hatch. The aircraft's own troop package, cabin weapons and internal laser installation take priority. |
| QS-46 Vandal | Four seats per side. A supply load in one compartment leaves the other available. Equipment spanning both compartments blocks passenger space. |

The Wild Vepr, Vandal, P220 Primrose, MC-260 Chimera and the helicopters below require their respective aircraft mods. Check the seat counter in **INF CARGO** for the capacity of your current loadout.

#### Additional helicopter transports

These six helicopter variants carry infantry on foot. The seat counts below assume default host settings and a free cabin. Recovered soldiers also count toward capacity. Motorbike squads generally need a different transport; the Super Ibis supports Motorbike Patrol (2), consuming all eight spaces.

| Helicopter | Seats | How to load and unload |
| --- | ---: | --- |
| CAH-621 Behemoth | 32 | Clear **Cargo Bay** and **Troop Seats**. Use the rear ramp. |
| AH-90 Super Ibis | 8 | Clear stock troops from **Infantry Bay**. Empty missile bay: side doors / dual fast ropes. Rotary launcher fitted: rear ramp, including rope deployment. Motorbike Patrol (2): rear ramp for ground loading/unloading. |
| AH-90 Imp | 20 | The front and rear selectors share cabin space. Remove the full-width launcher. Use the ramp or side doors. |
| VL-85 Goliath | 40 | Clear the single hold and use the rear ramp. |
| AL-62 and VL-62 Goliath | 50 each | The split hold supports the rear ramp and side doors. Occupied bays can restrict exits. |

The Behemoth and VL-85 support rear-ramp boarding and dismounts only, without fast roping. Super Ibis is an exception: available exits and rope modes depend on its loadout. Check the transport panel before deployment.

![Mercator paratrooper exit](images/mercator-airborne.jpg)

| Fast-rope deployment | High-altitude parachute descent |
| --- | --- |
| ![Two infantry on fast ropes](images/fast-rope.jpg) | ![Infantry gliding under parachutes](images/canopy-formation.jpg) |
| ![Mercator cargo deck with troops prepared to exit](images/troop-cabin.jpg) | ![Recovery team boarding the aircraft](images/recovery.jpg) |

### Command, logistics and mission creation

- Use **INF** on the game's tactical map to command squads. **F6** shows your aircraft's passengers and deployment controls. **F7** opens the dedicated command map.
- Build field positions, assign emplacement crews, deliver supplies with the Grasshopper glider and recover downed pilots.
- Place squads in the mission editor, assign starting waypoints and configure supported aircraft deployments.

| Current loadout screen | Engineering |
| --- | --- |
| ![Mercator loadout interface with 120 passenger spaces](images/mercator-loadout.jpg) | ![Engineer squad and field construction](images/construction.jpg) |

### Flight deck and airfield crews

On Annex and Hyperion, watch the director’s illuminated batons as you line up. Crossed batons mean hold. When the lane is clear and the aircraft is ready, the director gives a single launch signal. An obstructed recovery lane can trigger a wave-off. Helicopter crews give separate alignment, hover, descent and lift-off cues, including on Shard’s stern pad. The pilot controls the aircraft.

Look for fuel hoses, moving ammunition loaders, wheel chocks and maintenance inspections. Crews react to rotor wash, jet blast and emergencies. Cursor has a work group beside the lift. Annex, Argus and Hyperion have balcony lookouts, and Surf has two crew below the AA mount.

Airfield teams work around hangars, shelters and depots. Custom aircraft spawn points can also get a team when space permits. Adjacent stands reserve space for staff and equipment. All personnel and equipment are visual only and servicing follows the game’s normal rules.

### Built-in missions

**Population**, **Extraction** and **Operation Broomstick** install automatically in your local missions directory on startup. Existing player copies are preserved. Operation Broomstick is a work in progress.

When BattleSpace is enabled and loads successfully, it also installs seven training missions: BattleSpace Inbound, Field School, Motor Pool, Skyguard, Gun Line, Overwatch and Relay. The installer refreshes only exact, unmodified older bundled mission files and preserves edited or user-created copies. Current in-game menu visibility has not been independently retested. The online guides are the current reference if the downloadable ZIP contains older wording.

## Player guide

This section covers the core NOInfantry simulation with or without BattleSpace. As a pilot or commander, the AI moves individual soldiers, operates their equipment and handles boarding. For direct soldier and crew control, activate BattleSpace and use the [BattleSpace controls](CONTROLS.md). Use the squad roster to track survivors and the aircraft manifest to see who's aboard.

[Transport a squad](#start-here-transport-a-squad-for-the-first-time) · [Landing zones](#airborne-deployment-and-landing-zones-lzs) · [Airfield defence](#airfield-defence-and-visibility) · [Field Spotters](#field-spotters-and-indirect-fire) · [Audio and animation](#audio-and-animation)

### Start here: transport a squad for the first time

1. Open a single-player mission (one of the bundled missions or a sandbox with a friendly airfield) and choose a faction.
2. Select a compatible transport such as the UH-90 Ibis. Open its aircraft customization/loadout screen, then select **INF CARGO**.
3. Pick one infantry squad using the cargo picker. Watch the seat counter. Choose parachutes only if you intend to use an airdrop.
4. Save the loadout and spawn the aircraft. Press **F6** to see the passengers, free seats, and aircraft-specific deployment controls.
5. For a first flight, use **Ground unload** after landing and stopping on suitable ground. The soldiers physically exit the aircraft.
6. Press **F7** or open the game's tactical map and select its **INF** tab. Select the deployed squad and give it a ground destination. The same squad now appears in the deployed roster.
7. Bring the aircraft back onto suitable ground and stop. Use the pickup control, or select the squad in F7 and right-click your own aircraft to order it to walk aboard. Check F6 to confirm the passengers have returned.

The interface is aware of vehicle type, current cargo, flight state, available seats, squad ownership and deployment conditions. A button can be unavailable because that action does not make sense in the current state; this does not automatically mean the mod failed to load.

### Choosing your passengers: INF CARGO

![Example of the infantry loadout picker](images/mercator-loadout.jpg)

The loadout picker is where you decide what the aircraft carries **before spawning**. It is not the tactical-map INF tab.

- Choose a category on the left: Infantry, Ground squads, Weapon teams, Support, Recon & rescue, Airborne, or Loaded. The exact choices depend on the aircraft and its available cargo space.
- Use + and - to add or remove a squad type. Shift-click + fills available capacity; Shift-click - clears that type.
- The **CHUTES** control equips eligible squads for parachute delivery. Its count tells you how many of that type have chutes; Shift-click toggles all of that type where offered. Not every team supports every kind of deployment.
- The header shows squads, personnel, spaces used and free space. Space cost may exceed headcount where a squad carries additional equipment.
- The **Loaded** category shows only selected cargo. **Reset Infantry** clears the configuration and **Undo Reset** reverses that reset if still available.
- Supported aircraft can also display an **Emplacements** page for compatible equipment. Internal carry and sling-load options depend on the aircraft.
- Press **Done** or Esc to close. The cargo choices save when you close the picker.

Some ordinary aircraft stores use the same available cargo space as infantry. An aircraft that has room in one configuration may offer fewer seats in another. The displayed capacity is authoritative for that particular loadout.

### F6: aircraft transport controls

**F6** opens Infantry / Transport. Think of it as the quick aircraft-side control panel: it answers who is aboard, how much room is left, which doors are usable, and how the cargo can enter or leave. It also offers a faction-wide navigation policy when applicable. It is not the full map or the cargo purchase screen.

| Control | What it does in the game |
| --- | --- |
| Auto deploy | Requests an appropriate available deployment mode for the current transport state. |
| Pick up (default 7) | Requests pickup of eligible nearby friendly squads when the aircraft has seats and usable access. |
| Ground unload | Lets eligible squads leave a grounded, stopped aircraft. |
| Airdrop | Releases only eligible parachute-equipped squads. The displayed number is the eligible count, not necessarily every squad aboard. |
| Fast rope | Requests rope deployment from a suitable low hover on compatible aircraft. |
| Ready troops / Seat troops | Prepares troops for departure, or returns them to their seats. |
| Jump mode / Mark LZ on map / Clear LZ | Choose the available parachute mode and manage the aircraft's landing-zone plan. |
| Airdrop formation | Cycle the available exit patterns, depending on ramp layout and aircraft type. |
| Open ramp / Close ramp / Side doors | Manually control supported troop-access points. |
| Ground / Airdrop / Rope / Pickup exit choices | In Advanced mode, select available door/exit preferences for each operation. |
| STABO / Return pilots at base | Supported personnel recovery and transport options; these appear only in suitable contexts. |
| Squad orders | Opens the detailed F7 workspace for individual squads. |
| Advanced / Simple UI | Changes the number of visible controls without changing the underlying cargo. |
| Hold all squads / Follow objectives | Changes the faction navigation policy; individual map orders take priority. |

The default shortcut for Auto Deploy is Left Alt + 7. These and the F6/F7 shortcuts can be changed through the mod configuration. The menu shows unavailable controls or explains what the aircraft is waiting for. In multiplayer, some shared settings are host-only.

**Boarding and disembarkation:** wait for the animations. A route to the aircraft or an order accepted by the game is not the same as a soldier already seating inside. F6's on-board count updates when personnel have boarded; F7 shows deployed or approaching squads separately. Recovered squads retain their surviving personnel.

![Troops prepared in the aircraft cabin](images/troop-cabin.jpg)

### F7: dedicated infantry command map

![The NOInfantry command map](02-f7-command-map.png)

**F7** opens a standalone command workspace. Use it when you want to coordinate individual squads, plan multiple destinations, manage cargo separately, or see a searchable roster.

- The map shows friendly squads, routes, transports and other compatible game units. The roster distinguishes **Available units** from **On board**.
- Click a map icon or list row to select; Ctrl-click toggles units in the selection. Drag a selection box for multiple units. Right-drag pans the map and scrolling zooms it.
- Filter the roster with All, Infantry or Equipment. Search by squad name or #ID. **Select All** or **Select Shown** applies to the particular list/filter, and **Clear Selection** removes the selection.
- **Frame Selected** centers the map on your selection; **List View / Map View** switches the workspace presentation. **Advanced / Simple UI** controls the visible detail.
- The right-hand inspector changes with your selection. It shows the selected squad name and ID, remaining soldiers, current state and available orders. It also displays a combined summary if several groups are selected.

| Routine map control | Result |
| --- | --- |
| Right-click valid ground with friendly squads selected | Order the selected squads to that destination. |
| Shift + right-click valid ground | Append another waypoint rather than replacing the route. |
| Hold position | Stop selected squads' movement and hold their current position. |
| Follow objectives | Return the selected squads to normal objective-following behavior where supported. |
| Right-click your grounded transport aircraft with deployed squads selected | Request walk-in boarding for those squads. They approach the aircraft before physical pickup begins. |
| Select on-board squads, then Deploy selected | Request deployment for only the selected passengers. Use Deployment Options to choose an eligible mode. |
| Add landing zone | Save a map landing zone on suitable terrain. |
| Native Map / Close | Return to the regular game map or close the command view. |

Map orders can be pending until the host confirms them. Read the receipt; if the request was rejected or unconfirmed, check the selected unit, destination and vehicle state instead of repeatedly issuing it. A squad that is already boarding, airborne, unloading or aboard a carrier has different eligible actions than a deployed ground squad.

### The INF tab: controls inside Nuclear Option's own map

Open the normal in-game tactical map and click **INF** on the map's display. The INF tab integrates the infantry workflow into the native map, so you can keep using the normal game map instead of opening a separate F7 workspace.

| INF page | Purpose |
| --- | --- |
| Orders | Inspect selected friendly squads, move them, add waypoints, hold, return to objective following, or request boarding of a compatible ground vehicle. |
| Roster | Search friendly units by name or #ID, select/deselect them and locate them on the map. The roster also offers an Open F7 Command Map button. |
| Aircraft / Transport | See capacity, pickup and deployment controls, troop readiness, available doors, jump modes and landing-zone controls. |
| Cargo & landing zones | Select specific passengers, deploy only those selected, assign or clear individual landing zones, use the aircraft's default LZ, and manage saved landing zones. |
| Support | Context-dependent specialist options for compatible engineering, pilot rescue, logistics and equipment. Diagnostics can export a log or record a short performance trace if requested. |

To use the map tab, select the unit first, then choose the corresponding control. For example, select a squad, choose **Move To**, and click valid ground. **Add Waypoint** appends the next destination. To board a ground carrier, select a compatible deployed team, choose **Board APC / IFV**, and select an available friendly carrier. The INF panel shows an order confirmation or a reason why it cannot apply.

The INF tab, F6 and F7 work with the same game state. You can load squads in the cargo picker, deploy from F6, use the native map INF tab to manage them, and find the same squad in F7. It is not necessary to use all three screens every time. F6 is best for quick transport actions, F7 for a separate larger command workspace, and INF for working from the base game's map.

### Automatic door gunners

Lower the gear near reported enemies with infantry aboard. A hit or missile warning can also ready the cabin. Passengers need a valid hostile contact and a clear shot through an open exit. Raise the gear to end automatic duty. With the optional BepInEx Configuration Manager installed, the host can adjust **F1 → NO Infantry → Transport → Automatic door gunners** and the **Door gunner alert range** (800 m by default).

The Ibis and Tarantula can use one gunner on each side and two on the ramp. The Wild Vepr uses the port hatch and the Vandal uses separate passenger bays. Cargo can block a station. Boarding, deployment, rescue transfers and occupied compatible VCS stations take priority.

Passengers spend their own ammunition. They use primary guns and can fire unguided RPGs at vehicles. Guided missiles, grenades and crew-served weapons stay stowed.

### Airborne deployment and landing zones (LZs)

Parachute exits require at least 50 metres above the surface. Steerable jumps can require more height. Ordinary squads equipped with **CHUTES** use round parachutes for standard drops. Dedicated airborne teams can steer their nine-cell canopies toward a landing zone (LZ). Soldiers push off from the aircraft, ease into freefall and reach for the controls as the parachute lines extend and the canopy inflates. Use a shared LZ for the whole aircraft or assign different destinations to individual teams.

- From F6, choose a supported jump mode and **Mark LZ on map** to set the aircraft's default plan. Read the map prompt: Ctrl + left-click clear land to mark the new point, and the configurable LZ shortcut (middle mouse by default) can mark/remove a native marker.
- From the INF tab, open Aircraft > Cargo and airdrop plan. Select the team(s), then **Pick team LZ**, use a saved active LZ, or **Use aircraft** to return them to the shared default.
- In F7, **Plan Airdrop** shows supported steerable squads and their assigned destination. Save an LZ, select the teams, and assign that LZ to the selection. **Drop selected** or **Drop plan** requests the appropriate currently available release.

The UI distinguishes having parachutes equipped from having an assigned LZ. Assigning a location does not automatically release a group, and changing a plan does not retroactively change the plan of troops already released. Do not expect every squad type or transport to offer the same options.

Once all survivors have landed and finished their landing animations, the squad can move and fight. Soldiers outside the **Airdrop join distance** (15 m by default) walk back to join the squad.

![Parachute descent in the game](images/canopy-formation.jpg)

### Airfield defence and visibility

Faction-owned, capturable airfields can start with infantry beside approach roads and inside the perimeter. Larger fields can receive more defenders. Under **F1 → Airbase infantry**, the host can adjust garrison density, set limits or disable automatic placement. The default limits are eight squads per field and 48 across the mission.

Infantry observers have twice their usual optical range against exposed enemy infantry. That multiplier applies only when both the observer and the target are infantry.

| Squad | Default optical signature | While firing |
| --- | ---: | --- |
| Regular squads, including recon, snipers and airborne teams | 1,200 m | 2,000 m total |
| Special Forces and Field Spotters | 400 m | 900 m total |

These values describe how visible a squad is. Actual detection depends on line of sight, magnification and the observer's sensors. **F1 → Visibility** controls the infantry spotting multiplier, the Special Forces visibility factor and the Field Spotter radius.

### Field Spotters and indirect fire

A **Field Spotter Team** consists of a scout and a rifleman. Deploy the team where it can see the target. It automatically reports and laser-designates visible enemies for friendly units. Its default observation radius is 6 km. The team's designation ends when it loses sight, boards a vehicle or leaves the field.

| Weapon | Without a Field Spotter | With a Field Spotter watching the target |
| --- | --- | --- |
| Both 120 mm teams | Direct fire against visible ground vehicles, up to 4 km by default | Indirect missions against targets or ground points up to 30 km from the gun |
| Mortars and howitzers | Slight accuracy penalty unless a friendly laser marks the target | Normal accuracy |
| Stock artillery and MLRS | Standard game rules | Can use the team's laser designation under the game's targeting rules |

Ground mortar teams carry **18 shells** by default. Airborne mortar teams carry **20**. Each 120 mm team carries **25 shells and four AT missiles**. In automatic mode the gun can choose missiles against vehicles from 600 m, or closer if it runs out of shells. Both weapons share a loading delay.

**For AI/core indirect-fire orders**, check that a friendly Field Spotter can see the target or ground point. A pilot's laser alone cannot unlock this core fire mission. With BattleSpace active, the player-operated 120 mm field gun has a separate manual fire-control display. Press **1** with the cannon selected to order a single shot without a Field Spotter. See [Controls](CONTROLS.md).

### Streets, cover and buildings

Give the squad a move order as usual. Individual soldiers can pass on different sides of a wreck, take turns in narrow gaps and spread back into formation when space opens. A blocked order can stay pending while they check for another route. **Hold Position** stops the group, including anyone catching up.

With automatic shelter enabled, soldiers can occupy a building while others take cover outside. Solid buildings use assigned interior positions. A soldier may cross a clear section of wall during entry or exit. If the way out is blocked, the group can try another opening while retaining its orders.

While the building stands, the percentage of its full health lost in a hit sets each occupant’s injury chance and damage. A 10% loss gives each occupant a 10% chance of losing 10 HP. Injury is capped at 75 HP per hit. Collapse deals 75–150 damage to each soldier still inside. Survivors keep their squad. Direct hits and explosions can cause additional damage.

### Reconnaissance drones and ground launchers

The **Recon Drone Team** carries one drone and a folding rail. Stop the six scouts on open ground and allow time for setup. **Hold Fire** prevents launch. The team can investigate lost contacts between 3 and 15 km away.

Mission creators can also choose **MSV Drone Launcher** variants. Strike and Recon each carry five drones of their respective type. Mixed carries three strike and two reconnaissance drones. The vehicle must stop to launch.

Reconnaissance drones share search assignments so nearby launchers can investigate different lost contacts. Strike launchers normally assign one drone per target. Air defences, high-value targets and especially durable targets can receive two.

**F1 → AI → AI reconnaissance drones** lets AI pilots equip a spare compatible station and investigate lost ground and naval contacts. It is enabled by default. Player aircraft and bulk pallets stay under manual control.

### Ground vehicles, engineers, logistics and rescue

- **Ground transport** — Select an APC or IFV to inspect its passengers or give a dismount order. Select the dismounted squad to request boarding. With PlayableVehicles installed, you can also use its deploy/gear control or the supported radial menu.
- **Engineers** — Select an engineer squad and open **Build** in INF or F7. Choose a project, check its supply cost and construction time, then follow the placement prompt.
- **Grasshopper** — With a supply glider equipped, use **Mark Supply Drop** in INF to choose a delivery point. **Clear Drop Point** removes the destination. The aircraft cargo screen tracks supplies separately from passengers.
- **AI resupply** — AI deliveries can meet moving units ahead on their route. AI ammunition caches expire after 20 in-game minutes without a withdrawal. Taking supplies resets the timer. Refilling alone does not. Player-built caches have no inactivity timer.
- **Rescue** — Compatible teams can recover downed pilots. Check the F6 manifest for rescued pilots aboard and use the return option at a friendly base. External extraction requires a compatible hover transport.

| Ground transport | Field construction |
| --- | --- |
| ![Infantry leaving an APC](images/apc-dismount.jpg) | ![Engineering equipment in game](images/construction.jpg) |

### Creating your own missions

Search the Infantry category for **Solo** to place a single soldier. The 11 roles cover rifles, machine guns, automatic rifles, RPGs, guided AT, air defence, scouting, mortars, sniping, grenades and demolition. These units also have cargo entries.

The **Heavy Sniper Team** pairs a shooter with a spotter. **Solo Sniper** deploys the shooter alone. Both use a 20 mm anti-materiel rifle with a 3,100 m range. Under **F1 → Combat Balance**, the magazine count includes the loaded magazine. The default is six magazines of three rounds each.

The mod adds supported infantry and equipment types to the mission editor. Select their unit entries, assign a faction and initial location, and use the game's existing objective and waypoint tools. Compatible aircraft can have infantry cargo configured through their loadout screen. Airborne teams and supported editor options can use landing-zone plans.

If your mission uses NO Editor Tools or custom audio, declare the matching requirements in the mission editor. AMMDD checks these before starting a mission. Players can review and install supported packages. Audio-only repairs work immediately when the editor plugin is already loaded. [AMMDD guide](https://github.com/Leopodeo/AMMDD/tree/ammdd-v0.6.12)

### Demolition and pilot recovery

- Squads with demolition equipment can place a charge on a reported hostile building. The charge stays on the wall as the squad withdraws and detonates after a delay.
- For cargo-hook rescue, target a friendly downed pilot, lower the hook and use the fire control again once attached to winch them aboard. The rescue completes at the top. Squad-assisted rescues use their own boarding and handover controls.

### Audio and animation

Each soldier keeps a consistent voice. The 37 voices across BDF and PALA cover 481 calls and reactions, including exits, landings, contact, injuries and rescues. The sound bank also includes 127 effects. With Configuration Manager installed, use **F1 → Audio** to balance voices, fabric, footsteps, equipment, gunfire and reflections.

**F1 → Visuals → Native Ibis heads** changes the head model for newly created soldiers. Walking animations remain visible out to **5 km** by default. Distant soldiers use simpler movement, firing and reload animations. Zooming in restores detailed hand placement, recoil and footwork. You can shorten the walking animation distance in F1 for large missions.

### Multiplayer

Each infantry player commands their own squad. When several squads ride together, the first infantry player can lead the unclaimed squads after landing. Select another player’s deployed squad on the map to request command. The owner chooses whether to hand it over.

The pilot flies the aircraft while another player controls an onboard squad. Passengers can set a destination with **L**, ping the pilot with **middle mouse**, or request a landing or fast rope. The pilot chooses where to put down. Other squads can request a seat or control while a destination is active.

The host sets passenger limits, deployment timing, pickup, fast-rope and parachute opening rules. Your local settings return when you leave.

- Boarding squads reserve seats as they approach. Check the manifest before sending another squad to the same aircraft.
- Players joining mid-mission receive the current cargo, door positions, ready-up state, hot-drop setting and airdrop pattern. Remote soldiers also show firing and reload animations.
- Commands depend on faction, ownership and host confirmation. Only the controlling pilot can issue aircraft-specific cargo and supply commands.
- Observers can see Grasshopper flights without receiving an opponent's private supply destination. Remote drones follow the game's position updates beyond the nearby physics range.

## Source code

[Development](Development/) and the [source archive](https://github.com/Leopodeo/NOInfantry/releases/download/noinfantry-v0.9.43/NOInfantry-0.9.43-Source.zip) contain both projects, their build inputs and test sources. See the [build instructions](Development/BUILD.md). Game assemblies are excluded.

## Installation

**Target environment:** Nuclear Option 0.35.4 (build 27635720), [BepInEx 5](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.6) (Windows x64), [Blueprinter](https://github.com/nikkorap/NOBlueprinter-Releases/releases/latest) 2.2.2. Install BepInEx and Blueprinter separately first. Other game or dependency versions are not certified. Configuration Manager is optional and is needed for the F1 settings UI; BattleSpace does not require PlayableVehicles for its own direct control.

1. Close Nuclear Option.
2. Download the [current 0.9.43 ZIP](https://github.com/Leopodeo/NOInfantry/releases/download/noinfantry-v0.9.43/NOInfantry-0.9.43-Complete.zip) from the release assets, not the automatically generated source archive.
3. Back up the old NOInfantry folder outside `BepInEx/plugins`, then extract the new folder into `BepInEx/plugins` (do not merge or nest it). Keep `BepInEx/config` and user missions. The DLL path should be `BepInEx/plugins/NOInfantry/NOInfantry.dll`. Move duplicate standalone AMMDD/MissionModChecker, legacy VCSInfantry.dll and Map Crew Orders add-ons outside the plugins directory; keep the bundled copy of AMMDD. Do not retain the old RestartNuclearOption.exe.
4. Check that the folder contains `NOInfantry.dll`, `NOInfantry.BattleSpace.dll`, `NOInfantryVisuals_0.8.35.nobp`, the `Audio` directory (164 Ogg files and credits), the Missions and VisualBake_0.9.10 directories, and `MissionModChecker` (bundled AMMDD). Do not keep duplicate old visual packs or standalone Map Crew Orders add-ons.
5. Start Nuclear Option. Activate BattleSpace in the startup gallery and follow the restart prompt if you want direct control; leave it inactive for AI infantry only. Select Population, Extraction or Operation Broomstick in Single Player, or a BattleSpace training mission once the expansion is enabled. Open **INF CARGO**, **INF** on the map, or **F6** / **F7** for core orders; use **E** / **J** on a selected friendly unit and **Q** for BattleSpace controls.

The version numbers on `NOInfantryVisuals_0.8.35.nobp` and `VisualBake_0.9.10` are intentional. Keep both from the Complete ZIP. The 164 Ogg files contain 37 indexed voice recordings and 127 individual effects.

### Mission dependencies

[AMMDD 0.6.12](https://github.com/Leopodeo/AMMDD/releases/tag/ammdd-v0.6.12) checks mission dependencies and runs as a single BepInEx DLL. Complete already includes it. After installing missing dependencies, select **Quit & resume** and press **Play** in Steam within 10 minutes. AMMDD checks the requirements again and starts the same single-player mission. Choose **Later** to keep the files and skip automatic mission start.

Mission authors can also download [NO Editor Tools 0.8.9](https://github.com/Leopodeo/NOEditorTools/releases/tag/noeditortools-v0.8.9). Both companion mods are AI-assisted compatibility playtests.

### KAR compatibility

KAR is optional; the documented compatibility target is 1.1.2, not a guarantee for newer versions. The adapter recognizes AFV8 and Linebreaker APC/IFV configurations (empty turret slot: 9 spaces; compatible IFV turret: 6; other turrets: none). Other cargo can reduce space. These use rear access for ground boarding/unloading only, not parachutes or fast ropes. Motorbike squads are not supported.

## Troubleshooting and feedback

| Problem | What to check |
| --- | --- |
| INF CARGO is missing | Choose a supported transport and check that BepInEx loaded one copy of NOInfantry and Blueprinter loaded the bundled visual pack. |
| A squad will not board | Check free seats, existing reservations and blocked exits. For ordinary boarding, stop on suitable ground. |
| A command screen will not open | Check F6/F7 bindings in optional Configuration Manager (or the BepInEx config) for conflicts with other mods. For E/J/Q direct controls, confirm BattleSpace is activated and loaded, you selected an eligible friendly unit, and sights are lowered for Q. |
| Models or sounds are missing | Check the [installation files](#installation), including the visual pack, baked meshes and Audio folder. Check the mix in F1. |

For help, post in [Discord](https://discord.gg/nkkTasDyQF). Include the game and mod versions, other installed mods, mission, aircraft or squad, steps to reproduce and whether you were playing solo, hosting or joining. Attach the relevant `BepInEx/LogOutput.log` after removing personal details.

On the tactical map, open **INF → Orders** or **INF → Support**. **Export LOG** saves a diagnostic report. For stutters, choose **Trace 30 s** while the problem is happening. **Stop trace** ends the recording early. Look in the mod's **Diagnostics** folder for the files.

Gameplay screenshots include staged cinematic footage and earlier development builds. The combined-arms image is promotional artwork based on in-game imagery.

## Credits and disclaimer

**AI disclosure:** AI was used under my direction to develop the mod, including its codebase, custom 3D models, animations, UI, voices and sound effects.

This project is an unofficial community modification and is not affiliated with, sponsored by, or endorsed by Shockfront Studios Pty Ltd. Original Nuclear Option assets, vehicle designs, audio, and code are Copyright Shockfront Studios Pty Ltd 2026. All rights reserved.

Nuclear Option, the Nuclear Option logo, Shockfront Studios, the Shockfront Studios logo, and all associated logos, illustrations, images, names, vehicles, aircraft, locations, weapons, characters, and the distinctive likeness thereof, are either ® or ™, and/or © Shockfront Studios Pty Ltd, variably registered around the world. Developed and published by Shockfront Studios Pty Ltd. All other trademarks, logos, and copyrights are property of their respective owners.

Sound recording attribution and licenses are included in the release's `Audio/CREDITS.md`.
