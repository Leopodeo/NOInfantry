# NO Infantry - Short-term roadmap - 20 December 2026

## Current checkpoint - 0.8.35 - Aircraft cargo visuals

[Change notes and comparison](PATCH_NOTES_0.8.35.md)

- Recheck the Tarantula with the playtester's exact mission and loadout, in a clean install and with their other mods. Record whether the glow or silhouette appears only after pickup, a camera-distance change or a new spawn.
- Include a remote observer and check that all seated passengers become visible infantry after release.


## Previous checkpoint - 0.8.33 - Native map and cargo

[Patch notes](PATCH_NOTES_0.8.33.md) | [Test record](CONTROLS_TESTS_0.8.33.md) | [Edit requests](ROADMAP_EDITOR.html)

- [x] R437. Restore infantry bullet impact effects. fx9 verified 137 guns and seven grenade launchers. Live water contact is still a visual check.
- [x] R438. Filter infantry cargo by actual available space. cargo9 and stock9 covered Ibis and Tarantula native loadout callbacks, equipment and commit on close.
- [x] R439. Make INF the main native-map workspace. inf9 exercised the real virtual MFD callbacks and native team assignment. plan9 checked six teams and three landing zones in the airborne planner.
- [x] R440. Make secondary F6 and F7 controls contextual. cargo9 and inf9 covered transport, search, group selection and shared command-map state.
- [ ] R441. Check native-map workflows on other clients and screens. Record any extra clicks, hidden or clipped actions and command feedback that is missing or unclear.

## Previous checkpoint · 0.8.32 · Streets and buildings

[Patch notes](PATCH_NOTES_0.8.32.md) · [Test record](URBAN_TESTS_0.8.32.md) · [Add or edit a request](ROADMAP_EDITOR.html)

- [x] R432. Share narrow streets and doorways across squads. Exercise the original movement courses alongside the five new layouts.
- [x] R433. Walk across façades, retain exterior members, wait for obstructed exits and continue existing orders.
- [x] R434. Show indoor and outdoor counts and progress. Check sight lines for idle poses, neighbours for prone space and collision clearance for the leaning pose.
- [ ] R435. Check a player joining during a crossing and a simultaneous aircraft or APC pickup. Verify seat capacity and cancellation on both computers.
- [ ] R436. Observe crowded streets with moving obstacles and unusual terrain while the entry or exit is already underway. Check the poses across all rigs.
- [ ] R431. Retain the broader urban movement requests. This build uses stock scenery shells and the existing gameplay systems.
- [ ] R429–R430. Carry forward the earlier presentation and legacy vehicle test work.

## Previous checkpoint · 0.8.31 · Visuals and sound

[Release notes](PATCH_NOTES_0.8.31.md) · [Test evidence and limitations](PRESENTATION_TESTS_0.8.31.md) · [Edit the complete roadmap](ROADMAP_EDITOR.html)

- [x] R426. Rebuild five rigs, update movement and equipment, check the grips and shoulder contacts in game. Separate prone, transition, standing death and prone death.
- [x] R427. Replace the sound library with licensed recordings. Check Unity playback, surface selection, spatial returns, loudness headroom and the per-category controls.
- [x] R428. Rework field and portable gun operators. Verify hands at the controls and airborne AA feet on the steps. Verify a move order puts the portable sights away.
- [ ] R429. Compare cabin, open field and street sound at normal game volume. Observe remote passengers, operators, frequent camera cuts, distant models and the heaviest battles.
- [ ] R430. Investigate three earlier failures separately. Reproduce the long escort pass with congestion, the standalone empty-rope drop and the FactoryTall roof validation. Keep both versions' original evidence.
- [ ] R431. Next stage is urban gameplay. Give individual soldiers reachable cover, separate firing positions at corners and wrecks, movement through buildings and crowded streets, and context-aware leaning, kneeling, prone fire and flanking. Respect manual orders and measure stuck routes without teleporting.

### Player observations

Add an observation under its ID or open ROADMAP_EDITOR.html and export a JSON copy for the next session. Include the build, mission, camera angle, squad type and action.

## Previous checkpoint - 0.8.30 - Individual routes and ground transfers

[Changes](PATCH_NOTES_0.8.30.md) / [Test results and limits](PATHFINDING_TESTS_0.8.30.md)

- [x] R424. Reproduce blocked approaches with full squads. Follow all 160 members through 20 controlled courses. Require no detected jumps or solid penetrations. Check blocked routes before and after the obstacle opens.
- [x] R420. Exercise individual return paths on seven vehicles and check the queue, hatch clearance and total passengers.
- [x] R425. Check ground deployment and pickup on Ibis and Tarantula, including both sides, ramps, a raised helipad, rolling terrain, mountainsides, flat ground and a blocked ramp retry.
- [x] Final Reprisal replay. 56 carriers, 45 completed unloads, nine returns, zero boarding and regroup timeouts. Longest measured walker delay was 28 seconds. Two short column tests also passed.
- [ ] R420 / R424. Continue observing long delays around clustered wrecks, live combat traffic, mission-created initial overlaps and interrupted pickup. Check the last soldier independently of the carrier event.
- [ ] R425. Repeat with an active pilot, simultaneous full loads using all three exits, a clear side door with the ramp blocked, fresh cargo and an actual network client.
- [ ] Keep R423 from the previous release. See R426–R431 above for the presentation and urban stages.

