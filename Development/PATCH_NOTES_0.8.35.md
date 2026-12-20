# NO Infantry 0.8.35 - Cabin display and Blueprinter compatibility

## Installation

Close the game. Move the old NOInfantry folder outside BepInEx/plugins and extract the complete ZIP into BepInEx/plugins. Keep your existing settings. If using a mod manager, disable any other copy of the mod. Keep exactly one NOInfantry.dll and one NOInfantryVisuals_0.8.35.nobp. Replacing only the DLL leaves the earlier visual pack in place.

## Changes

- Prevent the game from copying a standing infantry formation into the aircraft. This applies to both mounted teams and Nuclear Option 0.35's separate cargo container. The previous fix disabled the copies after creation on the mounted path only.
- Keep the stationary long-distance soldier model hidden while a recovered passenger is seated. Restore it after release. Detailed cabin models keep their existing animations.
- The visual pack now explicitly declares Nuclear Option 0.35 and pack version 0.8.35. Blueprinter 2.2.0 interpreted the previous blank game version as 0.34.2. Verified that all 1,136 non-manifest objects match the original pack byte for byte.

## Offline results on Nuclear Option 0.35

- The stock container test went from 48 enabled parts for a rifle squad, including 32 outside the cabin width, to zero. A stock MSV MRAP kept its six visible meshes. Cargo mass, quantity and manifest checks passed.
- The mounted cargo checks created zero ground copies across the Ibis, Tarantula and Mercator. Detailed passenger rigs remained active in their seats.
- All 15 recovered passengers had their standing distance models suppressed while aboard. The 15 fresh passengers transferred their seat models into the deployed squads. All 30 exited and regained their distance models.
- Blueprinter 2.2.0 loaded NOInfantryVisuals 0.8.35 without the outdated warning. All 82 audio clips loaded.

## Test context

The test used an offline host and a local player assigned to a Tarantula. The exterior checks moved the aircraft in controlled increments and captured multiple views. The extra stock container was injected in the test to exercise a second attachment method. This reproduces the appearance of extra soldiers without establishing which path the playtester used. The recorded baseline screenshot predates a correction to the check that updates the stock ammunition counter. This correction affects the test only.

- [Earlier build with stock cargo container](Evidence/bay34-cabin035-native.png)
- [Same view after the fix](Evidence/pilot35-cabin035-native.png)
- [Distant exterior](Evidence/pilot35-cabin035-distant.png)
- [Player aircraft test](Evidence/pilot35.txt)
- [Ibis, Tarantula and Mercator tests](Evidence/mounts35.txt)

The offline game copies have a known BepInEx Unity log writer startup error. The separate player log and BepInEx log were available. Live multiplayer, other aircraft mods and the exact playtester loadout remain unverified.
