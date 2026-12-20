# Rebuild NO Infantry 0.8.35

Use the source ZIP for development and the playtester ZIP for the game. The two archives share the same tested DLL and visual pack.

## Plugin

Use PowerShell 7 with the Roslyn libraries supplied by PowerShell. Point the script at your installation of Nuclear Option 0.35 with BepInEx. The installer, game assemblies, editor-generated game references and Blueprinter runtime are external prerequisites.

```powershell
pwsh -NoProfile -File .\Source\build.ps1 -GamePath 'C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option'
```

The build reads the top-level C# files and `Source/SF08.bin`. It writes `Source/bin/NOInfantry.dll`. Keep the tested copy under `Distribution` until you have validated the replacement. Roslyn can assign a new module identifier on rebuild.

## Soldier assets

0.8.35 retains the art and recordings of 0.8.31. The visual manifest targets 0.35. To reproduce the metadata update, use Python with UnityPy 1.25.4 and run `python Studio/Tools/stamp_visual_manifest.py NOInfantryVisuals_0.8.31.nobp NOInfantryVisuals_0.8.35.nobp`. The two arguments are the original pack and new output. When rebuilding the art in Unity, apply that script to the new export, using a distinct output directory. It verifies all other objects against the input. The following steps are for editing the presentation assets.

1. The editable scene is `Studio/Assets/Soldiers/InfantrySoldiers.blend`. The source generator uses Blender 4.1.1. Save a separate copy before regenerating your own edits.
2. Run `blender --background --factory-startup --python Studio/Tools/create_soldiers.py` from the archive root. The script imports `field_kit.py` and `field_dress.py`. It writes five rig FBXs, four launcher FBXs, a palette and the scene. The script creates the models and animation clips. Additional pieces, posing and gun crews are implemented in C#.
3. Run `blender --background --factory-startup --python Studio/Tools/validate_soldiers.py` to reimport the FBXs and inspect their skeletons and animation sets.
4. Use a configured Blueprinter Editor project in `Studio/UnityProject/Blueprinter-Editor` with Unity 2022.3.62f2. The archive supplies the NO Infantry authoring files for that project. Install Blueprinter Editor and set up its local game references separately. Merge the supplied Assets folders and preserve the .meta files. The archive excludes the game, generated game references, editor packages, licences for running Unity and the Unity Library directory.
5. Copy the regenerated FBXs and InfantryPalette.png into `Assets/Blueprinter/Mods/NOInfantryVisuals` inside that editor project. Run Unity with `-batchmode -quit -projectPath "<absolute editor project>" -executeMethod SoldierBundleBuild.Build -logFile "<build log>"`. The builder creates the four layers for each role and outputs `Studio/Build/Visuals/NOInfantryVisuals_0.8.35.nobp`.
6. Run `python Studio/Tools/validate_layers.py` against the serialized meshes. It checks all twenty layers including the assignment of fitted triangles to individual joints. Confirm that Blueprinter registers the pack and that a live squad uses the moving uniform. No original Ibis geometry is exported into the pack. The runtime fits the locally installed game model.

## Sound

The 23 selected Freesound recordings and six metal-deck source cuts are in `Studio/Audio`. The original terms and source URLs are in [the credits](RECORDING_CREDITS.md). Keep them with the processed sounds. The builder writes all 82 Ogg files, their credits, the level report, the source index and the C# variant table. If you change the index, build the DLL again.

```powershell
python -m pip install numpy scipy soundfile
python Studio/Tools/mix_field_audio.py
```

## Verification

The source includes opt-in native host checks. Only use them in an isolated game copy. They create short-lived missions and some close their own process. For this release the host used separate game copies and a blank two-faction fixture, with `NO_INFANTRY_SELFTEST=1` and the test flag file in the test plugin directory. Music was disabled in those processes. The normal distribution contains no test flag. See [the test report](PATCH_NOTES_0.8.35.md) and the evidence folder for test names and results.