## Previous checkpoint · 0.8.29 · AI transport

[Patch notes](PATCH_NOTES_0.8.29.md) · [Flight and convoy results](TRANSPORT_TESTS_0.8.29.md)

- [x] R421. Use the width of the Mercator deck and ramp to release up to four files. Keep a single normal pass. Preserve single-file and alternating options. Shorten Tarantula queues where door geometry allows.
- [x] Match the AI release forecast to the actual cabin, open doors, occupied seats and exit timing. Protect both ends of a long stream. Keep separate release windows for steerable and conventional parachutes.
- [x] Check high-altitude and conventional landing spread, contact validation, flare and impact survival with large loads. Include a 48-team Mercator and two 50-passenger Tarantulas.
- [x] R422. Re-evaluate the defended approach from faction reports. Retain the ordered destination across a temporary warning and give the original objective to infantry after a diversion. Both automatic squads kept that objective for the first minute of the release test.
- [ ] Keep carrier losses, fuel diversions and abandoned assignments separate. Combat can still destroy an aircraft. Repeat automatic missions with hostile aircraft, long return legs and changing terrain.
- [ ] R423. Finish the 12-team pickup and rearm check using an actively piloted Mercator. The pilotless fixture was disabled during assembly, before the pickup command. Verify a full editor save/reload and passenger mass on return. Repeat on 0.35.2 and a real second client when available.

## Previous pathfinding intake · individual pathfinding

- [ ] R420. The second Reprisal run had two regroup timeouts and two failed returns in 510 simulation seconds. Repeat the approaches at a destroyed chassis and on a road 2.39 m below the walker. Check overlapping terrain and wrecks together. Preserve actual floors and prevent shortcuts through vehicles. The first run with zero timeouts did not establish general reliability.
- [ ] Check convoy spacing and recovery under pressure, jammed boarding lines, collisions at road edges and a disabled carrier during pickup. Count living soldiers returning to their own seats. Check camera-visible walking and squad movement after an alternate delivery.
- [x] Follow with the visual and sound pass. Urban combat remains next. The detailed requests are retained below.

## Priority order and acceptance criteria

1. **AI transport and capacity** · First priority

   - Increase C-75 Mercator capacity above 56 soldiers. Remove the eight-squad selection limit across transports while respecting actual passenger space and cargo restrictions. Check more than eight squads through loadout, save and reload, spawn, deployment, pickup and multiplayer.
   - Improve Mercator airdrop accuracy. Account for speed, altitude, drift and the time each squad takes to reach the exit. Measure each squad's landing distance from its assigned LZ, including the last squad in a full aircraft.
   - Shorten long airborne queues and prevent stalls. Check ground delivery, fast rope, standard parachutes, HALO and HAHO on compatible aircraft. Verify that surviving aircraft keep or resume their orders after combat interrupts an approach.
   - Recheck mechanized assaults, convoy spacing and recovery. Keep infantry ahead during advances, prevent vehicles bunching at exits and verify pickup after combat or capture. Handle lost or abandoned carriers.
   - **Before moving on**, repeat combat and objective missions in Altercation and Reprisal, plus a separate airborne scenario. Follow each squad through regrouping and movement to its objective. Record queue times, landing errors, stuck soldiers, recovery timeouts and any abandoned orders. Retest each fix across scenarios.
2. **Individual soldier pathfinding**

   - Make each soldier check clearance ahead, avoid vehicles, wrecks, buildings, walls, nearby soldiers and uneven terrain, and reroute around blocked paths.
   - Follow the last soldier through narrow gaps, congested roads and boarding queues. Verify everyone clears obstacles without walking through geometry or relying on timeout teleports.
3. **Major visual and sound overhaul · 0.8.31, player and remote review open**

   - Improve soldier and weapon models, grips and equipment fit. Rework walking, combat, boarding and deployment animations.
   - Use realistic recorded sounds for weapons, footsteps, the Grasshopper and drones. Add environmental echoes and improve firing effects.
   - Upgrade emplacement models and animate operators working the controls, aiming and reloading.
4. **Urban combat overhaul · next stage**

   - Give individual soldiers distinct cover positions and improve building entry, occupation, firing positions and exits.
   - Use leaning, crouching and prone firing where the soldier has a clear shot. Improve flanking and coordinated movement through congested streets.

[Detailed backlog and test history](TEMPORARY_ROADMAP.md) · [Full roadmap](ROADMAP.md)

## Earlier convoy checks

