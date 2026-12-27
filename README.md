# NOInfantry

**Nuclear Option 0.35.4 · Early Access · 0.9.22**

Fly troops into a contested airfield, command them from the tactical map and bring the survivors home. NOInfantry adds AI-controlled squads, mechanized assaults, air drops, field engineering and resupply to Nuclear Option. Three missions are included.

**[Download 0.9.22 Complete](https://github.com/Leopodeo/NOInfantry/releases/download/noinfantry-v0.9.22/NOInfantry-0.9.22-Complete.zip)** · [Installation](#installation) · [Player guide](#player-guide) · [Release notes](https://github.com/Leopodeo/NOInfantry/releases/tag/noinfantry-v0.9.22) · [Source code](#source-code) · [Discord](https://discord.gg/nkkTasDyQF)

Requires [BepInEx 5 for Windows x64](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.6) and [Blueprinter](https://github.com/nikkorap/NOBlueprinter-Releases/releases/latest). This build was tested with Blueprinter 2.2.1. You can also install through [NOMM](https://github.com/KopterBuzz/NOMNOM/pull/686).

> **Updating from an older version?** Replace the entire `NOInfantry` folder and keep `BepInEx/config`. Complete includes AMMDD 0.6.12 and no longer needs a restart executable. Update the multiplayer host and all clients together.

## GREEN SMOKE | NOInfantry cinematic trailer

[![Play GREEN SMOKE on YouTube](images/green-smoke-video-preview.svg)](https://youtu.be/ccVhKjzPO_8)

[Watch GREEN SMOKE](https://youtu.be/ccVhKjzPO_8)

## What's new in 0.9.22

These changes cover the releases since **0.9.11**.

### Airfield defenders and spotting

- Faction-owned, capturable airfields start with defenders beside approach roads and inside the perimeter. Larger fields can receive more squads. The defaults cap new defenders at eight squads per field and 48 per mission. Hosts can adjust density and limits or disable garrisons under **F1 → Airbase infantry**.
- Infantry can spot exposed enemy soldiers at twice their normal optical range. This affects infantry observing infantry. Vehicle detection and radar range stay the same.
- Ordinary squads now use the field gun's visibility profile, including recon, sniper and airborne teams. Special Forces and Field Spotters have a 25% shorter optical detection distance by default and no extra visibility when firing. Adjust these values under **F1 → Visibility**.
- The new **Field Spotter Team** pairs a scout with a rifleman. The team automatically reports and laser-designates visible enemies for its faction, including stock artillery and MLRS where their targeting rules allow. Both 120 mm teams can now switch between direct anti-tank fire and [spotter-assisted artillery](#field-spotters-and-indirect-fire).

### Transport, resupply and multiplayer

- **SAH-24 Wild Vepr** and **QS-46 Vandal** support infantry when their separate aircraft mods are installed. The Vepr carries up to eight soldiers through its port hatch when the cabin is clear. The Vandal seats four per side. A supply load in one compartment leaves the other available.
- Soldiers queue clear of busy fast ropes, step over low helipad edges and look for reachable regrouping positions on the correct floor. The SF08 RHIB can turn in place and cross clear water directly, with a 4 m arrival radius.
- AI Grasshopper flights can deliver supplies ahead of moving units along their route. AI ammunition caches expire after 20 in-game minutes without a withdrawal. Refilling alone does not reset the timer. Player-built caches are exempt.
- Fixed cases where aircraft spawned with the wrong loadout, mixed cargo disappeared or ejected pilots left aircraft that failed to despawn. Boarding groups reserve seats while they approach.
- Hosts now share transport limits and deployment timing. Late joiners receive door states, ready-up, hot drop, airdrop patterns and current magazine information. Remote firing and reload animations follow the host.
- Fixed drone errors outside the nearby physics simulation. Remote drone bodies and hitboxes stay together across detail changes. Grasshopper observers see the flight without receiving an opponent's private supply destination.
- PlayableVehicles users can deploy passengers through its existing deploy/gear control and supported radial menu.

### Models, movement and sound

- Reworked gun models, hand placement, recoil and reloads. Boots follow the ground through each step. Nearby muzzle flashes briefly light surrounding surfaces. Updated vehicle interiors and animated hatches make boarding and dismounting easier to follow.
- Round parachutes have 20 sewn panels and a vented crown. Steerable canopies have nine cells with shaped inlets. Both use woven fabric textures, grouped suspension lines and hand controls.
- **37 character voices** across BDF and PALA deliver **481 calls and reactions**, from boarding and landing to taking cover and rescuing pilots. Each soldier keeps the same voice.
- **127 sound effects** cover footsteps, equipment, parachutes and more. With Configuration Manager installed, use **F1 → Audio** to balance voices, fabric, boots, equipment, gunfire and reflections.

### Large battles

Walking animations remain visible out to **5 km** by default. Distant soldiers share lighter animations for movement, firing and reloading. Zooming in restores detailed models.

| 300-soldier scene | Previous average frame time | Updated average frame time |
| --- | ---: | ---: |
| Idle | 40.66 ms | 17.89 ms |
| Moving | 55.08 ms | 31.98 ms |
| Opening engagement | 89.55 ms | 53.58 ms |

Lower is better. These development builds ran on the same laptop at 1280 × 720 with VSync off and a 60 FPS cap. Results vary by mission and hardware.

[Release notes and downloads](https://github.com/Leopodeo/NOInfantry/releases/tag/noinfantry-v0.9.22) · [Compare the source changes since 0.9.11](https://github.com/Leopodeo/NOInfantry/compare/ce5cc98...22c5ba6)

## Features

![Infantry and armored vehicles in an in-game combined-arms scene](images/combined-arms.jpg)

### Infantry and ground transport

- Specialist infantry squads, including reconnaissance, rescue, supply, engineer, mechanized and airborne teams.
- Persistent personnel, casualties and equipment across boarding, transport and recovery.
- Improved individual character navigation, soldier models, animations, building occupation and idle behavior.
- Supported APCs and IFVs can carry squads, physically deploy them and recover surviving personnel. Compatible vehicles from KAR are supported, too.

| Infantry in motion | Vehicle dismount |
| --- | --- |
| ![Dismounted infantry squad](images/infantry-detail.jpg) | ![Infantry exiting the rear ramp of an APC](images/apc-dismount.jpg) |

### Aircraft transport and deployment

- Carry troops in supported aircraft, including the UH-90 Ibis, VL-49 Tarantula and C-75 Mercator. Optional P220 Primrose and MC-260 Chimera aircraft mods are supported when installed.
- Animated boarding, seating and disembarkation, with supported ramps and doors.
- Land and unload, fast-rope, or use parachute insertions, including HALO/HAHO for supported teams.
- The Mercator can transport up to 120 passengers in the default configuration, with seating and cargo capacity shared between compatible loads.
- Recover the same squad and transport downed personnel; pilot recovery and supported external extraction are available.

![Mercator paratrooper exit](images/mercator-airborne.jpg)

| Fast-rope deployment | High-altitude parachute descent |
| --- | --- |
| ![Two infantry on fast ropes](images/fast-rope.jpg) | ![Infantry gliding under parachutes](images/canopy-formation.jpg) |
| ![Mercator cargo deck with troops prepared to exit](images/troop-cabin.jpg) | ![Recovery team boarding the aircraft](images/recovery.jpg) |

### Command, logistics and mission creation

- Manage squads through the native INF map panel, F6 transport controls and F7 command map; inspect the squad roster and cargo manifest. Select deployed squads in F7 and right-click your own grounded aircraft to order walk-in boarding.
- Field engineering, supported emplacement crews, supply delivery and the Grasshopper supply glider.
- Place infantry squads directly in the mission editor, configure starting waypoints and supported aircraft deployment modes, and build missions around the infantry gameplay.
- Loadout and command UI integrates with the game where supported; the Mercator cargo picker saves and restores up to 60 two-person teams.

| Current loadout screen | Engineering |
| --- | --- |
| ![Mercator loadout interface with 120 passenger spaces](images/mercator-loadout.jpg) | ![Engineer squad and field construction](images/construction.jpg) |

### Built-in missions

NOInfantry 0.9.22 comes with three bundled missions: **Population**, **Extraction** and **Operation Broomstick**. All three install automatically on startup. Operation Broomstick is included as a work-in-progress mission. They appear in the game’s local mission directory; any existing player copy is kept unchanged. No separate mission download is required.

## Player guide

NOInfantry is an extension of Nuclear Option's normal aircraft, map, loadout and mission systems. You are still a pilot or commander in the game; you do not switch to a first-person infantry character. Squads are AI-controlled game units with individual visible soldiers, a roster, personnel counts and transport state. A squad can start on the ground, be loaded into a compatible aircraft or vehicle, deploy, move around the map and board again. Recovering a group does not create a replacement squad: surviving soldiers and the group's identity are retained.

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

### Airborne deployment and landing zones (LZs)

An LZ is a **landing zone**, saved as a point on the in-game map. A parachute-equipped ordinary squad and a dedicated steerable parachute team may have different available jump modes.

- From F6, choose a supported jump mode and **Mark LZ on map** to set the aircraft's default plan. Read the map prompt: Ctrl + left-click clear land to mark the new point, and the configurable LZ shortcut (middle mouse by default) can mark/remove a native marker.
- From the INF tab, open Aircraft > Cargo and airdrop plan. Select the team(s), then **Pick team LZ**, use a saved active LZ, or **Use aircraft** to return them to the shared default.
- In F7, **Plan Airdrop** shows supported steerable squads and their assigned destination. Save an LZ, select the teams, and assign that LZ to the selection. **Drop selected** or **Drop plan** requests the appropriate currently available release.

The UI distinguishes having parachutes equipped from having an assigned LZ. Assigning a location does not automatically release a group, and changing a plan does not retroactively change the plan of troops already released. Do not expect every squad type or transport to offer the same options.

![Parachute descent in the game](images/canopy-formation.jpg)

### Field Spotters and indirect fire

Deploy a **Field Spotter Team** where it can see the target. Its default observation radius is 6 km. Terrain and the target's visibility affect what the team can actually see. A spotter loses its designation when it loses sight, boards a vehicle or leaves the field.

| Weapon | Without a Field Spotter | With a Field Spotter watching the target |
| --- | --- | --- |
| Both 120 mm teams | Direct fire against visible ground vehicles, up to 4 km by default | Indirect missions against targets or ground points up to 30 km from the gun |
| Mortars and howitzers | Slight accuracy penalty unless a friendly laser marks the target | Normal accuracy |
| Stock artillery and MLRS | Standard game rules | Can use the team's laser designation under the game's targeting rules |

Each 120 mm team carries **25 shells and four AT missiles**. In automatic mode the gun can choose missiles against vehicles from 600 m, or closer if it runs out of shells. Both weapons share a loading delay.

**If a 120 mm mission is unavailable**, check that a friendly Field Spotter can see the target or ground point. A pilot's laser alone cannot unlock indirect fire for the 120 mm.

### Ground vehicles, engineers, logistics and rescue

- **Ground transport:** supported APCs and IFVs have infantry capacity and dismount orders. Select the carrier to inspect or dismount cargo; select the infantry to request boarding again. Compatible KAR vehicles can use the integration when installed.
- **Engineers:** select an available engineering squad and open the context-dependent Build menu in INF or F7. The menu lists available projects, supply costs, build time and state; choose a supported item and follow the in-game placement prompt. Construction completes through the squad's game behavior, not by instantly spawning an arbitrary unit.
- **Logistics:** compatible transports carry supply equipment, including the Grasshopper glider. The INF map's **Mark Supply Drop** and **Clear Drop Point** options appear with the relevant store. The aircraft cargo interface reports available supplies separately from people.
- **Personnel rescue:** compatible teams and aircraft expose pilot recovery, boarding, handover and external recovery options when conditions allow. The F6 manifest shows rescued pilots aboard, and the return option appears at an appropriate friendly base.

| Ground transport | Field construction |
| --- | --- |
| ![Infantry leaving an APC](images/apc-dismount.jpg) | ![Engineering equipment in game](images/construction.jpg) |

### Creating your own missions

The mod adds supported infantry and equipment types to the mission editor. Select their unit entries, assign a faction and initial location, and use the game's existing objective and waypoint tools. Compatible aircraft can have infantry cargo configured through their loadout screen. Airborne teams and supported editor options can use landing-zone plans.

If your mission uses NO Editor Tools or custom audio, declare the matching requirements in the mission editor. AMMDD checks these before starting a mission. Players can review and install supported packages. Audio-only repairs work immediately when the editor plugin is already loaded. [AMMDD guide](https://github.com/Leopodeo/AMMDD/tree/ammdd-v0.6.12)

### Multiplayer and troubleshooting

NOInfantry is early access. Use matching compatible game and mod versions for everyone in a modded session. Some commands depend on faction, player ownership and host confirmation, and not every transport or multiplayer combination has been live-tested.

- If you see no INF CARGO option, first check whether the aircraft/loadout supports it and whether the plugin and visual pack loaded.
- If the loadout is full, remove some cargo before adding another squad. If a ramp or exit is blocked, read the transport state and verify that the aircraft is stopped on the ground for ordinary unloading/boarding.
- If the command view won't open, check the configured shortcut and conflicting mod shortcuts. Try closing and reopening the view.
- If a marker or model disappears, include the exact mission, map, aircraft, unit and action in a bug report. A screenshot or short recording can help.
- Use F1 Configuration Manager if it is installed to review NOInfantry's options and Audio settings. Avoid changing shared host settings independently in multiplayer.

For an issue, share the exact game and NOInfantry versions, your mod list, reproduction steps and the BepInEx LogOutput.log in the Discord support channel. Export Log in F6 or INF Diagnostics can provide extra information. Do not send unrelated private files.

## Source code

The supplied 0.9.22 C# source snapshot and build script are included in [Development](Development/) and the [code-only source ZIP](https://github.com/Leopodeo/NOInfantry/releases/download/noinfantry-v0.9.22/NOInfantry-0.9.22-Source.zip). Private roadmaps, authoring projects, runtime binaries and game assemblies are not included. See [source notes](Development/README.md) for build requirements.

## Installation

**Requirements:** Nuclear Option 0.35.4, [BepInEx 5](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.6) (Windows x64), [Blueprinter 2.2.1 or latest compatible release](https://github.com/nikkorap/NOBlueprinter-Releases/releases/latest).

1. Close Nuclear Option.
2. Download the [current 0.9.22 ZIP](https://github.com/Leopodeo/NOInfantry/releases/download/noinfantry-v0.9.22/NOInfantry-0.9.22-Complete.zip) from the release assets, not the automatically generated source archive.
3. Replace the old NOInfantry folder in BepInEx/plugins. Merging files can leave the old RestartNuclearOption.exe behind. Keep BepInEx/config. Only one copy of AMMDD is needed, so remove any outdated separate MissionModChecker folder from the plugins directory.
4. Check that the folder contains `NOInfantry.dll`, `NOInfantryVisuals_0.8.35.nobp`, the `Audio` directory (164 Ogg files and credits), the Missions and VisualBake_0.9.10 directories, and `MissionModChecker` (bundled AMMDD). Do not keep duplicate old visual packs or standalone Map Crew Orders add-ons.
5. Start Nuclear Option and select Population, Extraction or Operation Broomstick in Single Player, or load another supported mission. Open the **INF CARGO** loadout picker, **INF** on the map, or the standalone **F6** and **F7** screens.

The version numbers on `NOInfantryVisuals_0.8.35.nobp` and `VisualBake_0.9.10` are intentional. Keep both from the Complete ZIP. The 164 Ogg files contain 37 indexed voice recordings and 127 individual effects.

### Mission dependencies

[AMMDD 0.6.12](https://github.com/Leopodeo/AMMDD/releases/tag/ammdd-v0.6.12) checks mission dependencies and runs as a single BepInEx DLL. Complete already includes it. After installing missing dependencies, select **Quit & resume** and press **Play** in Steam within 10 minutes. AMMDD checks the requirements again and starts the same single-player mission. Choose **Later** to keep the files and skip automatic mission start.

Mission authors can also download [NO Editor Tools 0.8.9](https://github.com/Leopodeo/NOEditorTools/releases/tag/noeditortools-v0.8.9). Both companion mods are AI-assisted compatibility playtests.

### KAR compatibility

KAR 1.1.2 is optional. NOInfantry adds infantry cargo to supported KAR AFV8 and Linebreaker loadouts; vehicle cargo configuration may limit the seats available. Earlier isolated tests verified dismounting and recovering the same team in both supported vehicles. Compatibility with every KAR vehicle and remote multiplayer is not verified.

## Early-access testing and feedback

Private two-player tests on one PC exercised cargo handoff and multiplayer synchronization. An isolated two-launch check verified AMMDD single-player resume. Reports from public servers and Workshop missions are welcome.

Report bugs in the [Discord](https://discord.gg/nkkTasDyQF), including the exact game and mod versions, mission, aircraft or squad, steps to reproduce, and the relevant BepInEx log. Say whether it happened in solo or multiplayer.

- **No infantry menu?** Make sure there is just one NOInfantry plugin and check the BepInEx log.
- **Missing models or visuals?** Install the correct Blueprinter version and the matching visual pack bundled with the mod.
- **Missing sound effects?** Keep the Audio directory beside the plugin; check the mod's F1 Audio settings.

The screenshots above are from actual Nuclear Option gameplay and staged cinematic footage on earlier 0.35 development builds, with the 0.8.38 Mercator loadout screenshot taken from its verified offline test. The combined-arms image is promotional artwork based on in-game imagery.

## Credits and disclaimer

**AI disclosure:** AI was used under my direction to develop the mod, including its codebase, custom 3D models, animations, UI, voices and sound effects.

This project is an unofficial community modification and is not affiliated with, sponsored by, or endorsed by Shockfront Studios Pty Ltd. Original Nuclear Option assets, vehicle designs, audio, and code are Copyright Shockfront Studios Pty Ltd 2026. All rights reserved.

Nuclear Option, the Nuclear Option logo, Shockfront Studios, the Shockfront Studios logo, and all associated logos, illustrations, images, names, vehicles, aircraft, locations, weapons, characters, and the distinctive likeness thereof, are either ® or ™, and/or © Shockfront Studios Pty Ltd, variably registered around the world. Developed and published by Shockfront Studios Pty Ltd. All other trademarks, logos, and copyrights are property of their respective owners.

Sound recording attribution and licenses are included in the release's `Audio/CREDITS.md`.
