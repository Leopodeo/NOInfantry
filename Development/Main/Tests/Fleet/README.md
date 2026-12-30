# Private vehicle survey

This host-only NO Agentic Framework fixture samples the installed game build 27635720. It is separate from the shipping plugins. The sole mission slot is a parked UtilityHelo1. A single native vehicle is spawned on the apron at a time through the game spawner with its hold order enabled. The test removes only its own vehicle through the server object manager after handback.

## Run

1. Build the matching VCS and NOInfantry assembly pair into VCS/Build/Expansion.
2. Run `pwsh -File VCS/Tests/Fleet/Build.ps1`. It compiles the private probe and generates two scenarios from Stock.tsv.
3. With the game closed, use the installed framework's isolated clean run for **Fleet.scenario.jsonc** for screenshots or **Sweep.scenario.jsonc** for the same seat checks without captures. Use **Seats.scenario.jsonc** for the optional seated comparison below. Use a graphical host. Keep one scenario active at a time.
4. To check a finished Fleet or Sweep archive, run `pwsh -File VCS/Tests/Fleet/Audit.ps1 -RunPath '<run folder>'`. The script reads both logs, the framework verdict, per-seat records and screenshot metadata.

## Wide seated comparison

The hand-authored **Seats** scenario uses mode 3 of the same private probe. The build script leaves this file intact. It captures the normally seated view of HLT-MART, Truck2-MLRS, SPAAG1, SPAAG2, RadarSAM1, Linebreaker_SAM, AFV8_SAM, Truck2-LADS and MBT1. The camera stays in the cab and the console stays closed. The selected role is commander where the vehicle has a usable mounted weapon. Otherwise the shot shows the driver, with a warning in the log. Check the `SEATS` log lines for the actual role, field of view and viewport size.

Review the nine PNGs for readable instruments, distinct side racks, a visible upper camera image and clear sight lines to the original physical controls. The full Fleet and Sweep checks remain separate. If the optional list changes, update `SeatKeys` in the probe and the matching screenshot sequence together.

## Sight and focus checks

**Lens.scenario.jsonc** runs mode 4 on the MBT1, SPAAG1 and 6x6_1_IFV. It captures thirteen views. The probe supplies button edges, held buttons, wheel steps and pointer coordinates only inside VCS input readers. It checks a short and a sustained aim press, daylight at 1×, an independent 2× and 1× cycle, thermal rendering, camera changes and return of the gunner station to AI. The MBT also checks the same physical screen and page across focus changes, hold-Alt reach, three HUD clicks without firing, range selection, sensor settings and return from the focused console to the same sight.

Use a fresh isolated graphic profile with default vehicle map scale at 1600 × 900. Check the images for legibility, cab clipping, visual differences between the sensors and the position of the chase camera. This fixture uses a local host, stationary hulls and synthetic input. Target selection, physical controller devices and client replication require separate checks.

## Full fleet survey

The stock list records JSON keys, displayed names and native unit types from the installed definitions. The probe resolves them at runtime using Encyclopedia. It logs speed, size, mass, armour, manpower, value, capture and sling properties, plus turrets, launchers, guns, radar and service components. Static trailer and container units are catalogued with their mobility flags. Injected infantry and third-party hulls are outside the stock baseline.

The probe uses actual VCS seat acquisition and release, camera and mounted hardware. It checks the world-space glass and its rendered text, presses both edges of the systems toggle through physical R3 from Drive or Nav, and verifies R1 mission access or the specialist operator page when fitted. It checks native turret, safety, owner, seat authority and parked pilot continuity. Inputs are scoped to VCS readers in the test plugin. No OS controls, live user settings or profile files are modified by this test.

Shot codes in Stock.tsv are D for seated driver, S for the focused systems page, C for seated commander and M for mission display. M shows the commander navigation or specialist station on an armed hull, and the driver's navigation page on an unarmed one. Only the framework takes screenshots. It acknowledges each before the survey resumes.

This is a stationary local ownership and display check. It does not fire, drive a course or simulate remote clients. Review the PNG captures separately for legibility and clipping.
