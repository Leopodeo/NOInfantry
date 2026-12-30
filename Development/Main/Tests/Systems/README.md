# Driver systems display survey

This private NO Agentic Framework scenario checks a parked local driver station. Its plugin and mission belong in the test folder only. They are unnecessary for normal gameplay.

## Preparation

Use PowerShell 7 to compile the fixture with `pwsh -File VCS/Tests/Systems/Build.ps1`. The script reads the paired `NOInfantry.dll` and `VCSInfantry.dll` from `VCS/Build/Expansion`, the installed game assemblies and Blueprinter. It writes the private probe and generated scenarios inside this folder. It does not rebuild or install the player binaries. The systems controls and telemetry are accessed at runtime so the test plugin can be prepared before a new candidate build.

Use the installed framework's graphical clean profile with one scenario at a time. The interactive display requires a rendering camera.

* `Systems.scenario.jsonc` asks the framework to save 12 screenshots. Each capture is acknowledged before the next page opens.
* `SystemsSweep.scenario.jsonc` uses the same in-game checks without screenshots.

Both use `Systems.mission.json` and the stock definitions in `Stock.tsv`. The stock list includes five fixed assets. The other 44 vehicles enter the scene individually and are removed after the driver releases control. The original aircraft remains parked.

## Coverage

The probe projects the actual 3D key caps through the seated camera and feeds those points to the VCS console input reader. It checks the resulting station state and rendered text. Clicking the corresponding legend on the display should leave the controls unchanged.

| Key | Check |
| --- | --- |
| R3 | Open Systems from Drive, then restore Drive |
| L1, L2, L3 | Overview, Mobility and chassis-specific Mission content |
| R1 on Mobility | Cycle the manual limiter through 10, 25 and 40 km/h, then off |
| R2 on Mobility | Toggle the native player hold order when available and restore its previous state |
| R4 on Mobility | Select and close the rear image when available. Check for an active render texture and its disappearance on return |
| R6 on Drive | Exit the console before releasing the driver |

The stock capture codes run in order. **O** means Overview, **M** Mobility, **P** Mission payload and **R** rear camera. The sampling includes armor, infantry carriers, artillery, radar, munitions, air defense and engineering equipment.

## Interpreting a run

The framework state path is `mods.leo.vcs.systems`. A successful run requires 44 checks on each standard tab, 132 passive-glass checks and 44 complete driver handbacks with the same pilot and owner. Hold and rear checks count unavailable controls separately. At least one real toggle of each is required.

The game log records the visible bezel captions and central data in `SYSTEMS page` lines. `SYSTEMS issue` indicates a failed display assertion such as clipped text, a missing control legend or a stale page. `SYSTEMS inspect` identifies possible text collisions using glyph bounds. Those warnings need visual review because font metrics include whitespace. Review the captured PNG files for contrast, texture content, clarity, alignment and clipping. A populated texture alone cannot establish that the camera image is correct.

The survey does not check actual road speed, moving AI routes, weapon use, a loaded troop compartment or multiplayer replication. It does not operate the OS cursor.
