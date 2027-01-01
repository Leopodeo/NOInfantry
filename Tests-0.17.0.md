# Test record • NOInfantry 0.9.40 and BattleSpace 0.17.0

1 January 2027. Nuclear Option build 27635720. NO Agentic Framework isolated profiles with Blueprinter and private test probes. Peer cases used two game processes on one computer. They do not measure Steam lobby latency or third-party mod interactions. Most tests used reduced graphics. The private profiles loaded the candidate DLLs and selected dependencies. They omitted the complete custom sound folder. Some peers ran without a renderer.

Across development, 26 of 26 scenarios passed on their most recent run. Earlier attempts are listed for comparison. The following 7 scenarios used the packaged binaries or the packaged core in a core-only run.

SmokePeers, InfantryMusic, FieldRepair/Peers, GroundConsent, SupportDesk/Mixed, StockPilot/Client, Transfer

| Check | Result | Steps | Profile | Revision | Core / add-on SHA-256 prefixes | Local time (UTC+1) |
|---|---|---:|---|---|---|---|
| Contacts | PASS | 15 | clean | Earlier candidate | 41891c1c0a / 653f51ca0b | 18:28:27 |
| NativePlatoon | INCONCLUSIVE | — | clean+clean | Earlier candidate | 41891c1c0a / 653f51ca0b | 18:29:34 |
| Remote | PASS | 24 | clean+clean | Earlier candidate | 41891c1c0a / 653f51ca0b | 18:35:58 |
| AirLock | PASS | 5 | clean | Earlier candidate | f16f0d262f / 84070c063f | 18:38:35 |
| NativePlatoon | PASS | 18 | clean+clean | Earlier candidate | f16f0d262f / 84070c063f | 18:39:54 |
| PersonalLift | PASS | 31 | clean+clean | Earlier candidate | f16f0d262f / ad0bd59df2 | 18:46:07 |
| IbisBayPeers | PASS | 40 | clean+clean | Earlier candidate | f16f0d262f / ad0bd59df2 | 18:48:14 |
| TroopBayPeers | PASS | 41 | clean+clean | Earlier candidate | f16f0d262f / ad0bd59df2 | 18:50:01 |
| FixedWingPeers | PASS | 38 | clean+clean | Earlier candidate | f16f0d262f / ad0bd59df2 | 18:52:03 |
| Actions | PASS | 34 | clean | Earlier candidate | f16f0d262f / ad0bd59df2 | 18:54:17 |
| Plot | PASS | 44 | clean | Earlier candidate | f16f0d262f / ad0bd59df2 | 18:55:26 |
| MissileCard | PASS | 23 | clean | Earlier candidate | f16f0d262f / ad0bd59df2 | 18:56:34 |
| Tracked | INCONCLUSIVE | — | clean | Earlier candidate | f16f0d262f / ad0bd59df2 | 18:57:40 |
| Contacts | PASS | 15 | clean | Earlier candidate | f16f0d262f / ad0bd59df2 | 18:58:53 |
| AirLock | PASS | 5 | clean | Earlier candidate | f16f0d262f / ad0bd59df2 | 18:59:59 |
| PersistentPing | FAIL | — | clean+clean | Earlier candidate | 085082a1c0 / c937dc216d | 19:04:19 |
| JumpFloor | FAIL | — | clean | Earlier candidate | 148ed46ba0 / edd6d46dc1 | 19:16:57 |
| Contacts | PASS | 17 | clean | Earlier candidate | 148ed46ba0 / edd6d46dc1 | 19:18:01 |
| Gsr | PASS | 10 | clean | Earlier candidate | 148ed46ba0 / edd6d46dc1 | 19:19:01 |
| Tracked | PASS | 69 | clean | Earlier candidate | 148ed46ba0 / edd6d46dc1 | 19:19:59 |
| FactionFocus | FAIL | — | clean+clean | Earlier candidate | 148ed46ba0 / edd6d46dc1 | 19:21:22 |
| PersistentPing | INCONCLUSIVE | — | clean+clean | Earlier candidate | 148ed46ba0 / edd6d46dc1 | 19:23:46 |
| JumpFloor | PASS | 22 | clean | Earlier candidate | 148ed46ba0 / edd6d46dc1 | 19:24:46 |
| SmokePeers | PASS | 28 | clean+clean | Earlier candidate | 148ed46ba0 / edd6d46dc1 | 19:25:46 |
| PersistentPing | PASS | 63 | clean+clean | Earlier candidate | 148ed46ba0 / edd6d46dc1 | 19:28:19 |
| FactionFocus | FAIL | — | clean+clean | Earlier candidate | 148ed46ba0 / edd6d46dc1 | 19:31:00 |
| FactionFocus | PASS | 40 | clean+clean | Earlier candidate | 148ed46ba0 / 889631abf0 | 19:34:42 |
| InfantryMusic | PASS | 30 | clean | Earlier candidate | 148ed46ba0 / b05e129e5a | 19:42:31 |
| SmokePeers | PASS | 56 | clean+clean | Earlier candidate | 148ed46ba0 / b05e129e5a | 19:43:46 |
| FieldRepair/Peers | PASS | 39 | clean+clean | Earlier candidate | dac418d2ea / stock only | 19:50:42 |
| FieldRepair/Stock | PASS | 23 | clean | Earlier candidate | 1df642710b / stock only | 19:53:03 |
| FieldRepair/Peers | FAIL | — | clean+clean | Earlier candidate | 1df642710b / stock only | 19:54:19 |
| GroundConsent | PASS | 46 | clean+clean | Earlier candidate | 2164bfba00 / 62d277dff4 | 19:57:18 |
| SupportDesk/Peers | PASS | 51 | clean+clean | Earlier candidate | 2164bfba00 / 62d277dff4 | 19:59:26 |
| SupportDesk/Tracks | PASS | 42 | clean+clean | Earlier candidate | 2164bfba00 / 62d277dff4 | 20:01:21 |
| SupportDesk/Mixed | PASS | 43 | clean+clean | Earlier candidate | 2164bfba00 / 62d277dff4 | 20:03:08 |
| StockPilot/Client | PASS | 37 | clean+clean | Earlier candidate | c8fb9ec85e / 9e0ea9da60 | 20:06:22 |
| FieldRepair/Peers | PASS | 39 | clean+clean | Earlier candidate | c8fb9ec85e / stock only | 20:08:05 |
| GroundConsent | PASS | 46 | clean+clean | Earlier candidate | c8fb9ec85e / 9e0ea9da60 | 20:09:34 |
| SupportDesk/Peers | PASS | 51 | clean+clean | Earlier candidate | c8fb9ec85e / 9e0ea9da60 | 20:11:27 |
| NativePlatoon | PASS | 18 | clean+clean | Earlier candidate | c8fb9ec85e / 9e0ea9da60 | 20:13:24 |
| InfantryMusic | PASS | 30 | clean | Earlier candidate | c8fb9ec85e / 9e0ea9da60 | 20:15:56 |
| Transfer | PASS | 24 | clean+clean | Packaged pair | 4d22e8fb5f / b3216c43ef | 20:17:41 |
| SupportDesk/Mixed | PASS | 43 | clean+clean | Packaged pair | 4d22e8fb5f / b3216c43ef | 20:20:15 |
| StockPilot/Client | PASS | 37 | clean+clean | Packaged host / core client | 4d22e8fb5f / b3216c43ef | 20:22:15 |
| GroundConsent | PASS | 46 | clean+clean | Packaged pair | 4d22e8fb5f / b3216c43ef | 20:24:02 |
| FieldRepair/Peers | PASS | 39 | clean+clean | Packaged core | 4d22e8fb5f / stock only | 20:25:59 |
| SmokePeers | PASS | 56 | clean+clean | Packaged pair | 4d22e8fb5f / b3216c43ef | 20:27:34 |
| InfantryMusic | PASS | 30 | clean | Packaged pair | 4d22e8fb5f / b3216c43ef | 20:30:29 |

