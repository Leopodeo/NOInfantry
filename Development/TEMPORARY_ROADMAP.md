[Current controls release and outstanding tests](SHORT_TERM_ROADMAP.md) · [Editable roadmap](ROADMAP_EDITOR.html)

> Archived planning notes for 0.8.27. Use the [current short-term roadmap](SHORT_TERM_ROADMAP.md) and [full tracker](ROADMAP.md) for recent progress.

# Temporary roadmap — 0.8.27 / 2026-12-19

Start from the 0.8.27 CargoStability playtest source. Keep AI transport first until its remaining failures are fixed and repeatable mission tests demonstrate the full trip. Record the build, mission, observed results and unresolved failures after each run.

## Development order

1. **AI transport and capacity** · First priority

   - Increase C-75 Mercator capacity above 56 soldiers. Remove the eight-squad selection limit across transports while respecting actual passenger space and cargo restrictions. Check more than eight squads through loadout, save and reload, spawn, deployment, pickup and multiplayer.
   - Improve Mercator airdrop accuracy. Account for speed, altitude, drift and the time each squad takes to reach the exit. Measure each squad's landing distance from its assigned LZ, including the last squad in a full aircraft.
   - Shorten long airborne queues and prevent stalls. Check ground delivery, fast rope, standard parachutes, HALO and HAHO on compatible aircraft. Verify that surviving aircraft keep or resume their orders after combat interrupts an approach.
   - Recheck mechanized assaults, convoy spacing and recovery. Keep infantry ahead during advances, prevent vehicles bunching at exits and verify pickup after combat or capture. Handle lost or abandoned carriers.
   - **Before moving on**, repeat combat and objective missions in Altercation and Reprisal, plus a separate airborne scenario. Follow each squad through regrouping and movement to its objective. Record queue times, landing errors, stuck soldiers, recovery timeouts and any abandoned orders. Retest each fix across scenarios.
2. **Individual soldier pathfinding**

   - Make each soldier check clearance ahead, avoid vehicles, wrecks, buildings, walls, nearby soldiers and uneven terrain, and reroute around blocked paths.
   - Follow the last soldier through narrow gaps, congested roads and boarding queues. Verify everyone clears obstacles without walking through geometry or relying on timeout teleports.
3. **Major visual and sound overhaul**

   - Improve soldier and weapon models, grips and equipment fit. Rework walking, combat, boarding and deployment animations.
   - Use realistic recorded sounds for weapons, footsteps, the Grasshopper and drones. Add environmental echoes and improve firing effects.
   - Upgrade emplacement models and animate operators working the controls, aiming and reloading.
4. **Urban combat overhaul**

   - Give individual soldiers distinct cover positions and improve building entry, occupation, firing positions and exits.
   - Use leaning, crouching and prone firing where the soldier has a clear shot. Improve flanking and coordinated movement through congested streets.

### Other retained requests

- Use the next convoy reports to prioritize remaining R413 and R420 failures.
- Review proposed Squad SOS, Squad Cam and Field Workshop work in R414 through R416.
- R211: Verify the full Ibis body in ordinary transport and combat. Refine shoulder, knee and glove deformation from player observations.
- Check small-arms tracer visibility and combat reactions in ordinary firefights. Continue specialist weapon and effects work from the observed gaps.
- Validate R326 detection, direct strikes and cleanup in live co-op, and verify moving or partially obstructed contacts.
- Preserve all remaining balance, persistence and gameplay requests.

## Previous results

**0.8.16 · Cold Front** — The packaged DLL starts on 0.35 with the original infantry visual bundle. Two Ibis sorties delivered 26/26 troops using standard airdrop and ground unload. Repeat with live multiplayer, optional packs and the new map. [Results](PATCH_NOTES_0.8.16.md)

**0.8.15 · AI aircraft** — Both Automatic deliveries in the local Altercation mission succeeded. Sixteen soldiers reached the ground about 2 km from the two markers. Check the subsequent walk, exact editor methods and co-op. Investigate airborne queues lasting 18–29 seconds, and repeat long-distance flights with more aircraft. Reprisal included one Automatic carrier loss before delivery. The longer observation delivered all 14 soldiers on another run. Record the difference between aircraft loss and an AI order ending. [Results](PATCH_NOTES_0.8.15.md)

**0.8.14 · Previous checkpoint** — The noncombat test delivered four squads. Neither Automatic transport unloaded in Altercation. [Earlier results](PATCH_NOTES_0.8.14.md)

**0.8.13 · vehicle test results** — The two offline runs completed 61 dismounts and 12 pickups without a blocked route or a boarding or regroup timeout. Check the 18.67-second first brake to door interval for Altercation carrier 213, and the three close Reprisal samples. Repeat in live co-op and KAR. [Measured results](PATCH_NOTES_0.8.13.md)

**0.8.12 follow-up · automatic pickup** — In the final offline Altercation run, carriers 213 and 214 reached 4/9 and 8/9 through the hatch. The remaining lead walkers stalled 11.24 m and 16.40 m from the step. Offline checks now record the blocked walker and nearby colliders. Repeat with near and distant cameras. Retest real wrecks, curved roads and sloped ramp approaches. Keep the 32-second abort until partial passenger recovery has a verified alternative.


This is the current short-term inventory, rendered from **ROADMAP_DATA.json**. The master retains all 420 IDs, prior user notes and longer-term requests. This view includes 189 rows from the recent prompts and supplied roadmap. Repeated/overlapping requests are identified in their details; these are not 189 distinct new features.

## Current status

- Implemented and tested (recorded scope): **42**
- Implemented; awaiting in-game acceptance: **79**
- Partially implemented: **55**
- Not started: **13**
- Blocked acceptance: **0**

“Tested” refers only to each row's recorded evidence. Controlled host fixtures, ordinary player acceptance, remote multiplayer and performance are separate. Earlier-version statements inside row details are history; read the latest dated evidence and current status.

## Earlier vehicle checkpoint

0.8.13 adds terrain and vehicle overlap recovery, validated route reuse and diagonal ramp checks. 0.8.12 adds individual regroup timers and lets lagging soldiers finish walking in after a march. The 0.8.11 convoy, ramp and obstacle updates are included.

Protocol 76 and existing audio and 0.6.27 visual assets remain compatible.

## Transport verification

Test a full Mercator and a smaller transport under fire. Compare first and last exits, landing accuracy, interrupted approaches and arrival at the objective.

1. Repeat Altercation past live vehicles and real wrecks. Track member blocks, boarding timeouts and regroup relocations.
2. Check Reprisal spacing, recovery after a carrier loss and independent rear exits.
3. Verify host and client orders, recovery, and passenger visibility in co-op.
4. Check KAR separately and revisit the Maris mixed-cover case.

## Add your notes

Edit this inbox directly; the renderer preserves it. For tracked rows use ROADMAP_EDITOR.html, export JSON and merge into ROADMAP_DATA.json. Browser edits alone do not update project files. Current view membership and planning text are in TEMPORARY_ROADMAP_SELECTION.json. Historical snapshots are preserved separately.

<!-- TEMP_INBOX_START -->
| Your next request | Desired behavior / evidence | Priority |
|---|---|---|
| Add notes here | | |
<!-- TEMP_INBOX_END -->

## Open and partial work

### R414 — Squad SOS: dynamic pickup and resupply requests

**Not started · P1**

Start with friendly pickup requests: a stranded squad radios for help and gets a temporary map marker. Allow the player to accept or ignore it. Resolve only when the squad actually boards; clear expired or invalid requests with no stale marker. Reuse existing pickup and boarding behavior. Add low-ammo supply requests as a follow-up, resolving on delivery. Prevent duplicate requests and let mission authors disable them.

### R415 — Squad Cam: soldier-height view from F7

**Not started · P1**

Open a soldier-height spectator view from a selected friendly squad in F7. Cycle through living soldiers and return to the previous aircraft or spectator view with one action. Reuse native following where practical; handle losing a tracked member, boarding, building shelter and a mission restart without leaving the camera stuck. Keep flight controls unaffected, and respect faction visibility in multiplayer.

### R416 — Field Workshop: fly-in vehicle recovery

**Not started · P1**

Deliver engineers and a repair crate by aircraft to recover a disabled friendly ground vehicle in the field. Start with one supported vehicle type and a timed repair that consumes parts once and returns the same vehicle to drivable condition. Give clear progress and completion feedback. A subsequent lift can bring parts for another recovery or bring more personnel instead. Verify cargo delivery, interruption, supply consumption, and whether the native disabled state can be reversed; exclude destroyed wrecks unless separately supported.

### R395 — Urban firefights with individual cover and building roles

**Partially implemented · P1**

Build on R392 and R394. In city firefights, let soldiers in the same squad reserve different nearby positions based on obstruction, combat exposure and available firing angles. Some can take cover at corners or wrecks while others use supported building positions. Keep squad cohesion, native targeting and explicit orders. Test varied street layouts and check that movement and poses look good from spectator view.

0.7.41: Individual cover reservations and mixed indoor/outdoor shelter implemented. Full urban missions and interactions across multiple squads remain to validate.

### R396 — Individual spacing and obstacle awareness in tight spaces

**Partially implemented · P1**

Extend the existing movement probes with better awareness of nearby soldiers, vehicle hulls and wrecks, small scenery, building walls, tight gaps and uneven terrain. Make soldiers yield or walk around obstructions without crowding, clipping, jitter or teleporting. Use bounded local checks and preserve native movement orders and cover recovery.

0.7.41: Adds same-squad movement clearance in tight cover, alongside existing terrain, collider and obstacle checks. Cross-squad congestion and larger missions remain open.

### R397 — Cover-height stance and corner leaning

**Partially implemented · P1**

Choose standing, crouching or prone per soldier using nearby cover height and usable fire lanes. Example target appearance: a rifleman crouches at a wreck edge, leans to fire, then pulls back while teammates use other cover or a building. Match the rendered pose, hitbox, hands and native muzzle. Check body and muzzle clearance and restore stance on movement or a change of weapon. Existing suppression-driven prone is a foundation.

0.7.41: Uses a lowered collision capsule and gun while in cover. A lateral peek requires a clear shoulder-to-muzzle and target line. Explicit movement restores normal posture. Co-op and varied props remain to validate.

### R399 — Soldier and weapon model overhaul

**Partially implemented · P1**

Improve all relevant mod models, with soldier bodies, head and helmet fit, role silhouettes, gear and weapon models first. Correct hand grip, shoulder fit and muzzle placement through standing, crouching, prone, leaning and reload animations. Check silhouettes and weapon alignment in-game from several angles, with shared rig and attachment changes reused across squads.

0.7.41: Five Blender rigs and four carried launchers exported. Updated held-gun details and Ibis equipment overlays use bundle 0.6.27. Remaining non-infantry model passes and ordinary visual acceptance are open.

### R394 — Combat reactions, prone and squad flanking

**Partially implemented · P1**

Native hostile hits drive prone posture, lower hitbox and muzzle, and retain HOLD. A split flank moved around a reported threat while its covering element held, then regrouped and kept its waypoint. Infantry under pressure took cover in stock city scenery and left on an explicit movement order. An observed armored vehicle triggered a detour for a squad without suitable weapons, and an even rifle matchup kept its original route. Existing cover, sniper and native window firing passed. Cross-squad tactics, authored building interiors and live co-op acceptance are open.

0.7.35 expands searches for solid cover and eligible city shelter to 100 m. Longer approaches use infantry ground movement and remain interruptible by player orders.

0.7.39: Infantry can stop advancing on nearby confirmed turret contact and resume its objective after the engagement. Explicit movement orders retain control.

### R393 — Mission-editor transport landing zones

**Partially implemented · P1**

Set LZ opens the native map for middle-click placement. Each supported transport saves its LZ and deployment mode. Options are Automatic, ground deploy, hot drop, fast rope, standard parachute, HALO, and HAHO where supported. The AI uses authored insertions. Native editor fixture and player airdrop regression passed. Hardware mouse input and full authored mission playback await in-game acceptance.

0.7.33 raises helicopter HAHO to a configurable 3,000 m above LZ. Native Ibis climbed to a HAHO release at 2983.3 m above the LZ, cleared its payload and resumed native flight. Ground unload, fast rope and Chimera drop also passed.

0.7.39: HAHO release planning weighs climb time, travel time and early release away from the LZ.

### R104 — Support all existing APCs rather than create a new APC

**Partially implemented · P1**

0.7.30 supports the six AFV6, AFV8 and Linebreaker APC/IFV variants with stock native vehicles. MSV MRAP is described as a personnel carrier and needs a verified troop compartment profile.

0.7.36 adds default capacity-matched passengers on the common host spawn path used by depots and mission vehicles.

0.8.4 (14 December 2026). See RELEASE_STATUS.json for controlled mission evidence. Live multiplayer and KAR remain open.

### R106 — Verify per-vehicle capacity and actual exit anchors

**Partially implemented · P1**

0.7.30 inspects stock hulls and uses native manpower minus three chassis crew (nine APC, six IFV). All six hulls passed a rear-exit fixture. Actual animated hatch components were absent and uneven surfaces need ordinary play.

0.7.37 aligns animated rear hatches to the common hull sill and gates initial egress on the visual opening time.

0.7.38 derives rear hatch mounting from the collision mesh and uses the original painted hull when closed.

0.8.4 (14 December 2026). See RELEASE_STATUS.json for controlled mission evidence. Live multiplayer and KAR remain open.

### R107 — Reuse animated dismount and passenger manifest modules

**Partially implemented · P1**

0.7.30 reuses the squad manifest, walking pose and exit sequence. It adds a queued rear boarding path and keeps passengers concealed. Native rear hatches are static and still need visual integration.

0.7.37 hides embarked markers on both maps and adds rear hatch presentation for boarding/dismount.

0.7.38 reserves separate exit lanes for nearby carriers before egress.

0.8.4 (14 December 2026). See RELEASE_STATUS.json for controlled mission evidence. Live multiplayer and KAR remain open.

### R110 — APC stays as fire support; survivors regroup/reboard/redeploy

**Partially implemented · P1**

0.7.30 passed the boarding, riding, dismount and survivor reboarding cycle with the original identity, casualties and ammunition. Stock carrier targeting remains in place. Combined fire support, varied terrain and remote co-op need ordinary acceptance.

0.7.36 sends dismounted infantry toward the carrier's objective and uses the carrier's native hold/resume behavior to keep it close enough to support its infantry.

0.7.38 adds native route-preserving convoy pacing and automatic survivor reboarding after combat or objective completion.

0.7.39: Capture-site ownership and persistent boarding approaches now support automatic recovery at a distance after the objective.

0.8.4 (14 December 2026). See RELEASE_STATUS.json for controlled mission evidence. Live multiplayer and KAR remain open.

### R111 — Native map orders and safe editor/save/network integration

**Partially implemented · P1**

0.7.30 implements native right-click boarding, INF/F7 controls, optional mission JSON and host-authorized messages with protocol 68. Faction isolation, native spawn, automatic order handoff and packet round trips passed in a controlled host. Live co-op remains open.

0.8.4 (14 December 2026). See RELEASE_STATUS.json for controlled mission evidence. Live multiplayer and KAR remain open.

### R392 — Automatic squad occupation of city buildings

**Partially implemented · P1**

User requests autonomous entry when stationary near a city building, explicitly excluding factories and vehicle depots. 0.7.28 prototype occupies supported stock city scenery, reserves one squad per scenery object, reports the state in F7 and returns survivors outside after a move order, pickup, or loss of the building. Stationary entry, move and destruction exits, reservation reuse, factory and depot exclusions, and packet positions passed in the controlled native host. 0.7.29 adds up to three marked firing apertures to a suitable occupied street-facing façade. The controlled native fixture confirms fire origin, ammo consumption, hostile damage, obstacle screening and Hold Fire. Occupants take 40% less native piercing, blast, fire and impact damage. The fixture measured 13.2 HP indoors versus 22 HP after exit. Timed transitions, match-up with painted scenery windows, and combat-aware building selection remain open. Ordinary missions, occupied pickup and live co-op remain open.

0.7.34 adds threat-triggered shelter choice and walking up to the facade while the objective is paused. Stock scenery uses the existing shelter slots and firing positions. Authored entries and interiors remain follow-up work.

0.7.35 expands searches for solid cover and eligible city shelter to 100 m. Longer approaches use infantry ground movement and remain interruptible by player orders.

0.7.37 discovers nearby civilian collision geometry by proximity and supports idle approaches with objective-following off. Facade slots use exterior ground height and remain under the same building shell.

0.7.39: Sheltered friendly map markers show a house badge at the actual shelter position. Spectating uses the living members' centroid.

### R379 — Safe operator recall including aircraft

**Partially implemented · P1**

Walk back within20m; instantly rejoin if farther, including exact reserved aircraft seat/passenger state; no duplicates/overcapacity; handle deaths/destroyed parent/unavailable seats.

0.6.74 checkpoint: 0.6.74 native host passes distant recall into original ground squad and reserved seat of an embarked parent, with no duplicate member. Nearby return walks toward original slot. Blocked return paths, unavailable seats, casualties/destroyed-parent and remote edge cases need further acceptance.

0.6.76 retains original membership and rear-hatch approach and recall for the engineer-built defenses. Transport seat restoration remains in the previous host evidence. Remote, unavailable-seat and destroyed-parent edges remain open.

### R389 — Engineer landmine construction roadmap only

**Not started · Future**

Future individual mines/minefields; DO NOT IMPLEMENT in this overhaul.

0.6.74 checkpoint: Roadmap only by explicit instruction: engineer minefields/individual mines. Do not implement yet.

### R390 — Portable infantry landmines roadmap only

**Not started · Future**

Future squad-carried/deployed landmines; DO NOT IMPLEMENT in this overhaul.

0.6.74 checkpoint: Roadmap only by explicit instruction: portable infantry landmines. Do not implement yet.

### R208 — Sling-loaded infantry-manned weapon emplacements

**Partially implemented · P2**

0.6.73 expands mixed pad selection/native sling weapons to23mm AA,HMG and AT145, distinct prices/hashes/finite ammunition; old AA config migrates, max4total. Exact field073 mixed UI/host/cost/placement and field071 native hook pass. Additional artillery/recoilless/other variants, normal flight/remote/persistence remain partial.

Previous scope/history:
0.6.72: separate Emplacements cargo page saves 0–4 native23mm guns per aircraft; real player+Hangar departure places guns at clear supported sites beside pad, outside aircraft, $180000 each only after successful spawn. Native sling hook retains/lifts/releases actual dynamic gun and finite ammo. Exact workflow072/field071 native checks pass. More weapon choices, ordinary manoeuvres, remote and persistence remain partial.

Previous scope/history:
0.6.71 first playable slice: separate native600kg sling-loadable23mm weapon vehicle, native hook attachment/joint/lift/release and retained identity/ammo. Engineers build120materials/20s;200-round native bullets and finite rearm. Two living dedicated crewmen required. Read final field071 receipt; carrier fixture stationary, actual player manoeuvres/remote controls pending. Additional emplacement types/loadout ergonomics and mapped manning visuals remain.

Previous scope/history:
Transport emplacements as actual cargo/sling equipment; riflemen can crew after deployment; preserve native weapon ownership.
Latest approved design: use a new dedicated crewman squad/soldier to operate sling-loaded emplacements; do not borrow or split ordinary rifle squads.
Sticky Note intake 9 November: reviewed note 1; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims. Fresh notes2.57–58: separate emplacement section in infantry loadout, AT gun/recoilless rifle/TOW/Javelin/AA/artillery choices; aircraft must have a cargo hook. Drop weapon and crewman team; crew automatically uses nearest compatible emplacement with an exit command.

### R216 — Dedicated crewman unit for manning emplacements

**Partially implemented · P1**

0.7.20 binds separate gunner and loader stations to the standalone 23 mm emplacement. Crew aim posture follows traverse and elevation, and the loader reacts to the native reload progress. Normal gameplay acceptance remains open.

0.6.73 shared crew support now gates ballistic guns and MissileLauncher, finite AT reload/rearm and actual native autonomous targeting. Fixed empty shooter role that made native opportunity score zero for every target, including old AA. Exact autonomous HMG damage/AT launch and retained AA fire/crew/sling pass. Custom operating hand poses/remote/persistent crew links remain partial.

Previous scope/history:
0.6.72 player approach-without-operation reproduced. Root arrived then HOLD froze member footprints and idle maintenance suppressed the explicit task. TakingPositions now drives surviving members to actual slots without root teleport, requires two crew within0.9m and releases safely on movement/casualty/sling. Client slot presentation derives from replicated ownership/root. Actual F7 55m approach, positions, real native bullet damage, exclusive crew, movement/casualty shutdown, finite rearm and native sling lift/release pass field071. Bespoke operating poses, remote/late-join and saved links remain partial.

Previous scope/history:
0.6.71 appends a three-rifleman Crewman Team at index22; existing22 IDs preserved. F7 MAN WEAPON/LEAVE WEAPON, host/faction validation, exclusive ownership, walking approach/crew slots, movement/transport/casualty/sling shutdown. Squad stays intact as its own casualty/cargo identity. Two survivors required; no universal RPG. Controlled native assignment/combat checks; full crew aircraft transport, remote and save-link restoration pending.

Previous scope/history:
User explicitly selects a new crewman squad/soldier as the operator for sling-loaded emplacements. Preserve unit identity, casualty, pickup and multiplayer ownership; existing rifle squads remain intact.

### R280 — Engineering squads and constructible FOBs

**Partially implemented · P1**

0.6.73 BUILD list now six recipes: FOB240/25s,AA120/20,HMG80/15,AT145160/25,100kgammoCache120/20,barricade40/10. Common authority, footprint/material/timer/backoff logic; anchored utility bodies skip driving AI. Exact new timed builds/material charges and retained native-terrain FOB test pass. Ammo cache cannot recycle construction supplies. Broader buildings/repair/bridge work/manual rotation/remote/save acceptance remain partial.

Previous scope/history:
0.6.72: one BUILD button opens FOB/23mm construction list. Existing finite materials/times retained; successful build issues supported8m backward clearance, face site/reverse gait, new orders override. Actual F7 construction and movement pass field071/workflow072. Wider structures/repair/bridge work and broad terrain/save/remote remain partial.

