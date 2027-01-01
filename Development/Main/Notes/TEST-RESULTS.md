# Test record • NOInfantry 0.9.39 and BattleSpace 0.16.0

**51 of 51 scenarios passed on the latest attempt.** 43 passing scenarios used two peers. 7 passing scenarios used the packaged binaries. The rest were run on earlier builds of this update. Counting each DLL separately, 9 passed with this core and 7 with this add-on. The history below identifies the build used in each run.

These runs used the NO Agentic Framework on Nuclear Option 0.35.4, build 27635720. Multiplayer runs used two local game processes in a private mission. The probes set up specific situations and use scripted controls. Many scenarios add latency and packet loss. No public lobby, independent PCs or physical controller sessions were used for this record.

## Latest result by scenario

The first 12 characters of the packaged SHA-256 hashes are **7fc5ae532ae5 / 48dce8393cf6** for BattleSpace / core. "Earlier" indicates the most recent run used an earlier candidate, even if it passed. StockCargo, Picker and Drones check just the core.

| Scenario | Session | Latest verdict | Binary | Steps or reason |
| --- | --- | --- | --- | --- |
| Actions | Single | PASS | Earlier | 34 steps passed |
| Area support | Host + client | PASS | Earlier | 21 steps passed |
| CargoArmor | Host + client | PASS | Packaged | 61 steps passed |
| CargoAuto | Host + client | PASS | Packaged | 59 steps passed |
| CargoDrone | Host + client | PASS | Earlier | 42 steps passed |
| CargoLand | Host + client | PASS | Earlier | 53 steps passed |
| CargoMark | Host + client | PASS | Packaged | 61 steps passed |
| CargoMixed | Host + client | PASS | Packaged | 48 steps passed |
| CargoService | Host + client | PASS | Earlier | 45 steps passed |
| ClientBuy | Host + client | PASS | Earlier | 61 steps passed |
| Concurrent | Host + client | PASS | Earlier | 67 steps passed |
| ConcurrentReverse | Host + client | PASS | Earlier | 67 steps passed |
| Drones | Host + client | PASS | Earlier | 31 steps passed |
| FastAisle | Host + client | PASS | Packaged | 43 steps passed |
| FastSeats | Host + client | PASS | Packaged | 35 steps passed |
| Fortifications | Host + client | PASS | Earlier | 28 steps passed |
| FpvAcroPeers | Host + client | PASS | Earlier | 93 steps passed |
| FpvAiPeers | Host + client | PASS | Earlier | 21 steps passed |
| FpvClientView | Host + client | PASS | Earlier | 105 steps passed |
| FpvHandoverPeers | Host + client | PASS | Earlier | 46 steps passed |
| FpvPeers | Host + client | PASS | Earlier | 80 steps passed |
| GroundPeers | Host + client | PASS | Earlier | 39 steps passed |
| HoldFirePeers | Host + client | PASS | Earlier | 62 steps passed |
| IbisPeers | Host + client | PASS | Earlier | 39 steps passed |
| JumpLink | Host + client | PASS | Earlier | 44 steps passed |
| JumpSight | Single | PASS | Earlier | 56 steps passed |
| KestrelSight | Single | PASS | Earlier | 30 steps passed |
| MedFollow | Host + client | PASS | Earlier | 28 steps passed |
| MedPurchase | Host + client | PASS | Earlier | 44 steps passed |
| PeerPilot | Host + client | PASS | Packaged | 45 steps passed |
| Picker | Single | PASS | Earlier | 13 steps passed |
| PilotRequests | Host + client | PASS | Earlier | 143 steps passed |
| PortSurvey | Single | PASS | Earlier | 98 steps passed |
| PortView | Host + client | PASS | Earlier | 118 steps passed |
| PresetPeers | Host + client | PASS | Earlier | 40 steps passed |
| Remote | Host + client | PASS | Earlier | 24 steps passed |
| ResupplyPeers | Host + client | PASS | Earlier | 50 steps passed |
| ReturnAir | Host + client | PASS | Earlier | 63 steps passed |
| ReturnRide | Host + client | PASS | Earlier | 66 steps passed |
| RifleWorksPeers | Host + client | PASS | Earlier | 45 steps passed |
| SeatMotion | Host + client | PASS | Current core | 32 steps passed |
| SeatReturn | Host + client | PASS | Current core | 46 steps passed |
| Selected contacts | Host + client | PASS | Earlier | 14 steps passed |
| Shell positions | Host + client | PASS | Earlier | 26 steps passed |
| Sprint | Single | PASS | Earlier | 15 steps passed |
| StockCargo | Host + client | PASS | Earlier | 7 steps passed |
| SupportPeers | Host + client | PASS | Earlier | 36 steps passed |
| Tracker | Single | PASS | Earlier | 59 steps passed |
| Wing | Single | PASS | Earlier | 66 steps passed |
| WingAiPeers | Host + client | PASS | Earlier | 26 steps passed |
| WingPeers | Host + client | PASS | Earlier | 73 steps passed |