Revision labels use the hashes recorded by the framework for each game process. Full packaged checksums

~~~text
4d22e8fb5f71c8fe6d067a941cacd9413776c5a4453b9f9c6c079279201605cd
b3216c43efd89917819fdac831b38dc9ccff72397c7b3c38e3d7f49d4f1666c4
~~~

## What the probes checked

- **Contacts** — A live mission and controlled faction reports. Friendly and hostile missiles, a radar truck, a map-visible building, missing reports, stale positions and reacquisition. The extended 17-step scenario adds both minimap projections and layer checks. These are renderer inputs, not pixel comparisons.
- **NativePlatoon** — Two players aboard an AI Ibis with three original squads. The client joins first, the host claims a different team, the client changes soldier, then all 14 soldiers dismount and the unclaimed squad follows the client. Break formation and independent host control are checked.
- **Remote** — Client input routing and remote grenade selection, smoke and release. This is separate from the on-foot Tab check.
- **AirLock** — MBT sight selection and two native shots against helicopter targets. An injected high-speed report checks eligibility. It does not measure the hit rate on fast aircraft.
- **PersonalLift** — A client uses Ground Forces and Join Alpha with an Ibis. The test supplies a landing point to the normal planner. It checks the buyer’s map pin, private Missions entry, both peers’ ownership and host rejection of locally replayed foreign status and completion packets.
- **IbisBayPeers** — Client selects a full load, checks the conflicting half-bays, removes it and requests a small pallet in each half on one Ibis. Checks both manifests, not delivery accuracy.
- **TroopBayPeers** — Client selects the Ibis front troop compartment, with seat offsets checked on both peers. Exercises dispatch, route redirection and rejection of an unrelated player’s redirect.
- **FixedWingPeers** — Client orders an AI aircraft with the fixed-wing filter. Checks aircraft type, loadout, cost, replicated ownership, AI startup and support priority. Does not wait for a combat engagement.
- **Actions** — On-foot actions with scripted input, including contextual Tab and roster behavior.
- **Plot** — Infantry HUD with an aircraft reported roughly 12 km away, map scaling, heading, magnified contact identification and return to the original aircraft.
- **MissileCard** — LADS fire-control display and HUD naming for an incoming missile, with no numerical track suffix.
- **Tracked** — Mortar gunner and map. Track selection, salvo, manual operation, return to aircraft and AI handback.
- **PersistentPing** — Two graphical peers. Host passenger marks and moves a cabin pin, remote pilot attempts to remove it, both maps are checked past the previous 12-second limit, then the passenger clears it. Does not cover a third passenger or late entry.
- **JumpFloor** — AI Ibis over a measured surface. Checks rejection below 50 m with the cargo and team retained, acceptance above the floor, higher guided minimums and a separate low-hover rope check.
- **Gsr** — Recon sensor and an opposing vehicle. Compares native visibility and report callbacks with an unobstructed path and different barrier thicknesses.
- **FactionFocus** — The infantry client shares a point and a live hostile contact. The pilot sees the same FOCUS symbol without taking a squad order. The test invokes the middle-click action handlers and checks the actual map rendering and removal. It does not simulate a physical mouse click.
- **SmokePeers** — The expanded case checks the full selector cycle, equipped count label, default gray and chosen purple, replicated grenade and particle RGB, inventory, concealment and expiry on both peers.
- **InfantryMusic** — Confirmed rifle rounds, ammunition use, native score intensity, layer transitions, playback sample movement and restoration of native aircraft input over 120 updates. The original run reached layer 4. The listener was muted in this test window. No audible balance assessment.
- **FieldRepair/Peers** — Core only. The client places a repair order. Both players observe work progress, hull recovery from 50 to 100 and inventory dropping from 480 to 470. Host attempts two invalid targets.
- **FieldRepair/Stock** — Core only. Inflict native damage on a friendly MBT, repair it through the real request handler, check supplies and refuse enemy and destroyed controls.
- **GroundConsent** — An owner receives a request on the tactical map, declines, receives a second request and grants it. The probe opens the map and invokes the real Unity button callbacks. The requester then takes a member, the host contests the occupied slot, and release is checked.
- **SupportDesk/Peers** — Remote soldier, human host pilot. Open the picker, request a pilot, decline, request a particular weapon, accept and recall. Verify that pilot control stays intact.
- **SupportDesk/Tracks** — Host requests support from a remote pilot for two designated contacts. The test checks the actual target identities.
- **SupportDesk/Mixed** — One order combines a player and an AI flight. Check pilot acceptance, AI weapon preference and group cancellation. No weapon hit-rate claims.
- **StockPilot/Client** — A BattleSpace infantry host sends a request to a remote NOInfantry pilot with no BattleSpace assembly. Check pilot authority, receipt of the chosen AT-145 and area, acceptance and cancellation. The add-on hash refers to the host only.
- **Transfer** — The host requests the remote leader’s AI team after dismount. Check immediate removal from the former formation, removal of command rights and reassignment to the host’s live recon squad while both players keep their soldiers.