Previous scope/history:
0.6.71 extends shared engineer work to build native23mm field guns: F7 map site, dry/support/footprint/range checks,120 finite materials,20seconds and spawn-before-spend. Old FOB job retained. Controlled real map callback/timed build tested via field071; broad terrain/remote/save and future structures remain partial.

Previous scope/history:
8–12 soldiers, finite supplies, helipad FOBs that register as bases, then repairs and wider construction. Dedicated crewman role for compatible emplacements. Fresh note2.66: engineers repair vehicles, demolish bridges and construct structures using limited supplies, in addition to operational helipad FOBs.
15November selected for next implementation. Latest size remains12 engineers mainly carrying finite supplies. F7 starts construction at a safe nearby point; build a real helipad FOB registered with native base/spawn systems, not just a decorative pad. Preserve mission limits/faction ownership/cargo/casualty/resources and host authority. Wider buildable crewed emplacements/structures, vehicle/building repair and bridge demolition remain subsequent capabilities. Validate the actual spawn/hangar path before claiming operational FOB completion.
15November 0.6.62 first playable engineering implementation: twelve engineers/480 material units,40 per living member, native rearmable material station and protocol42 twelve-member material/health state. F7 contextual BUILD FOB, site within500m, clear/level checks, walk to site,25s work,240-material atomic cost. Native helipad/hangar/airbase registers with faction; controlled test spawned an actual Ibis through native Airbase.TrySpawnAircraft. Multiple FOBs have unique synchronized pad/base names and follow pad/world-origin movement; client attachment restoration added. New field UI/material gates and spent-resource carried mass covered. Wider buildings, crewed emplacements, repair/bridge-demolition actions, ordinary terrain, save/reload and remote acceptance remain planned/unqualified. Do not mark allR280 complete.
15 November player report after0.6.62: Engineer Squads completely fail to get out of aircraft; described as very buggy. Confirmed report, not yet reproduced/root-caused or repaired. Prior native timed FOB test did not exercise engineer aircraft disembarkation. Fix twelve-member engineer transport/exit scheduling and inspect all affected limits/cargo state before expanding engineering. Aircraft/door/load-specific reproduction remains to collect.
15 November0.6.64 repair: actual installed-player logs identify NullReferenceException in Squad.SetMode from Dismount.Begin/Finish and recovered deployment. ConstructionSupplies has no SecondaryTurret, but shared transition unconditionally stowed it. Corrected that assumption while preserving inventory mode gates. Final exact native engineer064 PASS: fresh12-person engineer cargo physically unloads/regroups from Ibis and Tarantula with480materials; actual Ibis pickup and recovered native cargo redeployment preserves all12/sameID/360remaining materials, zero remaining passenger cargo. No global exception swallowing or queue rewrite. Root cause fixed/native transport verified; ordinary player exits/terrain/remote acceptance still pending. Broader engineering remains partial.
15 November0.6.65 FOB placement correction: player reported every site rejected. F7Unproject sends globalY0, but Apply checked3D range and used a short ground ray at that height. Host now resolves real terrain height first,then range/footprint; specific land/support/uneven/occupancy rejection reasons,existing500m/1.2m/240materials/25s limits retained. Final native fob065 actual BUILD FOB button/map callback withY0 accepts native terrainY9.924744; full25s build produces pad at correct height,friendly native Ibis-capable base and exactly240supplies spent. Prior full-height fixture missed map-input bug. Ordinary broad terrain/remote/persistence remain unqualified; broaderR280 stays partial.

**Your notes:** Notes intake, 11 November 2026 — Latest preference is 12 engineers mainly carrying supplies. Start construction in F7 and make the helipad a usable spawn base.
Sticky Note reiterates a twelve-person engineer squad carrying supplies and building spawnable helipad FOBs from F7.

### R326 — Aircraft three-tube drone pylon

**Partially implemented · P1**

0.7.6: Powered drones preserve aircraft velocity during release, accelerate during the booster burn, and slow toward cruise after unfolding.

0.7.4 follow-up: the native Scythe acquired radar lock and independently intercepted a reported drone in the isolated game. Ordinary and remote acceptance remain open.

0.7.3: Stock air defenses now lead a moving drone correctly. The drone's damageable hull is centered so missile near misses can register. Drones present a small infrared signature and qualify for native C-RAM engagement. Isolated coverage and remaining acceptance are recorded in PATCH_NOTES_0.7.3.md.

0.7.2: Cruising drones scan farther ahead along their actual travel and along the nose during turns. They begin climbing before a ridge and can temporarily slow to clear it. After crossing, they return toward the selected cruise height and speed.

0.7.1: F7 has a Swarm Area tool for multiple selected drones. Scroll to resize the red area, click to send the swarm, and right-click or press Escape to cancel. The host covers reported hostile ground and naval contacts first, gives extra drones to air defenses and durable buildings, and can redirect uncommitted drones to newly reported contacts.

0.6.99: External pod drones clear a path below and away from the launching aircraft before starting independent flight. A blocked launch retains its ammunition. Drone hitboxes continue to receive native weapon damage without applying rigidbody forces to the carrier.

0.6.96 adds aircraft and ship reconnaissance, explicit strikes against friendly and reported air, ground and naval contacts, synchronized fuselage and wing collision, and shared targeting for selected drones on both maps.

0.6.87 adds F7 altitude and speed presets, three switchable modes, game endurance-aware attack pacing and terminal movement. The AGM-68 stock effect and yield are used on contact. More carriers can use external pods, native internal bays or rear pallets. Ground vehicle spotting reaches 6.2 km and the encyclopedia has a deployed model. Co-op and ordinary acceptance still matter.

0.6.86 rebuilds the airframe, optical turret, folding surfaces and propeller. Launch gains exhaust and sound. The three-tube pod reflects spent ammunition, and the scripted flight controller produces bounded acceleration for native telemetry. Live co-op, ordinary long flight and audio balance remain open.

0.6.85 removes the patrol radius rejection. A friendly recon drone accepts any valid F7 map point. Drone endurance is 65 minutes. F7 can advise that a patrol exceeds remaining flight time, and a strike checks that it has enough endurance from the drone’s current position.

0.6.84 makes right-click on a reported hostile ground contact issue a direct strike for one F7-selected drone. A confirmed impact destroys the designated target and expends the drone. Right-click a map location to patrol. Live co-op and impact presentation remain open.

0.6.83 adds an explicit, single-use strike order to the recon drone on the F7 map. Target selection requires a reported hostile ground unit or building. The native airframe remains detectable and damageable and retains optional patrol, loiter and thermal-assisted reports. Cancellation restores the previous patrol. Live co-op, terrain and moving-target acceptance, saved flight, and a dedicated impact effect are open.

0.6.82 native airframe phase: pod launches a native uncrewed aircraft, with its own persistent ID, faction contacts and damageable hull. Patrol, loiter, thermal-assisted reports and finite pod inventory remain integrated with the same F7 control. Friendly commanders can inspect hull health in F7. The separately ordered in-game strike role and live multiplayer acceptance remain open.

23 November follow-up: the drone is multi-function. Keep thermal-assisted reconnaissance, native faction reporting, per-drone fly-to and sustained loiter on the same controllable aircraft. The existing three-tube aircraft loadout and F7 controls are the shared foundation. Native detection, damage, and multiplayer ownership/visibility come next, followed by the separately ordered in-game strike capability from the original request. The strike role must coexist with patrol and spotting in the same workflow. Current recon build remains unarmed.

0.6.79 recon phase: real three-tube external pods on Chicane, Ibis and Tarantula, finite stock, unfolding fixed-wing flight, F7 destination and patrol, and thermal-assisted exposed infantry spotting through native faction contacts. Scope is unarmed. The controlled native fixture covers Ibis loadout, weapon selector, F7 pointer orders, loiter, clear and terrain-blocked faction reports, three firings, expiry and protocol round trips. Native airframe damage and player, remote and saved-flight acceptance remain open.

15 November2026 user approved reconnaissance drones as the THIRD substantial feature, after field emplacements and STABO. Recon/thermal spotting and map fly-to/loiter first, attack later. No drone implementation in0.6.71.

Previous scope/history:
Roadmap feature. Model a three-tube launcher for aircraft stub-wing pylons. Launch a fixed-wing drone with a brief rocket booster, then unfold wings/control surfaces/propeller. Use the new tactical command map for per-drone fly-to orders and kamikaze strikes. Thermal-assisted optics give greater optical range and better infantry spotting than regular aircraft. Define native guidance, finite inventory, authority/network state, payload/drag, spotting knowledge, damage and balancing before implementation. 0.6.90 adds native-map right-click strike and patrol, Shift + right-click fly-by navigation, and grouped INF/F7 flight settings. 0.6.91 adds 6 km radar and 2 km visual spotting limits, retained last-known position when confirmed targets disappear behind cover, and an earlier descent in Normal attack. 0.6.92 adds the Tarantula front-bay pallet with a rear-lane check and physical cabin rollout before launch. 0.6.93 replaces the six-drone pallet with a twelve-slot rack that tips under canopy and gravity-releases folding drones, and strengthens powered launcher effects. 0.6.94 adds an active setup leg for too-close strike orders and improves dive timing by checking heading and motion before the final run. 0.6.95 awards native player kill credit to the launch pilot and makes the visible turn and pitch lead changes to the drone flight path.

### R260 — HALO/HAHO, stealth and tactical-map marked LZ

**Partially implemented · P1**

0.6.50 LATEST USER OVERRIDE (14 Nov): parachute-equipped squads may release at any height. Accepted aircraft/map LZ selects HALO toward it, superseding automatic HAHO and altitude bands. HAHO remains a deliberate mode choice. Default Ctrl+L at the native map cursor saves a shared reusable LZ with a native-map label; released flights retain their copied plan; remove marker and next-release plan after the committed flights land. Native/hardware/remote scope recorded in final0.6.50 receipts.

Previous checkpoints (history):
0.6.21 implements F6 standard/HALO/HAHO, native tactical-map Ctrl+left-click LZ marking, terrain-relative180m HALO opening, early HAHO canopy,18m/s glide steering,5m/s sink with2.8m/s low flare, individual offsets/landings and real existing regroup. Seven-cell procedural canopy.20m native optical/zero radar signatures; airborne infantry excluded from ground GSR. Controlled native profiles passed; ordinary map mouse, terrain/long-range/remote acceptance open.
0.6.28 adds HAHO body glide, a turning approach with terrain checks, separated touchdown lanes and a forward flare. Existing automatic HAHO on LZ mark and HALO opening are retained. See the focused HAHO receipt for measured cases.
0.6.50 focused native workflow050 passed on the candidate; final exact-hash receipt/package scope is in RELEASE_STATUS.json. Ordinary player and remote acceptance remains open.
0.7.38: AI HALO/HAHO computes a terrain-checked release point and altitude using the mod's glide model and reported AA. Standard chute loads use a forward-pass landing prediction. Mixed chute loads receive separate passes. Controlled moving entry into the native cargo-release flow passed. Ordinary missions and multiplayer remain open.

### R265 — Map LZ defaults HALO, explicit HAHO and guided touchdown

**Partially implemented · P1**

0.6.50 supersedes automatic HAHO: aircraft map LZ now defaults HALO; explicit HAHO remains. Existing dynamic guidance, terrain checks, flare and canopy presentation are retained rather than rebuilt.

Previous checkpoints (history):
Accepted map mark selects HAHO. Terrain probes, alternate approaches, flares and detached canopy fabric. Candidate 0.6.22.

### R085 — Functional demolition charges, placement and retreat

**Partially implemented · P2**

0.6.50 removes a verified retreat point as a mandatory precondition. Plant approach still needs a real walkable staging point/physical building wall. Longer native fuse and best-effort withdrawal remain; if no supported retreat point exists, use the supported staging point instead of refusing the demolition mission.

Previous checkpoints (history):
No charge-placement/retreat/detonation implementation; basic explosives tracked separately.
Latest feedback: User Priority 3: functional placeable demolition charges with appropriate explosive effects; placement/retreat/detonation remain unimplemented.
Sticky Note intake 9 November: reviewed note 7; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims. 0.6.25 implements a paratrooper F7 timed charge order with a supported approach, specialist placement, and withdrawal. Ordinary player and remote acceptance remain open.
0.6.26 verified the host-side order, reported-hostile eligibility, HOLD cancellation, placement, withdrawal, timed native building damage and the remaining charge in a squad snapshot. Ordinary mission F7 interaction and remote play remain open.
0.6.50 focused native workflow050 passed on the candidate; final exact-hash receipt/package scope is in RELEASE_STATUS.json. Ordinary player and remote acceptance remains open.
14 November user clarification: this preceding work is already finished; move to the next roadmap item. Retain its recorded evidence/scope and do not repeatedly select it as new work without fresh feedback.

### R261 — Stronger 12.7 mm aircraft engagement

**Partially implemented · P1**

0.6.50 adds primary native-gun opportunity for reported hostile aircraft, including parked aircraft, only with ammunition, in native range and a clear penetrable aircraft-part ray. Native turret/cone, aim solver, Gun/BulletSim and final fire checks remain. No separate combat AI or scripted damage. Cached physical visibility probes bounded to16 candidates.

Previous checkpoints (history):
12.7air-target changes exist only in separate NOInfantry-0.6.21 combat draft; not shipped in airborne checkpoint. Need actual native moving-aircraft firing/damage validation.
0.6.50 focused native workflow050 passed on the candidate; final exact-hash receipt/package scope is in RELEASE_STATUS.json. Ordinary player and remote acceptance remains open.

**Your notes:** Notes intake, 11 November 2026 — Requested: test engagement against game aircraft below 500 km/h, including 7.62 mm small arms and visible HMG tracers.

### R295 — Native gun damage to aircraft

**Partially implemented · P1**

0.6.50 adds aircraft-acquisition opportunity alongside retained native bullets; native parked-Cricket acquisition and intervening-obstacle refusal checked in workflow050. Actual moving-aircraft battle/remote acceptance remains separate.

Previous checkpoints (history):
Verify native small-arms and 23 mm rounds reach real aircraft parts and reduce HP. Check ground controls, stationary and moving aircraft, native aiming, armor and tracer behavior.
Controlled native Gun/BulletSim against stationary targets: 7.62 damaged Cricket; 12.7, .50 and 23 mm damaged Chicane parts. Moving/full-AI encounters are pending.
0.6.50 focused native workflow050 passed on the candidate; final exact-hash receipt/package scope is in RELEASE_STATUS.json. Ordinary player and remote acceptance remains open.

### R319 — Special Forces capability rework

**Partially implemented · P1**

Give Special Forces paratrooper-like special capabilities, especially demolition charges. Rework roles, equipment and settings while preserving rescue toggles, escort identity, finite ammo and transport. 0.6.35 Special Forces gain shared HEDP grenade launcher, demolition charges and AT-145 within eight members. Rescue system retained. Full capability/settings and airborne parity overhaul is queued. 14 November 2026, 0.6.48: Special Forces can select field completion or existing escort/base handover per team using shared SAR controls. Eight-person roster and default base-return mode retained; broader capability/balance rework remains partial.

### R360 — F7 Escalation pooled rows and scene rebuild corruption

**Partially implemented · P0**

Player log on0.6.42 repeatedly throws NullReferenceException in AboardRow.GetComponentInChildren because pooled button/label is inactive. Include inactive text for pooled/sidebar/header access; clear destroyed row/control pools when a persistent controller rebuilds a scene canvas. Initially disable unresolved map terrain Image to prevent white rectangle. Test hide/reuse, simple/advanced controls and destroyed-canvas rebuild; inspect recovered screenshot. Candidate0.6.44 implemented; focused native workflow evidence passes; exact final-build scope is recorded in RELEASE_STATUS.json. Ordinary player/remote acceptance remains separate. Nine exact-DLL native groups pass: workflow044, map038, light, haho, hold, allrope, para, water, camera. Player and remote acceptance not claimed. 0.6.47 player reports first-open F7 overlapping controls/white map again. Local layout now precedes network requests; not-ready networking guarded; dark independent background, initialized/hidden controls, incomplete-squad filter and invalid terrain texture rejection added. Explicit construction/refresh errors now logged. Compiled only; original exception/root cause not captured; awaiting player reproduction.

### R359 — Oversized held launcher visuals, including L-ATGM and unconfirmed shared model

**Partially implemented · P0**

User clarified held L-ATGM, not projectile or AT145. Normalize real authored launcher bounds to physical held length: LightRPG/LATGM0.82m, AT1451.1m, MANPADS1.45m. Scale grips/shoulder anchors with mesh. Inspect actual native held render and both weapon switches; preserve projectile scale/ballistics. Candidate0.6.44 implemented; focused native workflow evidence passes; exact final-build scope is recorded in RELEASE_STATUS.json. Ordinary player/remote acceptance remains separate. Nine exact-DLL native groups pass: workflow044, map038, light, haho, hold, allrope, para, water, camera. Player and remote acceptance not claimed. 0.6.47 player reports another oversized launcher across several squads. Added skinned-mesh bounds, animation/parent-scale guard and grenade-launcher coverage; DMR optic scale corrected. Compiled only; exact pictured object not yet identified and normal-player acceptance remains open.

### R222 — Special Forces reach pilots and escort them into transport

**Partially implemented · P1**

User confirmed workflow: Special Forces dismount, reach a friendly downed pilot, then escort that original pilot physically aboard and return to a friendly base. Connect to existing squad movement/cargo/native rescue rather than a separate complex AI or duplicate pilot. Handle reachability, casualties, abort, reserved capacity, interruption, pilot animation/kinematic ownership and exactly-once native completion. Current direct-call implementation does not fulfil this workflow.
0.6.3 implements SF reach, native-route escort and animated original-pilot boarding, team boarding, actual cargo, duplicate rejection and return-to-base completion. Native workflow evidence is not normal-player or remote acceptance. 0.6.47 pilot side-door boarding report: final-doorway arrival distinguished from flank waypoint, collision disabled before stair crossing, shared doorway ground geometry reused. Compiled only, awaiting player test. 14 November 2026, 0.6.48: native csarside regression found the pilot already aboard but one SF escort stuck at the fuselage edge. NeedsFlank now tests the exact starting point before its coarse samples, entering the existing below-hull outward escape stage. The final native Ibis rear-cargo/side-door fixture passes: original pilot and eight-member team board, selector/capacity stay consistent, explicit friendly-base handover completes and pilot cargo clears. Dense/Tarantula/ordinary/remote acceptance remains separate.

**Your notes:** Notes intake, 11 November 2026 — Reported: pilot walks too slowly. When no suitable helicopter is landed, escort the pilot back to the squad’s first regroup point and wait for pickup.

### R221 — Fix tactical map remaining washed out after opening F7

**Partially implemented · P0**

Screenshot shows grey/white layered tactical-map rendering. User confirms appears after F7 and persists after closing it. Reproduce from clean normal launch, compare map before/open/close, inspect cloned UI styling/material lifetime, input/cursor flags, canvas state and camera/render-texture state. Other installed rendering/map/VR mods exist; compatibility is a test dimension, not established blame. Do not modify those mods or settings during planning.
0.6.2 removes native settings-button/controller cloning and shared style-applier registrations from mod UI creation. Native game font/sprite/colour appearance retained. This is a targeted isolation change, NOT a proven fix of persistent map washout; reproduce normal player F7/map sequence next.

### R189 — Disable soldier-to-soldier blocking during reboarding

**Partially implemented · P0**

New requested option: remove soldier-to-soldier collision/blocking during reboarding where appropriate. First distinguish physical hitbox collisions from Embark.Crowded software avoidance and CanUseRamp reservations, which still exist. Keep terrain/aircraft safety, damage, casualties and cargo accounting intact. A smoother traffic solution is preferred if it solves the problem better. Cabin-phase hitboxes are already disabled for some boarding phases; that is not a complete soldier-to-soldier ignore policy, and scripted blocking still applies.
v0.6: removes hard controller blocking in cabin aisle/seat phases (physical cabin hitboxes were already disabled), fixing a real 0.60m avoidance versus 0.55m seat-row deadlock. Doorway reservations and outside avoidance remain. This does not claim a blanket outside soldier-collider waiver.

9 November 2026, v0.6.1 player review: Use route/headway ownership and soft infantry avoidance for parallel reboarding, rather than global removal of aircraft/building/terrain collision. Door choice must also work during pickup. Existing collision complaint remains covered here.
Sticky Note intake 9 November: reviewed note 3; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.
0.6.17: native8-person SF side-door pickup found a below-fuselage start and crossing exterior approach deadlock. Members now walk outward below cabin height and can sidestep/back away with frame-size-independent separation; doorway reservations and unique seat routes retained. See exact native CSAR/mixed-cargo reports; exhaustive dense/remote traffic remains acceptance. 14 November 2026, 0.6.48: native csarside regression found the pilot already aboard but one SF escort stuck at the fuselage edge. NeedsFlank now tests the exact starting point before its coarse samples, entering the existing below-hull outward escape stage. The final native Ibis rear-cargo/side-door fixture passes: original pilot and eight-member team board, selector/capacity stay consistent, explicit friendly-base handover completes and pilot cargo clears. Dense/Tarantula/ordinary/remote acceptance remains separate.

### R023 — Believable feet and formation motion on uneven ground

**Partially implemented · P0**

0.6.72: side-door step-off extends4.5m outward when support/obstacle checks allow; side regroup center margin increased radius+3 to radius+8. Ramp unchanged. Exact doors fixture passes two eight-member side pickup/unloads on Ibis/Tarantula, nearest permitted doors and three-door balance. Broader terrain/player/remote clearance appearance remains to accept.

Previous scope/history:
Staggered layout and height improvements exist; complex slopes/turns still need work.
Latest feedback: User reports unnatural leg positioning during exits/walking. Include Tarantula exit footwork and ground clipping/spacing in the acceptance criteria.
0.6.1 combat intake (player feedback): v0.6 player screenshot confirms jumping near the end of the ramp persists. Reproduce real ramp-to-ground height transition; do not accept the level-ground-only test as resolution.
0.6.1: exact ramp support calibrates shared exit anchor; support projection ends at physical ramp edge so it cannot lift the off-ramp segment. Native flat-ground motion suite passes; user location/uneven-terrain reproduction remains open.

