# NOInfantry 0.9.1 — bundled missions and installation

Requirements: Nuclear Option 0.35, BepInEx 5, Blueprinter 2.2.0.

1. With the game closed, keep your current config and move the older NOInfantry plugin folder out of BepInEx/plugins.
2. Extract the single NOInfantry folder into BepInEx/plugins; do not merge over an old folder.
3. Keep the included DLL, one visual pack, Audio directory, and Missions directory together.
4. Start Nuclear Option. The mod automatically copies any missing bundled missions into the game's local Missions directory.
5. Find Population, Extraction and Operation Broomstick in Single Player. If those names already exist in your local missions, the installer deliberately keeps your existing copies unchanged.

The installer copies only the native mission folder's same-name JSON and meta.json. It rejects folders containing extra files or subdirectories; existing mission folders/files are never overwritten, even if modified or incomplete. It does not install other mods or execute bundled files. The three missions are included. AMMDD is bundled as a separate plugin; see BUNDLED_AMMDD.md.

Check BepInEx/LogOutput.log for the NO Infantry 0.9.1 startup and bundled mission installation or skip messages. The existing configuration is preserved. If an install fails, report the relevant log and game version.

Game attribution and disclaimer: GAME_ATTRIBUTION.md.
Audio attribution and licenses: Audio/CREDITS.md.