## Review notes

The first offline platoon fixture still expected the smaller roster and did not compile. It now includes the real cabin and extended wing rules and the original assertions. Twelve new checks cover transfers and the larger manifest.

The first platoon test counted five unrelated airfield guard squads. The corrected probe follows only the three original cargo groups by identity and still checks their full composition and ownership.

The first mortar setup used a 1280 × 720 pointer on a 960 × 540 frame, selecting beyond the range ring. The rerun uses 1280 × 720 with an explicit range check. The first cabin ping run passed its mission steps, then the probe kept checking after the pilot disconnected. That run also logged a Blueprinter cache space error. The updated probe ends after confirming the final state on both connected players.

The initial JumpFloor run confirmed the threshold but the selected low hover did not have a safe rear rope footprint. The repeat checked each configured lane and verified the passenger manifest after the rejected release. The Ibis reported 49.75 m and 50.25 m during the two straight-chute checks, then 12 m for the rope check.

One cabin test was stopped by the framework before connection because the private network check did not pass. No networking safeguards were changed. The first focus run lost its test truck to Sandrift Airbase Guard 2 at 67.13 s. Another pilot then engaged the truck on the repeat. The final focus probe increased the durability of that test truck so the manual clearing check could finish. No live unit health limits were changed.

The first stock repair multiplayer case passed its checks but logged 31 bullet simulation exceptions on a graphics-free client when a parked helicopter fired at the hostile control truck. With two rendered peers the exceptions were absent. An exchange of fire disturbed the post-repair state after successful repair, so that repeat failed the final stability check. The revised probe removes the hostile control truck immediately after the rejection check, before the crew begins work. Both graphical players passed the revised 39-step scenario with no bullet exceptions.