9 November 2026, v0.6.1 player review: Player confirms infantry still jump near the ramp end; also reports visible jitter/teleports during formation changes. Treat previous flat-ground passes as limited evidence. Trace rendered ramp support, actual foot pivots, world/local handoff, configured ground offset and recovery writers; require normal Ibis/Tarantula and uneven-ground video acceptance.
Follow-up confirmation: user experiences road failures and ramp-end jumping everywhere tried, on flat pavement and terrain. Treat as widespread systemic regressions; no particular mission/location is needed before investigation.
Sticky Note intake 9 November: reviewed note 1; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.

### R016 — Dedicated natural turn animation and turn footwork

**Partially implemented · P0**

Facing interpolation exists; dedicated turn clip and footwork are unfinished.
Latest feedback: New feedback repeats smooth turning/transition needs; preserve existing facing interpolation while improving actual footwork.
0.5.2 update: 0.5.2 keeps deployment bodies upright on sloping ramp paths and interpolates yaw. Controlled pose checks pass; dedicated turn clips and visual footwork acceptance remain unfinished.
0.5.3 consolidation: First-step cabin facing passed for every living passenger on both aircraft after increasing the in-cabin turn allowance. Dedicated natural turn footwork remains unfinished. Recovery 2026-11-08: Turn clips authored and connected for stationary grounded/cabin yaw; exact foot planting and turn quality remain polish work.
0.6.1 combat intake (player feedback): v0.6 player confirms cockpit-facing/sideways turning inside and during exit persists. Test visual root, native turret and part rotations together.
0.6.1: prepared guards retain current cabin position and completed standing state when the shared batch commits, avoiding seat rewind and a second stand/turn cycle.

### R017 — Aim and guard stance integration

**Partially implemented · P1**

0.7.20 refines the rifle's running and reload poses, adds staged hand transfer to the secondary launcher, and rebuilds the unsupported rifle rail. Normal gameplay acceptance remains open.

Guard Aim/Crouch poses used; complete target elevation/stance acceptance remains.
0.6.3: guard/initial turning remains player acceptance; no broad animation rewrite or fresh asset export claimed.

### R150 — Correct knee flexion across gait, seated and air poses

**Partially implemented · P1**

Re-authored Blender chain alignment, non-reversing walking knees, lower crouch depth, StandUp/Board/FastRope/turn clips; build and native loading verified. All animation quality is not certified from compilation.
0.6.1 combat intake (player feedback): Player confirms guards have bent seated-looking legs. Inspect the actual guard clip and blending rather than only seated cabin IK.
0.6.1: guarding always uses standing Aim, no index-based Crouch selection. Native pose/player acceptance remains separate.
Sticky Note intake 9 November: reviewed note 8; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.
Sticky Note intake 9 November: reviewed note 9; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.

### R175 — Stand and queue before the ramp finishes opening

**Partially implemented · P1**

Implemented: initial nearest passengers prepare while ramp opens; crossing waits for actual door clearance and completed stand-up. Removed the arbitrary 2.5s floor. Remaining work: verify consistently immediate response, closest-seat guard choice under the one-guard-per-squad rule, and every multi-squad exit/animation variant. Do not mark the complete requested sequence accepted.
v0.6 / 0.6.0 intake: player observed cockpit/side/ramp turns and about 80cm upward step at Ibis ramp exit. Investigate prep-to-commit path changes, native orientation and ramp surface sampling.
v0.6 / 0.6.0 corrects pre-open rear direction, previews shared-batch guard selection, budgets actual initial turns and slows tight aisle corners enough for body yaw. Ramp ray fallback now selects nearest support rather than any higher face. The reported 80cm rise was not reproduced on level-ground native fixtures; terrain-specific player acceptance remains open.

9 November 2026, v0.6.1 player review: Retain immediate preparation while doors open and nearest-exit ordering; player still reports ramp jumping and the recent turning regression. Expand acceptance to selected doors and mixed batches rather than considering the previous flat-ground probe conclusive.
Follow-up confirmation: user experiences road failures and ramp-end jumping everywhere tried, on flat pavement and terrain. Treat as widespread systemic regressions; no particular mission/location is needed before investigation.
Sticky Note intake 9 November: reviewed note 2; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.
Sticky Note intake 9 November: reviewed note 3; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.
0.6.3: dynamic actual ramp-edge sampling added while the native ramp settles; controlled Ibis physical motion/clearance evidence recorded. Initial turning/guard legs and normal pavement/terrain acceptance remain open.

### R176 — Shared cabin queues without clipping across squads and aircraft

**Partially implemented · P0**

Implemented bounded cabin steps, rounded aisle turns, aircraft-wide nearest-seat lane planning, separated double-file cabin paths and open-ramp geometry. Native probes reproduce then eliminate a 1.3m catch-up jump. A complete crowd/queue solution across dense loads, late requests and all aircraft/airdrop/rope combinations is still unfinished.

9 November 2026, v0.6.1 player review: A shared route coordinator is proposed for all four operations: ground deploy, rope, parachute and pickup. Queue by actual route/doorway; spread a committed multi-squad batch across eligible exits; maintain cabin continuity and casualties. Dynamic distribution is R218; no implementation authorized by this intake.
Sticky Note intake 9 November: reviewed note 2; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.
Sticky Note intake 9 November: reviewed note 3; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.
Sticky Note intake 9 November: reviewed note 5; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.
0.6.4 intake: Latest report: next rope passenger steps onto the occupied rope before the release delay. R236 adds physical portal admission, shorter interval and headway. Fresh note2.22 requests reducing physical queue headway from2m to1.2m. Check body clearance and rope admission rather than only changing a timer.

### R238 — Fast-rope insertion onto tall building roofs

**Partially implemented · P1**

Latest Sticky Note: cannot insert onto high buildings. Validate attachment-to-roof height and actual roof support, rather than sea/terrain altitude. Preserve slope, obstruction, rope reach and safe landing checks.
11 November feedback: DeepSeek 0.6.31 FactoryTall roof test fails left rope attachment landing validation. Keep fixture and investigate actual roof geometry.

**Your notes:** Notes intake, 11 November 2026 — Reported: tall rooftops still reject fast-rope insertion. Reproduce on a walkable building roof.

### R049 — Manual map orders beat autonomous orders

**Partially implemented · P0**

36 competing native dispatches did not replace destination/cache. Recovery 2026-11-08: Native UnitCommand fixture proves manual orders resist AI takeover and retain blocked-order ownership.

9 November 2026, v0.6.1 player review: Player reports spectator tactical-map orders briefly move held squads, then stop. Reopened despite old controlled dispatch tests. Newest report contains 67 movement_order events and 159 route_blocked events; receipt is not successful traversal. Trace manual-owner metadata, Hold policy, blocked retry and native command dispatch without assuming F7 caused every navigation failure.
Sticky Note intake 9 November: reviewed note 10; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.

### R050 — Map-only hold versus native objective policy

**Partially implemented · P0**

Controlled policy, hold and deferred objective tests passed.
0.6.1 combat intake (player feedback): Allow per-squad objective/hold policy without forcing all squads to share one policy.

9 November 2026, v0.6.1 player review: F7 per-squad Hold/Objectives must not cancel explicit map commands. Represent default policy separately from current manual task; expose both states. Human spectator commands may need native command metadata beyond a non-null Player reference. Confirm with an actual native spectator order.
Sticky Note intake 9 November: reviewed note 10; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.

### R051 — Objectives resume after ground and air deployment

**Partially implemented · P0**

Saved native objective replays after safe completion when enabled. Recovery 2026-11-08: Real native running/faction-owned objective positions resolve; automatic resume updates the native command cache. Real mission chains still require acceptance.

9 November 2026, v0.6.1 player review: Objectives still fail in player missions. Diagnostics show objective_acquired and mission destination events, followed by blocked routes. Reopen end-to-end movement acceptance; preserve native acquisition while fixing route traversal and root/feet consistency.

### R052 — Respect explicit editor/player orders in real missions

**Partially implemented · P0**

Dispatcher ownership tested; full editor/mission sequence acceptance pending.

### R053 — Actual native road graph and pathfinding reuse

**Partially implemented · P0**

After 0.7.4, the user confirmed road routing already works. Removed the ordinary road-routing follow-up from the active queue. The broader steep-route and dynamic-hazard cases retain their recorded scope.

Native agent navigated synthetic road detour; real mission graph acceptance separate.
Latest feedback: Retain genuine native-road reuse; do not rebuild already proven native routing solely because navigation still needs broader fixes.
0.5.3 consolidation: Native road graph/agent preserved; spatial index accelerates exact segment projection and invalidates on RegenerateNetwork. Native U-shaped route and command ownership regressions passed. Recovery 2026-11-08: Native RoadPathfinding road graph/segment projection retained. Local obstacle fallback exists; current real mission routing is not accepted yet.

9 November 2026, v0.6.1 player review: No road_route events occur in either newest diagnostic export. Saved RoadBiasedNavigation=True and RoadCorridorMeters=5. Current Rebuild returns before its event for missing/remote nearest-road points; absence does not prove the native graph is unavailable. Log early rejection reasons, verify real graph connectors, and preserve native pathfinding.
0.6.2: separate native-road entry connector (up to 500m) from the configured following corridor. Native U-course and bounded held-order obstacle recovery passed exact-DLL checks; normal mission roads remain open.
0.6.2 native RoadPathfinder connector and command ownership corrections retained in 0.6.3; actual mission roads still need player verification.
10 November2026 recovery0.6.15: see PATCH_NOTES_0.6.15.md and exact-DLL RELEASE_STATUS.json. Controlled native validation remains separate from ordinary player/remote acceptance.

**Your notes:** Notes intake, 11 November 2026 — Close waypoints take unnecessary road detours. Compare travel cost and use direct walkable routes when faster.

### R055 — Physical no-road obstacle fallback and stuck recovery

**Partially implemented · P0**

Bounded local path search detoured around controlled building.
Latest feedback: Existing controlled physical detour passed; user still requests better stuck detection and recovery on real routes.
0.5.3 consolidation: Added per-detour recovery-budget reset and bounded retries of held orders. Removing a controlled enclosure resumed the same native player destination without AI takeover. Recovery 2026-11-08: Bounded local path/stuck recovery retained. Current controlled blocked recovery fixture planned; normal mission terrain acceptance remains open. Final controlled native graph projection/cache regeneration and blocked native map-order retry reached the unchanged destination after removing a temporary obstruction. Real mission terrain remains separate.

9 November 2026, v0.6.1 player review: Newest report records 456 local_detour and 159 route_blocked events, with repeated no-walkable-detour failures. Old synthetic obstacle success is insufficient. Validate root/ground elevations and collision masks before broadening bounded local searches; preserve blocked manual destinations and avoid endless retries.
10 November2026 recovery0.6.15: see PATCH_NOTES_0.6.15.md and exact-DLL RELEASE_STATUS.json. Controlled native validation remains separate from ordinary player/remote acceptance.

**Your notes:** Notes intake, 11 November 2026 — Special Forces got stuck during or just after unload. Logs mentioned; reproduce and trace the transition.

### R056 — Real mission roads, steep routes and dynamic hazards

**Partially implemented · P0**

After 0.7.4, the user confirmed road routing already works. Removed the ordinary road-routing follow-up from the active queue. The broader steep-route and dynamic-hazard cases retain their recorded scope.

Controlled course is not real-map acceptance; larger terrain/obstacle cases remain.
Latest feedback: Navigation is user Priority 1 and chosen patch group 3. Reproduce real map/terrain cases before changing native-route or fallback behavior.
0.5.3 consolidation: Controlled temporary-obstruction recovery and native routing passed; actual mission road graphs, steep routes and dynamic hazards still need player acceptance.
0.6.1 combat intake (player feedback): Player reports AI still does not follow roads; reproduce native mission route behavior, inspect route costs and connector shortcuts.
0.6.1: native pathfinder now routes to actual road-nearest goal, preventing its off-road destination shortcut; retains real destination for final connector. Goal outside road corridor no longer disables an otherwise available road route. Real-mission road acceptance remains open.

9 November 2026, v0.6.1 player review: Navigation remains the first gameplay priority. Use the actual reported mission/road segment, both faction objectives and manual orders, then camera-origin shifts and hills/buildings. Do not claim fixed after a synthetic road test alone.
Follow-up confirmation: user experiences road failures and ramp-end jumping everywhere tried, on flat pavement and terrain. Treat as widespread systemic regressions; no particular mission/location is needed before investigation.
Sticky Note intake 9 November: reviewed note 10; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.
10 November2026 recovery0.6.15: see PATCH_NOTES_0.6.15.md and exact-DLL RELEASE_STATUS.json. Controlled native validation remains separate from ordinary player/remote acceptance.

### R294 — Operation Broomstick exact-mission performance

**Partially implemented · P1**

Unity recorded repeated 100–164 ms update stalls and longer aggregates. Mission archive has 169 vehicle entries, 39 ships and 94 buildings. Compare the same mission, profile infantry phases, and separately investigate native landing-craft/pilot errors.
Added frame percentiles and per-frame peak section timings. Staggered GSR, skipped out-of-range contact/weapon loops, and removed repeat AA reservation allocations. Exact same-mission A/B remains open.
0.6.31 and 0.6.32 offline probes used the actual unmodified Broomstick mission. Both had 101 live infantry squads at end. Replacing the repeated aircraft search cut the instrumented transport/rescue peak from 18.90 ms to under 0.6 ms. Overall 24-second frame tails did not improve, so the game-wide stutter remains open.
A private no-infantry control measured p99 16.9 ms and no frame above 50 ms. The full mission still stalled with GSR off. Next capture Unity job waits and allocations while checking native Gun.FixedUpdate and Squad.FixedUpdate peaks. This remains partially implemented.
0.6.33 skips duplicate quiet fixed-step pose work and spreads combat wake checks. Matched 101-live-squad Broomstick timing: 879 to 654 ms total squad fixed-step work with similar call count. 17 frames still exceeded 100 ms in the 0.6.33 sample. Native Gun.FixedUpdate hit 43.4 ms. Continue profiling native first-shot and job costs.
12 November request: User reports the repeating sawtooth/jagged frame-time and 1% low spikes also occur with zero infantry. Revise prior attribution. Measure same game, map, mods and settings with zero squads, inspect always-running mod work, native first-shot setup, GC, physics/job waits and other mods. Do not claim infantry removal isolated the root cause. 0.6.35 audit acknowledges zero-squad stutter and does not isolate root cause. Empty cargo-refresh, CSAR and reservation maintenance avoid needless empty snapshots. Latest installed log shows 122.1ms Update warning, several other installed mods, no clear repeating exception. No FPS improvement claim. Need empty mission versus Broomstick and identical mod-set comparison. New isolated instrumented no-infantry Broomstick sample:1436 frames/24s, median16.67ms,p99 16.80,max136.31, one frame>=100ms. Did not reproduce repeating spikes. No root cause established; fixture has a different mod mix. Raw evidence in Review/Performance035/zero-infantry.txt. Latest user confirmation12 November: the periodic hitch also occurs in a completely empty mission. Investigate global/always-running code, native jobs/GC and the full installed mod mix; do not frame it as Broomstick-only. Next controlled comparison should use a genuinely empty mission with the installed six-mod set, followed by isolated reversible controls in owned fixtures. 0.6.36: true empty native mission with six installed mods and zero active aircraft/ground vehicles did not reproduce periodic hitches.35s raw sample2100frames,p99 16.74ms; first raw delta2088ms includes profiler setup and must not be treated as a gameplay spike. Last2048frames max29.4ms. Root cause remains open. Added F6 TRACE30S to capture actual player-session frame/Unity counters, GC counts, heap and Plugin maintenance timing into bounded CSV.
15November latest: user reports60FPS highs/25FPS0.1% lows in free flight with no infantry, from start before F6/F7/cargo. Not specific to Broomstick; seeR368. Two same-mod fixed-render controls show variable tails and long native wait times, no reliable FPS gain/root cause established.
15November0.6.60: cached shared native field lookup/typed access preserves reflection fallbacks; Unity Mono semantic check and helper benchmark. Corrected owned unmodified Broomstick101-squad/504-soldier30s comparison: mean27.1→22.8ms,median21.4→18.8ms,p9989.9→93.8ms,max156.9→145.5ms. Single pair, inclusive test hooks/static1280x800/companions DLLs but not all companion assets; native gameplay counts differ. Large hitches persist; sustained player improvement not proven. Per-callback attribution/raw traces saved. Next investigate main-thread work outside sampled callbacks, native jobs/render and airdrop-preparation stalls. See PERFORMANCE_INVESTIGATION_0.6.60.md.
15November latest user explicitly declines performance work for this update; leave it deferred and prioritize map ownership, boarding, supply/cannon teams and engineers.

### R255 — 103-squad idle simulation and visual budgets

**Partially implemented · P0**

Playtester saw poor FPS with103mostly idle squads even looking away. Settled threat-free squads run heavy maintenance near2Hz; orders/damage wake immediately, nearby reported threats wake within sensor poll, reloads/sensors/capture/identities remain active. Main-camera frustum skips offscreen explicit bone sampling. F1 exposes performance toggles and interval. Controlled103/759 ABAB results and wake/reload tests recorded; exact friend mission unavailable.
11 November feedback: Operation Broomstick has repeating CPU spikes above 100 ms. Compare measured exact-mission frame timings and isolated idle/deployment paths.
Broomstick archive has 105 infantry squads, 99 authored on HOLD, zero with authored waypoints, and 25 native landing craft. GSR scan load is now staggered; exact mission before/after timing is open.
0.6.31 and 0.6.32 offline probes used the actual unmodified Broomstick mission. Both had 101 live infantry squads at end. Replacing the repeated aircraft search cut the instrumented transport/rescue peak from 18.90 ms to under 0.6 ms. Overall 24-second frame tails did not improve, so the game-wide stutter remains open.
0.6.33 skips duplicate quiet fixed-step pose work and spreads combat wake checks. Matched 101-live-squad Broomstick timing: 879 to 654 ms total squad fixed-step work with similar call count. 17 frames still exceeded 100 ms in the 0.6.33 sample. Native Gun.FixedUpdate hit 43.4 ms. Continue profiling native first-shot and job costs.

**Your notes:** Notes intake, 11 November 2026 — Reconfirmed 103-squad mostly idle performance issue. Reproduce with a representative mission and measure simulation work.

### R019 — Weapon reload animations

**Partially implemented · P0**

Native reload timing exists; visible reload animation integration not implemented.
Latest feedback: New feedback explicitly repeats unfinished reload transitions. Native reload timing is not a visible reload animation.
Sticky Note intake 9 November: reviewed note 7; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims. 14 November 2026 roadmap/source audit: the older Not started label is stale. Current SoldierAppearance has an upper-body Reload clip driven by native Gun.GetReloadProgress (ApplyReload), as also recorded in R263. Treat primary-gun reload integration as partial; launcher, specialist, crew-served and all-role visual acceptance remain open. This audit ran no gameplay test.

### R262 — Blender role models and outside-vest stock

**Partially implemented · P1**

Five reworked Blender rigs with fitted helmets and head/neck geometry. Authored shoulder pocket and palms confirmed in the 0.6.22 rifle fixture and reviewed in front and side captures. Review all roles in a regular mission.

### R263 — Weapon handling and animation overhaul

**Partially implemented · P1**

Twenty-one clips, movement-rate gait, stance exclusions, magazine animation, recoil and native shot flashes. 0.6.22 authored shoulder and launcher clips resolve the hand transfer. Native fixture and front/side render verify light RPG grip and slung rifle; additional launcher variants await regular play.

### R267 — Transit formation smoothing

**Partially implemented · P1**

Stable slot assignments and blended offsets as squads compress for route recovery and spread again. Candidate 0.6.22.

**Your notes:** Notes intake, 11 November 2026 — Walking formation changes still jitter or teleport. Prefer stable slots or continuous interpolation.

### R278 — Pilot-only Fulton extraction

**Not started · P2**

Evaluate Tarantula and CJ-1 pilot pickup with limited balloons carried by the rescue team.

### R279 — Chicane and Vagrant EXINT pods

**Not started · P2**

Evaluate game pod deployment and recovery, passenger restrictions and flight stress consequences.

### R283 — Coordinate multiple deployed Special Forces teams

**Not started · P2**

Improve ordering and organization for multiple deployed teams. Recheck pilot assignment and prevent duplicate escorts.

### R352 — L-ATGM top attack

**Partially implemented · P1**

0.6.42: native OpticalSeeker TopAttack profile now active and reinitialized for each custom L-ATGM. Restored appropriate short-range angular response and physical fin area for the scaled 3.5kg missile. Controlled 300m native launch climbed about5.9m, descended about10.7m/s and actually damaged Linebreaker; finite ammo/rearm passed. Direct approach under85m, no new damage cheat. Native top-attack flag/trajectory is proven; roof armor-face, moving/long/close shots and remote acceptance remain unverified.
0.6.45: stricter native PenetrateObject armor-contact probe added for70/160/350/850m and moving target. Experimental fin/torque/loft/hull-aim changes failed some short/moving roof contacts and were withdrawn. Production LightGuidedLauncher stays identical to0.6.44. Do not infer a roof hit from a later ground detonation normal. Strict top045 remains unfinished acceptance; see Review/R352_TOP_ATTACK_TRIALS_0.6.45.md.
0.6.46 plain-DLL FCS candidate: native steering clamp/damping fixed; real roof collider point for launch aim, obstruction checks and optical guidance; dynamic intercept/curve acceleration/gravity/wind and live motor/fin authority. User explicitly requested no further tests at5% and a plain DLL. Final changes compile but are NOT runtime-validated; earlier trial roof contacts do not validate this DLL. Installed0.6.45 remains rollback. Native launch/ammo, short/moving roof contacts and remote acceptance remain open.

### R328 — P220 Primrose compatibility

**Partially implemented · P1**

0.6.43: installed P220 Primrose1.0.2 airliner optional adapter. Real embedded Blueprinter definition, two verified native internal bays/doors and <=16 loadout entries. Approved airborne-only infantry payloads use native cargo selections, F6/F7 release and existing parachute/landing plans. Default capacity20 configurable in F1; no ground unload, pickup or fixed-wing fast-rope. Two native six-person payloads actually released twelve living airborne soldiers and consumed both cargo entries in controlled test. Capsule is an in-bay cargo visual; a separately falling whole capsule and passenger-cabin marching are not implemented or claimed. Third-party binaries/assets excluded. Eleven exact-DLL groups pass, including optional P220 and Ibis/Tarantula insertion regressions. Ordinary player/high-speed/remote acceptance pending.