## Cargo releases

Each case requests one item from an aircraft on the server. The game records the aircraft height at release and the horizontal distance from the planned point at ground contact. One delivery is a sample, so the distance can vary in play.

| Case | Item | Delivery | Height above ground | Distance from mark |
| --- | --- | --- | --- | --- |
| CargoArmor | AFV6 APC (parachutes) | Airdrop | 280.1 m | 10.62 m |
| CargoAuto | Munitions Pallet (stock) | Airdrop | 99.56 m | 7.66 m |
| CargoLand | Munitions Pallet (test-only missing chute) | Quick landing | 1.1 m | 3.83 m |
| CargoMark | Munitions Pallet (stock) | Airdrop | 99.35 m | 5.36 m |

The stock Ibis loadout here had a parachute on the munitions pallet. CargoLand disabled the chute capability for that test item in a private mission to exercise the landing fallback. It used the real AI approach, ramp, cargo, tracking and billing. CargoAuto, CargoMark and CargoArmor use native chutes. CargoAuto requests delivery at the squad. CargoMark sends the location selected by the client 380 m west. The tests require pallet delivery within 10 m of the requested zone and APC delivery within 18 m. The earlier 170 m acceptance radius checked delivery in the general area. A 38 m miss would fail the new pallet test.

The Ibis pallet requested at the squad landed 34.46 m away on the earlier build and 7.66 m away on the revised approach. The Tarantula APC landed 46.65 m away and then 10.62 m away. All distances use the original request as the reference. For a request at the player, the crew deliberately aims 3 m to one side for a pallet and 10 m for a vehicle. The first load at a separate map marker aims at the marker itself. Subsequent loads are staggered to keep them from stacking.

## Helicopter passenger motion

In the SeatMotion scenario the host occupied the pilot seat of a UH-90 Ibis, and the client requested and took one member of a six-person squad. The test applied scripted velocities to the host aircraft. The game used its regular network updates with a 90 ms latency setting and 1% packet loss. It sampled all five neighbors and the client camera immediately before each render. Both games used reduced graphics. The helicopter traveled forward at up to about 22 m/s, turned, then settled into a hover.

The table gives the 95th percentile of each frame-to-frame movement in millimetres. The last two columns instead measure displacement from the median parked position. All positions are relative to the cabin except the head animation, measured relative to the soldier, and the head in view, measured relative to the passenger camera. The turn segment includes the return to hover. The archived results include the first failing run.

| Build | Segment | Frames | Seat | Eye | Head | Spine | Animation | Head in view | Seat offset | Eye offset |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Original | park | 38 | 0.02 | 0.02 | 0.02 | 0.02 | 0.00 | 0.00 | 0.10 | 0.10 |
| Original | cruise | 101 | 8.20 | 7.83 | 7.94 | 8.05 | 0.01 | 0.03 | 12.09 | 11.75 |
| Original | yaw | 387 | 26.40 | 24.71 | 24.40 | 25.17 | 0.01 | 0.03 | 113.41 | 93.79 |
| Updated | park | 41 | 0.00 | 0.00 | 0.00 | 0.00 | 0.00 | 0.00 | 0.00 | 0.00 |
| Updated | cruise | 97 | 0.02 | 0.03 | 0.02 | 0.02 | 0.01 | 0.03 | 0.00 | 0.00 |
| Updated | yaw | 384 | 0.02 | 0.02 | 0.02 | 0.02 | 0.01 | 0.03 | 0.00 | 0.00 |

In this slower seated test the view and seats shifted together against the moving cabin. The high-speed standing test below isolates the much larger jumps of the other soldiers while the player was stable. The updated core applies the remote aircraft’s latest pose to the squad root before the passenger camera samples it. Seat selection, crew authority and the pilot’s flight controls remain unchanged. The test captured a scripted flight on one machine. Real network conditions and third-party aircraft can differ.


### High-speed flight with a standing passenger

The pilot’s Ibis carried two squads. The other player requested one squad and stood in the aisle using F. Five seats were in that player's squad, six in an unclaimed squad. This test measured those groups separately, with a latency setting of 115 ms and 2% packet loss. It recorded both the aircraft host and the infantry client. Both ran locally with reduced graphics and a scripted pilot. The host retained the aircraft and the passenger retained one squad.

