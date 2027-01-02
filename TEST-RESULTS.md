# NOInfantry 0.9.43 and BattleSpace 0.18.2

2 January 2027 · Nuclear Option 0.35.4 build 27635720 · NO Agentic Framework on Windows · Blueprinter 2.2.2

## One landing site, seven flight profiles

A UH-90 Ibis started in flight with six riflemen, 1,600 m from the same LZ, moving at 54 m/s. All seven flights ended with six soldiers on the ground and the helicopter intact. These are individual runs in accelerated simulation. Times start at the initial airborne sample and end when the squad reaches Ground mode. The parked-start 5 km checks farther down used an earlier build.

| Approach | Height AGL at 800 m | Speed at 300 m | Height over LZ at 100 m | Peak bank | Peak pitch up inside 300 m | Speed at wheel contact | Offset at discharge | Squad down |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Straight | 77.23 | 44.78 | 23.72 | 1.07 | 33.53 | 0.32 | 2.54 | 46.31 |
| J-hook | 77.18 | 45.57 | 26.24 | 29.70 | 32.78 | 0.32 | 2.18 | 47.91 |
| Tight hook | 77.29 | 44.92 | 25.92 | 44.40 | 37.39 | 0.36 | 2.01 | 49.19 |
| Low level | 46.22 | 44.72 | 23.68 | 0.95 | 33.77 | 0.36 | 2.50 | 48.56 |
| Confined | 77.51 | 43.09 | 26.75 | 1.10 | 29.84 | 0.24 | 1.66 | 54.40 |
| Flare | 77.23 | 48.62 | 26.66 | 1.20 | 40.97 | 0.53 | 2.85 | 46.90 |
| Rolling | 77.23 | 44.80 | 18.76 | 1.55 | 29.82 | 5.08 | 4.95 | 47.15 |

Heights and offsets are metres, horizontal speeds are m/s, angles are degrees and time is simulation seconds. Wheel contact uses the first landing gear suspension compression above 1.5% travel. A rolling touchdown must still come to a stop before disembarkation.

## Other checks

- AutoRim placed a static wall beside the LZ. Auto selected a confined descent. BlockedRunout placed an obstruction beyond the pin. A rolling order reverted to a straight landing. Both delivered all six soldiers.
- ArrivalRope used a clear Ibis approach and delivered all six by fast rope. HeavyLift/Delivery flew a loaded VL-49 Tarantula to a ground LZ. The approach stayed within 30 m of the direct line and landed within 4 m of the accepted site.
- Insertion verified point rejection and retry, Ground, Fast rope, HAHO, HALO, standard parachutes and duplicate order prevention. The passenger probe checked the assigned flight plan and verified that jump orders discarded the helicopter preference.
- FlarePeers used separate host and client game processes on one machine. A remote passenger set a new LZ and a flare approach. The host received both, rejected an attempt by the wrong player to redirect the flight, and both peers followed the same squad through member change, landing, disembarkation and release. Both measured 3.2 m from the LZ on exit.
- PlannedRope requested a flare into a fast-rope hover using the passenger autopilot in the player's own Ibis. The squad descended on ropes, the passenger regained rifle control, then returned to the cockpit and handed the squad back to the AI.
- The standalone rotor math checks covered turn direction, braking and collective response. The build checked all 969 referenced NOInfantry members and repeat training mission installation. A clean rebuild from the source archive reproduced both gameplay DLLs byte for byte.

## Test boundaries

The private multiplayer check covers the local two-process scenario above. Internet latency, every aircraft mod, high winds, moving obstructions, every possible slope and every combination of airframe, payload and approach remain unverified. Sandbox launches reported the BepInEx Unity log writer and menu preloading messages. The headless client also logged a missing BuildCloudDepth kernel and an AutoConnect disconnect at shutdown. The framework reported these separately from the mod checks. The isolated profiles omitted the optional audio folder. No release claim depends on an audio or performance measurement.

The initial rolling prototype reached the pin without wheel contact. Its final descent now uses runway clearance and the follow-up measured forward wheel contact. A prototype of the confined approach limited speed throughout the inbound leg. The revised braking curve preserves speed farther out. Attempted starts that overlapped another private game were skipped. They do not count as completed flights.

## Run record

The framework recorded both release binary hashes in each of these runs.