### R305 — Restore F7 squad selection

**Partially implemented · P1**

User confirmed F7 opens but the squad list is empty. Reproduce faction/player binding, native UI layout, initialization and list refresh in aircraft and spectator modes. Preserve selection commands and avoid periodic flashes. 0.6.35 controlled HOLD/UI fixture renders two clickable friendly rows and three read-only spectator rows without a faction. Missing faction no longer silently empties the list; neutral commands are disabled. Screenshot recorded. Original player mission acceptance remains open. 0.6.47 player regression: first-open F7 unreliable. Prior fixture scope does not establish current player acceptance. See R360; candidate compiled but no tests run.

### R297 — Loose varied formation under HALO and HAHO canopies

**Partially implemented · P2**

Let airborne members form up with slight variation while keeping safe spacing, separate touchdown slots and approach corridors.
12 November request: Form up in air or choose nearby reachable landing slots so late jumpers do not land isolated too early or low. Consider actual release altitude, separation, glide budget and squad LZ. Avoid teleporting or collisions.
0.6.41 landing-cohesion subset: reserve assigned slots for unreleased members, keep validated alternate goals stable, allow flatter reachable final paths for lower/late arrivals, and retain separate per-member landings. Ten-person600m overhead/lower-late case stayed near shared LZ with <0.6m maximum slot error; two other groups retained about8m spacing. Formal in-air formation keeping is not implemented. Impossible altitude/range cannot guarantee reaching a selected LZ; actual queued mixed release and remote acceptance remain.

### R327 — Optional event and meme content

**Not started · Future**

Optional themed/event or funny meme content with individual F1 settings. Obtain examples and clarify cosmetic versus gameplay changes before design. Keep optional content disabled by default and separate from core reliability.

### R333 — Sling wreck salvage for base reward

**Not started · Future**

Recover eligible destroyed vehicles and aircraft fuselages with an actual cargo hook, transport and physically deliver to a friendly base for a substantial reward. Define wreck ownership, mass/hook limits, safe attach/detach, one-time credit and multiplayer authority without duplicating rewards or interfering with CSAR.

### R334 — Anti-drone jammer squad

**Not started · Future**

Dedicated Dronebuster-style game squad for the planned drones. A charged short-use jammer can disable/zap an eligible drone, then needs approximately one minute to recharge. Define range, knowledge, targets, effects, charge count, network authority and counterplay; no implementation yet.

### R335 — Medic role

**Not started · Future**

Add a medic role. Clarify healing versus casualty recovery/revival, supply costs and native health support before design. Preserve casualty and transport identity, do not silently revive confirmed dead soldiers, and include balanced configuration and multiplayer behavior.

### R339 — Improve AI use of infantry

**Partially implemented · P2**

Improve AI aircraft/ground-faction use and deployment of infantry, coordinated objectives and safe insertion. Preserve the existing setting that prevents AI equipping infantry; do not silently enable it. Distinguish aircraft hover/attack loop R284 and test in real missions and large battles.

0.7.31: Native automatic loadout selection and opt-out, mixed rescue/ground/parachute loads, two-squad cabin release in all three modes, and three freely flown native AI Ibis sorties on real terrain. A freely flown optional Chimera ran a fixed-wing parachute sortie. Aircraft select a site based on terrain and reported threats, reserve separate sites, choose a role mix, preserve manual priorities and share the normal deployment queues. Campaign and remote acceptance, AI escort/pilot extraction, and the broader AI ground-faction follow-up remain open.

0.7.33 raises helicopter HAHO to a configurable 3,000 m above LZ. Native Ibis climbed to a HAHO release at 2983.3 m above the LZ, cleared its payload and resumed native flight. Ground unload, fast rope and Chimera drop also passed.

### R284 — AI aircraft hover loop over infantry

**Not started · P1**

Reproduce AI aircraft hovering indefinitely while attempting to engage infantry.

### R203 — Shift-right-click waypoints and broader deployment routines

**Partially implemented · P2**

0.6.38 implements the movement subset: Shift + right-click queues up to 16 destinations for deployed ground squads. Normal right-click replaces the route; HOLD, objective delegation or transport cancels it. Existing native road/obstacle navigation runs between points. Controlled three-point arrivals, HOLD/native replacement, malformed and foreign ownership rejection checked. This does not implement timed waits, capture steps, fresh-cargo pre-deployment routines or mission-editor authoring. Those parts remain open; R322 is separate.

### R231 — Take appropriate cover when fired upon

**Partially implemented · P1**

0.7.5 implements reactions to confirmed hostile damage, short supported cover movement for autonomous infantry, crouch presentation, and F7 status. Hold, explicit movement and specialist work retain priority. 0.7.14 adds brief pressure from nearby hostile bullet impacts with cover screening. The controlled native fixture confirms that exposed impacts set Under fire and preserve Hold and manual destinations. Ordinary firefight and remote co-op acceptance remain open.

Proposed next gameplay feature after 0.7.4. Start with a short reaction for infantry under fire, reuse nearby usable in-game cover, respect Hold and explicit movement orders, and keep the squad together. Implementation is pending.

Recovered Sticky Note: Cover if shot at. Shared reactive cover behaviour for deployed infantry using native threat/target information and reachable cover where feasible, preserving map orders and squad cohesion. Distinct from the existing aircraft exit guards; cover selection/animation needs design.

## Implemented or resolved, with stated acceptance limits

### R413 — Combat-aware AI APC and IFV dismount decisions

**Implemented and tested (recorded scope) · P1**

Decide when and where to unload from the ground fight around the vehicle. Weigh known hostile infantry and vehicles, their strength and direction, recent incoming and outgoing fire, friendly infantry and vehicle support, and the convoy’s objective and progress. Decide whether to dismount now, keep moving to a better position, or keep troops aboard when unloading would expose them without helping. Coordinate nearby carriers so they avoid crowding or unloading every squad in response to the same contact. Keep the existing exit and muster-area clearance checks as one input to that decision. The bridge was an example, alongside open ground or airstrip assaults where the local fight matters even with ample room. Acceptance: compare multiple APCs and IFVs in Reprisal under uneven enemy pressure, friendly support, and open and constrained approaches. Verify they dismount when their infantry can help and keep moving when dismounting would expose the squad.

0.8.4 (14 December 2026). See RELEASE_STATUS.json for controlled mission evidence. Live multiplayer and KAR remain open. The final build passed coordinated dismount, clearance retry, player override and objective recovery checks. An earlier candidate completed 23 of 23 started exits in Reprisal. Repeat on the packaged DLL. In 0.8.11 a carrier’s ground engagement has no distance cap. Multiple carriers can unload together through separate lanes. Manual orders and exit checks remain active.

### R420 — Carrier pickup and convoy route ownership

**Implemented and tested (recorded scope) · P1**

The 0.8.4 host checks covered objective recovery, preserved passenger identity, player overrides and blocked exits. Repeat in live co-op. In 0.8.11 each walker can independently detour during pickup. Check live and destroyed vehicles, following traffic and abandoned pickups in long sessions. In 0.8.12 verify independent regroup timers, catch-up after arrival and explicit HOLD during catch-up. In 0.8.13 test vertical support, existing overlaps with live and destroyed vehicles, route reuse after fresh obstructions, and diagonal ramp reservations on slopes.

### R419 — Sheltered infantry tracking and building impacts

**Implemented; awaiting in-game acceptance · P1**

Check marker, camera, damage and exit behavior after a building changes state.

### R418 — Round parachute lines and tracking

**Implemented; awaiting in-game acceptance · P1**

Check in-flight camera and suspension lines through touchdown.

### R417 — SF-08 RHIB integration

**Implemented; awaiting in-game acceptance · P1**

Integrated source and packed model. Verify departure, waterline and recovery in a player mission.

### R409 — Ground transport unload clearance and contact retention

**Implemented and tested (recorded scope) · P1**

0.7.48 avoids stopping on narrow elevated routes, requires enough connected ground for the squad to assemble, checks nearby reported infantry and vehicles, remembers real combat past a bridge, and favors routes away from contact. Verify in Reprisal with multiple convoys and on normal terrain. The bridge fixture verifies unload-site clearance and retained contact. Wider combat judgment is tracked in R413.

0.8.4 (14 December 2026). See RELEASE_STATUS.json for controlled mission evidence. Live multiplayer and KAR remain open.

### R410 — Momentum-based Grasshopper glide and chute braking

**Implemented and tested (recorded scope) · P1**

0.7.48 models inherited speed, thrust spool and burnout, drag, descent and a smooth forward-to-vertical parachute transition. Continue varied-height release and live multiplayer acceptance.

### R411 — Distinct and stationary cache and barricade map entities

**Implemented and tested (recorded scope) · P1**

0.7.48 adds dedicated symbols and a Field Structures category, disables native heading rotation, and rejects map movement orders while preserving damage, construction, and rearm behavior.

### R412 — Prevent cargo trigger spillover to weapons and sling hooks

**Implemented and tested (recorded scope) · P1**

0.7.48 separates payloads from the hook when retaining or advancing the cargo selector after release. Held cargo Fire keeps missile, gun and hook dispatch blocked until a fresh press outside payload selection. Include KAR and the native hook in acceptance.

### R408 — KAR APC and IFV infantry cargo

**Implemented and tested (recorded scope) · P1**

0.7.47 adds an Infantry Cargo page for NOMM-installed KAR 1.1.2 AFV8 and Linebreaker. The APC loadout has nine seats and the IFV turret configuration has six. The native ammo-box rack must be empty. Stop on solid ground for rear dismount and pickup. Cargo remains selectable through the normal in-game selector. Verify ordinary driving and remote co-op with matching mods. Offline native host tests loaded KAR 1.1.2 with Blueprinter 2.1.2 and verified both ground deployments, IFV reboarding, loadout UI, and capacity enforcement.

### R400 — Grasshopper disposable supply glider

**Implemented and tested (recorded scope) · P1**

The note called this the US resupply glide bomb. The user identified the AFRL/DZYNE Grasshopper and requested the winged wooden shell and padded cargo that survives touchdown. The 0.7.43 implementation uses the native Ibis/Tarantula rear cargo bay, a separate INF map designation, ramp rollout, folding wings, terminal parachute and a breakaway shell. Landing leaves one friendly 100 kg native ammunition cache. The first release is scoped to ammunition delivery. Live co-op and regular player sorties still need acceptance. Controlled native host check covers both rear-bay loadouts and actual Tarantula ramp release, map designation, chute, shell break, one cache and native rearm.

### R398 — Stationary watch poses, sectors and binoculars

**Implemented and tested (recorded scope) · P1**

Give idle or HOLD squads stable outward watch sectors, with a mix of standing and crouched soldiers. Some periodically raise binoculars and scan. Use smooth turns and return to weapon-ready when needed. Preserve HOLD, firing eligibility and aircraft or crew-served poses. Build sectors and idle poses first, then add a binocular prop and animation.

0.7.40 implements stationary watch headings and rotating crouch poses. Native model and combat/move transitions passed. Binocular scan is still in development.

0.7.41: Idle lookout sectors, alternating crouches and binocular scans implemented. Native pose, interruption and movement checks cover this behavior.

### R146 — AI aircraft infantry release toggle

**Implemented; awaiting in-game acceptance · P1**

AllowAIInfantryAircraft exists for AI-piloted cargo release only. It is not a global ban on editor, script, purchase or already-spawned infantry. Broader requested no-AI-infantry toggle remains incomplete.

0.7.31: server release retains its own independent toggle. Authored infantry cargo can fly AI sorties while automatic equipping is disabled.

### R183 — Prevent AI aircraft from equipping infantry cargo

**Implemented and tested (recorded scope) · P1**

New AI.AllowAIInfantryLoadouts defaults false and removes infantry cargo from native AI aircraft loadout selection. Player/editor scripted loadouts and ground infantry are unaffected. Separate old AI release switch retained. Ordinary AI mission/loadout acceptance remains.
Sticky Note intake 9 November: reviewed note 2; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.
Sticky Note intake 9 November: reviewed note 8; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.
Sticky Note intake 9 November: reviewed note 9; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.

0.7.31: exact native loadout selector fixture passed for both opt-in and opt-out. Default remains off.

### R105 — Mission-editor starting infantry: None or Standard Squad

**Implemented and tested (recorded scope) · P1**

0.7.30 adds None or an eight-person Infantry Squad on APCs, and None or the six-person Rifle Squad on IFVs. Exact native save/load/spawn passed. Normal editor layout remains an acceptance check.

0.7.36 defaults to one new nine-person Mechanized Infantry Squad for APCs or a six-person Mechanized Infantry Team for IFVs. Explicit None and saved legacy squad selections remain available.

### R108 — Automatic dismount near assigned objectives

**Implemented and tested (recorded scope) · P1**

0.7.30 passed automatic dismount following a native ground-vehicle destination. A parked unit with no actual command retains its squad. Auto Dismount can be changed per occupied carrier in INF/F7.

0.7.36 stages automatic dismount around 1 km from a matching active mission objective or an authored vehicle waypoint. Ordinary movement orders such as departing the depot keep the squad aboard.

0.8.4 (14 December 2026). See RELEASE_STATUS.json for controlled mission evidence. Live multiplayer and KAR remain open.

### R109 — Automatic dismount under relevant vehicle combat/attack

**Implemented and tested (recorded scope) · P1**

0.7.30 passed automatic dismount from hostile ground-vehicle damage in a controlled native host. Nearby fire by the carrier can also trigger it. Distant radar contacts alone do not trigger deployment.

0.7.36 uses native gun shots, missile launches and damage from opposing ground vehicles. Aircraft engagements leave the infantry aboard.

0.8.4 (14 December 2026). See RELEASE_STATUS.json for controlled mission evidence. Live multiplayer and KAR remain open.

### R391 — Infantry quick orders on the native map

**Implemented and tested (recorded scope) · P1**

V7 command interface: V7 adds native click-to-move and queued waypoints, native group drone strike and patrol pickers, a responsive F7 map toolbar, roster search, and selection handoff both ways. Host receipts report accepted, partial, and rejected movement and fire orders.

0.6.81 adds host-confirmed batch receipts for native squad and artillery orders, explicit partial/rejected feedback, and waits for the mirrored aircraft plan before calling a remote landing zone active. The INF panel stays within the screen bounds.

Use an unused native tactical-map side button for an INF screen. Apply orders to native selection, mark validated landing zones or fire missions, and pass selection explicitly into F7. Keep native controls and existing command paths in place. Controlled UI080 checked real MFD click callbacks, native squad commands, LZ and point fire, and retained friendly selection on F7 handoff. Additional resolutions and live multiplayer are open. 0.6.90 adds native INF advanced controls for selected drones and preserves that selection when opening F7.

### R377 — Universal emplacement operators

**Implemented and tested (recorded scope) · P1**

Any living infantry soldier can operate; dedicated crewmen retained, cheap and more efficient traverse/aim/reload/operation.

0.6.74 checkpoint: 0.6.74 controlled native host: standard infantry and trained crew assigned and reached operating positions; native PIVADS fire. Dedicated crew cost15000 and faster handling. Ordinary/remote acceptance pending.

0.6.75 adds multi-operator crews, vacancy replacement and contributed operators from separate squads. AA guns need two and the howitzer needs three.

Controlled 0.6.75 test verified 2-person AA and 3-person howitzer operation, casualty shutdown and a replacement from a second squad.

### R378 — Detached operators with independent parent squad

**Implemented and tested (recorded scope) · P1**

Choose least valuable available members, riflemen before specialists/leaders; original membership/health/ammo/equipment retained; remaining squad moves/fights independently; multiple guns and squads.

0.6.74 checkpoint: 0.6.74 native host: two different original members occupy separate guns, leader protected, parent retains map movement; original count/health/ammo retained and distant recall passes. No independent AI units created.

0.6.75 selects the least specialized available operators and lets multiple squads staff one emplacement without changing their underlying membership.

Controlled 0.6.75 test verified that a reinforcement from another parent squad fills the single vacant slot.

### R380 — 155mm guided-shell howitzer

**Implemented and tested (recorded scope) · P1**

0.6.88 adds a distinct 155 mm carriage, shield attached to traverse, and an elevating barrel aligned with the native muzzle.

Native/shared fire missions and targeting; custom155mm projectile with adjusted ballistics/damage/model; crew-required, finite ammunition.

0.6.74 checkpoint: 0.6.74 native host: separate155mm guided shell definition,36 finite rounds/30km configured range, shared point mission accepted and actual shell spawned with ammo consumed. Full30km impact, three-shell completion, enemy queue deconfliction and remote gameplay remain unqualified.

0.6.75 adds F7 roster selection and howitzer commands, fixes stale movement rejection and restores the native flight controls on the guided 155 mm projectile.

Controlled 0.6.75 test verified F7 map/roster selection, movement-to-fire transition, all three rounds and marker cleanup, and damage to a moving reported vehicle at short range. Long-range and remote behavior still need qualification.

0.6.76 controlled host: assigned crew no longer push the gun out of position. Verified new crew limits, casualty replacement, accepted movement-to-fire transition and complete three-round fire mission. A 155 mm round damaged a moving reported vehicle at an initial 12 km range. Full 30 km and remote confirmation remain open.

### R381 — Native infantry bunker construction

**Implemented and tested (recorded scope) · P1**

Engineer builds native Nuclear Option infantry bunker asset/weapons; proper infantry occupancy/entry/exit/damage/destruction.

0.6.74 checkpoint: 0.6.74 native gabionBunker1 cloned/registered/spawned with original weapons; engineer recipe320supplies/40s. Individual operator assignment accepted. Complete doorway approach, physical occupation, firing/destruction and player acceptance still need qualification.

0.6.76 controlled host verifies two soldiers approach a service hatch, occupy the native bunker work positions, fire the original weapons, and return to their squad. Uses the native model and a short transfer at the hatch.

### R382 — Native pillbox construction

**Implemented and tested (recorded scope) · P1**

Engineer builds native pillbox assets/weapons; ordinary infantry and efficient crewmen occupy/leave safely.

0.6.74 checkpoint: 0.6.74 native pillbox cloned/registered/spawned with original weapons; engineer recipe280supplies/35s. Individual operator assignment accepted. Complete entry, firing/destruction and player acceptance remain.

0.6.76 controlled host verifies separate operating positions for both pillbox guns, native firing, and operator recall. Access is through a rear service hatch on the buildable variant.

### R383 — 20mm PIVADS replaces field HMG

**Implemented and tested (recorded scope) · P1**

0.6.88 adds a detailed PIVADS optical head, barrel cluster and pedestal, plus shared carriage and wheel refinements.

Replace emplacement only, preserve carried12.7mm weapons;3000APHE rounds, ground/air native target acquisition/aim/fire/ammo/damage.

0.6.74 checkpoint: 0.6.74 native host: field HMG key/hash preserved but replaced by20mm PIVADS/3000APHE; autonomous native acquisition of a lightly armored UGV and actual rounds consumed. Native BulletSim retained; ground damage and airborne engagement acceptance remain. Carried12.7mm unchanged.

0.6.75 requires two operators at the PIVADS.

Crew requirement applied to the PIVADS. The 0.6.75 casualty and replacement checks used the 23 mm and howitzer.

### R384 — Hands-on emplacement operating poses

**Implemented and tested (recorded scope) · P1**

Stow carried guns, sit/lean/reach actual controls, appropriate weapon-specific operator placement and smooth entry/exit.

0.6.74 checkpoint: 0.6.74 adds operator-specific pose and weapon-stow hooks, but inspected runtime capture still shows a held rifle; do not call poses finished. Need correct primary renderer suppression, control grip calibration, weapon-specific seating/leaning and visual recheck.

0.6.76 uses hand targets and shared weapon-specific postures. The game test verifies that the rifle skinning bone is suppressed while occupying the original defense guns.

### R385 — Sling/internal transport selection

**Implemented and tested (recorded scope) · P1**

Per-emplacement menu toggle like support preset; real internal loading/position/footprint/capacity/cargo/infantry compatibility, no overlapping geometry.

0.6.74 checkpoint: Full detailed internal carry request preserved in REQUEST_0.6.74.md. Next checkpoint: per-kind Sling Load/Internal Carry menu switch; physical footprint/capacity/seat/cargo reservations and real load/unload state; no overlap.

0.6.76 adds per-kind carry mode with geometry and native-cargo clearance checks. The game test checks a mixed Tarantula load, physically secured guns, incompatible Ibis width and native rear cargo rejection. Remote acceptance remains open.

0.6.77 replaces the fixed half-bay passenger cap with measured staggered and aft-facing seating. Tested a four-person manifest with the 155 mm howitzer and verified the side-door floor clearance and retained seat layout. 0.6.91 makes departure emplacements free and clears each quantity after spawning. Internal emplacements can be unloaded one at a time with the native Fire input; ramp support accepts mild grades and alternate rollout lanes.

### R386 — Physical reverse-wheel internal unloading

**Implemented and tested (recorded scope) · P1**

Open ramp, slow smooth reverse through cabin/down ramp until clear; rotating wheels/ground contact, stable stop; shared queue with infantry, multiple emplacements; unsafe/moving/airborne rejects without wedging retries.

0.6.74 checkpoint: Next checkpoint: shared aircraft ramp lane, smooth reverse rolling along actual cabin/ramp support, wheel spin and full clear/braking; multiple equipment queue; reject unsuitable aircraft states without wedging retry. Not in0.6.74.

0.6.76 controlled host verifies landed reverse rollout through the native ramp, rejected airborne retries, and side parking for a tandem load of two guns. 0.6.91 makes departure emplacements free and clears each quantity after spawning. Internal emplacements can be unloaded one at a time with the native Fire input; ramp support accepts mild grades and alternate rollout lanes.

### R387 — Slow tactical-map field-gun repositioning

**Implemented and tested (recorded scope) · P1**