The GSR test used a real sensor and a truck 4,800 m away with a 6,000 m clear range. The truck was reported at 0, 1 and 2.83 m of test cover, lost at 4.43 and 100 m, then reported again in the clear. Terrain thickness uses bounded sampling. This is a game balance rule.

Offline checks included 7,634 assertions against the platoon order logic using simulated deployments, 2,137 support request format checks, 41 tactical checks, 32 grenade checks, five smoke colors with all 102 strength values and invalid input handling. GSR attenuation was checked with 12 mock geometry cases and 72,000 monotonic range samples. The keyboard routing script also checked 26 simulated frames. The ownership regression ran 14 cases through the real request and approval handlers using simulated peers. These covered loss of both commanders and session or faction changes. The build verified the add-on dependency, all 960 member references and the training mission upgrades. The existing assembly metadata still produces compiler warning CS0618 for the obsolete SecurityAction.RequestMinimum attribute. The actor recording sheets are separate. No human recordings were included or auditioned.

The framework classified stock startup, graphics and shutdown messages separately. These included the BepInEx Unity log writer, the menu preload warning, a missing cloud shader kernel on a headless peer and AutoConnect closing. One private pilot test also logged an out-of-range exception in the loopback lag simulator. The pilot replies used the game request handlers directly. The tests did not press physical keys, evaluate multiple pilot layouts or prove an AI weapon hit. A passing scenario does not imply a silent Unity log.

Players reported that unrelated pilots could see another player’s personal insertion details on a previous public build. The personal insertion checks exercise the corrected behavior in private sessions. They do not establish which path triggered that earlier session. The tests do not cover every map, loadout, player disconnect, third-party aircraft or UI resolution.