The worst step is the largest movement relative to the cabin between successive frames. The table covers high-speed flight between 234 and 360 km/h after the first 280 m. Typical speed is the median. On the pilot, the final column is the largest seat displacement from its pre-flight position at speeds above 220 km/h. The standing player's view and the pilot remained stable even when the previous core let the controlled squad jump on the client.

| Build | Client frames | Typical speed | Worst seat step | Worst seat step outside captures | Other squad | Eye | Pilot frames | Pilot seat offset |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Original | 496 | 294.1 km/h | 2503.63 mm | 2503.63 mm | 0.11 mm | 0.10 mm | 655 | 0.032 mm |
| Updated | 623 | 293.5 km/h | 0.12 mm | 0.12 mm | 0.10 mm | 0.14 mm | 653 | 0.032 mm |

In a narrower comparison, both frames of each pair must fall inside the speed window. In the original build, 33 of 492 consecutive pairs had a soldier jump over one metre. The standing passenger’s viewpoint moved at most 0.06 mm during those 33 jumps. The largest jump in this narrower sample was 1.74 m at 295 km/h. The updated build had zero such jumps in 622 pairs and a maximum movement of 0.12 mm. The larger original peak in the table occurred as the aircraft reentered the speed window. The standing camera stayed still on that frame too.

Saving frames can cause a hitch. The outside-captures column excludes the captured frames and the five frames either side of them. The final flight checks the worst step, including captures, against 5 mm. It also checks the largest on-screen movement of the visible heads against two pixels. The FastSeats variant exercises the same turn with both groups seated. The history includes the deliberately repeated earlier-build failure, an interrupted run with low memory and a turn that did not satisfy the original bank setup. A probe reported a change of authority during teardown after the client disconnected on that incomplete run. The old high-speed comparison reached the turn. The test lost the aircraft after commanding an abrupt stop, before the hover check. The new run used gradual braking. Both speed samples include straight and turning flight before braking. The motion figures cover the measured high-speed segment in each run, even during any gradual deceleration above the speed threshold.

### Reversing the multiplayer roles

Both follow-up flights used two rendered peers, two squads, 115 ms simulated latency and 2% packet loss. These are measurements from inside the game, in the same cabin coordinate system used for the comparison above.

| Flight | Passenger view | Worst own seat step | Other squad | Eye | Largest head movement on screen | Pilot frames | Pilot seat offset |
| --- | --- | --- | --- | --- | --- | --- | --- |
| FastSeats, 05:02 UTC | Client seated, host flying | 0.151 mm | 0.063 mm | 0.156 mm | 0.048 px | 642 | 0.033 mm |
| PeerPilot, 05:04 UTC | Host standing, client flying | 0.154 mm | 0.080 mm | 0.096 mm | 0.042 px | 673 | 0.032 mm |

FastSeats passed 35 checks. PeerPilot passed 45 checks. The change keeps occupied seats aligned with the aircraft after the network update. It leaves the player’s view and movement in the aisle alone.


## How smooth was the turn?

The test banked the quad, held D, reversed with A, then released the controls. The numbers below cover steady yaw only. The server and client used an 85 ms latency setting and 1% packet loss. A headless game reports the simulated lens only. Camera rows sample the main camera at render time. The body and lens samples use the same frame clock. These brief measurements describe the test machine during these turns.

The steady part begins 140 ms after yaw starts. When the input exceeds 100°/s the check compares the 3D rotation change with 125°/s multiplied by the scaled game time since the last frame. The two excess columns give the largest step above that amount. The raw body advances in discrete simulation ticks. The lens accounts for the time between ticks. Frozen time measures the longest stretch below 0.05° per frame. A gap exceeds 350 ms.

| Scenario | View | Intervals | Sample | Mean | Body excess | View excess | Frozen | Gaps |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| FpvClientView | Host simulated lens | 41 | 0.683 s | 123.5°/s | 0.71° | 0.01° | 0.000 s | 0 |
| FpvClientView | Client camera | 41 | 0.683 s | 125.3°/s | 0.01° | 0.01° | 0.000 s | 0 |
| FpvClientView | Host camera | 41 | 0.683 s | 125.8°/s | 0.73° | 0.02° | 0.000 s | 0 |
| FpvAcroPeers | Host simulated lens | 41 | 0.683 s | 125.1°/s | 0.73° | 0.03° | 0.000 s | 0 |
| FpvAcroPeers | Client predicted lens | 41 | 0.684 s | 126.5°/s | 0.05° | 0.05° | 0.000 s | 0 |
| FpvAcroPeers | Host camera | 41 | 0.684 s | 125.6°/s | 0.72° | 0.02° | 0.000 s | 0 |