Wheeled mounts accept native map orders even unmanned;2–4km/h terrain-dependent speed, smooth acceleration/braking/turning, avoidance/contact and wheel rotation; disabled when slung/carried; bunkers/pillboxes static.

0.6.74 checkpoint: 0.6.74 implements FieldMobility native/F7 movement handlers, dynamic force-based2–4km/h movement, acceleration/braking/turning/obstacle/local-path foundation and wheel pivots. Native actual repositioning/terrain/HOLD acceptance not yet tested; stationary transported-state integration awaits internal carry.

0.6.75 filters out native AI movement orders, clears stalled relocation and adds Hold Position for selected wheeled emplacements.

Controlled 0.6.75 test verified native player relocation, F7 Hold Position, and cancellation by an accepted fire mission. Sling and terrain-motion acceptance remain open.

0.6.76 controlled host verifies an unmanned gun yawing and physically rolling 7.4 m toward an assigned map point, with its dynamic contact intact.

### R388 — Stable physical sling/release dynamics

**Implemented and tested (recorded scope) · P1**

Investigate footprint/wheels/chassis collisions, COM/inertia/hook orientation/velocity/angular momentum/release impulses; stable flat/uneven ground with physical extreme tipping; no rotation freeze or upright teleport.

0.6.74 checkpoint: 0.6.74 native-code inspection identifies root BoxCollider disabled by hook release. Compound chassis/wheel/trail footprint, friction/no-bounce material, low COM, dynamic inertia, angular damping and disabled native UGV propulsion implemented. Actual native hook lift/release/uneven/extreme tipping still need testing; no rotation freeze/upright teleport.

0.6.76 game test verifies the native physical sling joint, lift and stable release on both flat and sloped ground. Extreme impacts and flight envelopes remain to qualify.

### R373 — Deployable12.7mm HMG

**Implemented; awaiting in-game acceptance · P1**

0.6.73 implemented; focused native evidence only. 600 native ballistic/nonexplosive rounds,100loaded+5belts, crew2/3,180kg/native sling, $90000 pad purchase or80engineer materials/15s. Generated receiver/barrel/ammo-box/pedestal; native firing/rearm and actual autonomous infantry damage verified in field073. Broader aircraft/armor balance, crew poses, ordinary and remote acceptance remain.

### R374 — Deployable native AT-145 launcher

**Implemented; awaiting in-game acceptance · P1**

0.6.73 implemented; focused native evidence only. Native AT-145 turret/model/guided missile,4finite missiles,250kg/native sling, $240000 pad purchase or160materials/25s. Shared actual crew/safety; native autonomous armored target launch and real missile instance, no free reload and bounded rearm verified in field073. Full terrain/impact/remote balance and operating poses remain.

### R375 — Engineer-built finite ammunition cache

**Implemented; awaiting in-game acceptance · P1**

0.6.73 implemented; focused native evidence only. 120materials/20s builds native Rearmer with100kgstock/45m range. Weapons only: construction stations excluded during synchronous cache rearm, FullAmmo restored in finalizer; normal logistics still replenishes materials. Field073 tests actual600HMG-round refill with finite stock loss and disabled service. No build-material multiplication. Ordinary automatic logistics/remote/save acceptance remains.

### R376 — Engineer-built protective barricade

**Implemented; awaiting in-game acceptance · P1**

0.6.73 implemented; focused native evidence only. 40materials/10s,4.4m-wide physical cover with native damageable body and anchored chassis. Solid collision/line blocking and disabled-state cover removal verified in field073. Rotated footprint checks; faces builder orientation. Custom rotation, automatic troop cover occupation, broader terrain/damage/remote qualification remain.

### R277 — STABO specialist extraction

**Implemented and tested (recorded scope) · P2**

0.6.98: STABO automatically sets the team down when an Ibis or Tarantula lands on clear ground. Lifting off during set-down keeps the team attached for another landing. Escorted pilots are handed over at a friendly base once they reach the ground.

0.6.97: The normal infantry pickup shortcut (7 by default) starts STABO from an Ibis or Tarantula in a steady low hover. Landed pickup still boards personnel. Use the F6 STABO control to set an attached team down.

0.6.78: Ibis and Tarantula can extract one friendly SAR, Special Forces or dedicated airborne squad and its escorted pilots through F6. The external load retains squad and pilot identities, costs aircraft payload mass, occupies no cabin seats and has a separate visual state. Set down and use normal pickup to board. An explicit friendly-base drop-off lowers the group and hands over its pilots. Exact native stabo078 verified F6 activation, two pilots with the Ibis, mass and seating, synchronized phase round trips, and a nine-survivor Tarantula paratrooper set-down and normal reboarding. Ordinary flight, remote peers and save/reload acceptance remain.

15 November2026 user approved STABO as the SECOND substantial feature after crewed/sling-loaded/engineer-built emplacements. Preserve planned eligible SAR/SF/paratrooper identities and external suspension until boarding/return. No STABO implementation in0.6.71.

Previous scope/history:
In-game external extraction for CSAR, Special Forces and paratroopers. Keep squad state until internal boarding or base return.

### R325 — Held fire during cargo release

**Implemented; awaiting in-game acceptance · P1**

15 November 2026 fresh regression: empty cargo plus held Fire still shoots aircraft missiles. 0.6.70 reproduces the old exhausted-index infantry state selecting IRM-S1 and reaching one combat LaunchMount dispatch (terminal intercepted). Stable native Cargo/info/content classification now survives index past final mount. Cargo refresh retains empty selection instead of choosing armed combat, still prefers other remaining cargo and arms local combat guard. Local Rewired Fire is observed before native controls, scoped to owning pilot; unrelated player states cannot clear it. Exact native cargo070 checks infantry and stock Munitions Pallet, repeated empty refresh/manager Fire, explicit combat switch while guarded, release restoring intentional combat, remaining cargo, actual input prefix with fixture button state. Workflow050 retains native release regression. Hardware/VR/remote acceptance remains pending. No release required between cargo items. Earlier dispatch-only checks did not cover this exhausted-index fallback.

Previous checkpoints (history):
0.6.50 investigates actual dispatch beyond Pilot.Fire: gates native WeaponManager.Fire, WeaponStation.Fire/LaunchMount and linked-gun FireGuns for the local pilot; reads actual PilotPlayerState Rewired Fire input to release combat latch. Cargo remains eligible while held. Cargo/menu starts clear already queued native Gun trigger state and active combat salvo flags. Focused native dispatch and real cargo release checks; hardware and remote/multi-crew remain pending.

Previous checkpoints (history):
Prevent native guns or launchers firing unintentionally when holding the fire button while infantry deploy. Inspect active station changes, selector state, queued trigger, fallback weapons and next cargo. Preserve deliberate weapons use after release.
0.6.40 arms a local trigger-release latch when attempting infantry MountedCargo.Fire and when closing infantry menus. Subsequent Pilot.Fire calls are blocked until the native Fire input is released, avoiding held-trigger spill into another cargo or weapon. Direct F6/F7 manifest orders remain usable; the first deliberate native cargo shot is retained. Pure latch transitions plus native menu action gates checked. Full ordinary held-button/ammo and remote/multi-crew acceptance remains.
13 November user correction supersedes0.6.40 blanket trigger latch: cargo should remain droppable while holding Fire; the bug was aircraft missiles firing during cargo deployment.0.6.41 allows cargo stations during the same gesture, blocks only spillover into combat stations, prefers remaining cargo after a slot empties, and prevents cargo from entering the native multi-target missile-salvo path. Controlled native WeaponManager.Fire called twice with two locked targets: one LaunchMount per invocation, no salvo and exact target-list restoration; terminal launch was intercepted in that routing-only fixture. Actual fresh/recovered release remains exercised by map/transport tests. Normal mixed-cargo/hardware and remote acceptance open.
0.6.50 focused native workflow050 passed on the candidate; final exact-hash receipt/package scope is in RELEASE_STATUS.json. Ordinary player and remote acceptance remains open.
14 November user clarification: this preceding work is already finished; move to the next roadmap item. Retain its recorded evidence/scope and do not repeatedly select it as new work without fresh feedback.

### R372 — Tarantula cockpit detaching with dense infantry loadouts

**Implemented; awaiting in-game acceptance · P1**

User: multiple all-infantry Tarantula loadouts,no other cargo,many squads suspected,cockpit detaches while flying.0.6.69 diagnostic confirms custom slots assigned multi-tonne payload to700kg cockpit and shifted itsCoM12–16m aft. Repair routes custom/recovered/CSAR infantry mass/moments to native main structural UnitPart; native floor fallback,other aircraft unchanged. Occupied locally simulated Tarantulas use24/8minimum solver iterations with original restore; no increased break force/damage immunity/frozen aircraft. Exact native airframe069 PASS empty/48standard/48engineers/48gun-crew dynamic stress; cockpit retains mass/CoM/attachment.48recovered add4560kg once,maintenance no accumulation,unload restores mass/solver. Engineer064 actual transport regression passes. Original short baseline did not reproduce intermittent event; floor-only intermediate failed heavier stress; final main route passed. Ordinary pilot/remote/custommod/extreme-load acceptance pending.

### R371 — Shared native/F7 fire queues,allocation and strike-marker lifecycle

**Implemented; awaiting in-game acceptance · P1**

16November0.6.72 latest clarification: KEEP enemy-target queues and deconfliction; ONLY arbitrary point orders replace prior orders for each accepted selected unit. Other units unaffected; three shells per point per team. Invalid replacement keeps prior order; precise own-cross click cancels. Host validates before mutation; snapshots include ownerIDs. Native direct pointer+polled fallback deduplicated; inverse actual map transform handles zoom/pan; tight enemy glyph hit and separate centeredX/caption fix offset/stale-label selection. Immediate accepted updates and lifecycle cleanup on both maps. New limits200missions/faction,2048owner references,128crews/request under24000-byte packet, protocol45. Exact indirect072 passes independent3unit/10replacement/invalid/retainedenemyqueue cases, native pointer projection .7/1/3 zoom+pan, <0.1px cross center, F7 replacement and real native3shell completion/cleanup. Ordinary input/remote/casualty-heavy acceptance remains open.

Previous scope/history:
Native-map selected indirect crews,spawned or unspawned: MMBarea/enemy,additive target queue,repeat-click cancellation,properly scaled indicators without changing existing map icons. Same shared commands inF7; completed marker must disappear. Crews may retarget while prior shells fly; faction deconfliction prioritizes first-round coverage,up to3live shells per target.0.6.68 implementation uses bounded host/faction queues,actual shell emission/lifecycle,existing native targeting/arc/ammo/safety,network requests/snapshots,owned non-blocking markers and live F7state instead of stale point. Target budget3/battery;area3/selected crew. Native indirect068 PASS5crews/5targets,cross-interface toggles,unspawned selection,cap,natural cleanup,single crew simultaneous targets and real F7area completion. Actual spawned/cockpit/remote/terrain/zoom/casualty-heavy acceptance pending. Optional BulletSim fallback uses ammo confirmation/predicted retirement,not fully runtime-qualified. Queues mission-local;32missions/faction,128crews/request. Protocol43.

### R370 — Warnings above the F7 map

**Implemented; awaiting in-game acceptance · P1**

Render mod warnings/notifications on top of F7.0.6.67 adds dedicated notification canvas order100 above F7order90,retains F6root75,disables notification background/text raycasts and CanvasGroup input blocking. Existing timeout/placement/style/inlineF6 retained. Compiled; in-game visual/input acceptance pending.

### R369 — Neutral buildings use neutral affiliation/color in F7

**Implemented and tested (recorded scope) · P0**

0.6.61 adds an explicit neutral marker state when native HQ is null. Grey-white neutral icons, cyan friendly and red enemy contacts; reported contact knowledge unchanged. Actual native building enemy→neutral→friendly updates tested without reopening map037. Ordinary/player/remote acceptance remains separate.

### R368 — Fix zero-infantry free-flight frame pacing and low-percentile FPS

**Implemented and tested (recorded scope) · P0**

60FPS highs/25FPS0.1% lows in free flight with no infantry, from start before menus/cargo. Verified installed0.6.58.0.6.59 replaces global registry cargo scans with event-driven carriers, reuses mass buffers, early-outs empty work, suppresses idle timing-log spam. Native tests verify fresh/recovered mass/COM tracker lifetime. Two35s same-installed-mod rendered-world comparisons with0infantry show variable/reversed tails; initial slow control waits mostly in WaitForTargetFPS with0GC and<0.5ms mod maintenance. No proven sustained FPS improvement; exact player scenario/root cause still open. Expanded calibrated trace required from foreground free flight with original settings. Do not silently change graphics/VSync/fps cap or disable user mods. Private owned fixture configurations/foreignDLLs not redistributable.
15November0.6.60 investigation: actual paired player0-squad free-flight traces at1920x1080,VSync1→0,targetFPS-1 show >25ms intervals14→2,worst44.6→32.3ms and frame-cap waitmean6.91→0ms. User confirms “No more choppieness and higher max FPS counts.” Reported regular empty-flight choppiness resolved for this setup by VSync off; no mod code/driver root-cause or universal hardware fix claimed. Mod did not change graphics settings. Occasional spikes and101-squad CPU load remain separate R294.

### R366 — Six-rider motorbike infantry squads

**Implemented; awaiting in-game acceptance · P1**

0.6.88 replaces the motorcycle geometry for both sizes and reuses it in the mounted cargo preview. Ordinary handling and audio acceptance remain open.

User restores motorbike sticky-note request; no prior entry found in inherited365-item canonical source. Six-rider mixed team confirmed: four rifles,MG,RPG with primary guns. Store mounted facing ramp, drive out; mounted transport footprint24 spaces/1261kg, ground ramp pickup only. Native terrain/navigation travel at12m/s for orders over500m, immediate non-animated HOLD/arrival/combat dismount and remount. Collisionless bike meshes, normal native weapons/identity/casualties; appended index15, protocol41 rider state. Actual cabin/native cargo/deployment/navigation/combat/pickup fixture motor057; final result in RELEASE_STATUS. Ordinary/remote/dense-load acceptance and polished bike models/audio remain.
0.6.58 user update:100km/h mounted top speed; six changes to2rifle/MG/RPG/HEDP/demo assault loadout, existing key/index retained. Add Ibis four-rider rifle/RPG/HEDP/demo version,16 spaces/841kg, appended index16. Both use shared assault RPG/ground grenade/charge inventory. One focused native Ibis/loadout/speed smoke check; previous broad suites not repeated. Current exact result in RELEASE_STATUS.

### R367 — Unrestricted walking distance for demolition approaches

**Implemented; awaiting in-game acceptance · P1**

No total distance cap found; fixed60-second demolition order expiry removed so long walks do not time out. Keep specialist/target/ammo validity and real wall placement checks; fuse lifetime still exists intentionally. Reported hostile targets and supported approach staging retained. Source audit plus native demolition-order regressions; ordinary long routes remain field acceptance.

### R365 — Replace and shortcut-delete native-map landing zones

**Implemented; awaiting in-game acceptance · P1**

0.6.53: native-map marks replace the previous native-origin mark; pressing the configured shortcut while hovering a visible native-map marker removes it and the matching pending aircraft plan. Uses rendered marker rectangle/canvas camera at any zoom. Invalid new terrain retains the prior valid mark. F7 reusable presets remain separate; already released flights and explicit team assignments keep their plans. Native workflow050 verifies real released-flight retention, new/invalid marker behavior, zoomed hover/delete and unrelated F7 preset preservation. Normal player hardware/rebinding/remote acceptance remains.
0.6.54: latest user explicitly selects HAHO automatically for newly marked native-map LZs, superseding earlier HALO; explicit mode override and released copies retained. Native cargo/F6/F7 inheritance checked.
0.6.55: default native-map mark/delete shortcut changed to middle mouse (Mouse2) per user. Pickup default top-row7 (Alpha7). Existing saved binds retained. Compilation only; user explicitly requests no checks.

### R323 — Squad, weapon, ammunition, cost and default balance overhaul

**Implemented; awaiting in-game acceptance · P1**

0.6.52 implements the explicit15November agreed settings and final relative price table after the user's Add all instruction. Standard8-person squad500000; full approved input in BALANCE_DECISIONS_2026-11-15.json. Native ammo/ranges/prices, SAR-only instant rescue, ordinary objectives/mortar hold-auto, opportunistic vehicle engagement, capacities20/50/60/40, pickup300,35m rope/30m height/3m/s drift/0.9s cadence, default all usable doors, advanced F6/debug ON/tracers every shot at1.2/animation500/corpses45/road corridor10. Fresh defaults only; existing saved values retained, old value-based migrations retired, schema preserves previous profile semantics. Explicit full or weapon-only adoption backs up/sanitizes action flags; restart applies catalogue changes without refilling/recreating current units. Export/native79-value audit and final exact defaults052/upgrade052/adopted052/workflow050/rope052 PASS. Fifteen identities/compositions stable, full native inventory/rearm/price parity; actual restart and35m physical multi-portal insertion exercised. Field balance, dense optional airframes, remote/multi-crew and sustained FPS remain acceptance work. No player installation.

Previous discussion/draft history:
15 November2026: user supplied explicit new-install ammo/range/behavior/transport/UI/performance values, clarified MANPADS3400/mortar6000 and kept mortar damage/fire rate2x. Approved standard8-person price anchor500000 after rejecting higher tables. Relative prices still under discussion. See BALANCE_DISCUSSION.md and BALANCE_DECISIONS_2026-11-15.json for exact accepted values/assumptions and proposed prices. Preserve existing saved settings. No code/DLL/game changes this discussion;0.6.51 remains an unapproved draft.

LATEST USER CLARIFICATION14 November2026: discuss default settings and other balance choices in this chat FIRST, agree on the values, then implement them as new-install defaults. Existing players retain saved settings.0.6.51 prices/ammo/ranges were chosen prematurely by the assistant and are an UNAPPROVED DRAFT. Native tests do not approve the balance. R323 is not complete; no more balance implementation/install/promotion until the values are agreed. Preserve the draft and its mechanical evidence as reference. See BALANCE_DISCUSSION.md and DRAFT_STATUS_0.6.51.md.

Previous draft/history (not an approval):
0.6.51 implements the first complete recommended profile across the existing15 approved squads. Real native total-magazine capacities,5-round dedicated.50 magazines, separate ground/airborne grenade/charge/mortar/AT-145 budgets, carbine/LMG ranges,15 role-based squad/cargo prices and an infantry-only price multiplier. Existing approved roles/counts/keys/hashes and specialist capabilities preserved. Cargo UI/weapon descriptions show actual constructed equipment and current cost; misleading launcher/operator/ammo descriptions corrected. New installs use the profile; existing CFGs stay legacy until explicit F1 opt-in. One-shot preset backs up the CFG, sanitizes its own trigger, preserves transport/navigation/rescue/UI/keybind/tracer/experimental choices and applies catalogue changes only after restart. Optional ordinary parachutes now halve charges too; natural airborne squads exempt. Final exact native balance051/legacy051/workflow050 passed, including spawned15-team capacities, native full rearm across all types, cost parity/base-price invariance, old profile and scoped opt-in. Battlefield cost-effectiveness, normal cargo-menu text and remote acceptance remain open. This is a playable tuning baseline, not a claim that subjective balance is final. New capability systems remain their own separate roadmap features.

Original request: After tactical map release, overhaul squads, weapons, loadouts, capabilities, balance, costs and declared settings for new downloaders. Audit migration so existing players can opt into the new preset.
0.6.54: F7 had a separate simple-mode initialization despite F6 already defaulting advanced. Set F7 advanced on first open and exercise rendered advanced controls/simple/advanced toggles. Existing saved F6 preferences retained.

### R364 — Group and sort the infantry cargo list

**Implemented; awaiting in-game acceptance · P1**

0.6.52 groups the actual retained cargo list: Ground (standard/Rifle/Assault); Weapon teams (AT/MG/MANPADS/ground Mortar); Reconnaissance & rescue (Recon/Sniper/SF/SAR); Airborne (Infantry/AT/shared mortar-AA support). Standard shown first. UI-only index order6,0,7,1,2,3,12,4,9,8,14,10,13,5; AA remains preset11. No catalogue reorder/hash change or saved-loadout migration. Native hierarchy and actual button callbacks/preset switch passed on final build; captured UI screenshot inspected. Ordinary player scrolling/layout acceptance at other resolutions remains.

### R362 — Context-sensitive native cargo and AUTO deployment

**Implemented; awaiting in-game acceptance · P1**

Patator suggestion, revised by latest any-height request. Landed and stopped selects ground unloading; airborne parachute-equipped squads select parachutes at any height; without parachutes choose native-safe fast rope only when its conditions/aircraft profile permit. Fixed-wing never fast-ropes. Add DEPLOY AUTO to F6/F7 and resolve authoritative methods for fresh/recovered cargo. Existing explicit ground/rope/parachute controls retained. Mixed AUTO batch prioritizes eligible parachute squads and clearly leaves unequipped squads aboard for separate insertion; no silent gear addition.
0.6.50 focused native workflow050 passed on the candidate; final exact-hash receipt/package scope is in RELEASE_STATUS.json. Ordinary player and remote acceptance remains open.
14 November user clarification: this preceding work is already finished; move to the next roadmap item. Retain its recorded evidence/scope and do not repeatedly select it as new work without fresh feedback.
0.6.56: latest user removes maximum aircraft speed from all standard/HALO/HAHO parachute releases. Legacy config entries unused; rope/ground limits retained. Compilation only, no tests run.
0.6.57 latest feedback supersedes parachute-first AUTO: valid low-hover fast rope takes priority regardless of parachute equipment, after landed ground unload. Shared batch/native fresh/recovered paths updated. Explicit parachute action retained.

### R363 — Mission-editor mid-air spawn uses real individual parachutes

**Implemented; awaiting in-game acceptance · P1**

All infantry spawned mid-air in an authored mission use the existing individual normal parachute/landing pipeline, instead of legacy whole-squad falling vehicle. HALO/HAHO-capable editor squads given a first Unit Spawn waypoint use it as an explicit HAHO LZ; preserve later waypoints and hold/manual-order ownership. Avoid changing aircraft cargo activation and preserve full existing ammo. Test genuine saved-unit link/GetMissionWaypoints callbacks and ordinary mission-editor loading separately.
0.6.50 focused native workflow050 passed on the candidate; final exact-hash receipt/package scope is in RELEASE_STATUS.json. Ordinary player and remote acceptance remains open.
14 November user clarification: this preceding work is already finished; move to the next roadmap item. Retain its recorded evidence/scope and do not repeatedly select it as new work without fresh feedback.

