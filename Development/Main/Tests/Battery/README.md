# Off-centre pickup checks

The probe starts each drag behind and to one side of the projected part. It uses a second offset if the first would take the cursor off screen. Each attempt logs OFFSET_GRAB with the distance in pixels and the screen height. Steps still require server acceptance and intermediate movement.

# Battery emplacement checks

These private NO Agentic scenarios share one Sandrift mission, a parked Ibis and six independent infantry teams. They use the staged NOInfantry and VCS assemblies plus a local test plugin. The plugin is separate from the installable expansion.

| Scenario | Gameplay checked |
| --- | --- |
| Battery.scenario.jsonc | MG_TEAM tripod, PARA_AA portable gun, PIVADS and twin 23 mm. Fire each gun, handle the feed, fire again and return the squad to AI. |
| AT145.scenario.jsonc | Assign an AT-145 crew, acquire a reported hostile tank through the sight, launch one missile, replace the tube, wait for the native firing delay and release. |
| Howitzer.scenario.jsonc | Assign the full field crew and submit a one-round mission. Open, load projectile and charge, close, verify one actual shell emission, then release. |

The probe selects the original squad leader through the regular assignment service. Field pieces spawn vacant within walking distance. The runner presses F so the normal crew selection, movement and readiness logic has to complete. Firing, aiming down sights, R and F9 use framework inputs. The probe supplies mouse-axis deltas and frame-by-frame left-button motion only to the appropriate controls. It observes native emissions, the host mechanism and inventory independently. The simulation keeps running while the synthetic pointer pauses for a screenshot.

## Private setup

- PIVADS starts with a deliberately shortened three-round belt and all native 500-round reserves. The probe updates the native starting count once. After depletion it waits for the native reload to finish and attempts a shot before securing the feed. A successful test preserves the measured native reserve count until the service is complete and the trigger is pressed again.
- The other guns keep their original inventories. The first burst must leave a partial belt. The test compares loaded and total rounds across service before the second burst.
- The isolated AT test spawns one normal enemy MBT, immobilizes it, disables its turrets and supplies a friendly HQ contact. Lock and launch still use the real weapon and sight. The observer waits for new rendered frames at the default white-hot 4x setting, a Page Up gain change, at least two more frames, a shot and a stopped frame counter after leaving the sight. It reopens the sight before releasing the station. It also cycles polarity back to white-hot before firing. Inspect the screenshots separately for contrast, alignment and the bezel. Run **./Tests/Battery/Check-Optic.ps1 -Shots path/to/shots** for the daytime color and line check. A rendered-frame counter alone cannot prove the final screen displays the processed image.
- Run `./Test-Candidate.ps1 -Case Battery/Shells -Rebuild -Resolution 1280x720` in a rendered sandbox. A separate single-round case operates the 155 mm field gun, opens its map with 3, and compares the projectile from the game's spawner with both the live telemetry and the submitted map dot on each repaint. It requires a consistent ID, three samples spanning at least 120 m, world error below 0.25 m, map error below 0.5 m and three clean repaints after the shell expires. A framework screenshot captures the in-flight display. This is a local host check. It does not exercise remote interpolation.
- The howitzer test uses an ordinary order from the existing fire-control service at a valid, unoccupied terrain point. It does not navigate the map UI. The test also checks the visible lanyard pull, handle rotation and return, requests a framework screenshot at the pull crest and verifies rig cleanup after release.

## Running

Use a rendered NO Agentic session for the physical controls and pictures. From the VCS folder with the matched pair already staged in Build/Expansion, run the private build and choose a scenario.

```powershell
& ./Tests/Battery/Build.ps1
no-agentic run ./Tests/Battery/Battery.scenario.jsonc --realtime --resolution 1280x720 --no-activate --game-arg -noaudio --digest
no-agentic run ./Tests/Battery/AT145.scenario.jsonc --realtime --resolution 1280x720 --no-activate --game-arg -noaudio --digest
no-agentic run ./Tests/Battery/Howitzer.scenario.jsonc --realtime --resolution 1280x720 --no-activate --game-arg -noaudio --digest
```

These scenarios define checks. Run verdicts and screenshots are the record of which checks actually passed.

## Separate visual inspection

The inspection build writes to `InspectProbe`. The usual firing scenarios continue to load only `Probe`.

```powershell
& ./Tests/Battery/Build.ps1 -Inspection
no-agentic run ./Tests/Battery/Inspect.scenario.jsonc --realtime --resolution 1600x900 --no-activate --game-arg -noaudio --digest
```

Inspect uses the same six pads, ordinary crew assignment, F interaction and F9 release. A separate observer in the inspection assembly takes the place of the firing portion of the test. It stages no target, modifies no belt, and issues no fire mission. The exterior views use the active station camera and hide the reticle. The last picture of each set returns to the unmodified gunner view.

Each pad yields five captures in order. The first shows the full mesh from the front quarter, followed by the reduced model at 16 m equivalent distance and the original model at 60 m. The fourth looks back from the opposite rear quarter after returning to high detail. The fifth confirms camera restoration. The probe checks the actual renderer flags over three consecutive frames for each view, logs the full and reduced triangle counts, and compares every masked donor renderer against its pre-bind state after release.

## Separate live-fire inspection

```powershell
& ./Tests/Battery/Build.ps1 -Ballistics
no-agentic run ./Tests/Battery/Ballistics.scenario.jsonc --realtime --resolution 1600x900 --no-activate --game-arg -noaudio --digest
```

The `BallisticsProbe` profile uses the same controls and four gun crews as Battery, including the shortened PIVADS starting belt. A second observer samples the actual muzzle transform supplied to the game's initial trajectory calculation, before the simulation advances the projectile. It compares that point with the shot solution, moving barrel, native tracer, camera and soldier collider. It also checks the observed flash position, tracer count and successive caliber sizes.

Each pad requests one gunner-view image during its first burst. For the second burst the probe uses a side view matrix for one rendered frame and restores it before the next simulation frame. The camera transform, bore, aim inputs and projectile remain untouched. The framework writes each live flash capture and matching JSON sample into the run's `shots` folder. The sample reports the actual player camera transform, including on the side-view frame.