- 20270102-013913-QA-Straight — 7 steps passed
- 20270102-012421-QA-ArrivalLand — 9 steps passed
- 20270102-013514-QA-Tight — 8 steps passed
- 20270102-013635-QA-Combat — 7 steps passed
- 20270102-012007-QA-Confined — 7 steps passed
- 20270102-013754-QA-Flare — 7 steps passed
- 20270102-013353-QA-Rolling — 8 steps passed
- 20270102-012135-QA-AutoRim — 7 steps passed
- 20270102-012301-QA-BlockedRunout — 7 steps passed
- 20270102-012541-QA-ArrivalRope — 9 steps passed
- 20270102-014032-QA-Insertion — 11 steps passed
- 20270102-012702-QA-Delivery — 12 steps passed
- 20270102-012849-QA-FlarePeers — 36 steps passed
- 20270102-013137-QA-PlannedRope — 21 steps passed

## Earlier development results

# Ibis transport update • NOInfantry 0.9.42 and BattleSpace 0.18.1

1 January 2027 · Nuclear Option 0.35.4 build 27635720 · NO Agentic Framework on Windows, single-player missions with Blueprinter and both plugins. The published 0.9.41 and 0.18.0 plugin pair was checked against its local release checksums and run in a separate test profile.

## 5 km from a parked start

Each run used a loaded UH-90 Ibis, six riflemen, the same departure position and an LZ 5,000 m away horizontally. Each row is **one flight**, in simulation seconds after liftoff. The timer excludes engine startup. Arrival is the first crossing of a 20 m horizontal radius. Deployment begins at wheel contact or first rope release. Completion is the squad entering Ground mode with all six alive. Tests used accelerated simulation.

| Core | Mode | Arrival | Touchdown or first rope | Squad on ground | Offset at discharge |
| --- | --- | ---: | ---: | ---: | ---: |
| 0.9.41 | Fast rope | 97.27 | 102.64 | 116.94 | 1.16 m |
| 0.9.42 | Fast rope | 94.40 | 98.53 | 112.84 | 2.43 m |
| 0.9.41 | Ground | 101.86 | 108.30 | 119.65 | 1.31 m |
| 0.9.42 | Ground | 94.17 | 98.77 | 110.28 | 1.99 m |

All four tests passed ten checks each. No soldier was lost. Landing offset is measured after unloading on ground missions and at first rope on fast-rope missions. Runs in table order: 20270101-235243-QA-QARefRope, 20270101-235905-QA-FiveRope, 20270101-235454-QA-QARefLand, 20270102-000119-QA-FiveLand.

The first change to terminal braking alone left the 5 km rope time virtually unchanged. The earlier handoff still let the Ibis pitch up and gain altitude while braking. The revised core starts managing excess cruise speed earlier on fast Ibis arrivals. The previous large pitch-up was absent in both new runs. The Ibis still climbed about 14 m through part of the fast-rope turn. The peak bank inside 800 m increased from 19.8° to 29.0°. No terrain buffer or release limits were removed. The tests do not establish performance in every wind, terrain or loadout.

Discarded two early 5 km runs after fixing a test spawn that put the wheels underground. One counted a bounce as liftoff, one lost the airframe. An earlier startup failure in the development build was corrected by resolving the exact Unity method signature.

## Ibis approach measurements

One flight per build and method on the same 5 km route with six riflemen, measured in Nuclear Option using the NO Agentic Framework. The terrain rises between departure and arrival. Each row samples the first inbound crossing of the given horizontal range. Heights are relative to the landing site. Groundspeed includes the sideways component in a turn. Negative vertical speed indicates descent.

## Fast rope