### Render check

The revised test records the simulated pose and reads the main camera again immediately before rendering. An interval counts as paired when the body and lens agree with their respective earlier simulation readings within 0.001° in the same frame. Lens error compares the rendered rotation with the expected lens. The offset compares their positions. The time outside 0.05° is the longest continuous interval when the camera rotation differed from the simulated lens by more than that amount. The last two columns compare excess motion when reading early and at render time in the same run. The maximum elapsed time includes any scheduling delays on the test computer.

| UTC | Camera | Paired | Missed | Maximum lens error | Maximum offset | Time outside 0.05° | Longest game step | Longest elapsed step | Early excess | Render excess |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 04:17:08 | Client | 41/41 | 0 | 0.0000° | 0.0000 m | 0.00 ms | 16.67 ms | 18.89 ms | 0.015° | 0.01° |
| 04:17:08 | Host | 41/41 | 0 | 0.0000° | 0.0000 m | 0.00 ms | 16.67 ms | 18.80 ms | 0.025° | 0.02° |
| 04:24:52 | Host | 41/41 | 0 | 0.0000° | 0.0000 m | 0.00 ms | 16.87 ms | 18.78 ms | 0.031° | 0.02° |

### Earlier camera measurements

The original check ran in LateUpdate before the game moved its camera. It could compare the previous camera image to the current frame time. At 04:00 UTC this reported a 3.68° excess on the host. These pre-render measurements are retained here to show the discrepancy. They cannot establish how far the camera moved during the corresponding rendered interval.

| UTC | View | Intervals | Sample | Mean | Body excess | View excess | Frozen | Gaps |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 03:30:51 | Host camera | 41 | 0.684 s | 125.3°/s | 0.72° | 0.03° | 0.000 s | 0 |
| 03:40:46 | Host camera | 42 | 0.700 s | 125.4°/s | 0.72° | 0.03° | 0.000 s | 0 |
| 03:46:36 | Client camera | 41 | 0.683 s | 125.1°/s | 0.01° | 0.02° | 0.000 s | 0 |
| 03:46:36 | Host camera | 41 | 0.683 s | 125.7°/s | 0.73° | 0.02° | 0.000 s | 0 |
| 04:00:23 | Client camera | 42 | 0.700 s | 125.2°/s | 0.01° | 0.01° | 0.000 s | 0 |
| 04:00:23 | Host camera | 40 | 0.683 s | 125.8°/s | 0.73° | 3.68° | 0.000 s | 0 |

## Candidate history

The framework recorded 91 runs including retests. 75 used two game processes. The runs totaled 175.1 minutes including 157.2 minutes in multiplayer sessions. Development, offline checks and visual inspection overlapped these runs.

All completed candidate runs in the January 1 test window are shown in UTC. Setup failures, development diagnostics and reruns are retained. Compile and lint attempts that never started the game are excluded.

