# Local audio and controller check

Build the probe with `./Build.ps1` after staging the pair in `../../Build/Expansion`. Run the scenario in a clean, rendered NO Agentic profile. Keep the two cloned test dependencies and this probe out of the installation.

```powershell
no-agentic run .\Devices.scenario.jsonc --realtime --resolution 1280x720 --no-activate --digest
```

The test redirects the VCS sound directory to a fresh folder inside the runner's private profile. It copies `Audio/Hard-2.ogg` from the staged NOInfantry assembly directory into this folder as `MagIn.ogg`. It waits for the loader, checks the decoded clip has samples and becomes the selected recording, removes only that copy, reloads and compares the resulting stock clip to the original object. This checks decoding, replacement and fallback. It does not evaluate speaker output or test WAV files.

The test then takes an eligible rifle leader and adds one temporary Unity Input System gamepad. It submits states only to that device. The standard game update samples both sticks, sprint, B/B/A/A stance transitions, LT aiming, RT firing, the RB equipment wheel and RB + View release. Movement distance and the authoritative shot counter are checked. The device is removed on success, failure and teardown. The probe waives foreground focus for the three VCS input checks used during a background run. It does not change OS input or test controller hardware.

The final state exposes the last stage, reason and error count. Stages 0–2 are the stock recording, override and restoration. Stage 3 waits for possession. Stage 4 is movement and look. Stages 5–8 are stance changes, stage 9 is aiming and firing, stage 10 is the wheel and stage 11 is release. Stage 12 indicates the full sequence ran to completion. The framework verdict also checks every outcome independently.