1. Drive a convoy into a narrow street. Check the first and last vehicle and watch whether the rear exits share space.
2. Walk a squad past both sides of a parked vehicle and a wreck. Check the last soldier as well as the squad icon.
3. Compare a ground engagement and an aircraft-only engagement. Check F7 and the native INF page on the host.
4. Repeat with a remote player and KAR vehicles. Include the mission name, mod version, host or client and the diagnostics file with reports.

## Historical notes

# 0.7.29 — Window fire and city cover

City occupants can fire through marked apertures and take 40% less native damage while sheltered. Timed transitions and combat-aware building selection remain tracked under R392. See [the patch notes](PATCH_NOTES_0.7.29.md).

# 0.7.28 — Automatic city shelter

Idle squads can enter nearby city scenery without a map order. R392 tracks timed entry and exit, window firing, damage protection and combat-aware choice. See [the patch notes](PATCH_NOTES_0.7.28.md).

# 0.7.15 — Infantry HMG effects

Stock 12.7 mm muzzle, audio and impact assets now apply to infantry HMGs. The native fixture checks the catalogue and a live damaging shot. Ordinary audio balance and remote effects remain open. See the patch notes (historical archive).

# 0.7.14 — Nearby bullet impacts

Controlled native checks cover brief reactions to exposed hostile bullet impacts near infantry, the 12-drone Ibis pallet and drone blast immunity. Ordinary firefights, Ibis sorties, remote co-op and the remaining specialist weapon and effects work are open. See the checkpoint notes (historical archive).

# 0.7.6 — Drone launch speed

Powered drones preserve aircraft velocity during release, accelerate during the booster burn, and slow toward cruise after unfolding.

# 0.7.5 — Combat reactions and fire control

Ground infantry react to confirmed hostile damage, use nearby reachable cover during autonomous movement, and resume their original routes. Native sniper acquisition and finite-weapon target allocation have been corrected.

# 0.7.4 — Airborne planning

F7 Plan Airdrop links squad numbers to saved LZ markers, assigns groups with one map click, and releases the whole assigned plan through the existing aircraft queues.

The user confirmed simultaneous pickup and road routing already work. Proposed next feature is reactive infantry cover (R231), with Hold, map orders and squad cohesion preserved.

# 0.7.3 — Drone vulnerability to air defense

Stock air defenses now lead a moving drone correctly. The drone's damageable hull is centered so missile near misses can register. Drones present a small infrared signature and qualify for native C-RAM engagement.

# 0.7.2 — Drone cruise terrain clearance

Cruising drones scan farther ahead along their actual travel and along the nose during turns. They begin climbing before a ridge and can temporarily slow to clear it. After crossing, they return toward the selected cruise height and speed.

# 0.7.1 — Drone swarm orders

F7 has a Swarm Area tool for multiple selected drones. Scroll to resize the red area, click to send the swarm, and right-click or press Escape to cancel. The host covers reported hostile ground and naval contacts first, gives extra drones to air defenses and durable buildings, and can redirect uncommitted drones to newly reported contacts.

# V7 — Command interface

V7 adds native click-to-move and queued waypoints, native group drone strike and patrol pickers, a responsive F7 map toolbar, roster search, and selection handoff both ways. Host receipts report accepted, partial, and rejected movement and fire orders.

# Current checkpoint 0.6.99

External pod drones clear a path below and away from the launching aircraft before starting independent flight. A blocked launch retains its ammunition. Drone hitboxes continue to receive native weapon damage without applying rigidbody forces to the carrier.

# Current checkpoint 0.6.98

STABO automatically sets the team down when an Ibis or Tarantula lands on clear ground. Lifting off during set-down keeps the team attached for another landing. Escorted pilots are handed over at a friendly base once they reach the ground.

# Current checkpoint 0.6.97

The normal infantry pickup shortcut (7 by default) starts STABO from an Ibis or Tarantula in a steady low hover. Landed pickup still boards personnel. Use the F6 STABO control to set an attached team down.

# Current checkpoint 0.6.96

Drones spot aircraft and ships, accept explicit strikes against visible contacts including friendlies, and share one target across the whole selection. Native hull damage uses colliders covering the fuselage and wings.

# Current checkpoint 0.6.95

Drone kills use native player attribution. The drone points into a turn or dive before its path follows.

# Current checkpoint 0.6.94

Drone strikes now make room for short or poorly aligned runs, finish their descent earlier and require nose and velocity alignment before the final dive.

# Current checkpoint 0.6.93

The aircraft pallet is now a twelve-drone rack with downward gravity release. Powered launchers have stronger visual and audio effects.

# Current checkpoint 0.6.92

The Tarantula accepts a Recon Drone Pallet in the front cargo bay. Release uses the rear ramp after an animated trip through the cabin.

# Current checkpoint 0.6.91

Includes free, one-departure emplacement selections, native emplacement cargo fire, ramp support improvements, specialist Hold defaults, and drone contact retention and approach changes. Check mixed terrain and remote play in an ordinary mission.

# Current checkpoint 0.6.90

