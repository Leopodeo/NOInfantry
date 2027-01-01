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
