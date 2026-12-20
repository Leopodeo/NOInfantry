# Mission installer verification — 0.9.0

## Build and installed files

The normal build script compiled the exact 0.9.0 staged source against the installed Nuclear Option 0.35 game assemblies with zero errors. Existing obsolete Unity API warnings remain; there were no warnings attributed to the newly added installer. The only modified source file is Plugin.cs (numeric version bump and one generic startup call); BundledMissionInstaller.cs is new. No gameplay, combat or mission logic changed.

The staged DLL SHA-256 is 5867F42FA2FCFD9DDD517FBBAD75356B4DC22B90FF3470129F13584B76199215.

The four mission files are copied byte-for-byte from Leo's authorized Population and Extraction mission directories. The editor layout sidecars and other local missions are excluded. Both files parse as native JsonVersion 6 data using Terrain1 and each meta.json FileName matches its folder. No explicit external mod-dependency manifest was located in either mission folder.

## Automated checks

- 14 synthetic checks passed, including no-op without bundle, first install, byte equality, repeated install, preserving edits, rejecting missing/extra/nested files, existing file collisions, and cleanup. Two junction tests were skipped because Windows sandbox denied creating the test junctions; the installer includes reparse-point rejection.
- 14 further checks passed using the actual compiled DLL and the exact approved mission folders from the staged distribution: both missions installed to a fresh temporary user-data directory, correct native metadata and JSON structure, all four original hashes preserved, repeat install safe, user edit retained, no warnings or leftover staging folder.
- All existing 84 non-DLL assets match the previous distribution byte-for-byte.

## Limits

Nuclear Option's existing mission folder stores both files under each mission's same-name directory. This was verified from the live filesystem and native metadata. We did not open or run the actual missions or the live game; an independent clean user-profile mission-menu check is still pending. Existing isolated game copies use the same persistent mission directory, so launching one would not establish a fresh install and could modify the real profile. No live installation or save was modified.