R326 and R391 now include native drone map orders, a fly-by waypoint, grouped INF and F7 flight controls, and selection handoff. Check native mouse input and remote play in an ordinary sortie.

# Current checkpoint 0.6.89

The support equipment model pass covers the mortar mount, both mortar round variants, engineer and supply backpacks, and the demolition charge case. See the release receipt for the focused game check.

# Current checkpoint 0.6.88

Equipment visual pass for the howitzer, PIVADS, support cannon, shared field carriage and two motorbike variants. Live-game model captures and the release receipt document the scope.

# Current checkpoint 0.6.87

Selectable flight profiles, longer spotting, AGM-68 blast effects, new mounts and pallet releases, the encyclopedia model, motor sound, and two additional field model updates are in this checkpoint. Ordinary missions and co-op remain tracked.

# Current checkpoint 0.6.86

The recon drone has a revised airframe, animated surfaces, launch effects and sounds, a stateful three-tube pod, and acceleration limits driven by its own controller. Live sound balance and multiplayer presentation remain open.

# Current checkpoint 0.6.85

Recon drones have 65 minutes of endurance. F7 accepts valid patrol points beyond the old 18 km launch radius, and strike reach depends on remaining flight time.

# Current checkpoint 0.6.84

With a single recon drone selected, right-click a reported hostile ground contact in F7 to order a lethal strike. Open-ground patrol and the manual strike picker remain available.

# Current checkpoint 0.6.83

R326 now includes player-directed strikes in F7 alongside visual reconnaissance, thermal spotting, patrol, loiter and native damage. Remaining acceptance covers live co-op, varied targets, saved flights and a dedicated impact effect.

Earlier checkpoints follow.

# Current checkpoint 0.6.82

Recon drones use a native aircraft airframe for enemy detection and hull damage. F7 shows friendly hull health. Existing launch, patrol, loiter and ground spotting are retained.

Next for R326 are live co-op verification of detection and removal, and the remaining player-directed strike role. See [the editable roadmap](ROADMAP_EDITOR.html), [the current work list](TEMPORARY_ROADMAP.md), and the checkpoint notes (historical archive).

Earlier checkpoints follow.

# Current checkpoint 0.6.77

Mixed internal guns and infantry now use measured cabin seating. Pilot signal smoke persists and uses faction-relative color. See PATCH_NOTES_0.6.77.md and RELEASE_STATUS.json.

Earlier checkpoints follow.

# Current checkpoint 0.6.76

The emplacement overhaul adds measured internal and sling loadout modes, a sequential reverse-wheel rollout, physical wheeled movement, and operating positions for native guns and buildable defenses. See PATCH_NOTES_0.6.76.md for controls and RELEASE_STATUS.json for exact results.

Next in the agreed order are STABO extraction (R277) and recon drones (R326). Landmines remain roadmap-only.

Earlier checkpoints follow.
# Current checkpoint 0.6.75

F7 lists friendly emplacements and gives the howitzer its own actions. Construction and crew buttons share the command grid, leaving the map toolbar clear. A new fire mission cancels pending movement. The 23 mm AA gun and PIVADS require two operators, and the howitzer requires three. A second squad can fill vacancies after casualties.

See PATCH_NOTES_0.6.75.md and RELEASE_STATUS.json for the release scope. Ordinary missions and remote crew synchronization remain open. Internal carry, fuller operating poses and sling-load landing checks remain in the existing backlog.

Earlier checkpoints follow.
# Current 0.6.73 — expanded field engineering

New crew-operated12.7mm HMG (600 rounds) and native AT-145 launcher (4 missiles), finite100kg ammunition cache and physical barricade. F7 BUILD lists six recipes with finite materials/timers; Emplacements loadout supports mixed23mm/HMG/AT selections, four total, paid clear pad spawns. Fixed zero combat-role scores suppressing native autonomous field-gun targeting. Anchored structures do not run driving AI; ammo caches cannot refund construction supplies.

Four exact-build native groups pass: field073, field071, workflow072, fob065. Read RELEASE_STATUS.json and PATCH_NOTES_0.6.73.md for scope, controls and limitations. Native HMG bullet damage/AT launch, timed builds/materials/cache/cover/mixed selection, retained AA crew/sling and native-terrain FOB covered. Player/remote/save acceptance and operating animations remain open. Protocol46,23 squad types, five field equipment/structure definitions, bundle0.6.22. Packaged separately; main game not installed.

Earlier entries below are history.

# Current 0.6.72 — field weapons and predictable fire missions

Crewmen now finish their physical operating positions instead of being stopped by HOLD/idle movement budgets. Separate Emplacements loadout page places paid uncrewed guns beside the departure pad. Engineers use BUILD with a construction list and back away after success. Airborne AA shares the native gun model; side exits clear farther outward.