| UTC | Scenario | Verdict | Result | BattleSpace / core |
| --- | --- | --- | --- | --- |
| 01:46:55 | CargoService | INCONCLUSIVE | setup: not met within 15 s: mods.leo.vcs.cargodelivery.approved false (= true) | bec154ea9e7e / dd45e23f6cb4 |
| 01:49:24 | Remote | PASS | 24 steps passed | bec154ea9e7e / dd45e23f6cb4 |
| 01:51:43 | JumpSight | PASS | 56 steps passed | bec154ea9e7e / dd45e23f6cb4 |
| 01:55:27 | MedPurchase | PASS | 44 steps passed | bec154ea9e7e / dd45e23f6cb4 |
| 01:58:49 | PresetPeers | FAIL | builtin client: no errors from Deployment and redirection probe: 1 error line, first: [Error Deployment and redirection probe] System.Exception: Formation reload failed | bec154ea9e7e / dd45e23f6cb4 |
| 02:01:04 | SupportPeers | PASS | 36 steps passed | bec154ea9e7e / dd45e23f6cb4 |
| 02:04:09 | ReturnAir | PASS | 63 steps passed | ac9674fa9f3d / 574cf69f2252 |
| 02:06:49 | Fortifications | PASS | 28 steps passed | ac9674fa9f3d / 574cf69f2252 |
| 02:08:41 | CargoService | INCONCLUSIVE | setup: not met within 15 s: mods.leo.vcs.cargodelivery.debit false (= true) | ac9674fa9f3d / 574cf69f2252 |
| 02:10:54 | Concurrent | INCONCLUSIVE | setup: not met within 50 s: mods.leo.vcs.concurrent.ready false (= true) | ac9674fa9f3d / 574cf69f2252 |
| 02:13:42 | WingAiPeers | PASS | 26 steps passed | ac9674fa9f3d / 574cf69f2252 |
| 02:15:49 | ClientBuy | FAIL | builtin client: no errors from VCS transport and shared crew QA: 1 error line, first: [Error VCS transport and shared crew QA] System.NullReferenceException: Object reference not set to an instance of an object. | ac9674fa9f3d / 574cf69f2252 |
| 02:22:07 | PresetPeers | PASS | 40 steps passed | bf4e0149db42 / 4b568345379d |
| 02:23:51 | HoldFirePeers | INCONCLUSIVE | setup: not met within 10 s: mods.leo.vcs.reinforce.holdMask 5 (= 1) | bf4e0149db42 / 4b568345379d |
| 02:25:54 | WingPeers | PASS | 73 steps passed | bf4e0149db42 / 4b568345379d |
| 02:27:43 | CargoService | PASS | 45 steps passed | bf4e0149db42 / 4b568345379d |
| 02:29:26 | Concurrent | PASS | 67 steps passed | bf4e0149db42 / 4b568345379d |
| 02:31:35 | FpvAiPeers | PASS | 21 steps passed | bf4e0149db42 / 4b568345379d |
| 02:33:13 | MedFollow | PASS | 28 steps passed | bf4e0149db42 / 4b568345379d |
| 02:35:38 | ClientBuy | PASS | 61 steps passed | bf4e0149db42 / 4b568345379d |
| 02:38:05 | HoldFirePeers | PASS | 62 steps passed | 5e03d9852b38 / 4b568345379d |
| 02:39:47 | StockCargo | PASS | 7 steps passed | stock only / 4b568345379d |
| 02:40:56 | Picker | PASS | 13 steps passed | stock only / 4b568345379d |
| 02:41:38 | Wing | PASS | 65 steps passed | 5e03d9852b38 / 4b568345379d |
| 02:42:41 | ReturnRide | PASS | 66 steps passed | 5e03d9852b38 / 4b568345379d |
| 02:46:19 | ConcurrentReverse | PASS | 67 steps passed | 5e03d9852b38 / 4b568345379d |
| 02:48:51 | Drones | FAIL | builtin host: no errors from Stock AI dispatch checks: 1 error line, first: [Error Stock AI dispatch checks] System.InvalidOperationException: No valid common report location | stock only / 355afdb31378 |
| 02:50:35 | Wing | PASS | 65 steps passed | 9a9d7378691b / 355afdb31378 |
| 02:51:36 | WingAiPeers | PASS | 26 steps passed | 9a9d7378691b / 355afdb31378 |
| 02:53:17 | FpvAiPeers | PASS | 21 steps passed | 9a9d7378691b / 355afdb31378 |
| 02:54:54 | FpvHandoverPeers | PASS | 46 steps passed | 9a9d7378691b / 355afdb31378 |
| 02:56:38 | FpvPeers | PASS | 80 steps passed | 9a9d7378691b / 355afdb31378 |
| 02:58:31 | CargoDrone | PASS | 42 steps passed | 9a9d7378691b / 355afdb31378 |
| 03:00:52 | CargoMixed | PASS | 48 steps passed | 9a9d7378691b / 355afdb31378 |
| 03:04:08 | PilotRequests | PASS | 143 steps passed | 9a9d7378691b / 355afdb31378 |
| 03:06:21 | JumpLink | PASS | 44 steps passed | 9a9d7378691b / 355afdb31378 |
| 03:12:53 | Drones | PASS | 31 steps passed | stock only / 355afdb31378 |
| 03:14:31 | HoldFirePeers | PASS | 62 steps passed | 9a9d7378691b / 355afdb31378 |
| 03:16:19 | StockCargo | PASS | 7 steps passed | stock only / 355afdb31378 |
| 03:17:41 | Picker | PASS | 13 steps passed | stock only / 355afdb31378 |
| 03:18:47 | PortView | INCONCLUSIVE | setup: not met within 40 s: mods.leo.vcs.ports.alignment 0 (= 3) | 9a9d7378691b / 355afdb31378 |
| 03:22:16 | Actions | PASS | 34 steps passed | 9a9d7378691b / 355afdb31378 |
| 03:23:38 | Sprint | PASS | 15 steps passed | 9a9d7378691b / 355afdb31378 |
| 03:25:05 | ResupplyPeers | PASS | 50 steps passed | 9a9d7378691b / 355afdb31378 |
| 03:26:53 | RifleWorksPeers | PASS | 45 steps passed | 9a9d7378691b / 355afdb31378 |
| 03:28:50 | Area support | PASS | 21 steps passed | 9a9d7378691b / 355afdb31378 |
| 03:30:51 | FpvAcroPeers | PASS | 93 steps passed | f34da7331973 / 8b51bfac8e21 |
| 03:32:42 | Wing | PASS | 65 steps passed | f34da7331973 / 8b51bfac8e21 |
| 03:33:44 | FpvPeers | PASS | 80 steps passed | f34da7331973 / 8b51bfac8e21 |
| 03:35:39 | WingPeers | PASS | 73 steps passed | f34da7331973 / 8b51bfac8e21 |
| 03:37:30 | FpvHandoverPeers | PASS | 46 steps passed | f34da7331973 / 8b51bfac8e21 |
| 03:39:12 | Tracker | PASS | 59 steps passed | f34da7331973 / 8b51bfac8e21 |
| 03:40:46 | FpvAcroPeers | PASS | 93 steps passed | 3a8231bc447c / 02ad7fb8d8e6 |
| 03:42:40 | Wing | PASS | 66 steps passed | 3a8231bc447c / 02ad7fb8d8e6 |
| 03:43:42 | KestrelSight | INCONCLUSIVE | setup: not met within 18 s: mods.leo.vcs.wingcheck.dayGate false (= true) | 3a8231bc447c / 02ad7fb8d8e6 |
| 03:44:50 | Remote | PASS | 24 steps passed | 3a8231bc447c / 02ad7fb8d8e6 |
| 03:46:36 | FpvClientView | PASS | 105 steps passed | 3a8231bc447c / 02ad7fb8d8e6 |
| 03:48:35 | PortSurvey | PASS | 98 steps passed | 3a8231bc447c / 02ad7fb8d8e6 |
| 03:49:59 | PortView | PASS | 118 steps passed | 3a8231bc447c / 02ad7fb8d8e6 |
| 03:51:56 | Actions | PASS | 34 steps passed | 3a8231bc447c / 02ad7fb8d8e6 |
| 03:53:28 | KestrelSight | PASS | 30 steps passed | 4f8f8bff3849 / 02ad7fb8d8e6 |
| 03:54:30 | Picker | PASS | 13 steps passed | stock only / 02ad7fb8d8e6 |
| 03:55:15 | PortSurvey | PASS | 98 steps passed | 4f8f8bff3849 / 02ad7fb8d8e6 |
| 03:56:38 | PortView | PASS | 118 steps passed | 4f8f8bff3849 / 02ad7fb8d8e6 |
| 03:58:36 | Remote | PASS | 24 steps passed | 4f8f8bff3849 / 02ad7fb8d8e6 |
| 04:00:23 | FpvClientView | PASS | 105 steps passed | 4f8f8bff3849 / 02ad7fb8d8e6 |
| 04:02:30 | Shell positions | PASS | 26 steps passed | 4f8f8bff3849 / 02ad7fb8d8e6 |
| 04:04:34 | Selected contacts | PASS | 14 steps passed | 4f8f8bff3849 / 02ad7fb8d8e6 |
| 04:06:10 | IbisPeers | PASS | 39 steps passed | 4f8f8bff3849 / 02ad7fb8d8e6 |
| 04:07:57 | GroundPeers | PASS | 39 steps passed | 4f8f8bff3849 / 02ad7fb8d8e6 |
| 04:09:34 | CargoLand | INCONCLUSIVE | setup: not met within 15 s: mods.leo.vcs.cargodelivery.paid false (= true) | 4f8f8bff3849 / 02ad7fb8d8e6 |
| 04:11:28 | CargoAuto | INCONCLUSIVE | setup: not met within 15 s: mods.leo.vcs.cargodelivery.paid false (= true) | 4f8f8bff3849 / 02ad7fb8d8e6 |
| 04:13:26 | CargoArmor | PASS | 56 steps passed | 4f8f8bff3849 / 02ad7fb8d8e6 |
| 04:17:08 | FpvClientView | PASS | 105 steps passed | 4f8f8bff3849 / 02ad7fb8d8e6 |
| 04:19:35 | CargoAuto | PASS | 54 steps passed | 4f8f8bff3849 / 02ad7fb8d8e6 |
| 04:22:09 | CargoLand | PASS | 53 steps passed | 4f8f8bff3849 / 02ad7fb8d8e6 |
| 04:24:52 | FpvAcroPeers | PASS | 93 steps passed | 4f8f8bff3849 / 02ad7fb8d8e6 |
| 04:29:27 | SeatMotion | FAIL | check client: Carrier-relative seats and eye stay stable in translation and yaw, with bounded view-space motion: mods.leo.vcs.seatmotion.passed false (= true) at t=35.54 | 4f8f8bff3849 / 02ad7fb8d8e6 |
| 04:32:11 | SeatMotion | PASS | 32 steps passed | 4f8f8bff3849 / 48dce8393cf6 |
| 04:36:50 | SeatReturn | PASS | 46 steps passed | 4f8f8bff3849 / 48dce8393cf6 |
| 04:41:53 | FastSeats | INCONCLUSIVE | owner: peer host closed before the runner asked it to quit | 4f8f8bff3849 / 02ad7fb8d8e6 |
| 04:43:48 | FastSeats | FAIL | builtin host: no errors from BattleSpace seated passenger motion: 1 error line, first: [Error BattleSpace seated passenger motion] System.InvalidOperationException: Passenger authority changed | 4f8f8bff3849 / 02ad7fb8d8e6 |
| 04:47:30 | FastAisle | FAIL | builtin host: no errors from BattleSpace seated passenger motion: 1 error line, first: [Error BattleSpace seated passenger motion] System.InvalidOperationException: Passenger authority changed | 4f8f8bff3849 / 02ad7fb8d8e6 |
| 04:50:38 | FastAisle | FAIL | builtin host: no errors from BattleSpace seated passenger motion: 1 error line, first: [Error BattleSpace seated passenger motion] System.InvalidOperationException: Pilot or native host simulation changed | 4f8f8bff3849 / 02ad7fb8d8e6 |
| 04:53:40 | FastAisle | PASS | 43 steps passed | 7fc5ae532ae5 / 48dce8393cf6 |
| 04:56:03 | CargoAuto | PASS | 59 steps passed | 7fc5ae532ae5 / 48dce8393cf6 |
| 04:58:50 | CargoArmor | PASS | 61 steps passed | 7fc5ae532ae5 / 48dce8393cf6 |
| 05:02:32 | FastSeats | PASS | 35 steps passed | 7fc5ae532ae5 / 48dce8393cf6 |
| 05:04:59 | PeerPilot | PASS | 45 steps passed | 7fc5ae532ae5 / 48dce8393cf6 |
| 05:07:22 | CargoMark | PASS | 61 steps passed | 7fc5ae532ae5 / 48dce8393cf6 |
| 05:09:58 | CargoMixed | PASS | 48 steps passed | 7fc5ae532ae5 / 48dce8393cf6 |