### R269 — Distinct HALO and HAHO envelopes over water

**Implemented; awaiting in-game acceptance · P1**

0.6.50 latest any-altitude request removes all standard/HALO/HAHO minimum-release-height gates across native selector/F6/F7. Speed limits still apply; over-water splashdown/casualties remain. Old minimum-height config keys are retained as legacy references, clearly labelled as not release limits. Very low jumps may not open in time.

Previous checkpoints (history):
Accepted dry LZ selects HAHO. Separate configurable release heights and speeds, and over-water releases in both modes.

### R348 — Clickable reusable LZs marked before choosing squads

**Implemented; awaiting in-game acceptance · P1**

0.6.50 LZ marking/selection defaults HALO (latest override), not HAHO. Reusable F7 markers and native-map Ctrl+L share one book and landing cleanup. Explicit HAHO after selection persists on release; every flight keeps its original destination/mode.

Previous checkpoints (history):
ADD LANDING ZONE works before selecting squads. Saved buttons say SELECT LZ n / ACTIVE LZ n, with hover/active styling. Click one, then select fresh or recovered cargo and deploy; next group can use another LZ. New selection sets HAHO while explicit HALO override remains. Every release copies its plan; changing markers does not redirect existing flights. Up to 16 faction-local mission-only presets. Advanced REMOVE ACTIVE LZ removes a saved destination. F7 mixed fresh/recovered, normal cargo rail and immutable-flight checks passed; ordinary/remote acceptance remains. 0.6.40 preserves explicitly assigned team LZs across active destination changes. Unassigned teams keep the quick-drop fallback; USE ACTIVE LZ clears selected assignments.

### R322 — Mission editor infantry waypoints

**Implemented; awaiting in-game acceptance · P1**

0.6.50 extends native saved-waypoint handling: airborne editor units use individual normal parachutes; compatible teams take the first Unit Spawn waypoint as an explicit HAHO LZ, consume it, and retain subsequent mission points. Editor airborne spawn does not require buying an optional parachute kit or halve ammunition. Regular ground editor routes and HOLD remain.

Previous checkpoints (history):
0.6.42: use existing native SavedVehicle.waypoints/VehicleWaypoint and native mission objective names. Event-activated points execute in saved order through shared ground navigation; waiting editor routes prevent generic objective replacement. HOLD pauses; explicit player movement cancels editor route ownership. Native serialization and actual two-point travel/HOLD passed; editor ordinary UI and objective-trigger/remote acceptance pending.
14 November user clarification: this preceding work is already finished; move to the next roadmap item. Retain its recorded evidence/scope and do not repeatedly select it as new work without fresh feedback.

### R355 — Auger-power demolition charge with compact effects and wall placement

**Implemented; awaiting in-game acceptance · P1**

0.6.50 retains native Auger-power charge and compact blast effect/wall placement; mandatory retreat validation removed per latest request. No arbitrary planting through inaccessible terrain.

Previous checkpoints (history):
Copy native GPO-2P Auger explosive yield/penetration, retain artillery-shell warhead effects; plant3cm inside exact target wall using collider raycast, not nearest AABB/ground fallback. Validate actual native fused damage, correct faction owner and target, safe withdrawal; no full Auger presentation. Implemented0.6.44; final focused/native workflow evidence is recorded in RELEASE_STATUS.json. Ordinary player/remote acceptance remains separate. Actual native donor values are explosive yield800 and penetration3000, not weapon-card500/700. Native warhead power>200 requires Shockwave; copying numbers into small VFX alone caused zero damage. New composite keeps native invisible Auger shockwave damage and compact155mm presentation. Native target HP200→about100 observed. Normal planted charges extend fuse based on ~111m withdrawal and configured movement speed (~57s at3.4m/s); existing fuses continue under HOLD FIRE. Nine exact-DLL native groups pass: workflow044, map038, light, haho, hold, allrope, para, water, camera. Player and remote acceptance not claimed. 0.6.89 refreshes the planted charge case artwork. The attached prefab mesh was inspected in the focused visual check.

### R228 — Choose practical mortar charge and shorter clear arc before firing

**Implemented; awaiting in-game acceptance · P1**

User saw excessive high-arc miss against a moving MBT around 1km. Current solver always selects upper ballistic root and tries low charge first. Evaluate feasible charges/roots with predicted intercept and full terrain arc, prefer shorter useful flight within mortar elevation limits, reserve high arc for cover/terrain, and decline impossible shots. Match native projectile physics/guidance, visible tube/bipod, finite ammunition and faction-wide 3-live-shell cap. Retain configured 5km goal but fix physical reach honestly.
0.6.3 lower feasible ballistic branch first, high branch fallback if obstructed, 25–85-degree mechanical limits, shared aiming/emission solution, whole-path clearance and maximum charge scaled for saved range. Native impacts and long-range limits recorded explicitly.
Final native 1km moving-target result passed; lower arc about 32.34 degrees. Test surface is elevated to isolate trajectory choice from real preview-scene terrain. Actual obstructed lower paths may correctly select the high branch.
0.6.17: actual approximately5km native custom-shell impact supplements the prior1km moving-target/lower-arc tests. Configured range overrides remain deliberate; isolated range fixture explicitly requests5km. Broad moving target/terrain acceptance remains. 0.6.19 targets supported native hull/centre aimpoint and checks alternate feasible charges on low and high branches when one arc is blocked. Expensive arc tests bounded to four per branch, eight per search; blocked cache backs off. Observed6km native impact tested; complex map obstructions/moving targets still require acceptance.
12 November request: Evaluate valid low/high trajectories with adjustable charges and the full terrain path. Reproduce no-arc failures across range, slope, height differences and blocked paths. Report an actual obstruction when all physically possible paths fail. 0.6.35 checks eight charges spanning the full usable range per low/high branch instead of stopping after the first four low-charge candidates. Fire authorization uses that same solution. Native manual/supply/6km impact fixture passes; difficult terrain and moving-target arc scenarios remain.
13 November2026: 0.6.37 uses 25–85 degree candidates with range-matched charges and leading, shallow first, physically validated trajectories and terminal-impact distinction. Native point salvo, real Opal-terrain automatic shot and long-range supply/impact checks are recorded separately. User mission acceptance remains. 14 November2026, 0.6.49: user reports blocked by Radar Station. Reproduced the exact native point-fire bug with RadarStation1 (25.79m x47.23m x25m): named target clear at25deg, marked point inside it rejected all13 arcs by the station itself. Descending hostile-unit contact now accepts the actual unit covering the marked point, checked by real solid-collider raycast geometry; no name matching/global collision bypass. Named targets and terrain logic retained. Obstruction diagnostics include blocker ID and intended unit/point. Final native mortar049 verifies point and named native station damage, exactly three point shells/stop, plus refusal of intervening same-name station, friendly impact and a broad TerrainCollider ridge. Wider mortar/terrain/remote acceptance remains separate.

**Your notes:** Notes intake, 11 November 2026 — Reported intermittent mortar refusal at some ranges/elevations. Try high arc when low arc is blocked or infeasible.
New Sticky Note reports continued no-arc errors. Reproduce terrain/charge failures and try other valid arcs and charges.

### R345 — Three-shell manual ground-point mortar missions

**Implemented; awaiting in-game acceptance · P1**

User-approved THREE SHELLS PER SELECTED TEAM, not indefinite bombardment. Middle-click supported land, contextual repeat button, native gun ammo/reload/projectiles, copied shell aimpoint, host faction/range/friendly proximity validation, actual-emission countdown and automatic stop. HOLD/move/automatic cancels. Targeted-vehicle in-flight cap remains separate; no fake target Unit. 14 November2026, 0.6.49: user reports blocked by Radar Station. Reproduced the exact native point-fire bug with RadarStation1 (25.79m x47.23m x25m): named target clear at25deg, marked point inside it rejected all13 arcs by the station itself. Descending hostile-unit contact now accepts the actual unit covering the marked point, checked by real solid-collider raycast geometry; no name matching/global collision bypass. Named targets and terrain logic retained. Obstruction diagnostics include blocker ID and intended unit/point. Final native mortar049 verifies point and named native station damage, exactly three point shells/stop, plus refusal of intervening same-name station, friendly impact and a broad TerrainCollider ridge. Wider mortar/terrain/remote acceptance remains separate.
0.6.68 F7stale fire-point marker fixed: render current queued/inflight missions and clear retained mortarPoint when complete. Native-map andF7MMB share additive/toggle queues and natural cleanup; final native real F7area mission and marker expiry pass. Area budgets3perselected crew,shared3inflight cap; target strikes3perbattery. Native point-shell null laser lookup guarded; point counts require confirmed emissions. SeeR371.

### R317 — Complete mortar target picker

**Implemented; awaiting in-game acceptance · P1**

List all valid faction-reported ground targets and accurate availability reasons. Inspect observed/stale contacts, terrain/charge checks, range and team selection. Avoid doing full trajectory searches for every row each frame. 0.6.35 shared contact snapshot now retains previously reported fixed buildings after native four-second observed window, including mortar list. General missing mobile contacts, stale reports and picker UX remain to reproduce; no live hidden unit scan added.
13 November2026: 0.6.37 retains the advanced reported-contact picker and adds independent map target/ground-point controls, selected mortar shell/mode/arc status and a three-shell-per-team area mission. Captured-unit affiliation refreshes; normal mission/remote acceptance remains. 14 November2026, 0.6.49: user reports blocked by Radar Station. Reproduced the exact native point-fire bug with RadarStation1 (25.79m x47.23m x25m): named target clear at25deg, marked point inside it rejected all13 arcs by the station itself. Descending hostile-unit contact now accepts the actual unit covering the marked point, checked by real solid-collider raycast geometry; no name matching/global collision bypass. Named targets and terrain logic retained. Obstruction diagnostics include blocker ID and intended unit/point. Final native mortar049 verifies point and named native station damage, exactly three point shells/stop, plus refusal of intervening same-name station, friendly impact and a broad TerrainCollider ridge. Wider mortar/terrain/remote acceptance remains separate.

### R276 — Dedicated three-person SAR and field-credit mode

**Implemented; awaiting in-game acceptance · P2**

RPG specialist, MANPADS operator and rifleman. Operation switch for immediate credit once the team rescues a pilot in the field or existing transport to base. 14 November 2026, 0.6.48: appended SAR_TEAM at index14 with primary rifles for all three, one RPG specialist and one MANPADS operator, $22,000, normal visibility/no GSR, native cargo/mount registration and preserved fourteen legacy IDs/hashes. Shared rescue pipeline now supports this team and CSAR_SF. Contextual F7 ACTIVE/NORMAL and AT BASE/IN FIELD controls, roster mode labels and F1 new-team defaults implemented. Field mode physically reaches friendly grounded pilots, checks obstructions excluding the target pilot capsule, completes native Capture and native player rewards once without pilot cargo. Existing escorted pilots may switch to field rescue; already boarding/embarked pilots retain their cargo/base workflow. HOLD/manual orders retain priority. Per-team mode synchronized via protocol40; all peers need0.6.48. Native sar048 exact-build fixture verifies the kit, UI host callbacks, codec, actual native player score, duplicate rejection, second-pilot auto rescue and negative eligibility cases. Ordinary/remote/crowded aircraft acceptance remains open.

**Your notes:** Notes intake, 11 November 2026 — Reconfirmed dedicated SAR roster and operation toggle for field credit without transporting pilot.
New Sticky Note reinforces a two- to three-person pilot-rescue squad with a toggle for instant field credit versus physically returning the pilot. Earlier three-person RPG, MANPADS and rifleman composition remains recorded.

### R361 — Disable passenger physics aboard transports

**Implemented; awaiting in-game acceptance · P0**

Disable independently simulated infantry bodies, collisions and force-transmitting joints while inside Ibis/Tarantula and supported cargo transports. Cover fresh native MountedCargo previews, recovered squads, late child physics and deployment/pickup transitions. Preserve real aircraft physics, native payload mass, passenger health/crash handling and outside vulnerability.0.6.45 candidate isolates only owned passenger hierarchy; cache scans at0.5s and enforce cheap fixed-step state. Transition leaves authored outside hitboxes to deployment controller while ignoring the real carrier. Restore ground/ejection physics and remove stale external joints. Controlled48-person mixed fresh/recovered Tarantula dwell: passive full hierarchy, dynamic cockpit retained, unchanged hullHP, negligible angular velocity;32 recovered add3040kg once. Actual player flight/remote breakup reproduction and acceptance remain open.

### R217 — Choose ramp, side doors or both for each transport operation

**Implemented; awaiting in-game acceptance · P0**

After 0.7.4, the user confirmed simultaneous pickup from opposite sides already works. This covers the pickup follow-up. Other door operations retain their separate evidence.

Separate configurable route policy for ground deploy, fast rope, airdrop and pickup. Modes Ramp / Side doors / Both (with optional Auto and advanced left/right choices). Only offer physically supported/clear exits; show unavailable reasons. Shared route definitions and actual passenger/cargo state, not four conflicting implementations. Chimera remains fixed wing without ropes. Ground side entry needs verified walkable stairs/ground clearance.
Sticky Note intake 9 November: reviewed note 1; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.
0.6.4 intake: Highest-priority next feature: per-operation ramp / side doors / both for ground unload, parachute, rope and pickup. Side-door pickup is explicitly included. Use physical portals and shared queues; balance multiple committed squads dynamically.
0.6.6: shared five-mode per-operation F6 routing implemented. Ground side pickup/unload exercised on native Ibis and Tarantula; separate side-air and three-rope fixtures. Exact results/hashes in RELEASE_STATUS.json. Dense, slope, single-door and remote acceptance remain; cargo-bay restrictions separate.
0.6.16: occupied-aircraft loadout/respawn safety and unknown-anchor rejection; native mixed ground, fresh ramp-rope/side-parachute, UI/reset, recovered/fresh rope and CSAR fixtures passed in recorded scope. Pilot side entry, arbitrary geometry, remote and real mission acceptance remain.
0.6.18: shared committed manifest assigns whole squads to least-loaded usable doors, choosing nearest remaining squad/door pairs. Six8-member Tarantula squads tested at16passengers per ramp/left/right with overlapping streams. Rope members balance across lanes using distance for ties. Pickup retains nearest permitted entrance. Ordinary dense/remote acceptance remains. 0.6.19 fixes ground side-door regroup anchors/slot orientation to remain outside chosen fuselage side, preserving balanced distance-based exit assignment. Six-squad all-door and mixed-cargo route fixtures retained; normal mission and remote acceptance remain.

### R190 — Restore fast concurrent entry when multiple squads reboard

**Implemented and tested (recorded scope) · P0**

After 0.7.4, the user confirmed that simultaneous pickup from opposite sides already works. This closes the immediate multi-squad pickup follow-up.

Existing parallel approach and lanes are implemented, but the requested bulk-flow behavior is unresolved: user reports two squads reducing entry to roughly two at a time slowly. Audit crowd checks and lane reservations, replace unnecessary serialization, and validate simultaneous mixed-squad pickup. R189 is a proposed means, not a proven fix or mandatory dependency.
v0.6 fixes the adjacent-row/seat sidestep deadlock and uses a 0.52m narrow-lane clearance so four measured 0.60m lanes can progress. Native Chimera two-squad pickup now completes; shared Ibis/Tarantula regressions are recorded separately.
0.6.1 combat intake (player feedback): Player still observes two equal-distance squads from opposite directions serializing at the ramp. Replace full-ramp locks with aircraft-wide spatial headway and approach-aware lane assignment; verify concurrent progress.
0.6.1: ramp reservations release after 1.15m spatial headway instead of blocking the full ramp/cabin crossing. Lanes chosen from actual arrival side; removed unnecessary multi-squad setback.
Final native scope: Ibis observed four simultaneous ramp passengers; Tarantula six, with two squads aboard in roughly 9.6 seconds. Player approach/terrain/remote cases remain open.

9 November 2026, v0.6.1 player review: Parallel multi-squad pickup remains requested and extends to configurable doors (R217). Test two equally distant squads from different angles, reduced capacity, blocked doors and casualties. Preserve actual cargo identity after boarding.
Sticky Note intake 9 November: reviewed note 3; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.
Sticky Note intake 9 November: reviewed note 7; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims. 14 November 2026, 0.6.48: native csarside regression found the pilot already aboard but one SF escort stuck at the fuselage edge. NeedsFlank now tests the exact starting point before its coarse samples, entering the existing below-hull outward escape stage. The final native Ibis rear-cargo/side-door fixture passes: original pilot and eight-member team board, selector/capacity stay consistent, explicit friendly-base handover completes and pilot cargo clears. Dense/Tarantula/ordinary/remote acceptance remains separate.
15November0.6.61: near-threshold admission0.8m,0.85m spatial headway, deterministic approach priority, no close-range sidestep crossing; temporary cross-squad physical contact suppression retains projectile hitboxes and restores contacts on cleanup. Controlled real Ibis2x8 opposite-side approach20.82s/12inside concurrently; Tarantula4x8 four-angle33.45s/21inside concurrently. Survivors, unique seats and real cargo preserved; no blocked-member teleport warnings. Dense/uneven/player/remote acceptance remains.
15November 0.6.62 retains0.6.61 near-threshold admission/headway, deterministic arrival priority and cross-squad physical-contact isolation. Exact final board061 receipt required before delivery. Existing native cases cover opposite-side2x8 Ibis and four-angle4x8 Tarantula with actual cargo/survivors/unique seats; broad ordinary terrain/dense/multi-door/remote feedback remains.

### R253 — Pickup queues wait clear of the doorway

**Implemented; awaiting in-game acceptance · P0**

Increase ramp stand-off from0.7m to2.5m and side-door stand-off by1.5m so pending arrivals wait outside the exit. Existing per-lane admission still permits concurrent approaches. Larger dense-traffic acceptance remains.

**Your notes:** Notes intake, 11 November 2026 — Special Forces returning with a pilot can walk into and damage the ramp. Stage the escort and pilot farther back.

### R236 — Fast-rope queue holds behind the portal until admission

**Implemented; awaiting in-game acceptance · P0**

Keep the next soldier physically behind the doorway while the prior occupant has not cleared safe vertical headway or their release interval. Shorten the default interval from two seconds while preserving physical separation. No pre-positioning on the occupied rope.
0.6.4 stages the next rope passenger at least 0.75m behind the exit until their scheduled admission and safe per-rope headway. Default base cadence is 1.2s, with a physical 2m headway floor; no whole-rope occupant cap.

**Your notes:** Notes intake, 11 November 2026 — Requested: try reducing physical fast-rope headway from 2 m to 1.2 m while maintaining clearance.

### R239 — Investigate front-heavy transport mass and balance

**Implemented; awaiting in-game acceptance · P1**

Latest Sticky Note: aircraft becoming front-heavy. Audit passenger count, native cargo/weapon mass, added mass, centre-of-mass application and double accounting across pickup/release. Compare Ibis/Tarantula baseline loads without changing aircraft balance blindly. 0.6.19 replaces cockpit-only passenger centre-of-mass placement with seat-weighted moments for native fresh cargo, returning survivors and seated pilots. Native mass totals preserved; controlled seat-moment, no accumulation and unload restoration tested. Actual flight handling across Ibis/Tarantula loads remains acceptance.
0.6.69: Tarantula custom/recovered infantry receiver corrected to main structural body,not detachable cockpit. CoM policy follows same receiver; dense native dynamics/mass restoration checked. SeeR372 for player report and acceptance scope.

**Your notes:** Notes intake, 11 November 2026 — Reported again: aircraft become front-heavy. Measure center of mass through load, pickup, and release.

### R219 — Physical cargo bays reduce troop space and restrict usable exits

**Implemented; awaiting in-game acceptance · P1**

Research aircraft-native front/rear cargo occupancy, footprint and walkway obstruction. Quoted proposal: each occupied bay takes 50% infantry capacity; front cargo permits ramp, rear cargo permits sides. Quote duplicated front bay; user answered not sure, so NO blanket 50% or door restriction is approved. Measure Ibis/Tarantula/Chimera profiles first and propose actual rules. Never strand existing passengers, duplicate payload or silently discard squads.
Latest user decision confirms cargo restrictions: front non-infantry cargo reserves the front half and forces infantry to rear/ramp; rear cargo reserves rear half and forces front/side doors. One occupied bay removes half troop capacity. Allow mixed native cargo plus multiple custom squads in the other bay. Geometry and mass accounting must be validated.
10 November2026 recovery0.6.15: see PATCH_NOTES_0.6.15.md and exact-DLL RELEASE_STATUS.json. Controlled native validation remains separate from ordinary player/remote acceptance. Physical native Ibis/Tarantula bay mapping, free-section seat slots, capacity/exit enforcement and mixed ground unloading/pickup implemented; airborne/rearm/remote limitations remain explicit.
0.6.16: occupied-aircraft loadout/respawn safety and unknown-anchor rejection; native mixed ground, fresh ramp-rope/side-parachute, UI/reset, recovered/fresh rope and CSAR fixtures passed in recorded scope. Pilot side entry, arbitrary geometry, remote and real mission acceptance remain.
0.6.17: pilot rescue and explicit base walk-out now use free-section seats and allowed ramp/side portals with native cargo retained. Regression reports name tested physical loadouts. Unknown third-party geometry and exhaustive dense/max mixed manifest acceptance remain open. Fresh notes2.25–26: changing front/rear cargo should reset incompatible saved infantry and automatically remove enough squads to meet the halved capacity, with clear visible feedback.

**Your notes:** Notes intake, 11 November 2026 — Requested: front cargo including missiles blocks side doors and leaves ramp access; rear cargo blocks the ramp and leaves front/side doors. Recompute half-capacity on selection and trim infantry only as needed. User also requested reset on changing native bays; prefer trimming overflow for the new workflow.

### R240 — CSAR requires explicit physical pilot drop-off at a friendly base

**Implemented; awaiting in-game acceptance · P0**