Enemy targets retain their queue/deconfliction. Empty-map point orders replace only the accepted selected unit's prior orders, three shells per team; invalid commands preserve prior orders. Native/F7 input, exact cross placement, owner synchronization and cleanup repaired. Five exact-build offline native groups pass: field071, indirect072, workflow072, cargo070, doors. Read RELEASE_STATUS.json for hashes and scope. Normal-player/remote/save acceptance and custom operating poses remain open. Protocol45, 23 squad types, authored bundle0.6.22. Packaged separately, not installed. See PATCH_NOTES_0.6.72.md and FEATURE_PROGRAM.md.

Earlier entries below are history.

# Current0.6.71 — first field-emplacement checkpoint

Engineer-built native23mm field gun, separate3-person Crewman Team, finite200-round ammunition/rearm and native sling hook. F7 BUILD23mm/MAN WEAPON/LEAVE WEAPON;120supplies/20seconds. Protocol44,23squad types plus separate weapon. Native source model/decorative operator presentation and ordinary/remote/save association remain partial. Consult final RELEASE_STATUS.json for exact results; do not infer completion from compilation. Includes70cargo/69airframe repairs. No normal-game install. FEATURE_PROGRAM.md records emplacements -> STABO -> drones; old notes retained. Earlier entries below are history.

# Current 0.6.70 — safe empty cargo selection

Empty cargo no longer automatically selects a missile station. Recognize cargo after its last native mount index, keep remaining cargo usable while held, and observe local Rewired release before native controls dispatch. Cargo070 reproduces the old IRM-S1 handoff and checks the corrected state/input boundary; workflow050 retains core deployment coverage. Read final RELEASE_STATUS.json for exact hashes/results. Hardware and remote acceptance remain separate. Includes 0.6.69 cockpit payload correction. R325 updated; all 372 roadmap IDs/notes preserved. Packaged, not installed. Earlier entries below are history.

# Current0.6.69

R372 Tarantula dense-load cockpit repair delivered; exact native dynamic aircraft/mass/transport checks pass. Collect ordinary dense-flight/remote feedback before broadening. Prior IF/cannon/FOB features retained; editable detail in TEMPORARY_ROADMAP.md.

# Current0.6.68

R371 indirect-fire request implemented with final native indirect068/artillery068 receipts. Native map/F7 controls,marker cleanup and cannon corrections delivered. Next collect actual cockpit/terrain/moving target/remote and30km feedback; BulletSim fallback and casualty-heavy queue transitions need acceptance. Canonical details in TEMPORARY_ROADMAP.md.

# Current0.6.67 — warning overlay

Mod notifications use a separate non-blocking canvas above F7. DLL-only update; keep bundle/settings. See PATCH_NOTES_0.6.67.md and RELEASE_STATUS.json.

Earlier entries below are history.

# Current checkpoint0.6.66

120mm artillery range30km implemented; native focused profile/solver/retained firing check passes. Full-distance live impacts/ordinary combat remain to qualify. Editable TEMPORARY_ROADMAP.md retains all requests.

# Current checkpoint0.6.65

Corrected missing terrain-height resolution in actual F7 FOB placement. Focused native map-input/build result in RELEASE_STATUS.json. Engineer transport/artillery retained. Ordinary terrain/remote/FOB save-reload and wider engineering remain separately tracked in TEMPORARY_ROADMAP.md.

# Current checkpoint0.6.64

Engineer transport state failure fixed; focused native acceptance recorded in RELEASE_STATUS.json. Retains0.6.63 artillery. Get ordinary engineer transport/terrain feedback before wider engineering expansion; canonical remaining work in TEMPORARY_ROADMAP.md.

# Current short-term checkpoint —0.6.63

Artillery shell correction delivered; see PATCH_NOTES_0.6.63.md. Next: fix the confirmed engineer disembarkation failure before further engineering expansion. Canonical editable detail: ROADMAP_DATA.json / TEMPORARY_ROADMAP.md. No performance work.

# Current0.6.62 — support teams and engineer FOBs

Five appended support types:6-airborne/4-ground supply,6-airborne/8-ground120mm gun with25 rounds,12 engineers with480 materials. Native finite rearm/container integration, shared mortar artillery/AT trajectories and contextual F7 FOB construction (240 supplies/25s) are implemented. F7 neutral coloring, concurrent boarding and much stronger SAR smoke retained. Exact final native results/hashes in RELEASE_STATUS.json; ordinary combat, airborne, terrain, persistence and remote acceptance remain separate. Protocol42/22 types/bundle0.6.22. Prior17 identities/prices/settings preserved. No player install. See current patch notes and editable roadmap; larger engineer structures/repair stay planned. Performance deferred; user accepts airdrop lag fixed.

Earlier entries below are history.

# Current0.6.61 — map ownership, concurrent boarding and SAR smoke

F7 unowned buildings use neutral coloring. Ramp admission/right-of-way and passenger contact isolation improve multi-squad boarding. Two-squad Ibis/four-squad Tarantula native checks and map037 pass; smoke visual readability awaits player acceptance. No performance work: user confirms airdrop preparation lag fixed. Next R302/R303/R280 feature scope is detailed in the roadmap. See PATCH_NOTES_0.6.61.md/RELEASE_STATUS.json. Existing17 IDs/protocol41/bundle0.6.22 preserved. Packaged separately; no player install.