## Scope of verification

Most scenarios ran with reduced graphics and a rendered host plus a headless client. FpvClientView, PortView and the cabin motion checks rendered both host and client at reduced quality. FpvAcroPeers used normal rendering on the host. The 15 gallery stills use normal graphics. The separate cabin replay shows the reduced quality used in that trial. A headless client can check state and authority but cannot verify what a player would see. The framework reported some engine messages outside the tested plugins, including logging initialization, network preload and cloud shaders on graphics-free peers. Those messages are separate from the framework plugin verdict.

## Build and regression checks

The build verifies a separate BattleSpace assembly against stock NOInfantry, checks all 914 referenced members, inspects embedded resources, and tests repeated installation of seven training missions including preservation of local edits. The core build reports 282 deprecated API warnings and two unused extension field warnings. The add-on compiler also reports the existing deprecated SecurityAction.RequestMinimum declaration. None prevented compilation.

A clean rebuild of the extracted source reproduced both gameplay DLLs byte for byte. All 576 core files and 338 BattleSpace C# files matched the workspace. The complete package uses the existing models, audio, mission files and checker from the previous complete package alongside the new DLLs and guides. The new procedural drone geometry and materials are built into the mod.

The offline suites include 7,622 formation checks, 94 Follow checks, 149,786 passenger map assertions, 161 medical message checks and 100,000 input serialization round trips. These counts describe repeated simulated inputs and state checks. Only the scenarios in the table used game processes.

