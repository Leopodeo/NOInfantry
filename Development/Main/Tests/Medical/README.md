# Medical evacuation and controller loss

These are private NO Agentic Framework fixtures. Run from the VCS project directory with PowerShell 7, the game closed, Blueprinter installed and the intended core and add-on already in `Build/Expansion`. Leave the probe binaries, Blueprinter test copy and runner output out of the player package.

## Field rules

Choose MEDEVAC on the command wheel for a downed soldier or one with 65 HP or less. The request reserves a compatible helicopter and pauses bleeding for the existing limited evacuation grace period. A human pilot has 30 seconds to answer. A declined or unanswered offer tries the next eligible pilot or an available AI aircraft. Recall remains available until boarding starts.

The pilot receives a casualty count, a pickup location and a returning marker. Leaving the cockpit before pickup releases the flight and triggers a search for another pilot. After boarding, the original pilot has 30 seconds to return from a ground role and resume the same flight. Beyond that point, the patients remain available through ordinary passenger and cargo controls. If the pilot disconnects during boarding or after pickup, an intact helicopter with an available AI pilot can finish the trip. If the pilot leaves during a verified final unload, the survivors can still receive treatment without a pilot payment. A new human pilot keeps control of the aircraft. A new player cannot take over a detached patient group in transit. An existing operator of a fully wounded squad retains control.

The receiving pad stays within the friendly airbase and at least 56 m from pickup. This prevents a second unloading at the pickup point. A human pilot may use another friendly airbase. Medical markers keep clear of other reserved landing pads by 100 m.

The patient group uses normal NOInfantry seats, doors and dismounts. Fit members stay with the original squad. An evacuated slot shows EVAC instead of KIA. When the helicopter lands inside a friendly base and survivors reach the ground, the game treats them and pays the pilot, or the requester for an AI flight. The gross rescue value is $0.5m per survivor before mission allocation rules. A soldier can be credited once. The request, pickup and airborne return do not pay.

A lost soldier or crew vehicle triggers a three-second blackout followed by a short fade. During this interval the game can reserve a surviving squad member and inputs are held neutral. If no eligible survivor is available the view opens in free camera. Rapid losses share a bounded timeout. The survivor notice and any nearby aid prompt appear after the fade. A held weapon trigger must be released before firing again.

The host uses a test-only [startup guard](../Bootstrap/README.md) to prevent a menu selection during unattended launch.

## Scenarios

| Fixture | What its assertions cover |
| --- | --- |
| `Tests/Tactical/Evac` | AI helicopter pickup, single-patient manifest, autonomous return to a friendly airbase, treatment and one native rescue credit. Healthy members stay behind and follow a new AI route after handback. |
| `Tests/Tactical/CareGear` | A client controls a supply soldier, drags and revives a wounded MANPADS carrier. Both peers render the team, check the fitted pack and stowed launcher, inspect the fallback and hand back the team. |
| `Tests/Tactical/EvacSupply` | A wounded airborne supply soldier leaves the partly used station with the healthy team. No new supply stock on the medical manifest. |
| `Tests/Tactical/EvacTracking` | Live carrier readout, medical status desk, screenshots and recall. Its scripted status-desk step alone can open the interface while the test window is minimized. |
| `Tests/Tactical/EvacRecall` | Recall before boarding and release of the AI flight |
| `Tests/Medical/Integrity` | Real AI evacuation from an active supply team, duplicate request rejection, healthy member equipment, ownership, limited stores and replays after delivery |
| `Tests/Medical/RescuePeers` | Client request, rendered host pilot declining, a second request accepted, both pickup markers, patient transfer through the door, denial of an external claim on the medical passenger, return to a friendly airbase and native reward accounting |
| `Tests/Medical/PilotShift` | Human pilot leaves before boarding, takes a tank again with the patient aboard, then resumes the same flight. Checks that the host preserves the remote player's private ownership through delivery. |
| `Tests/Medical/PilotRamp` | Repeats the role changes, then leaves during the verified final unload. Checks treatment under retained private ownership and zero rescue credit. |
| `Tests/Medical/DeathSolo` | Four blackouts with actual presentation checks, roster and vehicle-console closure, surviving member handoff, rapid losses, direct tank destruction and free camera |
| `Tests/Medical/DeathPeers` | Authority driving deaths for a remote infantry and vehicle player, reliable notices, input blocking, handoff and bounded timeout |

```powershell
./Tests/Bootstrap/Build.ps1
./Tests/Tactical/Build.ps1 -Evac
no-agentic run ./Tests/Tactical/Evac.scenario.jsonc --realtime --resolution 1280x720 --no-activate --digest --game-arg -noaudio
no-agentic run ./Tests/Tactical/EvacSupply.scenario.jsonc --realtime --resolution 1280x720 --no-activate --digest --game-arg -noaudio
no-agentic run ./Tests/Tactical/EvacTracking.scenario.jsonc --realtime --resolution 1280x720 --no-activate --digest --game-arg -noaudio
no-agentic run ./Tests/Tactical/EvacRecall.scenario.jsonc --realtime --resolution 1280x720 --no-activate --digest --game-arg -noaudio

./Tests/Medical/Build.ps1 -Integrity
no-agentic run ./Tests/Medical/Integrity.scenario.jsonc --realtime --resolution 1280x720 --no-activate --digest --game-arg -noaudio

./Tests/Medical/Build.ps1 -Mixed
no-agentic run ./Tests/Medical/Mixed.scenario.jsonc --realtime --resolution 1280x720 --no-activate --digest --game-arg -noaudio

./Tests/Medical/Build.ps1 -Diversion
no-agentic run ./Tests/Medical/Diversion.scenario.jsonc --realtime --resolution 1280x720 --no-activate --digest --game-arg -noaudio

./Tests/Medical/Build.ps1
no-agentic run ./Tests/Medical/RescuePeers.scenario.jsonc --realtime --resolution 1280x720 --no-activate --digest --game-arg -noaudio

./Tests/Medical/Build.ps1 -PilotShift
no-agentic run ./Tests/Medical/PilotShift.scenario.jsonc --realtime --resolution 1280x720 --no-activate --digest --game-arg -noaudio
no-agentic run ./Tests/Medical/PilotRamp.scenario.jsonc --realtime --resolution 1280x720 --no-activate --digest --game-arg -noaudio

./Tests/Medical/Build.ps1 -Death
no-agentic run ./Tests/Medical/DeathSolo.scenario.jsonc --realtime --resolution 1280x720 --no-activate --digest --game-arg -noaudio
no-agentic run ./Tests/Medical/DeathPeers.scenario.jsonc --realtime --resolution 1280x720 --no-activate --digest --game-arg -noaudio
```