Earlier entries below are history.

# Current0.6.60 — performance checkpoint

Cached native field access with compatible fallbacks. Player confirms VSync off resolves empty-flight choppiness; no graphics setting was changed by the mod. One actual Broomstick101-squad/504-member comparison improves mean27.1→22.8ms but notp99; long hitches remain. Exact native checks are recorded in RELEASE_STATUS.json. Protocol41/bundle0.6.22/17 types unchanged. Packaged separately; installed0.6.59 is retained. Read PATCH_NOTES_0.6.60.md and PERFORMANCE_INVESTIGATION_0.6.60.md. R294 stays partial;368 original IDs and all notes retained.

Earlier entries below are history.

# Current0.6.59 — performance stage1

Idle carrier/collection/logging cleanup and expanded calibrated frame traces. Choppiness root cause remains open; real free-flight capture is next. See PATCH_NOTES_0.6.59.md, PERFORMANCE_INVESTIGATION_0.6.59.md and RELEASE_STATUS.json. Owned performance runs via Tools/Run-Performance059.ps1 baseline/candidate; final motor058 checks fresh/recovered carrier mass restoration and workflow050 checks UI/deployment/markers. No player install or graphics/fps/vsync changes.

# Current0.6.58

Motorbike Assault Squad(6) and Ibis Assault Team(4),100km/h. See PATCH_NOTES_0.6.58.md. Current smoke check: motor058 only via Tools/Run-Focused015.ps1. Package --checkpoint motor058 after exact receipt passes. Other suites below are history, not all rerun. No player installation.

# Current checkpoint0.6.57

Motorbike Infantry (six) plus long charge approaches and low-hover AUTO fast-rope priority. Read PATCH_NOTES_0.6.57.md, DEVELOPER_HANDOFF_0.6.57.md and RELEASE_STATUS.json. Protocol41; all peers need matching release. Motor057 is the new native test. Tests from older binaries remain historical. No player installation.

# 0.6.54 — current behavior

Native-map marking now selects HAHO automatically; explicit HALO override remains. F7 starts in advanced mode. F6 already defaults advanced, preserving saved preferences. See PATCH_NOTES_0.6.54.md and exact RELEASE_STATUS.json. This supersedes conflicting older native-map HALO text below. No normal-game install.

# Current checkpoint 0.6.53

Native-map replacement/shortcut deletion implemented as R365; native controlled evidence in RELEASE_STATUS.json, player acceptance pending. See editable TEMPORARY_ROADMAP.md and canonical ROADMAP_DATA.json. Earlier accepted defaults and sorted cargo retained.

# Short-term roadmap -0.6.52

Implemented agreed15November defaults/price table (R323) and grouped cargo list (R364). New-install values, preserved saved settings, explicit backed-up adoption/restart. Five final exact native groups pass, including79 config assertions,15 live teams/inventories/rearm/price parity, actual cargo callbacks and physical35m rope insertion at30m. Native evidence/player/remote/FPS acceptance remain separate. No player installation.

Next work should be a genuinely missing capability chosen with the user, such as crewmen/emplacements or specialist extraction, rather than another unrequested pass over finished systems. Field balance/UI/dense-load feedback can guide fixes when supplied.

The master retains364 stable IDs and all previous user_notes. TEMPORARY_ROADMAP.md is the current120-row selected inventory and preserved editable inbox. Full accepted values in BALANCE_DECISIONS_2026-11-15.json. Earlier unapproved0.6.51 draft notes below are superseded history.

# Current priority: discuss defaults and balance first

0.6.51 is an unapproved draft. The user wants to agree values in this chat before implementation, then make those values defaults for NEW installs while retaining existing saved settings. R323 is partial, not complete. See BALANCE_DISCUSSION.md and DRAFT_STATUS_0.6.51.md. No installation. Earlier claims below are draft history superseded by this clarification.

# Short-term roadmap -0.6.51 combat balance

R323 now has a complete first playable profile across the existing15 approved teams: real ammo/magazines/ranges, separate ground/airborne support budgets, role-based infantry/cargo costs, actual equipment information and safe new-install/legacy opt-in defaults. Final native recommended, legacy and retained workflow checks pass. Battlefield cost tuning and player/remote acceptance remain separate.

The user explicitly considers the preceding deployment/editor/LZ/fire/charge/aircraft set finished. Preserve it; do not repeatedly select it as new work. R218 basic dynamic shared door assignment also already exists; its stale Not started label was corrected to partial for the wider obstruction-replan scope.

Next substantial missing capability can be R216 crewmen/manned emplacements or R277 specialist STABO extraction; Fulton/EXINT, engineering/FOBs/supply and the aircraft drone pylon remain detailed in the master. Map-feel changes await user specifics. Keep performance/remote qualification separate from feature delivery.

