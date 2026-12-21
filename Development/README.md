# NO Infantry 0.9.9

The earlier 0.9.4 baseline includes the multiplayer cargo handoff and slot fix verified in 0.9.2, plus dismount and passenger visual fixes pending live retest in 0.9.4. Population, Extraction and Operation Broomstick (work in progress), plus AMMDD 0.6.11, remain included. The 0.9.9 prerelease adds art improvements and F7 walk-in boarding (native F7 verification pending). The supported playtester package uses BepInEx 5 and Blueprinter 2.2.1.

## Install the playtester ZIP

1. Close the game. Keep your existing `BepInEx/config/leo.no.infantry.cfg` and move your previous `NOInfantry` folder outside the game. Do not merge 0.9.9 over the old folder. Blueprinter can still load a leftover NOInfantryVisuals_0.8.31.nobp or an old mod-manager copy.
2. Extract the playtester ZIP into `BepInEx/plugins`. It contains a single folder called `NOInfantry`. Remove any second copy installed under a mod manager before starting.
3. Check that the folder contains `NOInfantry.dll`, `NOInfantryVisuals_0.8.35.nobp` and an `Audio` folder with 82 Ogg files and the recording credits. The DLL requires the matching visual and audio assets. Keep one visual pack.
4. Start the game. Check `BepInEx/LogOutput.log` for NO Infantry 0.9.9 and Blueprinter loading the 0.8.35 visual pack.
5. For the fitted native uniform, keep Ibis body and head models enabled. In **F1 → Audio** adjust gunfire, reflections, boots and equipment. Switch off recorded weapon reports if you prefer the original game sounds.

Keep your current settings. This update reuses the existing art and recordings and includes the three approved mission folders and bundled AMMDD. On startup the mod installs missing bundled missions into the game local Missions directory without replacing any existing player copy. It contains no personal settings, test switches, other local missions, BepInEx, Blueprinter or game assemblies. See Distribution/NOInfantry/INSTALL_MISSIONS.md and GAME_ATTRIBUTION.md.

[0.9.4 changes and verification](PATCH_NOTES_0.9.4.md) | [0.9.1 cargo changes](PATCH_NOTES_0.9.1.md) | [Bundled missions and installer](PATCH_NOTES_0.9.md) | [Audio and Mercator capacity](PATCH_NOTES_0.8.38.md) | [Mercator internal cargo](PATCH_NOTES_0.8.37.md) | [0.8.36 changes and tests](PATCH_NOTES_0.8.36.md) | [0.8.35 cabin fixes](PATCH_NOTES_0.8.35.md)

## Start here

Use Infantry Cargo in the native aircraft loadout. Click the game's map button and then **INF** for orders. Start on **Roster** to find friendly units or **Aircraft** to manage passengers. Change deployment and fire orders directly on this map. The standalone F6 and F7 screens are optional.

[Controls and patch notes](PATCH_NOTES_0.8.33.md) · [0.8.33 controls test record and limitations](CONTROLS_TESTS_0.8.33.md) · [Rebuild guide](REBUILD_0.8.35.md) · [Editable roadmap](ROADMAP_EDITOR.html)