Explicitly disembark via rescued-pilot cargo/fire or F6 Drop Off. Landing alone must never award credit. Native pilot walks out before Capture completes.
0.6.17: base walk-out uses permitted ground door selection, including side-only rear-cargo configurations. Landing alone still never credits rescue. Native Capture runs only after physical disembark; same pilot/seat/cargo cleanup retained. 0.6.19 uses friendly-base centre and horizontal capture radius, retaining a parked handover briefly through native speed/radar-altitude jitter. Each original pilot still physically disembarks before native Capture. Two real pilots sequentially delivered in controlled fixture; moving away invalidates parked cache. Original player-session refusal not reproduced end to end.

**Your notes:** Notes intake, 11 November 2026 — Reported: rescued-pilot cargo entry can remain after successful base delivery. Verify UI removal and prevent duplicate rescue credit.

### R244 — Rescue additional pilots within1km and retain multi-pilot escort

**Implemented; awaiting in-game acceptance · P0**

After first pilot is secured, active SF searches within1km; previous pilots follow while another is reached. Manual map orders keep all secured pilots attached and leave the group at the chosen point awaiting pickup. Native two-pilot acquisition and45m escort fixture passed; ordinary missions/remote acceptance pending. 0.6.19 adds sequential two-pilot boarding/delivery regression to prior two-pilot map-escort fixture. First delivery must not remove or invalidate second; seats and selector slots released independently. Ordinary mission reward/large rescue/remote acceptance remain.

### R346 — Mortar supply must count a shell reserved during reload

**Implemented; awaiting in-game acceptance · P1**

Remove conflicting mortar-only inventory formula. Reuse SquadSupply.GunAmmo including the in-progress reload reservation; prevents temporary phantom ammo loss and conflicting logistics reports. Native three-shell finite-ammo/stop plus existing native supply cases validate scope.

### R256 — Reduce airdrop preparation lag before first jumper

**Implemented and tested (recorded scope) · P0**

Player reports major lag from deployment start until first soldier jumps. Native ramp/door hierarchy was rediscovered repeatedly until path pinning. Cache transforms/doors and mesh corner geometry per aircraft, refresh discovery at2s or destroyed references; reevaluate live hinge/aircraft transforms each query. Instrument airborne staging and record before-first-jumper discovery count. Original stream/mission FPS reproduction remains acceptance.
15November latest user explicitly states airdrop lag has been fixed. Mark recorded player acceptance; do not reopen preparation/performance work as the next priority.

### R304 — Four-person standard mortar team with MANPADS

**Implemented; awaiting in-game acceptance · P1**

Adds a separate ground mortar team with mortar gunner, spotter, rifleman and one native MANPADS operator. Defaults to HOLD and uses existing mortar orders, native cargo and optional standard chutes. The dedicated airborne mortar team keeps its existing identity. Compile-only checkpoint.

### R342 — Unexpected flattened living soldier pose after airborne deployment

**Implemented; awaiting in-game acceptance · P1**

User screenshot shows living paratroopers lying flat; timing uncertain. Ground-idle view retained freefall pitch/roll after culled landing. Preserve yaw, level the body and delay quiet-pose throttling until upright. Loaded-rig82deg pitch/17deg roll recovery checked in native world; actual screenshot scenario still needs player acceptance.

### R343 — Captured-building command-map affiliation refresh

**Implemented; awaiting in-game acceptance · P1**

Invalidate F7 on native Unit.HQChanged, accept current friendly affiliation from still-present reports, reject stale faction list ownership. Native reported building enemy->friendly without reopening checked. Do not recolor unchanged enemy units merely because their base is captured.

### R302 — Supply team and cargo container replenishment

**Implemented; awaiting in-game acceptance · P1**

Playtester proposes a three- to six-person supply and replenishment team. Diagnose and fix infantry replenishment from containers independently of native supply trucks.
15November selected for next implementation. A paratrooper-capable supply/replenishment team, finite real supplies, primary weapons and native container/native Rearmer accounting. Provide separate variants where crew sizes or parachute requirements differ. Independently diagnose container replenishment, not only supply trucks; prevent free/infinite ammo and keep mortar/launcher ammunition supported.
15November 0.6.62 implementation: airborne6-person600kg supply team and non-parachute4-person400kg team, native Rearmer,45m ground radius and stowed/airborne service guard. A living crew member reaches the real3D service radius; no all-members-small-radius requirement. Actual MunitionsPallet1 container and native finite stock verified with25x15.5kg cannon replenishment. Existing truck logistics retained. Remaining stock included in recovered carrier mass/COM. Native recorded scope; ordinary mission/remote logistics acceptance remains.

### R303 — Paratrooper anti-tank cannon team

**Implemented; awaiting in-game acceptance · P1**

0.6.88 replaces the shared 120 mm team cannon mesh with a detailed carriage and an elevating barrel aligned to the existing muzzle.

Explore a dedicated air-droppable AT cannon squad, including packaging, setup, native targeting and balance.
15November explicit design: six paratroopers with a120mm anti-tank cannon,25 rounds. Use existing mortar variable-charge/arc/leading/point-mission system so the gun can also fire as artillery. Functional custom shell/native damage, visible deployed cannon/elevation/traverse, finite ammo/rearm, cargo mass/capacity and actual HALO/HAHO compatibility required. More support teams with other weapons/structures, larger/smaller crews and airborne/ground-only variants; use separate cargo entries when size or airborne eligibility differs. Exact additional variants/balance remain to choose; do not count a changed weapon name as implementation.
15November 0.6.62 implementation: six-person HALO/HAHO120mm gun team with exactly25 real shells, plus an eight-person non-parachute ground120mm team. Shared mortar variable charges, leading, shallow-to-high arc obstruction search, native target/point missions and custom120mm shells; generated carriage/shield/wheels/barrel visibly emplaced and traverses/elevates. Actual custom projectile emission and finite native full rearm verified. Crew sizes/airborne availability and new cargo rows are distinct. Ordinary moving-armour combat, model polishing, actual new-team airborne/remote acceptance and further weapon/structure variants remain.
15 November0.6.63 correction: dedicated120mm gun artillery shell from native artillery definition/model/collision/contact fuse, independent of custom mortar bombs.650m/s full-charge low fire with leading; shared elevation/variable-charge indirect fallback. Corrected close-target rejection caused by the old high-branch eligibility check. Native measured649.9997m/s flight/actual vehicle damage and exactly3-shot point salvo pass.25rounds/shared rearm retained. Field/remote acceptance still pending.
15 November log follow-up: native InertialSeekerShell.SlowChecks can call IsTargetLased(null) for a point-fired shell. Separate from engineer state failure, not repaired/qualified by0.6.64; investigate independently. Dedicated gun artillery correction from0.6.63 retained.
15November0.6.66 explicit user range30km: both120mm gun profiles use30000m independent of ordinary mortar setting,including runtime range refresh. Gun/shell650m/s shared constant already gives sufficient reach. Final native cannon063 PASS both profiles/mortar5000refresh separation/clear30km solver49.80532s flight and retained actual short-range native impact/3-shot salvo. Full-distance live30km impact/ordinary combat balance still unqualified.25rounds and mortar ranges unchanged.
0.6.68 cannon correction: actual muzzle/barrel model share breech and tip; emission re-solves there. Native startup/integration vertical bias compensated; shell nose follows velocity. Exact native isolated cannon impacts/source/flight tests pass at300m,1.5km,3km,10km with other crew weapons disabled.30km nominal range/25rounds retained; live30km,moving armour,terrain and remote acceptance pending.

### R313 — Sniper infantry engagement and one-hit accuracy

**Implemented; awaiting in-game acceptance · P1**

Fix sniper refusal against infantry. User clarified perfect accuracy and one-hit kills apply to infantry with native bullet travel and terrain obstruction. Validate moving targets, target member selection, native armor/tolerance, casualties and retargeting. 0.6.35 explicit reported/exposed infantry opportunity for snipers, zero dispersion against infantry through primary native fire, ordinary dispersion against aircraft. Native simulator hits kill surviving spotter at300m; one-shot count/ammo instrumentation inconsistent in Encyclopedia fixture, so perfect accuracy/one-shot guarantee remains unverified. See Review/SNIPER035_LIMITATION.md.
0.6.45: native target-body visibility selection and authoritative member velocity now feed AimSolver. Dedicated heavy sniper uses zero infantry dispersion and a separate immutable native BulletSim infantry damage profile; ordinary vehicle/aircraft profile stays72. Native mission fixture now includes real MissionStatsTracker so shot accounting can finish (old syntheticHQ threw after bullet emission). Controlled native stationary and moving surviving-spotter single-shot/ammo checks in combat045; final exact evidence will be recorded in release status. This proves these exposed300m cases, not perfect hits at every distance/obstruction or remote acceptance.

### R315 — Invulnerable sniper spotter

**Implemented; awaiting in-game acceptance · P1**

Reproduce a sniper team whose shooter dies but spotter survives incoming fire. Check hitbox state, correct UnitPart on colliders, inherited tolerance, target selection and casualty synchronization. 0.6.35 surviving spotter retained live collider after shooter casualty, native aim selected its body, and native bullets killed it. Invulnerability not reproduced in this controlled setup. Original mission/counterfire/remote reproduction remains open.
0.6.45: living spotter remains damageable/targetable after shooter casualty; body-aware native AimSolver retargets it and native bullets kill it. Controlled stationary/moving cases cover this casualty arrangement. Original player mission/counterfire/remote reproduction remains open.

### R329 — Embedded snipers below dedicated heavy sniper team

**Implemented; awaiting in-game acceptance · P2**

Use less powerful precision weapons for sniper roles embedded in ordinary squads. Keep the dedicated two-person Heavy Sniper Team clearly superior in long-range precision, while balancing roles and costs. Coordinate with R312/R313 and the planned loadout overhaul.
0.6.45: embedded Role.Sniper in standard/assault/SF squads now uses distinct7.62 DMR:26 native pierce,840m/s,1400m,20-round magazine/four reserves,finite reload and normal range-dependent spread. Uses rifle mesh with existing DMR optic/handling. Dedicated SNIPER_TEAM keeps2700m low-rate.50 and exclusive precision-infantry damage profile. No indices/hashes/types changed; broader balance/cost overhaul R323 remains planned.

### R330 — Stationary spotter spotting scope

**Implemented; awaiting in-game acceptance · P2**

Give the sniper spotter a visible spotting scope while stationary and not firing its primary. Restore gun handling during movement/combat, align hands, preserve native sensors and avoid making the spotter invulnerable.
0.6.45: sniper-team spotter unfolds an actual optical telescope/tripod mesh after0.8s stationary, slings the rifle and solves both hands to scope controls. Scope packs on movement, firing target or reload; native sensor/GSR and hitboxes unchanged. Fixed legacy animation render resampling that visually undid the late pose. Native close render and sub-millimetre palm/target checks exercised; general player/remote visual acceptance pending.

### R356 — Hold fire command

**Implemented; awaiting in-game acceptance · P1**

F7 selected-squad HOLD FIRE / WEAPONS FREE button. Host-authorized state blocks every owned primary/secondary at native fire gate and stops RPG controller attempts; native trigger queues released. Do not cancel navigation. Replicate new state with protocol39. Existing planted fuses continue. Candidate0.6.44 implemented; focused native workflow evidence passes; exact final-build scope is recorded in RELEASE_STATUS.json. Ordinary player/remote acceptance remains separate. Nine exact-DLL native groups pass: workflow044, map038, light, haho, hold, allrope, para, water, camera. Player and remote acceptance not claimed.

### R357 — Clear active LZ after all committed squads land

**Implemented; awaiting in-game acceptance · P1**

Latest clarification: remove the completed LZ marker itself, not just ACTIVE status.0.6.44 tracks friendly flight IDs per saved zone, including inactive used zones, waits for every member/squad Landing/Assembling/Ready/Dead phase, then removes its saved map-marker/button and old squad assignment. Future matching aircraft plan clears; released immutable plans remain. Unused planned zones stay visible. Guard squad assignment overlay by aboard/unlanded state so completed targets cannot reappear. Focused native two-flight/button-removal check passed; remote/player acceptance pending. Nine exact-DLL native groups pass: workflow044, map038, light, haho, hold, allrope, para, water, camera. Player and remote acceptance not claimed.

### R358 — HALO/HAHO controls in F7

**Implemented; awaiting in-game acceptance · P1**

Add visible STANDARD / HALO / HAHO cycle in F7 for current supported transport. Preserve existing LZ when explicitly changing mode. Selecting a new LZ still selects HAHO automatically; released flights retain captured plans. Candidate0.6.44 implemented; focused native workflow evidence passes; exact final-build scope is recorded in RELEASE_STATUS.json. Ordinary player/remote acceptance remains separate. Nine exact-DLL native groups pass: workflow044, map038, light, haho, hold, allrope, para, water, camera. Player and remote acceptance not claimed.

### R300 — Two launchers and target splitting for MANPADS teams

**Implemented; awaiting in-game acceptance · P2**

0.6.42: both MANPADS retain native launchers; native friendly missile launches reserve already-covered aircraft, and actual IR flare-induced lock defeats bias the next launcher toward another reported, in-range unobstructed aircraft for 8 seconds. Only suitable target remains engageable. Native launch/flare/alternative/fallback fixture passed; real battle and remote acceptance pending.

### R306 — Airborne AT ambush squad

**Implemented; awaiting in-game acceptance · P1**

Approved six-person specialist composition: two AT-145, two L-ATGM, one MANPADS and one scout/marksman, all with 7.62 DMR primaries. Appended PARA_AT/index13, hash1280198253, $68,000, finite native ammunition and HALO/HAHO/LZ capability; existing roster IDs and sizes retained. Native catalogue/loadout/save lookup and actual spawned composition passed; player insertion and remote acceptance pending.

### R307 — Airborne 7.62 DMR capability

**Implemented; awaiting in-game acceptance · P1**

0.6.42: airborne riflemen (four in existing ten-man squad) and the six-person Airborne AT Team receive distinct native BulletSim 7.62 DMRs: 840m/s, 20-round magazines, configurable airborne magazine count, 176rpm deliberate fire, 1km range, lower base spread with existing range falloff, no explosive damage, native supply, recoil profile and an authored runtime optic on existing rifle rig. This is a rifle/loadout addition, not a new Blender bundle. Native live ammunition/profile checks passed; normal visual acceptance pending.

### R314 — Damage-aware building targets across weapons

**Implemented; awaiting in-game acceptance · P1**

0.6.42: shared live building-part armor gate in native turret assessment and last-moment firing across infantry primaries and secondaries, plus mortar designation and charge placement. Missile/guided-shell damage is read from actual native projectile rather than launcher label. Ignore detached/dead parts; preserve useful AT/HE/demolition targets. Corrected reversed native demolition owner/target arguments. Native armor checks passed; broader actual-building battle acceptance pending.
0.6.45 shared damage-aware target acquisition/prefire gate also rejects fully immune native ground vehicles, using live armor/HP and real projectile damage. Existing aircraft/missile targeting remains unchanged; damageable weak parts and appropriate anti-armor launchers remain eligible. Wider battlefield balance/acceptance pending.

### R250 — All-weapon native infantry resupply

**Implemented; awaiting in-game acceptance · P0**

0.6.42: native ground resupply discovery used proxy radarAlt<=1m, which can remain stale after landing. Infantry now checks every living member against registered friendly Rearmer.GetPosition/Range in 3D and performs native ProcessRearmRequest, preserving stock/costs/casualties and all station types. Bounded 2s polls only scan stations when ammo is missing. Actual DMR/AT145/LATGM/MANPADS refill with deliberately stale 50m altitude and out-of-range rejection passed; native mortar manual/range/supply regression also passed; player truck/container/slope and cannon footprint acceptance pending.
0.6.51 balance checks exercise real native full Rearm for every constructed primary/secondary type under recommended and legacy capacity profiles; optional half-ammo applies to charges too. This inventory test does not establish every player supply-container/range interaction.

**Your notes:** Notes intake, 11 November 2026 — Rearm all weapons including mortars. Reproduce failures on slopes.
New playtester note reports container replenishment still fails. Native truck rearm evidence is separate.

### R336 — Uneven-ground assembly goes underground

**Implemented; awaiting in-game acceptance · P1**

0.6.42: grounded idle soldiers periodically validate individual feet against nearby real support, with bounded layer-local correction and body clearance; moving presentation never blends below the next supported curb footprint; airborne client assembly smoothing stays at least at its authoritative supported height. No global ramp/rope/flight ground clamp and no extra per-render-frame physics scan. Raised/sloping native scene fixture passed; full uneven ground/remote acceptance pending.

### R301 — Infantry loadout rebalance and assault kit

**Implemented; awaiting in-game acceptance · P2**

Discuss infantry loadout balance. Give Assault grenade launchers, demolition charges and HEDP grenades. Review existing specialist roles before adding duplicate weapons.
12 November request: Add functional grenade launchers, carried demolition charges and HEDP grenades to Assault using native finite ammunition, damage, switching, effects and resupply. Preserve its eight-person limit and remove any mortar. 0.6.35 eight-member Assault roster has HEDP grenadier, demolition specialist, AT-145 and RPG, two HMGs, rifleman and sniper. Shared grenade/charge implementations and finite inventory types verified in catalogue/native AA fixture. Ordinary explosive engagement and resupply acceptance pending. Late0.6.35 check: arbitrary180pierce/3blast override launched but failed damage. It was removed to preserve the native40mm profile. Shared native grenade test then fired2 rounds, consumed6→4 ammo and damaged100→0HP; native partial refill and timed demolition also passed. Dedicated HEDP balance remains acceptance work.

### R296 — HALO body steering and variable descent

**Implemented; awaiting in-game acceptance · P1**

HALO remains a late-opening jump. Steer the body before opening, vary forward speed and descent angle with the remaining approach, steer around terrain, reserve individual landing positions and flare. 0.6.33 candidate implements the controller.
Exact 0.6.33 native fixture: 18.8 m/s forward body glide, 2.6–8.9 m/s canopy sink, minimum 5.7 m between HALO touchdown points. All ten HALO and all ten HAHO soldiers regrouped. Ordinary mission and remote acceptance remain open.
12 November request: Continue HALO/HAHO flight system. Use height and range to control pitch, sink and airspeed, with steeper descent for overhead marks and a visible slower flare near the ground. Replace persistent circling/tornado descent. Match body/canopy bank and pitch, arm pull and line/harness positions to actual turns and control inputs. Include terrain avoidance, speed bounds and separated touchdown slots. Full dynamic pitch/bank/brake-line animation and overhead-descent update remains queued. Prior glide system retained, without claiming the newest request complete.
0.6.41: canopy horizontal speed follows remaining distance/descent time, including flare; stronger early-opening braking, bounded single outbound leg and braking at the slot prevent repeated high-altitude orbits. HALO freefall speed/sink adapt to remaining range/height. Canopy/body pitch derive from actual descent angle, while native authored clips/palm suspension remain. Native155m/long-ridge/600m overhead tests land all10;600m case includes3 lower/behind members, ~170deg total leader canopy turning and <0.6m max slot error. Varied terrain/wind, real cargo-release geometry, normal/remote acceptance remain.

### R291 — Mortar teams hold position by default

**Implemented; awaiting in-game acceptance · P1**

Default newly spawned mortar teams to HOLD even with faction autonomous movement enabled. Preserve explicit player and authored mission movement. F6/F7 and fire-mode choices remain independent.
Implemented default HOLD for newly spawned mortar teams, with explicit native editor waypoints and player orders available. Existing HOLD fixture passed.
12 November request: Fresh mortar squads hold by default. Other squad types follow faction objectives by default, with explicit mission-editor HOLD and waypoints honored. Mortars default to automatic fire missions. Update descriptions and provide a migration path for existing settings. 0.6.35 declared defaults: non-mortars follow objectives, mortar teams hold (except explicit authored waypoints), automatic mortar fire. Existing settings preserved; upgrade instructions explain required F1 switches. 0.6.91 extends the Hold default to specialist and support types. Mobile infantry still follow the objective setting. Authored and explicit orders take priority.

### R308 — Manual map orders revoke objective following

**Implemented and tested (recorded scope) · P1**

When a player gives an explicit map destination to an objective-following squad, switch that squad to manual movement and disable autonomous objective resumption. Both menus must display this and explicitly restore delegation when requested. 0.6.35 native player map destination clears autonomous following and cached objective at the actual ground dispatcher. Native HOLD/map/UI regression passes. Removed conflicting legacy re-cache of previous objective.

### R309 — Range-bounded AA aircraft preference

**Implemented and tested (recorded scope) · P1**

Interpret aircraft preference as active when an eligible known aircraft is within weapon range plus 500 m. Aircraft outside that envelope should not suppress ground opportunities. Apply the same rule when selecting alternative spread-fire targets. 0.6.35 AA preference and alternate-target eligibility share aircraft-range+500m gate. Native AA fixture verifies nearby aircraft veto and distant aircraft no longer suppressing ground fire.

### R310 — Nonexplosive 12.7 HMG ammunition

**Implemented and tested (recorded scope) · P1**

Every infantry 12.7 mm HMG uses a nonexplosive native projectile and matching effects, including donor/inherited explosive state. Keep 23 mm cannon ammunition separate. Verify a real shot. 0.6.35 inspection confirms 12.7 HMG has zero blast damage and no guided/explosive projectile. This damage profile already existed; no new HE ammo removal claimed. 0.7.15 assigns stock 12.7 mm muzzle, impact and audio assets from the native HMG emplacement to all nine infantry HMGs. The controlled host verifies a native damaging shot, ammo consumption and the stock impact callback. Ordinary audio balance and remote effects remain open.

### R311 — Road detour comparison

**Implemented and tested (recorded scope) · P1**

Compare native route distance/cost with a checked direct route. Choose cross-country when significantly shorter, including a 3 km direct destination with a long sideways/twisty road. Preserve obstacle and steep-slope checks, native orders and bounded path planning. 0.6.35 compares native route length with direct distance. A road detour over 1.5x and over 100m longer can be replaced after bounded terrain/grade/body-clearance sampling (up to5km). Existing per-step movement checks remain. Native U-route obstacle course passes: blocked direct stays on road; removing wall allows shortcut. 3km normal mission acceptance pending.

### R312 — Sniper 2.7 km range