## What the tests cover

- **Stock cargo.** StockCargo uses two occupied Ibis helicopters in a saved mission. The checks compare the four specialist team IDs with the actual passengers and exercise the catalogue, saved loadout and network representation. Picker drives an isolated copy of the native selection panel. Both run without BattleSpace.
- **Drone flight.** The wing tests check player and AI operation, ownership, the native aircraft, inventory and cleanup on two peers. The interception scenario uses a scripted in-game intercept. These tests do not measure the probability of a hit by a human player.
- **Crew authority.** Concurrent uses two live peers and staged additional requests. The checks exercise independent route and passenger decisions without requiring three human players.
- **Economy.** The service test compares the displayed quote to the balance change, including the 20% cargo aircraft fee. The purchase tests use actual transaction and ownership paths. A paid transport and a cargo flight have different refund policies.
- **Visual checks.** Graphics captures are from the game's renderer. Menu crops and inspection cameras in the tests help check geometry, clipping and layout. The instrumented checks invoke the actual controls and UI handlers in addition to supplying scripted inputs.
- **Manual input.** Acro-style flight means that mouse movement and yaw keys request a turn around the simulated drone’s body axes. The host advances the flight in fixed steps, and the camera accounts for the partial step on screen. Multiplayer replays recent control samples and smooths the difference from the host. This is a gameplay interpretation of [PX4 Acro](https://docs.px4.io/main/en/flight_modes_mc/acro) and [ArduPilot Acro](https://ardupilot.org/copter/docs/acro-mode.html). The game's gusts, timings and reverse thrust are design choices.
- **Visual references.** The handheld quad uses an original, generated-in-game mesh. The visual reference for its frame is the [GEPRC MARK5](https://geprc.com/product/geprc-gep-mk5-frame/). The Kestrel’s silhouette and matte finish were checked against the [museum catalogue, printed page 97](https://noramaerospace.org/wp-content/uploads/2026/11/NORAM-AIRCRAFT-COLLECTION-v.1.pdf#page=98). Its instruments read data from the game. Its thermal presentation draws on the [published monochrome view](https://www.armyrecognition.com/focus-analysis-conflicts/army/conflicts-in-the-world/ukraine-russia-conflict/russia-prioritizes-destruction-of-us-and-european-combat-vehicles-targeting-another-ukrainian-pzh-2000-howitzer-2). It does not duplicate an actual flight computer.
- **Input timing checks.** The offline player tests cover 33 checks for the handoff, 42 scripted flights and 7 camera pacing checks at 20–240 fps. A separate set of 54 delivery and 54 prediction cases includes packet loss, delayed reports, duplicate packets and out-of-order arrival. The 6,534 simulated pose reports produced a maximum final angular difference of 0.773° between pilot and host. That measures simulation agreement. It cannot certify frame pacing on a particular PC. The input mapping suite checks 512 possible loadouts and both keyboard number rows, with 42,898 assertions.
- **Offline verification.** The offline C# flight harness ran 288 flight cases at several frame rates. The largest relative difference in travel time between the tested frame rates was 0.38%. A separate comparison across 12 seeds per type measured the recurrence of lateral motion over 96 seconds. Its strongest repeated pattern averaged 0.29 with the new game pilot and 0.96 in an early 0.16 development build. This measures repetition within the simulation. It does not measure real aircraft behavior. Additional checks cover controller and mouse responses, stock cargo entries, passenger ownership, deployment messages, formation orders, Follow, input conflicts, rearming, medical orders and the mission list. Those are code-level checks.
- **Retests.** The first Kestrel sight run lost its intended truck and the game intercepted the drone. The retest used a radar truck and disabled the airbase infantry in that private mission. The contact remained MSV Radar #132 in both captures. A separate interception test still exercises the vulnerable aircraft. The first bunker test looked for an inactive mesh on a shared gun mount. The revised check finds the selected mesh and records ten views. The pillbox hip camera was then centered and moved 13 cm forward. The aimed camera retained its original position.

- **Earlier failures.** The first multiplayer preset reload exposed a serialization issue. Editing and reopening a saved draft passed after the fix. The early ClientBuy test read a missing test object, and the stock Drones test failed to find a common observation point. Both probes were corrected and rerun. The history includes the original failures.
- **Cargo accounting.** The first CargoLand and CargoAuto probes subtracted two rounded balances and reported an apparent discrepancy on an Ibis flight. The host log recorded a single 7.9 million charge, made up of 5.9 million for the flight and 2 million for the pallet. The revised check compares the exact single-precision closing balance used by the game. It also checks the host debit independently. In an isolated test, both versions of the checkout comparison accepted 50,000 correct payments and rejected both the skipped and duplicate versions of each one. Only the test changed for this discrepancy.

### Reading this record

The framework uses a private test plugin to set up scenarios and read state. Some tests suppress the verbose list of every mount in the framework's hardpoint report to stay within its message size. The game retains the real hardpoints, passengers and prices. The Complete ZIP contains no QA plugins. The source includes the scenarios for repeat runs with the NO Agentic Framework.

This is a local candidate. No public release, Steam installation change or external multiplayer session was made for this update. Third-party aircraft depend on their registered cargo, station and deployment metadata. Modded airframes, network disruptions, long sessions on busy maps and physical controller layouts still need wider playtesting.
