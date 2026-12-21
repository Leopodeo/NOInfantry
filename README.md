## GREEN SMOKE | NOInfantry cinematic trailer

[![Play GREEN SMOKE on YouTube](images/green-smoke-video-preview.svg)](https://youtu.be/ccVhKjzPO_8)

[Watch GREEN SMOKE](https://youtu.be/ccVhKjzPO_8)

# NOInfantry

**An infantry and combined-arms expansion for Nuclear Option.** Early Access for Nuclear Option 0.35.

**Three missions included:** Population, Extraction and Operation Broomstick (work in progress). They install automatically with NOInfantry on startup; no separate Workshop subscription or mission download is needed.

**[Download NOInfantry 0.9.1](https://github.com/Leopodeo/NOInfantry/releases/download/noinfantry-v0.9.1/NOInfantry-0.9.1-Complete.zip)** · [Release notes](https://github.com/Leopodeo/NOInfantry/releases/tag/noinfantry-v0.9.1) · [Source code](Development/) · [Discord](https://discord.gg/nkkTasDyQF)

**Requirements:** Nuclear Option 0.35, BepInEx 5, [Blueprinter 2.2.0](https://github.com/nikkorap/NOBlueprinter-Releases/releases/tag/2.2.0).
**Included:** AMMDD (Automatic Modded Mission Dependency Downloader) 0.6.11 is bundled inside the NOInfantry folder and discovered by BepInEx. It requires no additional download. [Complete source ZIP](https://github.com/Leopodeo/NOInfantry/releases/download/noinfantry-v0.9.1/NOInfantry-0.9.1-Complete-Source.zip) · [Bundled AMMDD source and installation notes](Development/BundledAMMDD/). Mission dependency authors should use the [mod-only ZIP](https://github.com/Leopodeo/NOInfantry/releases/download/noinfantry-v0.9.1/NOInfantry-0.9.1-Playtest.zip) because the complete package also contains a separate plugin and restart helper.

NOInfantry adds functional infantry squads, aircraft and ground transport, individual soldiers, command interfaces and tools for mission creators. The mod is actively developed and available for early-access testing.

**AI disclosure:** AI was used under my direction to develop the mod, including its codebase, custom 3D models, animations and UI.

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
- The Mercator can transport up to 120 passengers in version 0.8.38, with seating and cargo capacity shared between compatible loads.
- Recover the same squad and transport downed personnel; pilot recovery and supported external extraction are available.

![Mercator paratrooper exit](images/mercator-airborne.jpg)

| Fast-rope deployment | High-altitude parachute descent |
| --- | --- |
| ![Two infantry on fast ropes](images/fast-rope.jpg) | ![Infantry gliding under parachutes](images/canopy-formation.jpg) |
| ![Mercator cargo deck with troops prepared to exit](images/troop-cabin.jpg) | ![Recovery team boarding the aircraft](images/recovery.jpg) |

### Command, logistics and mission creation

- Manage squads through the native INF map panel, F6 transport controls and F7 command map; inspect the squad roster and cargo manifest.
- Field engineering, supported emplacement crews, supply delivery and the Grasshopper supply glider.
- Place infantry squads directly in the mission editor, configure starting waypoints and supported aircraft deployment modes, and build missions around the infantry gameplay.
- Loadout and command UI integrates with the game where supported; the 0.8.38 Mercator cargo picker saves and restores up to 60 two-person teams.

| Current loadout screen | Engineering |
| --- | --- |
| ![Mercator loadout interface with 120 passenger spaces](images/mercator-loadout.jpg) | ![Engineer squad and field construction](images/construction.jpg) |

### Built-in missions

NOInfantry 0.9.1 comes with three bundled missions: **Population**, **Extraction** and **Operation Broomstick**. All three install automatically on startup. Operation Broomstick is included as a work-in-progress mission. They appear in the game’s local mission directory; any existing player copy is kept unchanged. No separate mission download is required.

## Source code

The current 0.9.1 development source, custom assets, build documentation and tests are included in [Development](Development/). No Nuclear Option game assemblies are distributed. See the [build documentation](Development/README.md) for local requirements.

## Installation

**Requirements:** Nuclear Option 0.35, BepInEx 5, [Blueprinter 2.2.0](https://github.com/nikkorap/NOBlueprinter-Releases/releases/tag/2.2.0).

1. Close Nuclear Option.
2. Download the [current 0.9.1 ZIP](https://github.com/Leopodeo/NOInfantry/releases/download/noinfantry-v0.9.1/NOInfantry-0.9.1-Complete.zip) from the release assets, not the automatically generated source archive.
3. Extract the `NOInfantry` folder into `Nuclear Option/BepInEx/plugins`. If updating, back up and replace the old `NOInfantry` folder instead of merging it. Keep your configuration under `BepInEx/config`.
4. Check that the folder contains `NOInfantry.dll`, `NOInfantryVisuals_0.8.35.nobp`, the `Audio` directory (82 Ogg clips and credits), the `Missions` directory, and `MissionModChecker` (bundled AMMDD). Do not keep duplicate old visual packs or standalone Map Crew Orders add-ons.
5. Start Nuclear Option and select Population, Extraction or Operation Broomstick in Single Player, or load another supported mission. Open the **INF CARGO** loadout picker, **INF** on the map, or the standalone **F6** and **F7** screens.

### KAR compatibility

KAR 1.1.2 is optional. NOInfantry adds infantry cargo to supported KAR AFV8 and Linebreaker loadouts; vehicle cargo configuration may limit the seats available. Earlier isolated tests verified dismounting and recovering the same team in both supported vehicles. Compatibility with every KAR vehicle and remote multiplayer is not verified.

## Early-access testing and feedback

The previous 0.8.38 build passed focused offline tests, including the 120-passenger Mercator spawn, saving and restoring 60 teams, and loading all 82 audio clips. 0.9.1 retains the 0.9 Complete bundle: Population, Extraction and Operation Broomstick (work in progress), plus AMMDD 0.6.11. The preceding 0.9 Complete package passed 18 mission-installation checks, including fresh installation, repeat installation and preservation of an edited local mission. AMMDD passed 72 manifest/editor tests and 48 package checks. 0.9.1 commits pending infantry loadout changes before Fly and records outgoing/assigned loadouts for troubleshooting. Compilation and native method signatures were verified; the multiplayer cargo fix, native mission menu and AMMDD restart flow still need in-game verification. The new sound mix still needs player feedback. Live multiplayer, unrestricted long missions and all third-party vehicles are not fully verified. Prefer single-player when trying a feature for the first time.

Report bugs in the [Discord](https://discord.gg/nkkTasDyQF), including the exact game and mod versions, mission, aircraft or squad, steps to reproduce, and the relevant BepInEx log. Say whether it happened in solo or multiplayer.

- **No infantry menu?** Make sure there is just one NOInfantry plugin and check the BepInEx log.
- **Missing models or visuals?** Install the correct Blueprinter version and the matching visual pack bundled with the mod.
- **Missing sound effects?** Keep the Audio directory beside the plugin; check the mod's F1 Audio settings.

The screenshots above are from actual Nuclear Option gameplay and staged cinematic footage on earlier 0.35 development builds, with the 0.8.38 Mercator loadout screenshot taken from its verified offline test. The combined-arms image is promotional artwork based on in-game imagery.

## Credits and disclaimer

This project is an unofficial community modification and is not affiliated with, sponsored by, or endorsed by Shockfront Studios Pty Ltd. Original Nuclear Option assets, vehicle designs, audio, and code are Copyright Shockfront Studios Pty Ltd 2026. All rights reserved.

Nuclear Option, the Nuclear Option logo, Shockfront Studios, the Shockfront Studios logo, and all associated logos, illustrations, images, names, vehicles, aircraft, locations, weapons, characters, and the distinctive likeness thereof, are either ® or ™, and/or © Shockfront Studios Pty Ltd, variably registered around the world. Developed and published by Shockfront Studios Pty Ltd. All other trademarks, logos, and copyrights are property of their respective owners.

Sound recording attribution and licenses are included in the release's `Audio/CREDITS.md`.