The integrity probe orders a real AI flight for one injured supplier after setting the field depot to 137 units. It checks healthy members by identity, role, health, weapons and ordnance. It submits a second request during approach, attempts to take the patient during an AI return, checks flight reservations through all three transport stages and confirms release after delivery. It then repeats the completed boarding and delivery callbacks and submits a stale copy of the server flight record after native unloading. These are server callback checks. They do not inject live network packets. Inspect `mods.leo.vcs.evacproof` for the board, handoff, treatment and credit counts.

The mixed return probe adds a healthy, privately assigned team to a real AI return flight after dispatch. The added squad has the same type as the patient team. Both teams must keep their identity and ownership, and only the patient may dismount. Inspect `mods.leo.vcs.mixedproof` for retention through the end of the AI task. The passenger setup is scripted. It exercises the mixed manifest after a handover and does not simulate a network disconnect.

The diversion fixture runs the original integrity flight alongside a separate optional-parachute equipment check. DiversionProbe.cs temporarily reports the receiving area unavailable at the first ground release attempt. It expects no initial unload or payment, a new native order at least 56 m from the first stop, and one real handoff and credit after the second landing. The test scripts the rejected approach and leaves the airbase ownership intact. The optional-kit check uses the split routine with an isolated assault squad and verifies the native parachute flag, a partial reload, issued ammunition limits and a depleted demolition bag. Inspect mods.leo.vcs.medicaldiversion for the two sets of results.

### Passenger geometry

Integrity, Mixed and Diversion use the same equipment observer. Read `mods.leo.vcs.equipproof` at the end of the run. The observer samples real meshes after the normal pose update. It uses active renderers even when the requester is facing away. It checks the original field slot and the five unused slots on the medical squad separately from the one visible passenger. A visible stock pack left on an empty slot increments `emptyDraws`. A second pack on a detailed soldier increments `duplicates`. The first violation and aircraft-relative coordinates appear in `first` and the run log.

The stage masks use 1 for the downed soldier, 2 for boarding, 4 for airborne carriage, 8 for native unloading and 16 for recovery. The patient needs a native body, a fitted pack on the spine and a baked sample of the posed uniform in all five stages, yielding 31. Empty-slot checks begin after the split and total 30. The probe also measures the rifle stock, launcher and retainers on healthy teammates. Distances are in metres. A slung stock may be clear of the shoulder if it remains near the spine or sling. Mixed must observe six fitted healthy passengers together in the same cabin. The probe counts naturally occurring drags in `dragSamples`. These flights do not order a drag. CareGear uses a separate two-player treatment scenario. The client captures SupplierDown, SupplierDrag and SupplierRevived. The test samples the actual visible tube against its pack retainers during incapacitation. During a flight, a healthy soldier may have the launcher raised. The probe then compares its shoulder rest and visible geometry to the shoulder pocket. The probe skips the brief motion between the two poses.

Integrity alone requests four PNG images and paired JSON samples in the run’s `shots` folder. Review `Med-01-Wounded`, `Med-02-Boarding`, `Med-03-Ibis` and `Med-04-Recovered`. The view matrix changes for one render per image, with no camera transform or control changes. Both `photos` and `restored` must reach 23. The aircraft view also logs nearby small underside meshes for identification. Aircraft fixtures alone do not fail a passenger check.

### Two-peer fixtures

The two-peer fixtures run on private loopback with simulated delay and loss. CareGear and DeathDisplay render both peers. The other medical fixtures render the host and use a headless client. The headless side can check time, control and networking but cannot render a fade. Inspect `mods.leo.vcs.transitionprobe` for packet count, opaque time, total time, control suppression and final ownership.

The rescue probe scripts a wound, sends normal orders and guides the pilot's aircraft with rigidbody motion. It continuously brakes after touchdown. The game still has to report a safe landing, board the patient, show the return leg, register real travel and complete unloading. Inspect `mods.leo.vcs.rescueprobe` on both peers. Reward instrumentation records the recipient and allocation delta around the existing faction reward function. The expected net amount applies to this mission's economy. No award should occur before recovery in the receiving area.

The two pilot role fixtures compile the original rescue probe together with `PilotShiftProbe.cs`. They use the actual vehicle controls to take the nearby tank while the Ibis remains parked and owned by the pilot. Inspect `mods.leo.vcs.pilotshift` on the host for aircraft ownership, original assignment, private patient custody and marker restoration. After every assertion, the final step disarms the custody observer before the framework deliberately disconnects the client. Changing ground roles exercises parked pilot availability. It does not simulate a network disconnect.

These tests do not establish human-control ergonomics, Steam matchmaking or behavior across physical PCs. Check individual runner verdicts and logs before claiming coverage.