All363 master IDs and user_notes preserved. TEMPORARY_ROADMAP.md is the current119-row selected view and editable inbox. Older plans below are history.

# Short-term roadmap - 0.6.50 deployment workflow

Latest user rules supersede earlier defaults: parachute-equipped units can release at any height; an aircraft marked LZ defaults compatible paratroopers to HALO. HAHO remains explicit. Implemented this checkpoint: common native/AUTO deployment selection, native dispatch Fire isolation while cargo stays repeatable, native-map Ctrl+L/marker/cleanup, individual round parachutes for authored airborne editor units and waypoint HAHO for compatible teams, best-effort charge withdrawal and primary aircraft-gun opportunity. Exact native scopes/hashes are in RELEASE_STATUS.json; ordinary/player/remote acceptance remains.

Next useful work after feedback: hardware/mixed-cargo Fire behavior and native-map/editor workflow, existing R323 squad/loadout/default overhaul, then unresolved F7/launcher/transport/airborne/navigation and empty-mission frame pacing with exact reproductions. STABO/Fulton/EXINT, engineering FOB/crew/supply and aircraft drones remain detailed in the master; they have not been silently dropped. Dedicated SAR and0.6.49 mortar correction already exist and are retained.

The master has363 stable IDs including two new explicit workflow/editor items. TEMPORARY_ROADMAP.md shows119 recent rows and an editable preserved notes inbox. No live Sticky Notes capture is claimed this session. Previous checkpoint plans below are history.

# Short-term roadmap —0.6.49 mortar impact patch

14 November2026. Exact Radar Station ground-point self-obstruction reproduced and corrected. Focused native mortar049 passes: named and point station damage, exactly three point shells/stop, intervening terrain/same-name unit/friendly rejection. SAR0.6.48 preserved. No player installation. Wider acceptance remains open.

Try the reported radar mission first. Continue R323 roster/loadout/cost/default work and unresolved real transport/navigation/airborne/performance requests after checkpoint feedback. Full details/inbox remain in TEMPORARY_ROADMAP.md.

Previous checkpoint plans below are historical.

# Short-term roadmap — 0.6.48 SAR checkpoint

14 November 2026. R276 is now implemented: three-person SAR, per-team active/normal and field/base handover controls, native player rescue credit and protocol40 state. SAR, HOLD and Ibis side-door rescue native fixtures pass on the exact final DLL; scope is in RELEASE_STATUS.json. No player installation performed.

## Try this new feature

Load Search and Rescue Team, deploy near a friendly grounded pilot, select it in F7, keep RESCUE ACTIVE and choose HANDOVER AT BASE or IN FIELD. Field mode completes near the pilot; base mode requires actual boarding and explicit friendly-base drop-off. Special Forces can choose the same mode. HOLD stops automatic rescue. F1 / CSAR sets new-team defaults.

## Next

1. Ordinary player/remote SAR and existing transport/F7/launcher acceptance; do not automatically rebuild working features.
2. R323 squad/weapon/loadout/cost/default overhaul, with mortar/RPG/AT reliability and balance.
3. Remaining airborne guidance/cohesion, queues/animations, road traversal and global stutter as separate bounded investigations.
4. STABO/Fulton/EXINT, engineering/FOBs, supply/crew and drone features remain queued.

The detailed current inventory and preserved note inbox are in TEMPORARY_ROADMAP.md. Older planning below is history, retained to avoid losing requested work.

# Previous roadmap review — 14 November 2026

Latest candidate: **0.6.47, compiled only**. Last recorded installed DLL: **0.6.46**, verified 13 November. This roadmap review changed documentation only; it did not install or test the game.

## Current blockers and recommended next checkpoint

1. **F7 first-open corruption — R360/R305/R221.** Identify the actual exception/state failure and confirm readable map, lists, selection and commands. The 0.6.47 safeguards are candidate changes, not confirmed resolution.
2. **Oversized held launcher — R359.** Identify the actual model across affected squads; inspect raised/slung scale, mesh and attachment. The newer screenshot is not proven to be L-ATGM.
3. **Pilot side-door pickup — R222/R217/R240/R244.** Confirm final approach, stairs, seating, multiple rescued pilots and explicit base handover. Preserve allowed-door settings and native cargo identity.
4. **Loaded aircraft and boarding — R361/R189/R190/R253.** Verify dense, parallel, different-angle arrivals, nearest allowed entrances, safe doorstep spacing and cabin physics. There is no established hard two-squad boarding cap.

## Continue existing gameplay work

