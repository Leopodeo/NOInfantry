## GREEN SMOKE | NOInfantry cinematic trailer

[![Play GREEN SMOKE on YouTube](images/green-smoke-video-preview.svg)](https://youtu.be/ccVhKjzPO_8)

[Watch GREEN SMOKE](https://youtu.be/ccVhKjzPO_8)

# NOInfantry

**An infantry and combined-arms expansion for Nuclear Option.** Early Access for Nuclear Option 0.35.

**Three missions included:** Population, Extraction and Operation Broomstick (work in progress). They install automatically with NOInfantry on startup; no separate Workshop subscription or mission download is needed.

**[Download NOInfantry 0.9.4](https://github.com/Leopodeo/NOInfantry/releases/download/noinfantry-v0.9.4/NOInfantry-0.9.4-Complete.zip)** · [Release notes](https://github.com/Leopodeo/NOInfantry/releases/tag/noinfantry-v0.9.4) · [Source code](Development/) · [Discord](https://discord.gg/nkkTasDyQF)

**Requirements:** Nuclear Option 0.35, [BepInEx 5](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.6) (Windows x64), [Blueprinter 2.2.1 or latest compatible release](https://github.com/nikkorap/NOBlueprinter-Releases/releases/latest).
**Included:** AMMDD (Automatic Modded Mission Dependency Downloader) 0.6.11 is bundled inside the NOInfantry folder and discovered by BepInEx. It requires no additional download. [Complete source ZIP](https://github.com/Leopodeo/NOInfantry/releases/download/noinfantry-v0.9.4/NOInfantry-0.9.4-Complete-Source.zip) · [Bundled AMMDD source and installation notes](Development/BundledAMMDD/). Mission dependency authors should use the [mod-only ZIP](https://github.com/Leopodeo/NOInfantry/releases/download/noinfantry-v0.9.4/NOInfantry-0.9.4-Playtest.zip) because the complete package also contains a separate plugin and restart helper.

**Standalone companion mods:** [AMMDD 0.6.11](https://github.com/Leopodeo/AMMDD/releases/tag/ammdd-v0.6.11) ([repository](https://github.com/Leopodeo/AMMDD)) and [NO Editor Tools 0.8.9](https://github.com/Leopodeo/NOEditorTools/releases/tag/noeditortools-v0.8.9) ([repository](https://github.com/Leopodeo/NOEditorTools)). Both are AI-assisted compatibility playtests. AMMDD is already included with NOInfantry Complete; standalone installation is only needed without that bundle.

**NOMM:** [Registry submission](https://github.com/KopterBuzz/NOMNOM/pull/686) is pending review. Use the direct downloads until the registry lists the mods.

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

NOInfantry 0.9.4 comes with three bundled missions: **Population**, **Extraction** and **Operation Broomstick**. All three install automatically on startup. Operation Broomstick is included as a work-in-progress mission. They appear in the game’s local mission directory; any existing player copy is kept unchanged. No separate mission download is required.

## Source code

The current 0.9.4 development source, custom assets, build documentation and tests are included in [Development](Development/). No Nuclear Option game assemblies are distributed. See the [build documentation](Development/README.md) for local requirements.

## Installation

**Requirements:** Nuclear Option 0.35, [BepInEx 5](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.6) (Windows x64), [Blueprinter 2.2.1 or latest compatible release](https://github.com/nikkorap/NOBlueprinter-Releases/releases/latest).

1. Close Nuclear Option.
2. Download the [current 0.9.4 ZIP](https://github.com/Leopodeo/NOInfantry/releases/download/noinfantry-v0.9.4/NOInfantry-0.9.4-Complete.zip) from the release assets, not the automatically generated source archive.
3. Extract the `NOInfantry` folder into `Nuclear Option/BepInEx/plugins`. If updating, back up and replace the old `NOInfantry` folder instead of merging it. Keep your configuration under `BepInEx/config`.
4. Check that the folder contains `NOInfantry.dll`, `NOInfantryVisuals_0.8.35.nobp`, the `Audio` directory (82 Ogg clips and credits), the `Missions` directory, and `MissionModChecker` (bundled AMMDD). Do not keep duplicate old visual packs or standalone Map Crew Orders add-ons.
5. Start Nuclear Option and select Population, Extraction or Operation Broomstick in Single Player, or load another supported mission. Open the **INF CARGO** loadout picker, **INF** on the map, or the standalone **F6** and **F7** screens.

### KAR compatibility

KAR 1.1.2 is optional. NOInfantry adds infantry cargo to supported KAR AFV8 and Linebreaker loadouts; vehicle cargo configuration may limit the seats available. Earlier isolated tests verified dismounting and recovering the same team in both supported vehicles. Compatibility with every KAR vehicle and remote multiplayer is not verified.

## Early-access testing and feedback

0.9.4 retains the three missions and AMMDD 0.6.11. The 0.9 Complete package passed 18 installation checks; AMMDD passed 72 manifest/editor tests and 48 package checks. The 0.9.2 cargo fix succeeded in a real two-peer Linebreakers V2 session: both peers used 52 matching cargo slots and received their selected cargo. 0.9.4 includes cumulative fixes to remote dismount animations, owner ramp control, stale cabin previews and structure visual lifecycle, plus diagnostic logging for blocked walking. The candidate compiled and passed focused offline checks; physical dismount, ramp and structure fixes still require a live retest. Native mission menu and AMMDD restart flow remain unverified. See [0.9.4 changes and verification](Development/PATCH_NOTES_0.9.4.md).

Report bugs in the [Discord](https://discord.gg/nkkTasDyQF), including the exact game and mod versions, mission, aircraft or squad, steps to reproduce, and the relevant BepInEx log. Say whether it happened in solo or multiplayer.

- **No infantry menu?** Make sure there is just one NOInfantry plugin and check the BepInEx log.
- **Missing models or visuals?** Install the correct Blueprinter version and the matching visual pack bundled with the mod.
- **Missing sound effects?** Keep the Audio directory beside the plugin; check the mod's F1 Audio settings.

The screenshots above are from actual Nuclear Option gameplay and staged cinematic footage on earlier 0.35 development builds, with the 0.8.38 Mercator loadout screenshot taken from its verified offline test. The combined-arms image is promotional artwork based on in-game imagery.

## Credits and disclaimer

This project is an unofficial community modification and is not affiliated with, sponsored by, or endorsed by Shockfront Studios Pty Ltd. Original Nuclear Option assets, vehicle designs, audio, and code are Copyright Shockfront Studios Pty Ltd 2026. All rights reserved.

Nuclear Option, the Nuclear Option logo, Shockfront Studios, the Shockfront Studios logo, and all associated logos, illustrations, images, names, vehicles, aircraft, locations, weapons, characters, and the distinctive likeness thereof, are either ® or ™, and/or © Shockfront Studios Pty Ltd, variably registered around the world. Developed and published by Shockfront Studios Pty Ltd. All other trademarks, logos, and copyrights are property of their respective owners.

Sound recording attribution and licenses are included in the release's `Audio/CREDITS.md`.