**Implemented; awaiting in-game acceptance · P1**

Increase the intended dedicated sniper range to 2700 m with matching targeting, ammunition lifetime, lead, and visual feedback. Consider shared squad snipers separately in the balance stage. 0.6.35 sniper range2700m, native bullet lifetime7s. Configuration checked; live normal-mission hit testing at2.7km pending.

### R316 — Longer-range small-arms firefights

**Implemented; awaiting in-game acceptance · P1**

Increase rifle and applicable gun reach for fights around 1 km, with a range-dependent native accuracy model. Balance dispersion, hit probability, native lead and bullet lifetime so engagements depend on accuracy and cover as well as range. 0.6.35 declared rifle reach1100m, seven-second bullet lifetime, native per-fire angular spread increases with distance from250m through1100m. Existing F1 range override retained. Ordinary1km engagement/balance acceptance pending.

### R318 — Reported building picker

**Implemented; awaiting in-game acceptance · P1**

Fix no reported buildings when known eligible buildings exist. Align UI and server knowledge checks and demolition capability, retain native faction reports and paging. 0.6.35 known fixed buildings remain eligible in shared UI/server contact filters after native Observed expires at4s. Previously known hostile building must still exist in faction report database. Ordinary demolition UI acceptance pending.

### R320 — Close ramp after final airborne exit

**Implemented; awaiting in-game acceptance · P1**

Release only the doors used by a drop as soon as the final passenger clears the aircraft. Do not wait for landing or regrouping. Keep manual-open and other active door users respected. 0.6.35 found unconditional ramp hold in AirDrop.Render despite correct waiting-only tick logic. Render now holds only while waiting passengers/active ramp ropers remain. Automatic door idle grace/manual-open/other users retained. New native airborne regression checks no ramp timer renewal after last exit.

### R321 — Two guided lightweight airborne launchers

**Implemented; awaiting in-game acceptance · P1**

0.6.38: two existing riflemen in the unchanged ten-man Paratrooper Infantry Squad gain secondary L-ATGM launchers; all existing primary guns and specialist roles stay. Own lightweight missile definition clones the native AT-145 seeker/motor/fuse/damage with mass-matched motor and prompt native guidance; vehicle-only filtering at selection and firing, native LOS/safety checks, finite rounds and rearming. Default 1 round per operator; F1 Paratrooper Ammunition/LightGuidedATRounds (1-4, restart). Existing light-RPG shoulder model reused. Actual native 300m vehicle impact/damage, emission and rearm checked. This is gameplay-oriented native optical guidance, not NLAW PLOS or top-attack. Normal moving-target/terrain/multiplayer acceptance remains. Top attack requested separately inR352; not enabled in0.6.39.

### R274 — Separate interactive F7 command map

**Implemented; awaiting in-game acceptance · P2**

Independent infantry multi-select, other units dimmed, last-sortie deployments highlighted, commands above and below, middle-click mortar target point and paratrooper LZ marking. No cockpit targeting changes.
12 November request: After this reliability update implement the separate F7 map and low-UI mode. Support own multi-selection without aircraft target-lock changes, last-sortie highlighting, squad move/HOLD/objective commands, mortar point fires, demolition/building selection and multiple per-team LZs. Keep native map available. 0.6.36: separate native-terrain F7 map, own multi/box selection, zoom/pan, dim reported context, native right-click movement with separated squad destinations, contextual commands, individual recovered/fresh cargo LZs, LZ pins, last local transport highlights and list fallback. Native world fixture checks independent selection/material and fresh-cargo transfer. Arbitrary mortar ground-point fires, editable multi-waypoint routines and complete map UX/remote acceptance remain unfinished. Reported hostile unit targeting reuses existing mortar orders.
13 November2026: 0.6.37 completes the cut-short core map point-mission control: middle-click supported land for three shells per selected team, repeat point button, existing demolition building orders, selected-team/mortar sidebar, scaling icons, ownership refresh and landed-LZ cleanup. Controlled native world checks cover these paths. Ordinary mouse/mission/remote and late-join acceptance remain open. R203 multi-step routines and R322 editor authoring remain distinct, not claimed implemented.

**Your notes:** Notes intake, 11 November 2026 — F7 map should also accept custom mortar aimpoints and unit targets; middle click with mortars selected marks the aimpoint.

### R324 — Higher airborne deployment speed

**Implemented; awaiting in-game acceptance · P1**

0.6.50 preserves independent standard/HALO/HAHO maximum speeds while removing minimum heights per latest user instruction. No new arbitrary6000m compatibility cutoff or4000-6000m forbidden gap.

Previous checkpoints (history):
Increase maximum paratrooper release speed with independent HALO/HAHO envelopes, safe aircraft exit separation, copied plan, and correct warnings. Verify real high-speed multi-squad exit. 0.6.35 declared HALO and HAHO release speeds250m/s with configurable ceiling300m/s. Retains saved user limits; real high-speed multi-squad release acceptance pending.

### R289 — Crew-served 23 mm airborne AA cannon and aircraft lead

**Implemented; awaiting in-game acceptance · P1**

0.6.72: PortableAAView shares standalone native23mm mesh hierarchy with PARA_AA, visual-only copy without duplicate logic/collision/network unit; old placeholder tripod hidden when deployed. Muzzle follows copied barrel tip and actual gun direction. Exact workflow072 checks mesh identity, stable muzzle and no duplicate weapons/colliders. Player combat appearance/aim and remote acceptance remain open.

Previous scope/history:
PARA_AA keeps its stable index and five-soldier roster; its machine-gun slot is now a deployed 23 mm cannon (970 m/s, 105 pierce, 1.5 blast, two 50-round belts, 500 rpm, 1,700 m, -8/+82 degrees, anti-air 1.0) and the MANPADS operator keeps the native launcher with the paratrooper missile allowance. The cannon fires only while dug in and stationary, packs up for a native map order and redeploys on HOLD, and the crew uses the existing emplacement pose. Infantry bullet fire adds a bounded acceleration lead (24 m cap) for an aircraft that is still turning or climbing, while native lead, drag, gravity and observed-shot correction stay in the native AimSolver; steady flight adds no lead and the sniper restriction now accepts aircraft. Exact-DLL check aa029 passed with the para, moving and hold regressions in 0.6.29. Ordinary mission, player mouse and remote acceptance remain open.
0.6.30 AA focus pack: cannon resupply, spread-fire reservations and an AA-prefers-aircraft rule added on top of the cannon (see R126/R250).
12 November request: Improve native 23 mm muzzle, smoke, tracer and impact feedback and use the existing 23 mm emplacement firing audio. Set total carried ammunition to 200 and verify native resupply/cost, loaded belt plus reserves, UI counters and effects performance. 0.6.35 23mm full inventory200 rounds (50 loaded plus3 reserve belts), native supply consumption/refill checked. Native23mm audio/effect donor and improved smoke/tracer polish remain queued.
0.6.41: uses actual native Emplacement1_23mm firing clips/loop and muzzle particle systems, native-pitch audio, every-shot native tracers (size>=0.5) and reused per-gun native muzzle gas on confirmed ShotSound emissions. Existing200-round inventory, ammo cost, projectiles and damage unchanged. Native aircraft impact and muzzle-feedback counters/material references checked; source sound is verified as the real23mm emplacement asset, not a renamed rifle clip. Ordinary audible/visual feel and remote effects acceptance remain.

### R331 — Scope correction: no on-foot F7 speed sliders

**Implemented; awaiting in-game acceptance · P2**

Latest user correction 13 November: they did not request on-foot speed controls in F7. Candidate sliders have been removed completely. Keep existing F1 settings and F6 transport tempo only. This row preserves the audit history; it is not a new feature request and is not planned for later reintroduction.

### R332 — CSAR pilot smoke within five kilometres

**Implemented; awaiting in-game acceptance · P1**

Friendly downed pilots deploy visible smoke when a friendly player aircraft carrying CSAR or Special Forces is within5km. Define cooldown and eligibility, use native smoke/effects where possible, preserve knowledge and multiplayer authority, and avoid continuous smoke spam.
0.6.40 adds local visual pilot signals using native GameAssets.contactSmoke particles: living, grounded, uncaptured friendly pilot within5km of the local player aircraft carrying Special Forces. Smoke emits20s with120s cooldown; stops on boarding, loss of eligibility, leaving range or destruction. No new contacts or rescue credits are generated. One-second staggered checks and shared2s receiver/cargo cache limit repeated work. Native emitters/materials, actual carried rescue-team detection, range/stop/cooldown checked. This is local cosmetic presentation; shared trigger visibility to other players and ordinary weather/distance readability remain open.
15November0.6.61: user specifically requests more visible SAR pilot signal smoke. Increased native particle density5→20/s, size1.4→2.8–4.2m with growth, lifetime7→10–13s and rise1.3→2.2m/s. Existing native materials,5km gate,20s signal and120s cooldown retained; distance/weather/player readability still awaits acceptance.
15November 0.6.62 native visual fixture confirms active larger20/s green pilot signal emitters, materials and screenshots.5km/20s signal/120s cooldown retained. Distant/night/weather readability and ordinary multi-pilot/remote acceptance remain.

0.6.77 replaces the intermittent native pilot particles with a persistent mesh plume. Enemy pilots are red and friendly pilots green within 5 km. The isolated game rendered enemy red and recovered after the display was disabled.

### R337 — Airborne mortar team gains two-round MANPADS

**Implemented; awaiting in-game acceptance · P2**

0.6.38: existing five-man Paratrooper Mortar Team is Mortar / Rifle / Rifle / MANPADS / Recon. Replaces the fallback RPG with a MANPADS operator, retaining a primary carbine and the recon spotter. Up to 2 missiles, bounded by existing paratrooper specialist-ammo setting. Native roster/primary/launcher/ammo checks passed. Separate four-person standard mortar team and five-person AA preset are unchanged. Normal deployment/combat acceptance remains.

### R338 — Horizontal paratrooper pose after uneven landing

**Implemented; awaiting in-game acceptance · P1**

Covered by the 0.6.37 grounded-pose correction, not rebuilt as a new feature: stationary ground facing keeps yaw but clears freefall pitch/roll; quiet animation throttling waits until upright. Native loaded-rig 82deg/17deg recovery checked. Overlaps R342; both IDs retained to preserve the Sticky Note and screenshot intake. Normal uneven-landing acceptance remains.

### R298 — Regular and advanced infantry UI modes

**Implemented; awaiting in-game acceptance · P2**

0.6.38: actual F6 LOW UI MODE / SHOW ADVANCED changes the controls and reflows categorized scrolling content. Low mode retains normal pickup/deploy/jump/LZ and supported door choices. Advanced reveals readiness, transport tempo, manual doors, detailed manifest and diagnostics. Unsupported rope controls are hidden; live rope release and rescued-pilot delivery remain contextual. Preference is local F1 Interface/F6LowUIMode. F6 and F7 close each other to avoid overlap. F7 already has simple/contextual and Advanced modes. Native callback/reflow/screenshots checked; ordinary mouse/resolution/remote acceptance remains.

### R273 — Track falling squads on the map and in spectator view

**Implemented; awaiting in-game acceptance · P1**

Track the living formation from first release through landing in standard, HALO and HAHO. Verify UI and remote behavior.
0.6.28 adds a shared presentation center from live airborne members to native tactical-map, HUD and orbit tracking. Standard, HALO and HAHO use the same source. Ordinary mission mouse input and remote acceptance remain open. 0.6.36 independent F7 map positions an airborne squad icon from its living released soldiers rather than the stale vehicle origin. Native tactical-map icon and spectator-camera tracking still need their separate acceptance/fix.
13 November2026 latest user explicitly confirms this is already in the mod and excludes it from the next work. Preserve existing airborne tracking/spectator implementation; do not rebuild it. Further defects need new evidence.0.6.41 does not change that system.

### R340 — Bounded player-session frame hitch capture

**Implemented and tested (recorded scope) · P0**

0.6.36 F6 TRACE30S captures at most16384 frames over30seconds with last-frame Unity counters, previous Plugin maintenance time, GC collections, sampled heap, squad count, F7 state and concurrent game-process count. Automatic CSV export under mod Diagnostics, no per-frame file writes and no idle profiler recorders. Native fixture verifies bounded completion and CSV output. A real hitch reproduction from the player is still required; this is not itself an FPS fix.
13 November2026: Player provided a30s/2202-frame trace containing the visible repeating graph pattern. Unity samples quantize near10/20ms; main peak58.8235ms, maintenance max0.3263ms, one GC. No root cause identified. Added independent Stopwatch wall_ms for future captures. User describes playable approximately60FPS but sharp exact graph dips; recurring pacing remains open.
0.6.59: added frame-cap/present waits, FrameTiming CPU/GPU/resolution/focus metadata and allocation-counter calibration. Runtime zero-valued allocation stub marked unavailable(-1); GPU0 is missing data. New foreground free-flight trace needed. Existing101/6-squad player traces do not prove zero-squad root cause.
15November: real player0-squad VSync-on/off and101-squad Broomstick captures successfully recorded foreground CPU/GPU/waits/GC data; led to user-accepted VSync-off empty-flight resolution. Allocation API unavailable(-1) remains explicit; GPU/frame telemetry delayed and may be unavailable in owned tests. Capture works in recorded scope; no universal attribution claim.

### R341 — Map icons scale with zoom and avoid overview label clutter

**Implemented; awaiting in-game acceptance · P1**

Shrink/grow F7 markers and click tolerance with zoom, retain a small readable minimum and suppress overlapping overview labels. Controlled map scale assertion and screenshots; normal dense-mission acceptance remains. 0.6.38 also scales the text, label rectangles, LZ buttons and waypoint labels with zoom. Unit labels remain upright and hide below overview threshold; ordinary dense-mission acceptance remains.

### R344 — Remove individual LZ markers when soldiers land

**Implemented; awaiting in-game acceptance · P1**

Only carried plans or members still waiting/falling/chuting/roping draw LZ pins. Landed/regrouping members do not keep a pin; consume stored team plan at ground handoff. Native state transition check passed; remote acceptance remains. 0.6.38 distinguishes live airborne/team pins from reusable saved destination buttons: live pins clear on touchdown; deliberately saved LZ buttons remain available until REMOVE ACTIVE LZ or mission reset.

### R347 — On board and all Available squads in separate F7 lists

**Implemented; awaiting in-game acceptance · P1**

Split right sidebar into independently scrolling ON BOARD above AVAILABLE SQUADS. On board includes fresh cargo and surviving embarked teams on the current aircraft. Available includes all live friendly squads not on the current aircraft, not only selected teams. Ownership/mode gating still determines which orders are usable; no duplicate rows. Native unselected/fresh/recovered list checks and screenshot reviewed.

### R349 — Map symbols display live unit heading

**Implemented; awaiting in-game acceptance · P1**

Rotate the icon and heading chevron with unit yaw; keep labels/rings upright. Airborne heading uses released living members velocity. Stale enemy contacts retain their last confirmed heading, rather than gaining hidden orientation information. Native 95-degree icon versus upright text check passed; ordinary dense/airborne acceptance remains.

### R350 — Improve tactical-map feel after player elaboration

**Implemented and tested (recorded scope) · P2**

0.6.80 reworks F7 with a fixed map viewport, metric grid and zoom-aware scale, filterable roster, contextual orders and feedback. Native-map short commands are tracked in R391.

User requests a further map-feel pass and will elaborate after trying the current map. Preserve this as a pending design request; do not invent controls or treat current map functionality as final feel acceptance.

### R351 — Command map icon contrast and overview visibility

**Implemented; awaiting in-game acceptance · P1**

0.6.39: stronger cyan/red colors, other-unit opacity raised from19/23 percent to85/90 percent, dark icon outlines, larger unit sizes and overview minimum. Infantry remains prominent; existing contact/faction rules are unchanged. Normal dense-map readability acceptance remains.

### R353 — Coordinated multi-LZ airborne insertion planning

**Implemented; awaiting in-game acceptance · P1**

0.7.4: F7 Plan Airdrop links squad numbers to saved LZ markers, assigns groups with one map click, and releases the whole assigned plan through the existing aircraft queues. The Tarantula fixture verified three fresh and three recovered teams, three destinations and a preserved HAHO override. Ordinary and remote acceptance remain open.

Current reusable active-LZ workflow is cumbersome for large coordinated insertions: e.g. six LZs require activating each destination, selecting its squad, pressing airdrop and repeating. Design a faster workflow that preserves BOTH reusable clickable active-LZ destinations and distinct per-squad/per-group landing assignments. Candidate approach for discussion: preassign squads/groups to saved LZs, show assignments clearly, then release all assigned/selected squads with one coordinated deployment action through the existing safe aircraft exit scheduler. Keep a simple active-LZ quick-drop path for unassigned squads. Define assignment precedence, selection/reassignment, partial selection, multiple aircraft, fresh/recovered cargo and failure handling; released troops retain copied plans. Coordinated means one planned launch action with normal safe sequencing, not forcing everyone through doors in the same frame. Exact interaction design remains to discuss; no code, build or installation authorized by this roadmap-only request.
0.6.40 implements assign-now/release-later: select carried airborne teams or fresh airborne cargo, click a reusable LZ, ASSIGN ACTIVE LZ; repeat for more groups. On-board rows show explicit LZ, saved buttons show assignment counts. SELECT ON BOARD + AIRDROP SELECTED sends the combined selection through existing safe exit scheduling. USE ACTIVE LZ clears assignments only for the selected airborne teams. Explicit assignments survive active-LZ switches, menu closing and jump-mode changes; released flights retain copies. Batch host validation is atomic across up to128 entries. Ordinary dense/multi-aircraft/remote acceptance remains; assignment books are not shared plan-editing or persistent mission files.

### R354 — Disable flight controls while mod menus are open

**Implemented; awaiting in-game acceptance · P1**

Prevent menu interactions from controlling the aircraft while an interactive mod menu is open, including F6 and F7. Suppress flight-axis and aircraft action inputs that conflict with menu clicks, scrolling or shortcuts, using native input/UI gating where possible. Restore normal input on menu close, Escape, destruction or mission transition without leaving controls stuck. Preserve intentional menu commands and existing pause/autopilot state. Check keyboard/mouse and controller input. Exact other-menu coverage to confirm during implementation; this is a roadmap request, not an implemented fix.
0.6.40 guards native PilotPlayerState axis/actions while F6, F7 or the custom infantry cargo panel is open. Neutralizes pitch/roll/yaw and virtual joystick, holds current throttle/collective/brake and leaves native assists/global flightControlsEnabled untouched. Closing/Escape/destruction restores normal sampling; a held closing click cannot fire until trigger release. Native patched F6/F7 callbacks checked in owned fixture. External BepInEx F1/third-party menus are not hooked; controller/mouse feel remains normal-player acceptance.

### R401 — Targetable Grasshopper supply flight

**Implemented and tested (recorded scope) · P1**

0.7.45 uses a native targetable munition with RCS 0.0005, exactly half the clean FS-20 Vortex, and no IR source. The offline native fixture verified the map icon, orbit tracking, weapon-ray collision and hostile damage without cache delivery. Live co-op remains open.

### R402 — Urban cover on manual orders and blocked routes

**Implemented and tested (recorded scope) · P1**

A squad with a manual waypoint or blocked retry takes temporary member cover, enters nearby buildings where practical and resumes the same order. New orders interrupt reactions. Physical search keeps narrower city gaps and bypasses blocked native road segments. Passed the matching scenario in a controlled native offline host. Ordinary battles and live co-op remain open.

### R403 — Infantry footsteps and distinct prone and fatal poses

**Implemented; awaiting in-game acceptance · P1**

Gait-synced positional hard-surface and grass clips. Braced aim, raised head and asymmetric legs in prone. Fatal hits use a separate collapse that supports both standing and prone starts. The native shelter badge scales to the squad icon. The controlled host decoded all six clips and passed the visible prone-to-upright transition. Subjective audio mix and the death pose still need player verification.

### R404 — Proximity-driven APC and IFV dismount

**Implemented and tested (recorded scope) · P1**

Use reported ground contacts to begin automatic dismount before exchanging fire. Vehicle proximity 325 m and infantry proximity 180 m. Keep objective staging, no airborne contact trigger, safe rear exits, and threat-aware recovery. Passed the matching scenario in a controlled native offline host. Ordinary battles and live co-op remain open. 0.7.45 adds separate F1 vehicle and infantry contact ranges, objective distance, approach look-ahead and reboarding quiet time. The approach allowance scales with closing speed and caps at 90 m.

### R405 — Gun audio and missing-target firing faults in city battles

**Implemented and tested (recorded scope) · P1**

Live logs show repeated native bullet-spawn exceptions and missing aim targets. A gun with broken audio can still emit projectiles. Missing aiming references cancel that aim cycle. Passed the matching scenario in a controlled native offline host. Ordinary battles and live co-op remain open.

### R406 — Grasshopper Fire-to-LZ workflow and powered glide

**Implemented and tested (recorded scope) · P1**

Press Fire to open the native tactical map. A clear LZ commits one rear bay release. An invalid LZ keeps the store aboard. The powered approach extends range, banks, uses a terminal parachute and creates one cache. The controlled native fixture verified the release and resupply chain and a 3 km plan from 150 m above the LZ.

### R407 — Grasshopper visuals, vertical parachute descent and touchdown audio

**Implemented and tested (recorded scope) · P1**

Rebuild the airframe, animate actual ramp wheel contact and clean separation, carry forward release velocity, and retain native targetability. Brake over the LZ, deploy the parachute from the rear and descend vertically. Remove the flame, use a native cruise-missile engine loop and add soil/stone impact and plywood break sounds. Animate the shell and canopy settling around the cache. Passed the controlled native fixture, including release on both carriers, vertical descent, positional audio and camera handoff. Live co-op and player audio balance remain open.

## Preserved raw history

- TEMPORARY_ROADMAP_HISTORY_0.6.37.md preserves the previous accumulated intake verbatim.
- TEMPORARY_ROADMAP_USER_2026-11-13.md preserves the file supplied by the user; its old statuses are historical.
- STICKY_NOTES_RAW_2026-11-12.md and STICKY_NOTES_COVERAGE_0.6.35.md preserve the earlier notes and coverage.
- No new live Sticky Notes capture is claimed during this checkpoint.