- **Navigation — R049–R056/R311/R322.** Real faction objectives and native roads, direct-route cost comparison, editor/player orders, HOLD and obstruction recovery. A road comparison fixture is not proof all real navigation is fixed.
- **Deployment and regrouping — R023/R150/R175/R176/R236/R238/R267.** Ramp-end jumping, turn/leg poses, ready state, aisle queues, rope admission/cadence, tall roofs and smooth formation transitions. Keep ramp/left/right/sides/all choices across unload, airdrop, rope and pickup (R217), with mixed-cargo restrictions (R219).
- **Mortars and launchers — R228/R317/R345/R346/R352.** Both automatic and chosen targets, three-shell point salvos, feasible charge/arc, rearming on uneven ground, native projectile behavior and L-ATGM/RPG impacts. Existing FCS code is not a roof-hit guarantee.
- **Frame pacing — R294/R255/R256/R340.** The repeating hitch also occurs without squads. Match full-mod empty-mission traces before attribution; keep 103-squad idle budgets and pre-first-jumper lag separate.
- **Airborne guidance — R292/R296/R297/R336/R338/R342.** Queue completion, variable descent, visible maneuvers, separated terrain-aware touchdowns, cohesive landing and stable grounded poses. Preserve over-water HALO/HAHO, automatic HAHO, optional half-ammo ordinary parachutes and copied release plans.
- **Visuals and combat — R019/R184/R262/R263/R295.** Continue weapon grips, reloads/recoil, mortar crew/bipod, native-model feasibility and real native bullet/aircraft damage. Primary reload code already exists; all weapon types are not finished.
- **Map completion — R343/R344/R347–R358.** Preserve live allegiance refresh, independent selection, zoom-scaled icons/text/headings, LZ cleanup, group assignments, fire controls and menu input gating. R350 map-feel changes await the user's description.

## Requested feature work after the reliability checkpoint

- **R323:** squad roles, weapons, capabilities, ammo, prices and new-player defaults, with existing-settings migration.
- **R319/R283:** broader Special Forces capability and multi-team coordination work. R276 dedicated SAR/field mode implemented in0.6.48; ordinary/remote acceptance remains.
- **R277–R280:** STABO, Fulton, EXINT and engineering/constructible FOBs; substantial features retained for later planning.
- **R302/R303/R326:** supply/cargo replenishment teams, airborne AT cannon support and the three-tube reconnaissance/attack drone pylon.
- **R328:** P220 airborne payload adapter is partial; full physical capsule and cabin representation remain unfinished.

These are existing requests, not new features added during this audit. The recommended order is not a new implementation authorization.

## Detailed inventory and your notes

- [Current detailed temporary roadmap](TEMPORARY_ROADMAP.md): selected current requests, exact evidence, open work and preserved editable inbox.
- [Master roadmap](ROADMAP.md) and [editor](ROADMAP_EDITOR.html): all 361 stable IDs. Export editor changes for merging; browser edits alone do not save project files.
- Historical audit report (ROADMAP_AUDIT_2026-11-14.md, archived separately): stale text, restored visibility, historical preservation and limits.

Older releases, the supplied roadmap and raw Sticky Notes remain historical records. Do not treat their old statuses as current.


## Previous checkpoint · 0.8.28 · Transport still in progress

[Patch notes](PATCH_NOTES_0.8.28.md) · [Test record and outstanding work](TRANSPORT_TESTS_0.8.28.md)

- [x] Raise the Mercator default from 56 to 96. Check 96 distinct physical seats and a 48-team manifest in the game's serializer. Verify 12 eight-person squads exit and regroup in an authored mission.
- [x] Replace the default eight-squad cap with capacity-based slots on ordinary transport aircraft. Keep room for native options. Preserve mixed cargo restrictions.
- [x] Match the rear-ramp release estimate to seat travel, staggered pairs and flight speed. Pre-open and measure the actual ramp. Budget for early and late steerable jumpers.
- [x] Split mixed jump types. Confirm a HAHO group and conventional passengers can use separate release windows on one pass.
- [x] Wait for stable ground contact. Retry squads reseated by a bounce and check for retained passengers before reporting success.
- [x] Verify the fixed-wing and helicopter pilot state handoffs in the interruption check. Preserve the original point during combat and restart the release wait after another warning.
- [ ] Reduce full-deck standard drop spread further. The user chose faster parallel exits over additional passes. Keep the time cost visible and preserve the player's choice of standard parachutes.
- [ ] Repeat combat runs with different mission seeds and several simultaneous aircraft. Track actual carrier losses separately from abandoned or cancelled orders. Follow surviving squads to their objectives.
- [ ] Verify manual selection, editor save and reopen, rearm and pickup above eight squads and verify carrier weight changes. Test an actual remote client with matching settings. Repeat on the 0.35.2 game build referenced in the supplied compatibility archive.
- [ ] Investigate eight regroup and two boarding timeouts in the 56-carrier Reprisal run. Log lost transport, separation, blocked path and boarding reservation expiry as distinct reasons. Recheck the two close approaches under 5 m. Keep infantry ahead on the move.
- [ ] In Altercation, track altitude, vertical speed and aircraft damage through each combat handoff. Separate a destroyed aircraft from one that still holds a valid assignment at the test deadline. Reassess the cost of a return pass after repeated warnings. Compare the current approach and alternate routes against the same fresh threat reports. The diagnostic flight recorded a steep descent during native evasion before a loss of 16 aircraft parts.