| Range | Height, m | Groundspeed, km/h | Vertical speed, m/s |
| ---: | ---: | ---: | ---: |
| 3200 m | 167.3 → 169.5 | 334.6 → 336.2 | -12.8 → -4.6 |
| 2500 m | 196.5 → 139.7 | 358.0 → 297.3 | 7.5 → -3.7 |
| 2000 m | 140.4 → 121.8 | 324.6 → 269.3 | 10.3 → -3.8 |
| 1600 m | 214.1 → 100.4 | 250.8 → 249.3 | -1.4 → -4.4 |
| 1300 m | 181.7 → 64.5 | 248.4 → 248.6 | -9.6 → -7.2 |
| 1000 m | 140.4 → 56.9 | 248.5 → 247.4 | -9.4 → -0.1 |
| 800 m | 116.7 → 59.8 | 237.2 → 238.8 | -3.2 → 2.7 |
| 600 m | 114.0 → 68.6 | 207.5 → 207.6 | 1.1 → 2.5 |
| 500 m | 115.8 → 73.1 | 190.2 → 187.7 | -0.9 → 1.4 |
| 400 m | 114.8 → 69.6 | 166.2 → 176.5 | -0.6 → -3.9 |
| 300 m | 112.5 → 60.4 | 135.4 → 161.2 | -1.5 → -3.8 |
| 200 m | 101.0 → 50.7 | 100.1 → 139.2 | -3.8 → -3.7 |
| 150 m | 91.7 → 45.5 | 79.8 → 123.1 | -4.2 → -2.9 |
| 100 m | 77.9 → 39.9 | 60.6 → 100.0 | -6.2 → -2.7 |
| 75 m | 66.6 → 37.3 | 52.6 → 88.0 | -7.6 → -2.8 |
| 50 m | 52.4 → 33.1 | 46.7 → 68.3 | -7.6 → -4.4 |
| 30 m | 40.3 → 28.1 | 44.4 → 56.1 | -7.5 → -4.6 |
| 20 m | 33.9 → 24.6 | 38.0 → 45.2 | -6.8 → -5.4 |
| 10 m | 27.8 → 21.4 | 26.1 → 33.6 | -3.2 → -2.9 |

Each pair is previous 0.9.41 → revised 0.9.42.

## Landing

| Range | Height, m | Groundspeed, km/h | Vertical speed, m/s |
| ---: | ---: | ---: | ---: |
| 3200 m | 160.1 → 170.3 | 344.2 → 337.2 | -9.0 → -4.1 |
| 2500 m | 197.9 → 140.6 | 362.4 → 298.3 | 7.1 → -3.7 |
| 2000 m | 151.1 → 122.3 | 321.9 → 270.4 | 12.8 → -3.8 |
| 1600 m | 227.7 → 101.1 | 250.9 → 249.9 | -1.3 → -4.0 |
| 1300 m | 195.6 → 66.5 | 248.4 → 248.5 | -9.6 → -9.0 |
| 1000 m | 154.3 → 57.0 | 248.5 → 247.4 | -9.4 → -0.2 |
| 800 m | 132.1 → 54.5 | 237.8 → 238.4 | -3.0 → -0.1 |
| 600 m | 132.4 → 58.6 | 203.4 → 207.1 | 2.5 → 1.8 |
| 500 m | 141.3 → 62.2 | 169.4 → 187.3 | 5.5 → 1.3 |
| 400 m | 153.4 → 57.5 | 130.1 → 177.7 | 2.0 → -3.9 |
| 300 m | 145.7 → 48.2 | 86.0 → 163.9 | -4.2 → -3.3 |
| 200 m | 111.8 → 38.5 | 67.6 → 141.9 | -7.5 → -3.5 |
| 150 m | 87.7 → 33.2 | 62.8 → 126.4 | -8.1 → -3.5 |
| 100 m | 62.3 → 27.9 | 56.5 → 101.5 | -7.9 → -2.9 |
| 75 m | 49.0 → 25.0 | 53.7 → 85.9 | -7.9 → -3.4 |
| 50 m | 35.8 → 20.6 | 55.1 → 69.4 | -7.2 → -4.2 |
| 30 m | 26.5 → 16.1 | 46.4 → 54.4 | -5.6 → -3.7 |
| 20 m | 21.9 → 13.4 | 38.4 → 46.1 | -5.0 → -3.5 |
| 10 m | 16.9 → 10.6 | 28.1 → 31.6 | -4.2 → -2.6 |

Each pair is previous 0.9.41 → revised 0.9.42.


## Other checks

- In the final BattleSpace add-on the Insertion probe checked an invalid map point and an unsuitable helicopter footprint using real game order handlers. The latter was refused by the host. The map stayed open, the previous message cleared when repinning, and all five insertion orders were accepted in sequence. Reviewed screenshots of the cabin keys and map. This used a local host, not a second network client.
- Before the final adjustment to high-speed entry, the short airborne Ibis rope and landing missions delivered all six soldiers. A high approach from 260 m away passed with first rope at 19.51 s. The loaded Tarantula landed about 0.2 m from the objective on a straight final. The extra entry logic applies only to fast light transports. These checks were not repeated with the final core.
- Offline checks covered the speed envelope, vertical recovery and six simplified flights. The final build passed 966 core member reference checks. No new multiplayer, manual pilot, controller, Super Ibis or contested approach test in this update. No live installation or publication.

