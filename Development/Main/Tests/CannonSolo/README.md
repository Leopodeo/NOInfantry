# Solo gunner visual inspection

This private scenario compiles the [Atlas input fixture](../Cannon/README.md) unchanged into an isolated test folder. A second probe prevents eligible assistants from accepting this one gun assignment. The original gunner still operates the gun and the other seven squad members remain in the simulation. The probe never writes ammunition, chamber, damage or shot counters.

Stage the release pair and assets in `Build/Expansion`, then use PowerShell 7 from the VCS project directory.

```powershell
& ./Tests/CannonSolo/Build.ps1
no-agentic lint ./Tests/CannonSolo/Solo.scenario.jsonc
no-agentic run ./Tests/CannonSolo/Solo.scenario.jsonc --realtime --resolution 1600x900 --no-activate --game-arg -noaudio
```

After the first shot and case extraction, the scenario leaves the loading view. Frames **01–06** use temporary inspection angles with the VCS overlay hidden to show both sides, the forward oblique, the case catcher, the ammunition case and the upper assembly. The rendered mesh bounds determine the wide framing. These are inspection views and do not add a player camera.

Three additional frames at a 64-degree field of view move out to 16 m and 60 m, then return to 4.5 m. The probe checks the reduced, original and full models in that order. Each capture requires two settled frames with consistent renderer flags. The run records intermediate and high triangle totals and checks both original renderers against their pre-possession state after release.

Frames **07–10** return to the production first-person view. They show pickup, transfer and seating with no inspection camera override. Only the synthetic pointer pauses during the three intermediate views. The simulation continues, including the hand animation. The test completes the cycle, fires a second shell and releases the gun. Each shot also requests a framework image at the observed lanyard pull crest.

Look in the BepInEx log for `Atlas mesh`, `Atlas material`, `Atlas inventory` and `Atlas solo`. Geometry totals count each enabled, non-shadow-only mesh instance at the sampled pose, including shared meshes once per instance. The log identifies visibility, material blocks, shader settings, keywords and texture slots. These totals describe the sampled model, not frame cost or GPU draw counts. The framework records peak local scale on both upper arms and both forearms, plus the round's starting height and rise relative to the carriage.