---

# Previous release record

# Test record • NOInfantry 0.9.41 and BattleSpace 0.18.0

1 January 2027 · Nuclear Option build 27635720 · NO Agentic Framework. Local Windows game, Blueprinter, test probes, isolated profiles. The multiplayer cases used separate host and client game processes on one computer with simulated network conditions. These are separate in-game checks across development builds. The section on build coverage identifies the checks using the final pair.

## In-game checks

| Scenario | Steps passed | What the check covered |
|---|---:|---|
| CarePeers | 21 | Two players at 90 ms simulated latency. Both resolved the native Ibis icon. Verified chart-relative rotation, stale heading suppression, the parachute selection bit, kit synchronization, the 7.62 DMR scale, torso versus head hits, health spending, a dead member returning, client control of that soldier and a shooter-only kill notification. |
| KestrelLockPeers | 28 | Two players at 85 ms and 1% packet loss. The client launched, highlighted a reported enemy truck and pressed E. Both peers agreed on the lock and the impact without further steering. The host counted one detonation. Both players stayed connected. |
| PilotRequests | 143 | The remote pilot declined and accepted passenger access. Both peers retained the squad and aircraft LZs independently. The pilot received fast-rope, HALO and HAHO requests. Verified pilot ownership, ground deployment, AI handoff and six survivors in one team at 90 ms with 1% packet loss. This tested requests, not a live multiplayer rope descent. |
| KestrelLock | 29 | Day and thermal identified the same contact. E locked, released and reacquired it. The drone flew to impact. Checked the signature, MANPADS exclusion and optical gun eligibility. |
| Fpv | 79 | The quad kept its native map identity, scouting sensor and manual flight. Checked the 360 m cap, reduced signature, no IR signature, launcher rejection, gun eligibility, inventory and cleanup. |
| Contacts | 17 | Faction reports, missiles, retained or expired contacts, reacquisition and both minimaps. |
| Plot | 44 | Map orientation and scale, binocular view, squad roster and MANPADS lock on a conventional aircraft. |
| Marksman | 11 | Ten projected divisions with the final 2,500 m mark visible in the scope. |
| Chutes | 23 | Selected, removed and restored a parachute kit through Ground Forces, then deployed the squad. |
| AirSymbols | 17 | Selected the hostile Ibis inside the Aerosentry and inspected the fire-control display. |

## Helicopter arrivals

The Sandrift approach scenarios record game time from the first onboard sample. The Ibis begins 1,600 m from the same assigned point, 105 m above the site and moving at 54 m/s. The framework ran the simulation at 2× speed. The release time below is the first observed rope deployment. The ground test waits for touchdown and an empty cabin.

| Scenario | Result in simulation seconds | Observed outcome |
|---|---|---|
| Before the helicopter changes | 48.04 s | First rope release 1.22 m from the mark |
| Wider experimental turn, rejected | 63.62 s | Overshot the approach and circled |
| ArrivalRope | 40.80 s | First rope release 0.85 m from the mark, six survivors |
| ArrivalLand | 51.22 s | All six out, aircraft intact, 1.38 m from the mark |
| ArrivalHigh | 19.58 s | Started high and close, 260 m out and 135 m above the site. First rope release 1.11 m from the mark, six survivors |
| HeavyLift / Delivery | 47.99 s | Separate loaded VL-49 flight. Straight approach, maximum sideways displacement 3.99 m, touchdown 0.7 m from the assigned point |

[Flight paths and height profiles](https://github.com/Leopodeo/NOInfantry/blob/noinfantry-v0.9.41/images/ibis-approach.png)

The 1.6 km rope run saved 7.24 seconds, about 15%. The improvement was in the approach. The final 100 m took roughly 10.4 seconds in both runs. These are individual runs in clear conditions. Speed and routing vary with terrain, load and threat state.

The simulated pilot uses a turning approach on compatible Ibis flights and a braking approach on heavy transports. The visual references were the [FAA description of a quick stop](https://www.faa.gov/sites/faa.gov/files/regulations_policies/handbooks_manuals/aviation/helicopter_flying_handbook/hfh_ch10.pdf#page=5) and the [switchback in Dent’s simulator guide](https://dent.m4engine.com/document/helo). Nuclear Option’s native aircraft controls and flight model determine the motion.

The first passenger test attempted the old F8 shortcut. After correcting that step to E, the next run found that the passenger in their own assisted Ibis could not request ropes. The owner check now permits a supported passenger flight while preserving the dedicated path for a different pilot.

- **OwnRope** passed 70 steps. Boarded six, took off, requested a nearby hover, blocked premature exit, changed passenger, confirmed, checked grip and descent, restored the leader, returned to the cockpit and confirmed AI movement toward a new waypoint.
- **PlannedRope** passed 21 steps. The test sent the marked destination through the passenger insertion command. The owner remained the pilot, the flight deployed the controlled member on a physical rope automatically, the whole squad reached the ground and the player returned to the aircraft. This check called the insertion command directly after boarding. It did not click through the map UI.

## Damage and field care

The test used the game's penetration and part damage calls. Its torso hit left 23.5 HP. The head hit killed one member without destroying the squad. The test reset another member to 50 HP and gave the supply source 5 kg. The member recovered to 100 HP. With 999 kg left in the source a dead member stayed dead. With 1,000 kg the member returned once with the hitbox, model level of detail and weapon station restored. The remote player took control of the same slot and the host confirmed it. The probe called the service routine directly to isolate cost and synchronization from automatic polling and normal ammunition use.

For the individual feedback check the probe assigned a simulated shot to the remote player, then ran real penetration against one enemy squad member. The remote player received the red cross and KILL CONFIRMED. The host did not. The test did not use a manually aimed live shot or record speaker output. The full external sound bank was omitted from the test profiles.

## Build and regression checks

The full build checked plugin registration and 966 referenced core members, verified that the expansion did not include a second infantry implementation and checked training mission setup on repeat launch. Offline tests passed for 41 tactical rules, 2,137 air-support order cases, 14 approved handoffs, 7,634 platoon checks, grenade prediction and smoke settings.

The drone regression suite passed 288 flight paths, 33 controller-model checks, 54 network cases and 54 prediction cases covering 6,534 updates. The old offline adapter initially lacked the two target IDs and the tracking point. It now reads those fields, checks select and release packets and includes the production wing tracking method.

The offline rotor simulation checked both turns, a loaded Ibis, straight and heavy approaches, high entry, overflight protection, final descent and rope hover. Its simplified model is separate from the actual game results above.

## Build coverage

OwnRope, PlannedRope, CarePeers, KestrelLockPeers and PilotRequests passed on the release pair. The runner recorded the release hashes for each participating instance. These five cases passed 283 steps including three private multiplayer scenarios. The arrival scenarios used the release core. ArrivalRope, ArrivalLand, ArrivalHigh and Delivery ran before the final passenger controls change in BattleSpace. The single-player scope, contact, eligibility, HUD and deployment checks in the first table ran on earlier candidates. The Fpv check exercised native weapon eligibility, including four radar and 21 infrared mounts. It did not fire every weapon in the game.

| File | Release SHA-256 |
|---|---|
| NOInfantry.dll | `db4e00b2d5fa9ffbbf30a9017b5c994f389c33ec2426d5dd42d14111c82625db` |
| NOInfantry.BattleSpace.dll | `a5eaf279999c583d58548e24e3ffd8816d2384cfbfb12b9073b6aba208936c31` |

## Scope of verification

Most probes used reduced graphics. These cases test behavior and do not benchmark FPS. Two early supply runs used an incorrect assumption about a remote weapon's idle state. Remote replica guns sleep on healthy squadmates too, so the final check verified the real control lease. An earlier multiplayer run emitted a Mirage lag-simulator exception at shutdown. The repeat passed. The runner also recorded unrelated startup, log-writer and automatic disconnect messages. These are isolated-profile results. No public Steam lobby or mixed third-party mod stack was tested.

Remaining coverage gaps include every vehicle or sprite variant, every missile or third-party seeker, all stances and damage sources, listening to the audio mix, and long-duration supply competition. The range scale check is separate from measuring a live 2,500 m hit grouping. See BUILD.md in the source package for reproduction steps.
