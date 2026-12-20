# NO Infantry roadmap · 0.8.33

Updated 20 December 2026. Start with the [short-term roadmap](SHORT_TERM_ROADMAP.md). Open the [editable roadmap](ROADMAP_EDITOR.html) to add notes and export a copy of the changes. This document is a snapshot of [the underlying data](ROADMAP_DATA.json).

## Counts

These 441 records include requests, fixes and validation tasks. A tested item applies only to its recorded scope. A check on an earlier version does not certify every scenario on this release.

| State | Items |
| --- | ---: |
| T · Implemented and tested (recorded scope) | 124 |
| U · Implemented and awaiting in-game acceptance | 169 |
| P · Partially implemented | 124 |
| N · Not started | 21 |
| B · Blocked acceptance | 3 |

## Request sources

- H · Original adopted development handoff
- F · Earlier follow-up overhaul and later deferral
- L · Latest three-milestone development request
- D · Export, installation, patch notes and editable-roadmap requests
- V · User v5.1 playtest feedback and next-task backlog, 7 November
- S · Latest chat: fast-rope exploration, smaller patches and Tarantula details
- F61 · v0.6.1 player feedback, latest logs and confirmed answers, 9 November
- ST · Ten mod Sticky Notes, reviewed against current source and newer chat
- ST33 · 11 November live Sticky Notes, checked in the Windows app

## Tracked items

### R001 · Original handoff and source audit

**T** · P0 · Foundation · Phase A · H/L

Original archive and 0.4.8 source reviewed before implementation. Recovery 2026-11-08: Recovery audit reread the adopted handoff, previous Codex source and 0.5.34/0.5.35 candidates. Installed 0.5.34 exactly matches its rebuilt source hash.

### R002 · Preserve original archives and recoverable checkpoints

**T** · P0 · Foundation · Phase A · H/D

Original source/DLL retained; release archives and installation backups exist.

### R003 · BepInEx architecture and one native unit per squad

**T** · P0 · Foundation · Phase A · H/L

One squad identity with subordinate soldiers; no eight independent combat AI units.

### R004 · Eight visible soldiers and 16 for two intact squads

**T** · P0 · Foundation · Phase A · H/L

Native two-squad fixtures counted 8 + 8 and loaded all models.

### R005 · Preserve six legacy infantry types and identifiers

**T** · P0 · Foundation · Phase A · H/L

Legacy counts/keys/hashes retained; common modules reused.

### R006 · Individual hitboxes, casualties and surviving capture strength

**T** · P0 · Foundation · Phase A · H/L

Native individual casualty tests; one death does not delete the squad.

### R007 · No F8 replacement command system

**T** · P0 · Foundation · Phase A · H/F/L

F6 policy plus native map orders retained.

### R008 · Keep existing mission files safe in normal editor use

**P** · P0 · Foundation · Phase B · H/L

Lookup/serialization tested; normal old-mission load/edit/save acceptance remains. Recovery 2026-11-08: Internal definition keys and indices preserved; ordinary editor/save migration still unverified.

### R009 · Major soldier-model improvement and five distinct role loadouts

**T** · P1 · Models · Phase A · H/F

Original camouflage models, faces, gear and role weapons loaded natively.

### R010 · Reproducible Blender rig, FBX and asset generation

**T** · P1 · Models · Phase A · H

Authored blend/FBX/scripts and import validation preserved.

### R011 · Unity and Blueprinter asset pipeline actually loads

**T** · P0 · Models · Phase A · H/L

Visual bundle 0.4.5 loaded in native fixtures and installed game. Recovery 2026-11-08: Blender 4.1 exports and local Unity 2022/Blueprinter builds the 0.5.36 bundle; native fixtures load its seventeen clips.

### R012 · Shared materials, rig and distant LODs

**T** · P1 · Models · Phase A · H/L

One material per detailed soldier; fourteen bones and distant LOD verified.

### R013 · Faction appearance variation where practical

**N** · P2 · Models · Phase C · H

Optional original request; no completed faction-specific visual system recorded.

### R014 · Bring mortar/support-role visuals up to the shared standard

**P** · P2 · Models · Phase C · L

0.8.31. Portable control grips, crewed sight, carriage, positions and stowing checked. See R428.
Earlier record. 0.5.37 restores visible crew-served geometry to the detailed LOD and replaces the mortar emplacement with tube/baseplate/bipod/sight/ammunition case. Full crew animation and weapon articulation remain unfinished.
0.5.39: mortar barrel/sight now articulate separately from the baseplate and bipod. Native gun muzzle drives the visible tube; complete crew operation/reload animation remains open.
Sticky Note intake 9 November: reviewed note 8; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.
Sticky Note intake 9 November: reviewed note 9; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims. 0.6.89 rebuilds the support backpack, mortar mount, bipod and both mortar round meshes. The isolated game fixture confirms mesh loading and appearance.

### R015 · Idle, walk, run and dismount clips used

**U** · P0 · Animations · Phase A · H/F/V

Loaded clips used in native deployment/movement fixtures.
Latest feedback: Existing idle/walk/run/dismount clips load and play. New playtest feedback reports unnatural legs; animation quality is open under R023/R132 rather than rebuilding the asset pipeline. Recovery 2026-11-08: Corrected authored gait with one-direction knee flexion, plus Board/FastRope/turn clips. Native runtime loads them; final perceived motion still needs player feedback.

### R016 · Dedicated natural turn animation and turn footwork

**P** · P0 · Animations · Phase A · H/V

0.8.31. Separate turn cycles and runtime turn selection in place. Check foot sliding during abrupt changes on a real client.
Earlier record. Facing interpolation exists; dedicated turn clip and footwork are unfinished.
Latest feedback: New feedback repeats smooth turning/transition needs; preserve existing facing interpolation while improving actual footwork.
0.5.2 update: 0.5.2 keeps deployment bodies upright on sloping ramp paths and interpolates yaw. Controlled pose checks pass; dedicated turn clips and visual footwork acceptance remain unfinished.
0.5.3 consolidation: First-step cabin facing passed for every living passenger on both aircraft after increasing the in-cabin turn allowance. Dedicated natural turn footwork remains unfinished. Recovery 2026-11-08: Turn clips authored and connected for stationary grounded/cabin yaw; exact foot planting and turn quality remain polish work.
0.6.1 combat intake (player feedback): v0.6 player confirms cockpit-facing/sideways turning inside and during exit persists. Test visual root, native turret and part rotations together.
0.6.1: prepared guards retain current cabin position and completed standing state when the shared batch commits, avoiding seat rewind and a second stand/turn cycle.

### R017 · Aim and guard stance integration

**P** · P1 · Animations · Phase A · H/F/L

0.7.20 refines the rifle's running and reload poses, adds staged hand transfer to the secondary launcher, and rebuilds the unsupported rifle rail. Normal gameplay acceptance remains open.

Guard Aim/Crouch poses used; complete target elevation/stance acceptance remains.
0.6.3: guard/initial turning remains player acceptance; no broad animation rewrite or fresh asset export claimed.

### R018 · Actual-shot upper-body recoil while moving

**T** · P1 · Animations · Phase C · H/L

Prior 0.5.1 test observed Fire plus Walk/Run; final exported binary not regression-tested. Recovery 2026-11-08: Actual-shot upper-body recoil retained; current moving-recoil fixture is under review, so no new passing claim. Final native fixture with proper nearby MainCamera and final 0.5.36 bundle passed actual-shot recoil alongside walking, detailed death, casualty and independent corpse.

### R019 · Weapon reload animations

**P** · P0 · Animations · Phase C · H/V

0.8.31. Rifle reload uses the actual countdown. Loader, ammo tray, magazine and bolt movement now have independent support. Check rare weapon classes separately.
Earlier record. Native reload timing exists; visible reload animation integration not implemented.
Latest feedback: New feedback explicitly repeats unfinished reload transitions. Native reload timing is not a visible reload animation.
Sticky Note intake 9 November: reviewed note 7; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims. 14 November 2026 roadmap/source audit: the older Not started label is stale. Current SoldierAppearance has an upper-body Reload clip driven by native Gun.GetReloadProgress (ApplyReload), as also recorded in R263. Treat primary-gun reload integration as partial; launcher, specialist, crew-served and all-role visual acceptance remain open. This audit ran no gameplay test.

### R020 · Detailed death animation and independent corpse

**T** · P0 · Animations · Phase C · H/L/V

0.8.31. Standing and prone damage tests verified on the live mesh, including body persistence.
Earlier record. 0.5.1 correction compiles; previous test froze/cull-failed; final correction never launched.
Latest feedback: User requests final death/culling validation again. General v5.1 feedback is not a specific pass for that correction.
0.5.2 update: Final 0.5.1 death/culling correction is retained in 0.5.2, which loads in headless unloading fixtures. These tests do not establish detailed death animation or renderer culling acceptance; the prior failure remains separately tracked.

### R021 · Horizontal freefall and upright canopy transition

**T** · P0 · Animations · Phase A · F/L

Native animation observations passed; no new mesh required.

### R022 · Landing animation before safe movement/combat

**T** · P0 · Animations · Phase A · H/F/L

Individual landing phases and weapon inhibition verified.

### R023 · Believable feet and formation motion on uneven ground

**P** · P0 · Animations · Phase A · H/F/L/V

0.6.72: side-door step-off extends4.5m outward when support/obstacle checks allow; side regroup center margin increased radius+3 to radius+8. Ramp unchanged. Exact doors fixture passes two eight-member side pickup/unloads on Ibis/Tarantula, nearest permitted doors and three-door balance. Broader terrain/player/remote clearance appearance remains to accept.

Previous scope/history:
Staggered layout and height improvements exist; complex slopes/turns still need work.
Latest feedback: User reports unnatural leg positioning during exits/walking. Include Tarantula exit footwork and ground clipping/spacing in the acceptance criteria.
0.6.1 combat intake (player feedback): v0.6 player screenshot confirms jumping near the end of the ramp persists. Reproduce real ramp-to-ground height transition; do not accept the level-ground-only test as resolution.
0.6.1: exact ramp support calibrates shared exit anchor; support projection ends at physical ramp edge so it cannot lift the off-ramp segment. Native flat-ground motion suite passes; user location/uneven-terrain reproduction remains open.

9 November 2026, v0.6.1 player review: Player confirms infantry still jump near the ramp end; also reports visible jitter/teleports during formation changes. Treat previous flat-ground passes as limited evidence. Trace rendered ramp support, actual foot pivots, world/local handoff, configured ground offset and recovery writers; require normal Ibis/Tarantula and uneven-ground video acceptance.
Follow-up confirmation: user experiences road failures and ramp-end jumping everywhere tried, on flat pavement and terrain. Treat as widespread systemic regressions; no particular mission/location is needed before investigation.
Sticky Note intake 9 November: reviewed note 1; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.

### R024 · Seated cabin poses and boarding transitions

**U** · P0 · Animations · Phase C · H/F/L/V

Walking cabin entry exists; polished seating/continuous cabin models unfinished.
Latest feedback: User wants actual in-cabin seating, standing up, walking to doors and smooth entering/exiting, with current models.
0.5.3 consolidation: Authored Sit/StandUp clips built in bundle 0.5.3; current cabin models and front-to-back boarding work in controlled native cases. Final seating/transition quality awaits player inspection. Recovery 2026-11-08: New authored seated/stand-up/crouch/landing legs replace the old procedural correction when the new bundle is loaded. Tight cabin fit still needs player inspection.
0.5.38: Added a timed reverse sample of the existing authored StandUp clip after reaching/turning into the actual seat. Native Ibis fixture observes the transition; visuals remain the loaded 0.5.37 bundle.
Sticky Note intake 9 November: reviewed note 7; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.

### R025 · Real Ibis and Tarantula ramp/doorway anchors

**T** · P0 · Ground unload · Phase A · H/L

Native mesh anchors and physical ramp opening/hold verified.

### R026 · Infantry walk out without native vehicle reversing

**T** · P0 · Ground unload · Phase A · H/F/L

Subordinate exit sequence; native wheeled propulsion stays disabled.

### R027 · Solo squad sends two initial left/right guards

**T** · P0 · Ground unload · Phase B · F/L

Confirmed solo fixture; remaining members use one exit stream.

### R028 · Reliable two-squad detection and one guard per squad

**T** · P0 · Ground unload · Phase B · L

Server committed batch sealed before exit; one guard per original squad tested. Recovery 2026-11-08: Controlled three-squad mixed fresh/survivor session commits one shared batch with exactly two guards. Same server-owned batch membership handles two squads.

### R029 · Late unload requests cannot reassign active guards

**U** · P0 · Ground unload · Phase B · L

Ibis late request received separate batch and waited; original guards unchanged. Recovery 2026-11-08: Late-attach scheduling retained from newer source; current two/three-squad late-request interruption matrix not yet rerun.

### R030 · Remaining soldiers single-file to own regroup area

**T** · P0 · Ground unload · Phase B · L/V

Shared aircraft schedule and own-squad formation verified.
Latest feedback: Historical single-file requirement is superseded by the new natural stagger/side-by-side/zigzag request in R120. Preserve a safe shared queue where clearance requires it. Recovery 2026-11-08: Standard sequential exit retained; Hot Drop adds left/right trails behind wider guards. The original rigid single-file-only requirement was superseded.

### R031 · Guards rejoin original squads after all-outside barrier

**T** · P0 · Ground unload · Phase B · L

Both-aircraft controlled sequences passed. Recovery 2026-11-08: Controlled three-squad Hot Drop completed with guards released after followers assembled. Guards retain their own squad identities.

### R032 · Guard live hostile acquisition and engagement

**P** · P0 · Ground unload · Phase B · L

Native weapon eligibility verified; real hostile discovery/return fire not accepted.

### R033 · Smooth regroup facing and unexplained-shot fix

**P** · P0 · Ground unload · Phase A · F/L

Native yaw reset and frozen trigger reproduced; corrective fixture passed. Recovery 2026-11-08: Stationary stand/turn before initial walk; Ibis first-travel facing passes. Full corner smoothing, all native-controller handoffs and sound-source acceptance remain open.
0.5.38: Ground dismount handoff recentres the native controller on its own assembled squad while preserving every world foot/rotation, retaining separate rally offsets instead of walking back into the shared staging origin.

9 November 2026, v0.6.1 player review: Repeated turns and formation handoffs remain open. Smooth movement must be physical rather than hidden by animation. Cross-reference controller/member drift and emergency relocation in R115; preserve independent facing and native combat activation.
0.6.3 samples the animated ramp edge while it settles instead of reusing its height when the batch was sealed. Controlled Ibis motion probe is recorded separately; widespread player report remains open.

### R034 · Eliminate all interruption teleports and unsafe handoffs

**P** · P0 · Ground unload · Phase B · H/L/V

Normal pose preserved; older movement/ramp-failure safety fallbacks still remain.
Latest feedback: User reports aircraft separation after last physical exit is still problematic. Resolve the handoff without an interruption teleport; see R119.
0.5.2 update: 0.5.2 separates physical aircraft clearance from ground regrouping and retains cargo if movement cancels before the first exit. Carrier-loss survivors recover at their actual feet. Movement midway through unloading still uses legacy staging recovery; full interruption continuity is incomplete.

9 November 2026, v0.6.1 player review: Formation repositions visibly jitter/teleport. StragglerRecovery can directly relocate member transforms and correct the squad root; newest diagnostics record 65 root corrections. Audit authority and single transform ownership before adding cosmetic smoothing. Origin-rebase events alone do not prove a fault.
0.6.2: ordinary ordered movement no longer emergency-teleports valid living soldiers into formation slots. Root waits while member detours continue. Nonfinite/emergency recovery remains. Normal mission jitter acceptance open.

### R035 · Cancelled batches, guard casualties and two carriers

**P** · P0 · Ground unload · Phase B · H/L/V

Batch design coded; dedicated edge-case acceptance incomplete.
Latest feedback: New feedback repeats cancelled queues, guard casualties and two aircraft at once as dedicated acceptance cases.
0.5.2 update: 0.5.2 controlled native checks cover guard casualties, pre-first-exit cancellation, preserved ammo/identities, a second carried squad and nonoverlapping seat ranges. Existing committed/late batch regressions retained. Concurrent two-aircraft, mixed-size queues and broader cancellation acceptance remain.

### R036 · Carrier destruction preserves outside survivors correctly

**P** · P0 · Ground unload · Phase B · H/L

Injected disabled-state test exists; actual destruction propagation not proven. Recovery 2026-11-08: Crash/ejection and outside-survivor recovery exist in newer source, but current controlled crash/remote matrix not executed.

### R037 · Two separated soldiers per aircraft release wave

**T** · P0 · Airdrop · Phase B · L

Ibis four-pair cadence and distinct exit positions verified. Recovery 2026-11-08: Moving-carrier controlled survivor drop released separated pairs with per-member canopy and landing; fresh-cargo final assembly failure is separately tracked.

### R038 · Individual canopy, trajectory and landing per soldier

**T** · P0 · Airdrop · Phase A · H/L

Native canopy reference and individual landings verified.

### R039 · Shared carrier queue and unsafe pause/resume

**T** · P0 · Airdrop · Phase B · L

Waiting passengers retained; no resume burst in controlled tests. Recovery 2026-11-08: Moving-carrier pause/resume and survivors pass. Current fresh second-drop assembly failure requires diagnosis, not a general airdrop success claim. Final controlled moving fresh and returning deployments pass. Initial second fresh fixture left verified land corridor; corrected land setup passes without weakening timeout/casualty rules.

### R040 · Odd survivor count and original ID/ammo retained

**T** · P0 · Airdrop · Phase B · H/L

Seven-survivor cycle passed on both carriers.

### R041 · Early landers begin regrouping while others descend

**T** · P0 · Airdrop · Phase B · L/V

Observed movement before later parachutists landed.
Latest feedback: Early regrouping works in recorded tests; the first-landed anchor becomes stale. Adaptive central regrouping is separately added as R122. Recovery 2026-11-08: Controlled survivor drop observed early landed movement and native firing eligibility while later members remained airborne.

### R042 · Safe landed combat eligibility; airborne firing blocked

**T** · P0 · Airdrop · Phase B · L

Per-member readiness observed; live engagement is separately tracked.

### R043 · Respond to enemies attacking descending squadmates

**P** · P0 · Airdrop · Phase B · L/V

Uses native targeting; threat sharing/retaliation scenario not demonstrated.
Latest feedback: Preserve landed soldiers native threat response while regrouping, including attackers of descending members; live scenario acceptance remains.

### R044 · Blocked formation slots never trap whole squad

**P** · P0 · Airdrop · Phase B · L/V

Alternate slots/path recovery/safe hold coded; dedicated blocked-slot acceptance pending.
Latest feedback: Latest feedback repeats inaccessible/blocked formation positions near buildings and uneven terrain. Recovery 2026-11-08: Fallback slots/path retries exist; fresh second-drop completion regression and difficult terrain remain unresolved.

### R045 · Inclines and mountainside reliability

**P** · P0 · Airdrop · Phase B · F/L/V

Slope checks/sliding/recovery coded; no dedicated mountainside acceptance.
Latest feedback: Latest feedback repeats complex uneven landing terrain and mountainside recovery.

### R046 · Buildings, rooftops and inaccessible landing locations

**P** · P0 · Airdrop · Phase B · H/L/V

Building surface checks present; roof connectivity and recovery remain unverified.
Latest feedback: Latest feedback explicitly calls out building roofs and obstacles as dedicated acceptance.

### R047 · Water, low altitude and failed/dispersed landings

**P** · P0 · Airdrop · Phase B · H/L

Unsafe height/land refusal tested; full water/dispersal/impact matrix incomplete.

### R048 · All small/mixed teams use common deployment behavior

**U** · P0 · Airdrop · Phase B · F/L/V

Eligibility/codec accept 1–8; small/mixed-team scenarios not accepted.
Latest feedback: Latest feedback repeats small teams and mixed types/compositions in the test matrix.

### R049 · Manual map orders beat autonomous orders

**P** · P0 · Navigation · Phase B · F/L

36 competing native dispatches did not replace destination/cache. Recovery 2026-11-08: Native UnitCommand fixture proves manual orders resist AI takeover and retain blocked-order ownership.

9 November 2026, v0.6.1 player review: Player reports spectator tactical-map orders briefly move held squads, then stop. Reopened despite old controlled dispatch tests. Newest report contains 67 movement_order events and 159 route_blocked events; receipt is not successful traversal. Trace manual-owner metadata, Hold policy, blocked retry and native command dispatch without assuming F7 caused every navigation failure.
Sticky Note intake 9 November: reviewed note 10; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.

### R050 · Map-only hold versus native objective policy

**P** · P0 · Navigation · Phase B · F/L

Controlled policy, hold and deferred objective tests passed.
0.6.1 combat intake (player feedback): Allow per-squad objective/hold policy without forcing all squads to share one policy.

9 November 2026, v0.6.1 player review: F7 per-squad Hold/Objectives must not cancel explicit map commands. Represent default policy separately from current manual task; expose both states. Human spectator commands may need native command metadata beyond a non-null Player reference. Confirm with an actual native spectator order.
Sticky Note intake 9 November: reviewed note 10; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.

### R051 · Objectives resume after ground and air deployment

**P** · P0 · Navigation · Phase B · L

Saved native objective replays after safe completion when enabled. Recovery 2026-11-08: Real native running/faction-owned objective positions resolve; automatic resume updates the native command cache. Real mission chains still require acceptance.

9 November 2026, v0.6.1 player review: Objectives still fail in player missions. Diagnostics show objective_acquired and mission destination events, followed by blocked routes. Reopen end-to-end movement acceptance; preserve native acquisition while fixing route traversal and root/feet consistency.

### R052 · Respect explicit editor/player orders in real missions

**P** · P0 · Navigation · Phase B · H/L

Dispatcher ownership tested; full editor/mission sequence acceptance pending.

### R053 · Actual native road graph and pathfinding reuse

**P** · P0 · Navigation · Phase B · L/V

After 0.7.4, the user confirmed road routing already works. Removed the ordinary road-routing follow-up from the active queue. The broader steep-route and dynamic-hazard cases retain their recorded scope.

Native agent navigated synthetic road detour; real mission graph acceptance separate.
Latest feedback: Retain genuine native-road reuse; do not rebuild already proven native routing solely because navigation still needs broader fixes.
0.5.3 consolidation: Native road graph/agent preserved; spatial index accelerates exact segment projection and invalidates on RegenerateNetwork. Native U-shaped route and command ownership regressions passed. Recovery 2026-11-08: Native RoadPathfinding road graph/segment projection retained. Local obstacle fallback exists; current real mission routing is not accepted yet.

9 November 2026, v0.6.1 player review: No road_route events occur in either newest diagnostic export. Saved RoadBiasedNavigation=True and RoadCorridorMeters=5. Current Rebuild returns before its event for missing/remote nearest-road points; absence does not prove the native graph is unavailable. Log early rejection reasons, verify real graph connectors, and preserve native pathfinding.
0.6.2: separate native-road entry connector (up to 500m) from the configured following corridor. Native U-course and bounded held-order obstacle recovery passed exact-DLL checks; normal mission roads remain open.
0.6.2 native RoadPathfinder connector and command ownership corrections retained in 0.6.3; actual mission roads still need player verification.
10 November2026 recovery0.6.15: see PATCH_NOTES_0.6.15.md and exact-DLL RELEASE_STATUS.json. Controlled native validation remains separate from ordinary player/remote acceptance.

> Notes intake, 11 November 2026 — Close waypoints take unnecessary road detours. Compare travel cost and use direct walkable routes when faster.

### R054 · Road corridor up to 500 m and final approach

**U** · P0 · Navigation · Phase B · L

Controlled native road course used the configured corridor; 5–500 m range/final-approach behavior are implemented. All values and real mission roads have not been accepted.

9 November 2026, v0.6.1 player review: The installed corridor is still 5m, so starts farther than 5m from the nearest road reject the route. User still reports failure; 100-250m is a proposed comparison, not a settings change or proven fix. Separate the road-approach search distance from permitted route deviation if warranted. Keep the requested configurable corridor up to 500m.
0.6.2: 5m corridor no longer rejects a 30m physical approach. Native connector check passed; actual user mission acceptance remains open.
10 November2026 recovery0.6.15: see PATCH_NOTES_0.6.15.md and exact-DLL RELEASE_STATUS.json. Controlled native validation remains separate from ordinary player/remote acceptance.

### R055 · Physical no-road obstacle fallback and stuck recovery

**P** · P0 · Navigation · Phase B · L/V

Bounded local path search detoured around controlled building.
Latest feedback: Existing controlled physical detour passed; user still requests better stuck detection and recovery on real routes.
0.5.3 consolidation: Added per-detour recovery-budget reset and bounded retries of held orders. Removing a controlled enclosure resumed the same native player destination without AI takeover. Recovery 2026-11-08: Bounded local path/stuck recovery retained. Current controlled blocked recovery fixture planned; normal mission terrain acceptance remains open. Final controlled native graph projection/cache regeneration and blocked native map-order retry reached the unchanged destination after removing a temporary obstruction. Real mission terrain remains separate.

9 November 2026, v0.6.1 player review: Newest report records 456 local_detour and 159 route_blocked events, with repeated no-walkable-detour failures. Old synthetic obstacle success is insufficient. Validate root/ground elevations and collision masks before broadening bounded local searches; preserve blocked manual destinations and avoid endless retries.
10 November2026 recovery0.6.15: see PATCH_NOTES_0.6.15.md and exact-DLL RELEASE_STATUS.json. Controlled native validation remains separate from ordinary player/remote acceptance.

> Notes intake, 11 November 2026 — Special Forces got stuck during or just after unload. Logs mentioned; reproduce and trace the transition.

### R056 · Real mission roads, steep routes and dynamic hazards

**P** · P0 · Navigation · Phase B · L/V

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

### R057 · F6 available outside aircraft with aircraft-only controls hidden

**T** · P1 · Interface · Phase B · F/L

Code/native no-aircraft policy verified; actual menu clicks not verified. 0.5.4: user also requested native F6 styling; retained native UI replaces IMGUI, with compact on-foot layout, hidden aircraft commands and styled notifications. Player acceptance remains open. Recovery 2026-11-08: Controlled native UI fixture keeps on-foot navigation visible and hides aircraft-only controls. Ordinary pilot styling acceptance remains open.

### R058 · One navigation toggle without recreating command menu

**T** · P1 · Interface · Phase B · F/L

Existing F6 retained with native-objective policy toggle.

### R059 · Readable names in definitions and cargo

**T** · P1 · Interface · Phase B · L

Display metadata updated; internal identifiers retained.

### R060 · Consistent HMD, camera, map and editor names on-screen

**U** · P1 · Interface · Phase B · L

Actual GUI display acceptance pending; custom mission names must remain supported.

### R061 · Custom infantry icon in in-flight weapon selector

**U** · P1 · Interface · Phase B · F/L/V

Authored icon bound to native info; actual pilot HUD interaction pending.
Latest feedback: User reports the icon does not fit the weapon selector tab. Binding an icon is not a pass for its padding, aspect, size or actual on-screen presentation. Recovery 2026-11-08: Separate padded 192x96 role-specific HUD sprites and square map glyphs. Actual in-flight selector fit still requires pilot acceptance.
10 November2026 recovery0.6.15: see PATCH_NOTES_0.6.15.md and exact-DLL RELEASE_STATUS.json. Controlled native validation remains separate from ordinary player/remote acceptance.

### R062 · Configurable Configuration Manager pickup shortcut

**U** · P0 · Pickup · Phase B · L

Left Shift + F6 coded using KeyboardShortcut; actual key/menu interaction pending.

### R063 · Soldiers approach, queue and physically enter correct door

**T** · P0 · Pickup · Phase B · H/L/V

Both-carrier physical boarding fixtures passed.
Latest feedback: Existing controlled physical boarding passed; user now requests faster parallel entry where actual doorway width permits it (R117).
0.5.3 consolidation: Parallel native pickup tested on both aircraft, preserving IDs, casualties, ammunition and seat reservations; pickup can start all fitting nearby squads, with nearest-only setting retained. Recovery 2026-11-08: Controlled Ibis simultaneous pickup now completes in about 22.5 game seconds for seven plus eight survivors using parallel ramp lanes; closest physical doorway admission removes a reproduced deadlock.
0.6.17: native8-person SF side-door pickup found a below-fuselage start and crossing exterior approach deadlock. Members now walk outward below cabin height and can sidestep/back away with frame-size-independent separation; doorway reservations and unique seat routes retained. See exact native CSAR/mixed-cargo reports; exhaustive dense/remote traffic remains acceptance.

### R064 · Recovered squads in native selector and normal fire controls

**T** · P0 · Pickup · Phase B · L

Selective native release left other squad aboard on both carriers.

### R065 · Repeated pickup, airdrop and later ground unload

**T** · P0 · Pickup · Phase B · H/L

Complete controlled 7 + 8 survivor cargo cycles passed.

### R066 · Preserve identity, casualties, equipment and ammunition

**T** · P0 · Pickup · Phase B · H/L

Identity/casualty/partial-ammo tests passed; no replacement unit workaround. Recovery 2026-11-08: Controlled transport preserves seven/eight survivors, original IDs and partial AT ammunition. Native ammo caches now restore with magazine state.

### R067 · Exact seats, passenger mass and no duplication/value inflation

**T** · P0 · Pickup · Phase B · H/L

15 survivors = 1,425 kg; original aircraft mass restored; no duplicate selector value.
Sticky Note intake 9 November: reviewed note 10; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.

### R068 · Fresh cargo consumes exactly once without unsafe loss

**T** · P0 · Pickup · Phase B · H/L

Native Fire/cargo refusal and exactly-one-squad creation verified. Recovery 2026-11-08: Invalid native cargo fire keeps its one shot; safe retry consumes once. Mixed manifest unload consumes each fresh mount once.

### R069 · Emergency boarding abort, takeoff and carrier loss recovery

**P** · P0 · Pickup · Phase B · H/L/V

Position-preserving recovery coded; dedicated emergency acceptance not run.
Latest feedback: Latest feedback repeats emergency boarding/deboarding interruption and moving-aircraft separation; preserve casualties/cargo while fixing them.

### R070 · Extra quantities selectable from spawn/loadout menu

**U** · P1 · Cargo expansion · Phase C · F/L/V

Capacity configuration does not implement quantity selection; investigation only.
Latest feedback: Expanded scope: aircraft Infantry Cargo Configuration menu for squad counts/types beyond front/rear dropdowns, constrained by capacity/weight/space. This is not a squad weapons/equipment editor; preserve 0/1/2-squad cases and eight-member units.
0.5.3 consolidation: Native extra cargo selections and Infantry Cargo Configuration panel coded. Actual manifest spawning and selector/fire tested; ordinary spawn/rearm panel UI still needs player acceptance. 0.5.4: user confirmed the prior UI works. Cargo menu now uses native game fonts, cloned button states and panel assets with clipped scrolling; new layout awaits ordinary menu acceptance.
Sticky Note intake 9 November: reviewed note 7; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.
0.6.18: cargo editor synchronizes AFTER native LoadDefaults and applied weapon selections. Restoring a saved manifest is distinguished from editing native cargo bays; reset and native-cargo preservation remain. Freshly opened menu regression addressed; normal sortie/respawn acceptance remains.

### R071 · Continuous cabin models throughout deployment

**T** · P0 · Cargo expansion · Phase C · F/L/V

Packed models still differ from walking soldiers; disappearance gap remains.
Latest feedback: User confirms cabin models disappear before unloading. Actual current soldier models must remain in the physical cabin and walk through the doorway, not be recreated outside.
0.5.3 consolidation: Local ground continuity tested using the exact same detailed mesh instances for recovered passengers and fresh-cargo mesh transfer. Waiting airborne passengers stay visible. Remote fresh-release gaps, high-density crowding and full acceptance remain open. Recovery 2026-11-08: Controlled native selector transfers the exact visible passenger mesh instances into the deployed squad. Carried-to-exit also preserves seat world positions.
Sticky Note intake 9 November: reviewed note 7; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.

### R072 · Arbitrary mixed manifests, including eight 2-man AA teams

**T** · P1 · Cargo expansion · Phase C · F/L/V

Small definitions exist; selectable quantity/cabin packing/complete cycle not proven.
Latest feedback: Support mixed standard/assault/small-team cargo and more than two squads without breaking independent selection, drops, pickup or redeployment.
0.5.3 consolidation: Native Ibis manifest with eight two-man AA teams tested; one normal cargo fire released one team and left seven aboard. Exhaustive mixed manifests and full >2-squad pickup/airdrop cycles remain open. Recovery 2026-11-08: Controlled Ibis loadout carried eight separately selectable two-man teams; normal selector fire deployed one and retained seven.

### R073 · Updated standard 3 rifle + 2 MG + AT + AA + sniper roster

**P** · P0 · Combat · Phase B · L

Eight-member catalogue/native spawn checked.
Latest clarification: every soldier has a primary gun and a secondary launcher. Standard role roster stays eight; AA specialists have rifle + native MANPADS and AT specialists rifle + RPG.

9 November 2026, v0.6.1 player review: Latest roster direction supersedes universal RPGs: standard remains eight, with one AT-145 operator, one RPG specialist and one MANPADS operator. Practical roster: two riflemen, two machine gunners, AT-145, RPG, MANPADS, sniper; primary guns retained. Dedicated AT team remains two AT-145 plus two RPG. See R227.
Sticky Note intake 9 November: reviewed note 1; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.

### R074 · Real 7.62 rifle and 12.7 MG behavior

**T** · P0 · Combat · Phase B · L

Changed native profiles; actual bullet damage/turret/station tests passed.

### R075 · Fix close-range misses and casualty retargeting

**P** · P0 · Combat · Phase A · F/L

0.7.5 removes a precision-targeting shortcut that reported priority without setting the native target. The stock turret now commits reported infantry, using the existing native soldier aim points and damage path.

Body aiming/observed correction and sustained native hit tests passed. Recovery 2026-11-08: Native rifle/MG behavior retained, but current live opposing squad accuracy has not been re-accepted.
0.6.1 combat intake (player feedback): Combat update: improve actual small-arms accuracy, recoil, hand grip and target aim/leading; validate moving MBT at 300m and Linebreaker impact detonation.

9 November 2026, v0.6.1 player review: Combat rework remains requested: actual hit probability, native tracers, grips, recoil and effects. Do not let rifle damage hide failed launcher hits in tests; preserve specialist filtering.

### R076 · Appropriate specialist target filtering and finite ammunition

**P** · P0 · Combat · Phase B · H/L

0.7.5 reserves limited launcher targets only for launcher shots. Alternate target checks now include ammunition, native damage capability, range and line-of-fire safety. Invalid or newly friendly targets are refused.

Native roles/ammo restrictions present; full AT/AA/sniper acquisition matrix incomplete.

9 November 2026, v0.6.1 player review: User observes firing at tanks through terrain. Revalidate native hostility, direct-fire line of sight and friendly/terrain safety at actual emission, including cached native targets; known contacts are not proof of a clear shot. See R223.

### R077 · Functional anti-vehicle and installation launchers

**P** · P0 · Combat · Phase B · H/L

Native AT missile destroyed controlled installation; ordinary mission acquisition separate.
v0.6 / 0.6.0 intake: specialist AT still uses AT-145; user now requests RPG-like fast unguided arcing ammunition. Preserve old evidence but reopen behavior and aiming for this new requirement.
v0.6 / 0.6.0 replaces infantry AT-145 specialists with finite native unguided RPGs under the latest user instruction. Eight-member rosters, legacy squad keys and the MANPADS guided weapon remain. Native flight/impact regression is recorded separately.

9 November 2026, v0.6.1 player review: Infantry must retain native AT-145 capability alongside RPGs. Latest user confirms standard AT-145 specialist and RPG specialist; dedicated AT team stays two of each, all with primary guns. RPG overshoot remains reported against stationary AND moving vehicles.

### R078 · Functional short-range infantry AT weapon in every squad/team

**P** · P0 · Combat · Phase B · F/V

Visible AT tube is not the requested extra functional AT4/secondary system.
Latest feedback: Expanded to every existing squad/team: functional powerful short-range medium infantry AT (RPG-7/AT4/NLAW style), not exclusively long-range AT145 guided missiles. Preserve eight soldiers; specialist/secondary integration must be practical and native where possible.
0.5.3 consolidation: Every existing type has one finite SRAT-600 secondary alongside primary weapons. A Recon Team fired its real native guided AT-145 HEAT projectile, consumed one round and destroyed a controlled installation. This is not a separate unguided AT4 simulation. Recovery 2026-11-08: Native unguided SRAT using production DirectArc consumed finite ammo and destroyed a controlled installation target; shared secondary setup retained across all types.
v0.6 / 0.6.0 intake: live log shows repeated SRAT fire requests without ammunition consumption; old controlled target test disabled turret updates. Reproduce the enabled-turret firing path and emission timing.
v0.6 / 0.6.0 fixes native Gun idle wake-up and a secondary acquisition/fire-permission dependency. Both primary and secondary RPGs use a visible native projectile at 230 m/s with gravity and predictive low-arc aim, without AT-145 guidance/ejection.
0.6.1: secondary launcher on every soldier, native AT-145/MANPADS for designated specialists and native RPG otherwise; primary guns retained. Updated clone binding, finite ammo snapshots, weapon safety and presentation. Native/player acceptance tracked separately.

9 November 2026, v0.6.1 player review: Superseded universal-per-soldier distribution: launchers belong to designated specialists rather than ordinary riflemen. Do not remove appropriate AT-145/MANPADS capability while reducing RPGs; secondary primary-gun integration remains shared. Exact peripheral-team rosters may be discussed later.
Sticky Note intake 9 November: reviewed note 7; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.

### R079 · Specialist primary/secondary weapons where supported

**U** · P0 · Combat · Phase B · L/V

Primary native roles exist; broad secondary-weapon integration unfinished.
Latest feedback: Latest feedback again requests secondary functional AT4 weapons on additional roles. Universal short-range AT is Priority 1; retain working specialist capabilities.
0.5.3 consolidation: One secondary short-range native launcher added per type, with ammo synchronization and casualty/fire inhibition. More specialist primary/secondary combinations and a dedicated unguided AT4 remain unfinished.

9 November 2026, v0.6.1 player review: Primary gun plus appropriate specialist launcher remains desired. New R227 supersedes R215 universal secondaries; ordinary soldiers need not carry RPGs. Keep ammunition, weapon-switch poses, casualties and pickup persistence coherent.
0.6.3 restores specialist-only secondaries and primary guns for every soldier. Standard eight: two riflemen, two MG, AT-145, RPG, MANPADS, sniper. AT four: two AT-145 and two RPG. Ordinary riflemen no longer all get RPGs; legacy teams without another specialist retain one assigned RPG operator, Heavy Sniper none.

### R080 · Native faction discovery, hostility and live engagements

**P** · P0 · Combat · Phase B · H/L

Controlled target assignment is not full faction-combat acceptance. Recovery 2026-11-08: Fallback targeting now filters fresh native HQ contacts instead of scanning hidden global scene units; unknown/allied-HQ diplomacy and live battle response need wider tests.

### R081 · Stationary MG/mortar dig-in and packing for orders

**P** · P1 · Combat · Phase A · H/V

Existing controlled movement/dig-in and mortar regressions retained.
Latest feedback: Preserve working MG/mortar dig-in. Requested new 120 mm+ guided long-range mortar is separate R125; existing 81 mm arc is not that feature. Recovery 2026-11-08: Dig-in retained. Mortar native high-arc shell retirement repaired and controlled target destroyed; full autonomous mortar performance/balance still open.

### R082 · New eight-member Assault Squad selectable definition

**U** · P0 · Assault squad · Phase B · L

2 rifle, 2 MG, 2 AT, mortar, sniper; appended legacy-safe key.
0.6.1 combat intake (player feedback): Remove mortar from Assault Squad; retain eight people and preserve its internal identity.
0.6.1: Assault Squad remains eight: 3 rifle, 2 MG, 2 AT/RPG specialists and 1 sniper; no mortar.

### R083 · Native explosive combat against installations

**T** · P0 · Assault squad · Phase B · L

Guided missile and 81 mm shell each destroyed separate controlled installation.

### R084 · Grenade/explosive launcher variety beyond mortar/AT

**P** · P1 · Assault squad · Phase C · L/V

Derived weapon-variety follow-up: current AT and 81 mm explosive support are the practical basic-combat implementation. Additional grenade/launcher equipment beyond them has not been implemented.
Latest feedback: Now explicitly requested as missing functional grenades/launchers, user Priority 2. Existing AT and 81 mm support do not close this distinct request. 0.6.25 adds a finite native grenade launcher to the Paratrooper Infantry Squad. Broader grenade and assault-roster changes remain open.
0.6.26 verified the Paratrooper Infantry Squad grenade launcher in a controlled native host. Two confirmed rounds cost two grenades, destroyed the test vehicle and could be resupplied by the native rearm call. Broader grenade and assault-roster work remains open.

### R085 · Functional demolition charges, placement and retreat

**P** · P2 · Assault squad · Phase C · L/V

0.6.50 removes a verified retreat point as a mandatory precondition. Plant approach still needs a real walkable staging point/physical building wall. Longer native fuse and best-effort withdrawal remain; if no supported retreat point exists, use the supported staging point instead of refusing the demolition mission.

Previous checkpoints (history):
No charge-placement/retreat/detonation implementation; basic explosives tracked separately.
Latest feedback: User Priority 3: functional placeable demolition charges with appropriate explosive effects; placement/retreat/detonation remain unimplemented.
Sticky Note intake 9 November: reviewed note 7; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims. 0.6.25 implements a paratrooper F7 timed charge order with a supported approach, specialist placement, and withdrawal. Ordinary player and remote acceptance remain open.
0.6.26 verified the host-side order, reported-hostile eligibility, HOLD cancellation, placement, withdrawal, timed native building damage and the remaining charge in a squad snapshot. Ordinary mission F7 interaction and remote play remain open.
0.6.50 focused native workflow050 passed on the candidate; final exact-hash receipt/package scope is in RELEASE_STATUS.json. Ordinary player and remote acceptance remains open.
14 November user clarification: this preceding work is already finished; move to the next roadmap item. Retain its recorded evidence/scope and do not repeatedly select it as new work without fresh feedback.

### R086 · Sabotage interactions against defended airbase installations

**N** · P2 · Assault squad · Phase C · L/V

Optional dedicated sabotage-interaction extension, distinct from the requested practical installation attack capability already supplied by native explosive weapons. No dedicated sabotage mechanic exists.
Latest feedback: User explicitly repeats advanced sabotage as unfinished Priority 3 functionality. It remains separate from the already-tested native installation attacks.

### R087 · Independent radar, optical and firing visibility settings

**U** · P0 · Visibility · Phase A · H/F/L

Separate native configuration/catalogue values verified.
11 November feedback: Restore ordinary squad detection; reserve low signature for Recon, Special Forces and dedicated paratroopers. Current legacy config has optical 439 m, fired 660 m, and radar zero.
0.6.31 adds independent regular optical/fired/radar settings and distinct Recon, Special Forces and airborne signatures. Player detection balance is pending.

### R088 · Actual extremely low stationary/firing detection acceptance

**P** · P0 · Visibility · Phase B · H/L

No measured stationary/firing/radar detection distances; low settings alone are not proof.

### R089 · Friendly icons and visible humans despite low signatures

**P** · P1 · Visibility · Phase B · H

Icon/model bindings retained; full friendly/enemy spotting GUI matrix pending.

### R090 · Server authority, versioned packets and owner validation

**P** · P0 · Multiplayer · Phase B · H/L

Protocol/codec/requests implemented; actual remote peer acceptance pending. Recovery 2026-11-08: Protocol 21 replicates Hot Drop profile and validates commands; no remote session acceptance. Individual grounded member positions remain a material synchronization gap.

### R091 · Remote exit/boarding/airdrop visuals and casualty sync

**P** · P0 · Multiplayer · Phase B · H/L

State fields/poses coded; no accepted two-machine session. Recovery 2026-11-08: Transport snapshots exist, but independently navigated ground members and crash motion lack remote acceptance and some authoritative state.
Sticky Note intake 9 November: reviewed note 5; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.

### R092 · Late join and recovered cargo identity consistency

**P** · P0 · Multiplayer · Phase B · H/L

Pending state/version logic exists; actual late-join/cargo cycle not tested. Recovery 2026-11-08: Version matching and late-state snapshots retained; late-join ground-member consistency unverified.
0.6.16: occupied-aircraft loadout/respawn safety and unknown-anchor rejection; native mixed ground, fresh ramp-rope/side-parachute, UI/reset, recovered/fresh rope and CSAR fixtures passed in recorded scope. Pilot side entry, arbitrary geometry, remote and real mission acceptance remain.

### R093 · Bounded navigation work and shared rendering resources

**P** · P1 · Performance · Phase B · H/L

Bounded search code plus controlled detours; shared assets/LOD verified. Recovery 2026-11-08: Shared contacts, throttled probes and query budgets implemented. Newer code allocations/scan costs and 200–300-soldier sustained battle remain unmeasured.
Sticky Note intake 9 November: reviewed note 5; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.
0.6.17: added sustained256-member native movement fixture with real origin shifts and recorded actual frame-time distribution. This controlled host is not a large combat/campaign or remote performance benchmark. 0.6.20: 103-squad/759-soldier native-host ABAB cadence stress case; settled no-threat maintenance staggered around0.5s, actual weapon/contact-specific combat wake ranges, loaded-gun sleep bookkeeping, no repeated native auto-sleep repair, offscreen explicit-pose culling and no-peer snapshot skip. Controlled measured component results separate from friend stream/ordinary mission FPS.

### R094 · Sustained 200–300 soldier battle benchmark

**N** · P1 · Performance · Phase C · H/L

Historical spawn timing is not sustained movement/combat FPS or allocation testing.

### R095 · Normal Ibis hangar spawn, HUD, cold start, flight and cargo

**B** · P0 · Validation · Phase B · H/L/V

Native engine/loadout tests exist; GUI automation failed to start with kernel-assets error. This records the last failed tooling attempt on 6 November; no GUI retest was performed for this audit.
Latest feedback: New user feedback supplies partial manual observations on v5.1; complete normal hangar/HUD/cold-start/flight/selector acceptance is not thereby closed.

### R096 · Normal Tarantula pilot/editor/selector/keybind acceptance

**B** · P0 · Validation · Phase B · H/L/V

Native sequences pass; actual UI interaction blocked by same unavailable app-control tools. This records the last failed tooling attempt on 6 November; no GUI retest was performed for this audit.
Latest feedback: User specifically requests Tarantula cabin/ramp geometry and exit-position improvements. Preserve the controlled passes while accepting that normal-play visual/placement defects remain.

### R097 · Multiplayer/performance/terrain regression matrix

**P** · P0 · Validation · Phase B · H/L/V

Checklist exists; several required acceptance scenarios remain unrun.
Latest feedback: Keep dedicated small/mixed-team, casualties, cancelled queues, concurrent aircraft, emergency abort, moving-deck, roof and complex-terrain acceptance cases explicit.
0.5.2 update: 0.5.2 adds controlled native aircraft-clearance/takeoff/later carrier-loss, guard casualty and cancellation regression coverage. Actual player UI, remote peers, mixed/small teams, moving decks and sustained performance remain separate open checks.
Sticky Note intake 9 November: reviewed note 5; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.

### R098 · Playable 0.5.0 runtime/source/assets/configuration ZIP

**T** · P0 · Delivery · Phase B · H/L/D

Delivered; ZIP CRC/manifests and installer/rollback checks passed.

### R099 · User-approved installation and settings preservation

**T** · P0 · Delivery · Phase B · D

0.5.0 installed; eight types/bundle loaded; 38 prior values preserved with backup. Recovery 2026-11-08: Historical user-authorized 0.5.0 installation only. This recovery session has not installed or overwritten the normal 0.5.34 mod.
0.5.38 runtime/source ZIPs verified; user-authorized installation hash/startup checked, 99 existing settings preserved. See LOCAL_INSTALLATION_0.5.38.md.

### R100 · Latest 0.5.1 experimental downloadable package

**T** · P1 · Delivery · Phase C · D

Exported existing binary/source/assets; archive integrity checked, not runtime-tested. Recovery 2026-11-08: Historical archives preserved; new recovery build/package is additional, not an overwrite.

### R101 · Honest patch notes, source, authored assets and evidence

**T** · P1 · Delivery · Phase B · H/L/D

Full patch notes and source packages delivered; proprietary game DLLs excluded.
0.5.2 update: 0.5.0/0.5.1 deliveries retained. 0.5.2 focused deployment package includes source, existing authored assets, declared defaults, installation/rollback instructions, patch notes and native evidence. Archive integrity/source match checks are part of delivery; game assemblies excluded.
Sticky Note intake 9 November: reviewed note 8; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.
Sticky Note intake 9 November: reviewed note 9; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.

### R102 · No unnecessary proprietary redistribution or broken dependencies

**T** · P0 · Delivery · Phase A · H/L

Owned game assemblies referenced locally; own loaded bundle supplied; dependencies stated.

### R103 · Comprehensive editable master roadmap and counts

**T** · P1 · Delivery · Phase C · L/D

This audit and editable roadmap; snapshot counts use explicit unique IDs. Recovery 2026-11-08: Original 139 IDs and user notes preserved, newer requirements appended, statuses audited; offline HTML editor exports JSON for future additions.

### R104 · Support all existing APCs rather than create a new APC

**P** · P1 · APCs · Phase C · H

0.7.30 supports the six AFV6, AFV8 and Linebreaker APC/IFV variants with stock native vehicles. MSV MRAP is described as a personnel carrier and needs a verified troop compartment profile.

0.7.36 adds default capacity-matched passengers on the common host spawn path used by depots and mission vehicles.

0.8.4 (14 December 2026). See RELEASE_STATUS.json for controlled mission evidence. Live multiplayer and KAR remain open.

### R105 · Mission-editor starting infantry: None or Standard Squad

**T** · P1 · APCs · Phase C · H

0.7.30 adds None or an eight-person Infantry Squad on APCs, and None or the six-person Rifle Squad on IFVs. Exact native save/load/spawn passed. Normal editor layout remains an acceptance check.

0.7.36 defaults to one new nine-person Mechanized Infantry Squad for APCs or a six-person Mechanized Infantry Team for IFVs. Explicit None and saved legacy squad selections remain available.

### R106 · Verify per-vehicle capacity and actual exit anchors

**P** · P1 · APCs · Phase C · H

0.7.30 inspects stock hulls and uses native manpower minus three chassis crew (nine APC, six IFV). All six hulls passed a rear-exit fixture. Actual animated hatch components were absent and uneven surfaces need ordinary play.

0.7.37 aligns animated rear hatches to the common hull sill and gates initial egress on the visual opening time.

0.7.38 derives rear hatch mounting from the collision mesh and uses the original painted hull when closed.

0.8.4 (14 December 2026). See RELEASE_STATUS.json for controlled mission evidence. Live multiplayer and KAR remain open.

### R107 · Reuse animated dismount and passenger manifest modules

**P** · P1 · APCs · Phase C · H

0.7.30 reuses the squad manifest, walking pose and exit sequence. It adds a queued rear boarding path and keeps passengers concealed. Native rear hatches are static and still need visual integration.

0.7.37 hides embarked markers on both maps and adds rear hatch presentation for boarding/dismount.

0.7.38 reserves separate exit lanes for nearby carriers before egress.

0.8.4 (14 December 2026). See RELEASE_STATUS.json for controlled mission evidence. Live multiplayer and KAR remain open.

### R108 · Automatic dismount near assigned objectives

**T** · P1 · APCs · Phase C · H

0.7.30 passed automatic dismount following a native ground-vehicle destination. A parked unit with no actual command retains its squad. Auto Dismount can be changed per occupied carrier in INF/F7.

0.7.36 stages automatic dismount around 1 km from a matching active mission objective or an authored vehicle waypoint. Ordinary movement orders such as departing the depot keep the squad aboard.

0.8.4 (14 December 2026). See RELEASE_STATUS.json for controlled mission evidence. Live multiplayer and KAR remain open.

### R109 · Automatic dismount under relevant vehicle combat/attack

**T** · P1 · APCs · Phase C · H

0.7.30 passed automatic dismount from hostile ground-vehicle damage in a controlled native host. Nearby fire by the carrier can also trigger it. Distant radar contacts alone do not trigger deployment.

0.7.36 uses native gun shots, missile launches and damage from opposing ground vehicles. Aircraft engagements leave the infantry aboard.

0.8.4 (14 December 2026). See RELEASE_STATUS.json for controlled mission evidence. Live multiplayer and KAR remain open.

### R110 · APC stays as fire support; survivors regroup/reboard/redeploy

**P** · P1 · APCs · Phase C · H

0.7.30 passed the boarding, riding, dismount and survivor reboarding cycle with the original identity, casualties and ammunition. Stock carrier targeting remains in place. Combined fire support, varied terrain and remote co-op need ordinary acceptance.

0.7.36 sends dismounted infantry toward the carrier's objective and uses the carrier's native hold/resume behavior to keep it close enough to support its infantry.

0.7.38 adds native route-preserving convoy pacing and automatic survivor reboarding after combat or objective completion.

0.7.39: Capture-site ownership and persistent boarding approaches now support automatic recovery at a distance after the objective.

0.8.4 (14 December 2026). See RELEASE_STATUS.json for controlled mission evidence. Live multiplayer and KAR remain open.

### R111 · Native map orders and safe editor/save/network integration

**P** · P1 · APCs · Phase C · H

0.7.30 implements native right-click boarding, INF/F7 controls, optional mission JSON and host-authorized messages with protocol 68. Faction isolation, native spawn, automatic order handoff and packet round trips passed in a controlled host. Live co-op remains open.

0.8.4 (14 December 2026). See RELEASE_STATUS.json for controlled mission evidence. Live multiplayer and KAR remain open.

### R112 · Soldier-specific muzzle origins and aligned weapon effects

**P** · P0 · Combat · Phase A · H/L

0.7.16 restores the stock 40 mm particles at the infantry grenade launcher muzzle. The isolated native host verified all five catalogue launchers and confirmed particle playback on a live Assault grenadier shot. Player and remote acceptance remain open.

Native muzzle transforms are subordinate to member parts and native bullet tests pass. Full visible muzzle/effect alignment across roles, aiming and animations needs acceptance.
v0.6 / 0.6.0 intake: improve launcher/weapon models, aiming, muzzle placement and hand attachment, including visible projectiles.
v0.6 / 0.6.0 adds native muzzle-driven weapon-bone aiming and two-arm hand placement, plus a newly exported detailed RPG model. Secondary carried-launcher presentation and complete weapon switching/reloads remain unfinished.
0.6.1 combat intake (player feedback): Prevent low launch positions causing self-kills with infantry AT-145/RPG; use physical shoulder muzzle and terrain/friendly clearance at actual emission.

### R113 · Dead soldiers stop firing without disabling surviving members

**T** · P0 · Combat · Phase A · H/L

Native individual-casualty fixture verified the dead member cannot fire while living members remain able to fire.

### R114 · Correct currency conversion and no unrelated vehicle-price regressions

**P** · P0 · Foundation · Phase B · H/L

Million-dollar-unit conversion and squad/cargo prices were checked. Full normal aircraft/vehicle economy regression is not accepted; survivor selector value is separately verified.
Sticky Note intake 9 November: reviewed note 10; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.

### R115 · Floating-origin-safe deployment, route and passenger coordinates

**P** · P0 · Foundation · Phase B · H/L

GlobalPosition origins/routes and local member poses are implemented; codec round-trips passed. A live floating-origin shift during transport/deployment remains untested. Recovery 2026-11-08: Pinned rope endpoints now use GlobalPosition; several navigation paths already do. Full origin-shift/network matrix remains open.

9 November 2026, v0.6.1 player review: Newest export records 349 per-squad world_origin_rebased events, 65 root_offset_suspected and 65 squad_root_recovered events. Some corrections are about 170-200m; squad 272 repeated blocked-position Y changes from 758m to 956m while orders report negative local Y. These local coordinates cross origin changes and cannot prove absolute altitude. Audit globals, parent Rigidbody timing, survivor centroid and transforms together. Suspected shared cause for movement/formation/camera symptoms, not a proven root cause.
Follow-up confirmation: user experiences road failures and ramp-end jumping everywhere tried, on flat pavement and terrain. Treat as widespread systemic regressions; no particular mission/location is needed before investigation.
Sticky Note intake 9 November: reviewed note 5; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.
0.6.2: kinematic root position/rotation now committed before independent feet in the same fixed step; preserve member yaw. Group waits beyond 28m rather than outrunning survivors. Flat-ground native run with saved 0.343m offset completed with maximum member distance 8.16m. Long mission/origin/spectator acceptance open.
10 November2026 recovery0.6.15: see PATCH_NOTES_0.6.15.md and exact-DLL RELEASE_STATUS.json. Controlled native validation remains separate from ordinary player/remote acceptance.
0.6.17: ground proxy correction also handles rotation-only writers while preserving individual feet/facing. Sustained256-member native fixture completed100m manual moves through eight real rebases without layer/root drift. Original player-session80–95m writer reproduction and full transport/remote matrix remain open.

### R116 · Staggered ground formation instead of a perfect square grid

**T** · P0 · Foundation · Phase A · F/L/V

Asymmetric centered formation is already implemented; native catalogue checks verified distinct spacing and centered layouts for team sizes 2, 3, 4, 6 and 8. Uneven feet/turning remain separately tracked in R023.
Latest feedback: This earlier staggered formation is implemented, but the new mostly horizontal left/right formation supersedes its target layout; see R123.
Sticky Note intake 9 November: reviewed note 7; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.

### R117 · Parallel boarding where actual doorway space allows

**P** · P0 · Pickup · Phase B · V

Parallel boarding exists and controlled two-squad tests observed concurrent entry. The latest request identifies an unresolved slowdown to roughly two people at a time when squads converge. Broader bulk reboarding is still open under R189/R190; previous native test passes do not certify that request complete.

9 November 2026, v0.6.1 player review: Extend concurrent boarding to the chosen ramp/side/both policy, with available-route load balancing. Keep practical parallel entry rather than returning to aircraft-wide single-file. Preserve hull, terrain and vehicle collision checks.
Sticky Note intake 9 November: reviewed note 1; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.
Sticky Note intake 9 November: reviewed note 3; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.
0.6.17: native8-person SF side-door pickup found a below-fuselage start and crossing exterior approach deadlock. Members now walk outward below cabin height and can sidestep/back away with frame-size-independent separation; doorway reservations and unique seat routes retained. See exact native CSAR/mixed-cargo reports; exhaustive dense/remote traffic remains acceptance. 0.6.19 moves doorway waiting positions farther outside ramp/side portals; per-door nearest-person admission and parallel approaches remain. Mixed native cargo two-squad pickup regressions retained. No hard two-squad limit. Larger approach-angle/traffic stress remains.

> Notes intake, 11 November 2026 — Stress-test simultaneous boarding of 50 troops on a Tarantula ramp. Audit redundant path requests, building avoidance and ledge handling.

### R118 · Replace remaining old cabin passengers with current soldier models

**T** · P0 · Models · Phase B · V/S

User reports packed cabin passengers still use old models. Use the redesigned role models inside both aircraft, including continuity into walking deployment.
0.5.3 consolidation: Old packed cabin passengers replaced by current authored visuals. Bundle 0.5.3 loads with sitting/stand-up clips; same mesh instances survive local native cargo release/boarding.

### R119 · Aircraft may leave as soon as the last living passenger clears it

**T** · P0 · Ground unload · Phase B · V/S

Investigate the reported restriction/glitch when departing after the last physical exit. Separate aircraft clearance from squad regroup completion; never interrupt already-outside soldiers or lose waiting cargo. Source finding: Dismount.Tick continues to require Transport.GroundSafe during regrouping, so departure can invoke interruption after physical exits.
0.5.2 update: 0.5.2: committed group records all-clear only after every living member passes the actual ramp edge and validated ground step-off. Ground assembly then ignores carrier landed state and later loss. Controlled native Tarantula/Ibis checks record takeoff before assembly, no foot teleport, original IDs and sixteen survivors. Normal pilot and remote acceptance remain open.
Sticky Note intake 9 November: reviewed note 7; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.

### R120 · Natural staggered, zigzag or side-by-side exits instead of rigid single file

**P** · P0 · Ground unload · Phase B · V

Use small natural timing/depth variation and multiple lanes only where actual geometry permits. Preserve the reliable committed guard group and synchronized collision-safe exit scheduling. Recovery 2026-11-08: Hot Drop adds guarded split streams after the ramp; full natural side-by-side exit choreography still pending.
Sticky Note intake 9 November: reviewed note 7; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.

### R121 · Expose additional deployment timing and stagger settings

**P** · P2 · Ground unload · Phase C · V

Dismount interval/speed and pickup gathering delay already exist. Add only needed controls for stagger/parallel timing and related behavior; do not rebuild existing settings.
0.6.1 combat intake (player feedback): Add configurable up-to-40m fast ropes and higher default Tarantula capacity; retain practical cabin seating and safety.
Sticky Note intake 9 November: reviewed note 7; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.

### R122 · Adaptive central regroup point based on the landing group

**T** · P0 · Airdrop · Phase B · V

Early arrivals must move immediately, but the first landing must not permanently fix the rally point. Re-evaluate a reachable central point as more members land, with tolerances that prevent oscillation and unnecessary cross-area travel.
0.5.3 consolidation: Rally origin recomputes from actual landing points as later members arrive; centroid/continuity checks and early landed readiness passed in the controlled Ibis drop. Complex terrain acceptance remains under R045/R046.
Sticky Note intake 9 November: reviewed note 7; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.

### R123 · Mostly horizontal formation with slight stable depth variation

**N** · P0 · Foundation · Phase B · V

Spread mainly left/right with small bounded forward/back offsets, not a perfect line. Preserve useful separation, targeting and different team sizes. Supersedes the old staggered layout target in R116.
0.5.3 consolidation: Horizontal layout experiment was held back after wider approach dispersion caused boarding congestion. Proven prior layout retained; horizontal formation needs coordinated crowd/ground movement work.
Sticky Note intake 9 November: reviewed note 7; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.

### R124 · Gun engagement of helicopters and airplanes within sensible limits

**P** · P1 · Combat · Phase B · V

Some MG anti-air effectiveness exists; full infantry-gun eligibility with appropriate range/speed limits and native acquisition is not accepted. Add the requested capability without letting unsuitable targets waste ammunition.
Sticky Note intake 9 November: reviewed note 7; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims. Fresh note2.21 asks gun engagement of aircraft below500km/h; audit target-speed gates and balance rather than assuming maxSpeed1000 meets this intent.

### R125 · Long-range guided mortar of 120 mm or larger

**P** · P2 · Combat · Phase C · V

Investigate native artillery/guidance and Hexhound-style ballistic gun systems. Existing 81 mm un-guided support is not this upgrade; range, ammunition, guidance and balance require validation. Recovery 2026-11-08: Opt-in 120mm ballistic mortar exists; guided steering is NOT implemented. Native apex retirement fixed for both named mod shell types.
v0.6 / 0.6.0 implements optional native 120mm guided-shell ammunition alongside the standard 81mm guided mortar. Full 120mm long-range moving-target balance and ordinary battle acceptance remain open.

### R126 · Distribute AT145 targets to reduce unnecessary overkill

**P** · P1 · Combat · Phase B · V

Investigate multiple squad launchers selecting the same target. Reuse native targeting and narrow coordination/reservation where practical, with release on casualty/target loss rather than a separate combat AI.
Sticky Note intake 9 November: reviewed note 7; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.
0.6.30 AA focus pack: host-authoritative spread-fire reservations now cover the AT-145/RPG/MANPADS launchers and the 23 mm cannon. The first squad holds a target; another is denied only while a distinct valid contact exists and re-aims otherwise. Release is automatic on holder death, stopped fire or target loss. Exact-DLL check aa030 passed; ordinary mission and remote fire-spread feel remain open.

### R127 · Infantry Cargo Configuration option in native spawn/loadout menu

**U** · P1 · Cargo expansion · Phase C · V

Small native-menu button or cargo-entry option opens squad quantity/type controls. This configures aircraft passengers only, never individual infantry weapons, roles or composition.
0.5.3 consolidation: Infantry Cargo Configuration panel attached to native LoadoutSelector, with quantities/types and descriptions. Isolated scene loads no LoadoutSelector objects; ordinary player UI acceptance is pending. 0.5.4: user confirmed the prior UI works. Cargo menu now uses native game fonts, cloned button states and panel assets with clipped scrolling; new layout awaits ordinary menu acceptance.
Sticky Note intake 9 November: reviewed note 7; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.
10 November2026 recovery0.6.15: see PATCH_NOTES_0.6.15.md and exact-DLL RELEASE_STATUS.json. Controlled native validation remains separate from ordinary player/remote acceptance.
0.6.16: occupied-aircraft loadout/respawn safety and unknown-anchor rejection; native mixed ground, fresh ramp-rope/side-parachute, UI/reset, recovered/fresh rope and CSAR fixtures passed in recorded scope. Pilot side entry, arbitrary geometry, remote and real mission acceptance remain.

> Notes intake, 11 November 2026 — Reset button already exists. Verify reopening with restored selections and changing either native bay.

### R128 · Configurable zero/one/two/many-squad cargo manifests

**U** · P1 · Cargo expansion · Phase C · V

Preserve existing 0/1/2-squad choices; add more squad counts/types within configured and verified capacity, weight and occupied space. Examples 3x8=24 and 4x8=32 are examples, not a promised maximum.
0.5.3 consolidation: Extra selections default to eight, configurable up to 24; original slots/names stay intact. Seat/standing-space and capacity checks coded. Native Tarantula 3x8 and Ibis 8x2 cases passed; high-density standing arrangements need testing. Recovery 2026-11-08: Custom quantities/menu retained; safety cap of eight extra stations intentionally preserved. Large 50-seat/10+ selection loads are not certified.
Sticky Note intake 9 November: reviewed note 7; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.

### R129 · Each additional loaded squad independently selectable and deployable

**T** · P1 · Cargo expansion · Phase C · V

Normal aircraft selector/fire must address every extra squad, with ground unload, parachutes, pickup and redeployment, and no duplication or loss. Existing two-squad recovered-cargo tests do not close expanded fresh configurations.
0.5.3 consolidation: Native selector/fire consumed one of three Tarantula squads or eight Ibis teams and left the other fresh entries aboard. Recovered selection behavior retained. Full expanded-manifest redeployment matrix remains open. Recovery 2026-11-08: Controlled eight-team Ibis native selector/fire identity check passes; recovered entries use matching squad names/icons.

### R130 · Clear descriptions for infantry cargo configurations

**U** · P1 · Cargo expansion · Phase C · V

Describe squad types/counts, total soldiers, occupied capacity and relevant cargo rules on custom configurations or native loadout entries.
0.5.3 consolidation: Cargo WeaponInfo descriptions and panel descriptions populated from each squad definition, including member counts and short-range launcher. Native menu layout/readability unaccepted. 0.5.4: user confirmed the prior UI works. Cargo menu now uses native game fonts, cloned button states and panel assets with clipped scrolling; new layout awaits ordinary menu acceptance.
Sticky Note intake 9 November: reviewed note 7; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.

### R131 · Boarding and deployment remain correct with more than two squads

**P** · P0 · Cargo expansion · Phase C · V

0.5.38 native fixtures complete four intact squads/32 soldiers through Tarantula ground unloading and side-door roping. More-than-two-squad pickup, repeated mixed cargo cycles and all dense traffic cases remain unaccepted. Preserve the proven deployment cases while addressing reboarding.
0.6.4 intake: Latest report suggests a two-squad simultaneous pickup limit. Source has no explicit cap; test three/four simultaneous squads with capacity and doorway admission instrumented.
User retracts suspected two-squad cap. Actual remaining fault: crowding, unsafe angles and occasional helicopter damage. Prioritize concurrent approach/admission over investigating a nonexistent hard limit.

### R132 · Tarantula cabin fit and aircraft-specific path/position targeting

**P** · P0 · Ground unload · Phase B · V/S

Improve seat/standing positions, physical bay occupancy, doorway/ramp waypoints and clear exterior assembly locations. Interpret location targeting as valid movement/occupancy points; use actual Tarantula geometry rather than generic offsets.
0.5.2 update: 0.5.2 adds validated straight ground step-off beyond the actual ramp edge before fan-out, and keeps bodies upright on sloping ramp paths. Cabin seating/standing/current models, continuous cabin movement, wider lanes and visual fit/animation acceptance remain unfinished.
0.5.3 consolidation: Measured floor-based seats, front-to-back filling, current seated meshes and continuous cabin-to-ramp paths tested on both aircraft. Dense standing loads, wider/staggered exits and visual polish remain. Recovery 2026-11-08: Tarantula rear vestibule/ramp bounds retained and new poses loaded. Dense 4x8 cabin fit and every exit angle still need player inspection.
0.5.38: Tarantula bench pitch is now 0.55m, fitting 32 seated passengers inside the measured cabin while keeping rear vestibule and middle aisle. Wider-cabin standing overflow uses two side columns. Native dense-cabin screenshot inspected.

9 November 2026, v0.6.1 player review: Door/bay-aware routing must validate actual Tarantula cabin geometry, ramp edge, side-door reachability and retained troop capacity. No generic front/rear 50% rule is approved yet.
Sticky Note intake 9 November: reviewed note 8; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.
Sticky Note intake 9 November: reviewed note 9; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.
Sticky Note intake 9 November: reviewed note 10; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.

### R133 · Dedicated moving-deck deployment acceptance

**N** · P1 · Validation · Phase C · V

Test boarding/unload/landing on moving decks, including relative-platform coordinates and collision recovery. Ships-mask surface checks alone do not prove moving-deck support.

### R134 · Investigate aircraft movement during active unloading

**P** · P0 · Ground unload · Phase B · V

Keep this distinct from departure after all soldiers are clear (R119). Determine whether limited movement can preserve aircraft-relative paths and safe abort behavior while passengers remain; do not promise moving insertion before clearance testing.
0.5.2 update: Investigated 0.5.2: GroundSafe was enforced through regrouping. Post-clearance movement is now independent; movement before first release cancels into the same surviving cargo. Movement midway through unloading still uses legacy staging recovery. Aircraft-relative in-progress paths and polished emergency abort are not complete.
Sticky Note intake 9 November: reviewed note 7; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.

### R135 · Small focused patches with a user test opportunity after each

**T** · P0 · Delivery · Phase C · S/V

Adopt one observable fix/small feature, focused checks, installable package, concise notes and one user test step per release. Stop for feedback before the next scope; report blockers/checkpoint instead of silently expanding into another two-hour update.
0.5.2 update: User clarified: useful groups of related fixes per patch, rather than every tiny change separately, and no two-hour scope accumulation. 0.5.2 groups ground-clearance, ramp step-off/upright motion, cancellation and guard-casualty fixes into a testable package. User feedback on this build remains pending.

### R136 · Explore Ibis side-door fast-rope insertion; stationary low hover first

**T** · P1 · Fast-rope · Phase C · S

User chose stationary low hover for the first prototype. Source-level feasibility review is authorized now; fast-rope implementation has not started. Validate both reported side openings, native door behavior and safe ground endpoints. Cached native hierarchy confirms slidingDoor_L and slidingDoor_R; native usable opening/control validation remains. Feasibility assessment is in IBIS_FAST_ROPE_FEASIBILITY.md; investigation is not implementation. Recovery 2026-11-08: Controlled stationary low-hover Ibis rope fixture completed two mixed squads, fifteen survivors, native cargo accounting and regroup.

### R137 · Verify fast-rope door anchors, rope lanes and hover safety envelope

**T** · P1 · Fast-rope · Phase C · S

Implementation/acceptance subtask of R136: actual left/right side-door transforms, opening/clearance, stable low hover, ground/obstacle checks and controlled one-member-per-lane spacing. Recovery 2026-11-08: Actual Ibis mesh panels slide open before release; fixed door portals remain stable. Drift/tilt/height safety gates retained; more terrain and Tarantula rope acceptance remain open. User correction for 0.5.37: 0.5.36 animated the upper section only; the separate lower stairs panel also needs to fold out. Do not describe upper-section movement alone as the complete opening.

> Notes intake, 11 November 2026 — Extend clear release-envelope warnings across fast rope, ground deployment and parachute release.

### R138 · Reuse real squad cargo, casualty and authority state for roping

**T** · P1 · Fast-rope · Phase C · S

Implementation/acceptance subtask of R136: retain one squad ID, survivor/ammo/seat/mass accounting, waiting cabin members, early landed readiness, server-owned schedules and interruption/network recovery. Recovery 2026-11-08: Mixed native mission cargo and returning seven-survivor squad completed rope insertion with original identity and zero remaining cargo.
0.6.16: occupied-aircraft loadout/respawn safety and unknown-anchor rejection; native mixed ground, fresh ramp-rope/side-parachute, UI/reset, recovered/fresh rope and CSAR fixtures passed in recorded scope. Pilot side entry, arbitrary geometry, remote and real mission acceptance remain.

### R139 · Rope visuals and a dedicated descent/ground-contact animation

**U** · P1 · Fast-rope · Phase C · S

Implementation/acceptance subtask of R136: visible ropes connected to actual doors, suitable hands/body pose and controlled ground contact; no parachute/ejection workaround or cargo teleport. Recovery 2026-11-08: One visible pair of textured cables per aircraft, gravity deployment and authored FastRope pose observed. Doors close after clearance. Fine hand/rope contact and full descent aesthetics remain player review items. Superseded by the user request for 25m physical cables, black/thicker rope, automatic release, and hand/leg grip poses in 0.5.37.

### R140 · F6 Hot Drop security toggle

**T** · P1 · Hot Drop · Phase B · Recovery audit / latest user request 2026-11-08

Per-aircraft server setting, snapshotted at shared batch commit. Wider first two guards and followers behind their side. Validated initial ground paths; blocked wider perimeter falls back to standard unloading.

> Notes intake, 11 November 2026 — Polish Hot Drop with the earlier playtester’s wider in-game perimeter and staged exits.

### R141 · One manifest and deployment controls for every embarked squad

**T** · P0 · Transport · Phase B · Recovery audit / latest user request 2026-11-08

Remove separate fresh/recovered F6 action buttons; combine descriptions and ALL SQUADS ground/air/rope actions. Keep native unopened cargo and existing survivor identities internally to avoid duplication.

### R142 · Audit and focused rewrite of stacked integration failures

**T** · P0 · Recovery · Phase A · Recovery audit / latest user request 2026-11-08

Installed hash/source baseline, original compile failure, stale tests, pickup deadlock, wrong objective lookup, cached ammo and native mortar lifetime investigated. This is a focused transport/target/objective rewrite; independent AI was not discarded wholesale.
Sticky Note intake 9 November: reviewed note 4; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.

### R143 · Real Ibis side doors open and close

**T** · P1 · Fast rope · Phase B · Recovery audit / latest user request 2026-11-08

Native prefab inspection proved mesh-only panels, not BayDoor. Slide both real panels; keep closed-door-derived portals fixed. Controlled opening before descent and closing after clearance passed.

### R144 · Mortar shells survive their ballistic apex

**T** · P0 · Weapons · Phase B · Recovery audit / latest user request 2026-11-08

Native BulletSim retires slow bullets below 2% muzzle-speed squared. Scoped transpiler disables only that cutoff for our 81/120mm shell names; native trajectory, collision, damage and finite lifetime remain. Controlled 81mm shell descended and destroyed target.

### R145 · 120mm balance and predictive moving-target mortar acceptance

**P** · P1 · Weapons · Phase C · Recovery audit / latest user request 2026-11-08

Heavy ballistic configuration and origin-stable lead samples implemented. Actual heavy long-range impact, guidance request and autonomous moving-target balance remain separate work.
0.6.1 combat intake (player feedback): Increase useful standard mortar range; validate moving-target lead and charge. User approves maximum three live shells per vehicle across all friendly mortar teams; no cap for non-vehicle targets.
0.6.1 standard mortar default range increased to 2,000m, configurable to 5,000m subject to actual ballistic reach. 120mm remains optional. Existing user range values are preserved.

9 November 2026, v0.6.1 player review: Moving MBT around 1km was missed after an excessively high arc. Compare feasible charges and both ballistic roots; prefer a shorter clear flight within mortar elevation limits. Continue physical long-range work and three-live-round-per-vehicle limit; no flat guaranteed-hit shortcut. See R228.
Sticky Note intake 9 November: reviewed note 1; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.
0.6.3 selects lower feasible arc first with target leading, variable charges and full-path obstruction sampling; configured 5km has a physically sufficient maximum charge. Moving-target native result and long-range/normal-mission limits are in release evidence.
0.6.3 native 81mm moving-target case passed: 8m/s side-moving Linebreaker at about 1km, 32.34-degree launch, native target damage 200 -> 0. 120mm balance and 5km impact acceptance remain open.

### R146 · AI aircraft infantry release toggle

**U** · P1 · AI · Phase C · Recovery audit / latest user request 2026-11-08

AllowAIInfantryAircraft exists for AI-piloted cargo release only. It is not a global ban on editor, script, purchase or already-spawned infantry. Broader requested no-AI-infantry toggle remains incomplete.

0.7.31: server release retains its own independent toggle. Authored infantry cargo can fly AI sorties while automatic equipping is disabled.

### R147 · Ibis left door survives AGM-48 loadout changes

**U** · P0 · Cargo · Phase B · Recovery audit / latest user request 2026-11-08

Synthetic cargo station references were changed to stable cockpit ownership and clear native door references in newer source. Normal loadout deselection/door persistence not accepted yet.
Sticky Note intake 9 November: reviewed note 8; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.
Sticky Note intake 9 November: reviewed note 9; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.

### R148 · Role-specific HUD icons separated from map symbols

**U** · P1 · Visuals · Phase B · Recovery audit / latest user request 2026-11-08

192x96 transparent padded cargo icon per type, 64px map glyph per type. Native in-flight caption/ammo overlap still requires actual pilot screen validation.
10 November2026 recovery0.6.15: see PATCH_NOTES_0.6.15.md and exact-DLL RELEASE_STATUS.json. Controlled native validation remains separate from ordinary player/remote acceptance.

### R149 · Native F6 and cargo menu polish

**T** · P1 · UI · Phase B · Recovery audit / latest user request 2026-11-08

Both use actual game buttons, font, colors and style controllers. Controlled scrolling/callback/disabled/on-foot tests and screenshots inspected. User taste and normal hangar placement acceptance remain open.

### R150 · Correct knee flexion across gait, seated and air poses

**P** · P1 · Animation · Phase B · Recovery audit / latest user request 2026-11-08

Re-authored Blender chain alignment, non-reversing walking knees, lower crouch depth, StandUp/Board/FastRope/turn clips; build and native loading verified. All animation quality is not certified from compilation.
0.6.1 combat intake (player feedback): Player confirms guards have bent seated-looking legs. Inspect the actual guard clip and blending rather than only seated cabin IK.
0.6.1: guarding always uses standing Aim, no index-based Crouch selection. Native pose/player acceptance remains separate.
Sticky Note intake 9 November: reviewed note 8; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.
Sticky Note intake 9 November: reviewed note 9; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.

### R151 · Detailed development report for normal ChatGPT

**T** · P0 · Recovery · Phase A · Recovery audit / latest user request 2026-11-08

DEVELOPER_HANDOFF_0.5.36.md provides architecture, invariants, engine findings, implementation history, tests, known failures, tool/asset pipeline and future workflow.

### R152 · Aircraft crash ejection and survivor recovery

**P** · P1 · Crash · Phase C · Recovery audit / latest user request 2026-11-08

Newer source contains Ejected state/crash module, not the forbidden aircraft-as-infantry identity workaround. Physics, casualty, terrain and remote behavior need focused testing.
Sticky Note intake 9 November: reviewed note 5; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.

### R153 · Independent grounded member navigation

**P** · P0 · Navigation · Phase B · Recovery audit / latest user request 2026-11-08

MemberNavigation is the sole grounded member transform writer; common native squad root remains. Obstacle steps, local routes, straggler recovery and interpolation exist. Remote authoritative member position synchronization is incomplete.
Sticky Note intake 9 November: reviewed note 5; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.
10 November2026 recovery0.6.15: see PATCH_NOTES_0.6.15.md and exact-DLL RELEASE_STATUS.json. Controlled native validation remains separate from ordinary player/remote acceptance.

### R154 · Native-contact-only fallback targeting

**T** · P0 · AI · Phase B · Recovery audit / latest user request 2026-11-08

Shared half-second native faction tracking snapshots exclude unreported and expired units; controlled visibility tests pass. Wider allied diplomacy/live battlefield acquisition remains open.

### R155 · Export actionable infantry debug report

**U** · P1 · Diagnostics · Phase B · Recovery audit / latest user request 2026-11-08

F6 EXPORT DEBUG retained with diagnostics/profiling. Review exported artifacts for relevant state without bundling personal logs in public downloads.

### R156 · Existing Special Forces squad compatibility

**U** · P2 · Squads · Phase C · Recovery audit / latest user request 2026-11-08

Ninth CSAR_SF eight-person type already present in 0.5.34; retain index/hash and update stale eight-type tests. Do not claim pilot rescue merely because the squad exists.

9 November 2026, v0.6.1 player review: Special Forces must have an active rescue role, not merely remain a selectable type. User confirms dismount, reach pilot and escort pilot physically aboard. Reuse the existing Special Forces identity and original pilot; see R222.
0.6.3 per-SF active rescue/normal behaviour, saved/networked mode and native navigation added. Explicit map orders take priority. No claim of full remote rescue acceptance.

### R157 · Native CSAR interaction integration

**U** · Future · CSAR · Phase C · Recovery audit / latest user request 2026-11-08

Read-only discovery probe exists. Actual rescue pickup/scoring and mission-specific interaction are not implemented.
0.6.1 combat intake (player feedback): Approved scope: friendly ejected pilots physically board through existing transport cargo system and safe return to friendly base credits native rescue. Preserve native pilot identity/scoring.
0.6.1: real PilotDismounted boards through ramp/aisle, reserves an actual seat and payload, appears as native Rescued Pilot cargo, remains same native unit and calls native Capture only at friendly base. Controlled boarding/return passes; player reward, mission save/reload and remote acceptance remain open.
Final native pilot boarding and safe return passes, including exact seat reservation and native cargo selector. The Encyclopedia fixture supplies the native message singleton and suppresses absent mission UI only; real player reward/save/remote acceptance remains open.

9 November 2026, v0.6.1 player review: Current player reports pilot does not walk. Current CSAR directly calls pilots to aircraft and never requires Special Forces, so it does not meet the confirmed workflow. User explicitly selects Special Forces dismount/reach/escort. Trace Begin rejection, phase, path and native animation ownership; broad friendly Capture interception must not suppress native rescue indefinitely. Player rescue completion is unaccepted.
Sticky Note intake 9 November: reviewed note 1; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.
Sticky Note intake 9 November: reviewed note 4; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.
Sticky Note intake 9 November: reviewed note 6; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.
0.6.3 SF reaches original native pilot, escorts them to a landed transport with room for the team plus pilot, pilot walks/ramp-boards and remains real cargo until friendly-base return. Native safe-return completion tested separately from player reward and remote peers.
10 November2026 recovery0.6.15: see PATCH_NOTES_0.6.15.md and exact-DLL RELEASE_STATUS.json. Controlled native validation remains separate from ordinary player/remote acceptance.
0.6.17: native pilot rescue now selects permitted ramp/side entrances; shared bounded feet-space detours retry failed jobs, ignore self-collider/controlled escorts, and keep cancellation returns in global coordinates. Protocol26 pilot-pose records retained. See exact-DLL CSAR fixture reports for aircraft/occupancy coverage; normal mission rewards/remote acceptance separate.
0.6.18: rescued pilots stay attached during and after manual map orders; automatic rescue finds additional pilots within1km after the first. Controlled two-pilot45m manual escort passed. Pilot pelvis now held0.65m above measured cabin floor with seated legs; walking/drop-off restores original skeleton. See exact release evidence.

### R158 · Diagnose fresh second-drop fixture failure

**T** · P0 · Validation · Phase B · Recovery audit / latest user request 2026-11-08

Current native airdrop fixture passes survivors, paired exits, unsafe pause, canopy and early regroup, but a fresh second drop failed final eight-living assembly assertion. Diagnose state rather than hiding the failing test. RESOLVED controlled fixture: aircraft flew beyond the first test area into an unsafe/coastal corridor. Repositioning the second moving drop over the same verified land produced Ground with eight alive and one consumed cargo. Water safety was not bypassed.

### R159 · Current moving recoil and death fixture

**T** · P1 · Validation · Phase B · Recovery audit / latest user request 2026-11-08

0.8.31. Verified on the new rig with shot feedback, layered recoil and both casualty poses.
Earlier record. All seventeen clips load. Current recoil fixture failed layered locomotion observation; nearby main-camera setup and gait timing are being checked. Preserve failed evidence and do not claim a pass until rerun. RESOLVED fixture camera setup; final bundle passed moving recoil and death assertions. No fabricated native shot events were added.

### R160 · 0.5.36 installable recovery preview and source assets

**T** · P0 · Release · Phase B · Recovery audit / latest user request 2026-11-08

Package DLL, newly built visuals, declared defaults, source, original authored assets, pinned Blueprinter package, installation/rollback, patch notes, test evidence and roadmap. Normal installation remains unchanged. Runtime/source recovery packaging includes exact-binary native test evidence and per-file SHA256/ZIP CRC verification; normal game remains untouched.

### R161 · Main-menu Fly / hangar regression ordinary acceptance

**B** · P0 · Validation · Phase B · Recovery audit / latest user request 2026-11-08

Newer source reports all hangars unavailable while aircraft appears. Eight-station safety cap retained. Encyclopedia fixtures do not test real pilot spawning and cannot certify this blocker resolved.

### R162 · Complete Ibis split-door motion: upper slides, lower stairs fold

**U** · P1 · Fast rope · Phase B · User rope/door feedback 2026-11-08

Upper window and frame slide aft; separate lower stairs_L/R panel folds outward. Corrects the incomplete 0.5.36 upper-only opening. Native geometry inspection and visible full-opening screenshots retained.

### R163 · 25m physical Ibis ropes with ground slack and dragging

**U** · P1 · Fast rope · Phase B · User rope/door feedback 2026-11-08

Two 101-point constrained cables with 25m rest material, gravity, terrain contact, ground slack and dragging. Controlled length/31m aircraft-translation/ground/codec tests pass; ordinary terrain and helicopter load feedback are not certified.

### R164 · Release ropes automatically after the last soldier clears

**U** · P1 · Fast rope · Phase B · User rope/door feedback 2026-11-08

Detach both upper endpoints shortly after the final waiting/descending passenger clears. Released cables continue falling and settle independently; doors close. Released debris expires after 60 seconds and sleeps when settled.

### R165 · Black thicker fast-rope profile

**U** · P1 · Visuals · Phase B · User rope/door feedback 2026-11-08

Dark charcoal/black braided texture and 64mm presentation diameter, increased from the previous 46mm cable.

### R166 · Hands and legs grip the simulated rope

**U** · P1 · Animation · Phase B · User rope/door feedback 2026-11-08

0.8.31. FastRope clip verified during the actual Ibis insertion. Check the relative hand and leg positions at high lateral movement in a live game.
Earlier record. Presentation two-bone IK aligns hands and bent legs/boots around the actual cable. Bone-only pose adjustments preserve native hitboxes and ammo. Refined hand contact still requires visual player feedback.

### R167 · Sling the primary weapon during rope descent

**U** · P1 · Animation · Phase B · User rope/door feedback 2026-11-08

New original authored Weapon bone in five role prefabs moves the primary weapon to the back/side during FastRope, freeing hands. Blender export and Unity/Blueprinter rebuild required; old bundle cannot supply this.

### R168 · Install 0.5.36 and the following validated patch

**T** · P1 · Release · Phase B · User rope/door feedback 2026-11-08

Both user-authorized installations completed. 0.5.36 retained as rollback; 0.5.37 DLL/bundle match verified release hashes. Configuration bytes unchanged at installation; normal startup subsequently preserved all 96 existing setting values and appended 3 defaults. Installed mod stack reached the main menu without error/exception log entries. This verifies installation/startup, not player mission acceptance.

### R169 · Authoritative rope particle snapshots and detached operations

**P** · P1 · Multiplayer · Phase B · User rope/door feedback 2026-11-08

Protocol 22 adds bounded 1234-byte pair snapshots with unique operation IDs, attached/detached state and origin-stable coordinates; clients display server points. Remote and late-join sessions still need acceptance.

### R170 · Use normal native vehicle objective selection plus editor waypoints

**P** · P0 · Navigation · Phase B · User logs and short-term roadmap 2026-11-08

Implemented in 0.5.37 and retained in 0.5.38: native MissionPosition objective selection, real UnitCommand dispatch, native road pathfinding and configurable corridor up to 500m. Manual map orders take priority over faction objectives and editor waypoints. Controlled selection/ownership/routing tests pass; actual mission objective behavior still needs player verification.

9 November 2026, v0.6.1 player review: New logs demonstrate native objectives are acquired in some cases but squads fail traversal. Preserve acquisition and editor objectives while fixing road connectors, coordinate consistency, stuck recovery and explicit map priority. User considers current navigation unreliable.
Sticky Note intake 9 November: reviewed note 2; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.
Sticky Note intake 9 November: reviewed note 5; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.

### R171 · Resolve the two logged post-airdrop regroup deadlocks

**U** · P0 · Regrouping · Phase B · User logs and short-term roadmap 2026-11-08

Implemented regroup fixes: terrain support/detours, bounded settled handoff and preserved world feet; controlled 20m-dispersed landing reproduction passes. 0.5.38 adds separate squad assembly areas. Universal mountain/building reliability is still partial under R044-R046.
Sticky Note intake 9 November: reviewed note 2; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.

### R172 · Retry all native selector cargo after an unsafe release

**U** · P0 · Cargo · Phase B · User logs and short-term roadmap 2026-11-08

Implemented unsafe-release retry repair before native cargo-station index advancement. Controlled normal-selector test refuses moving release, then releases all three remaining squads once stationary. F6 is not required for that tested recovery; ordinary player verification remains.
Sticky Note intake 9 November: reviewed note 2; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.

### R173 · Prevent mortar fire at or through the transport during insertion

**U** · P0 · Combat · Phase B · User logs and short-term roadmap 2026-11-08

Implemented mortar firing inhibition during insertion/regrouping, near the last transport, while its ropes remain attached and against aircraft/friendly targets, with initial-arc clearance checks. Native safety and ballistic installation-damage tests pass; user combat acceptance remains.
Sticky Note intake 9 November: reviewed note 2; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.

### R174 · Fresh squads visibly sit in aircraft

**U** · P0 · Cabin · Phase B · User logs and short-term roadmap 2026-11-08

Fresh seated passengers use the actual Sit clip. 0.5.38 supports 32 seated Tarantula soldiers and preserves standing overflow for larger loads. Native loaded-pose checks and cabin screenshot exist; overflow is intentionally not all seated.
Sticky Note intake 9 November: reviewed note 2; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.

### R175 · Stand and queue before the ramp finishes opening

**P** · P1 · Deployment · Phase B · User logs and short-term roadmap 2026-11-08

Implemented: initial nearest passengers prepare while ramp opens; crossing waits for actual door clearance and completed stand-up. Removed the arbitrary 2.5s floor. Remaining work: verify consistently immediate response, closest-seat guard choice under the one-guard-per-squad rule, and every multi-squad exit/animation variant. Do not mark the complete requested sequence accepted.
v0.6 / 0.6.0 intake: player observed cockpit/side/ramp turns and about 80cm upward step at Ibis ramp exit. Investigate prep-to-commit path changes, native orientation and ramp surface sampling.
v0.6 / 0.6.0 corrects pre-open rear direction, previews shared-batch guard selection, budgets actual initial turns and slows tight aisle corners enough for body yaw. Ramp ray fallback now selects nearest support rather than any higher face. The reported 80cm rise was not reproduced on level-ground native fixtures; terrain-specific player acceptance remains open.

9 November 2026, v0.6.1 player review: Retain immediate preparation while doors open and nearest-exit ordering; player still reports ramp jumping and the recent turning regression. Expand acceptance to selected doors and mixed batches rather than considering the previous flat-ground probe conclusive.
Follow-up confirmation: user experiences road failures and ramp-end jumping everywhere tried, on flat pavement and terrain. Treat as widespread systemic regressions; no particular mission/location is needed before investigation.
Sticky Note intake 9 November: reviewed note 2; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.
Sticky Note intake 9 November: reviewed note 3; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.
0.6.3: dynamic actual ramp-edge sampling added while the native ramp settles; controlled Ibis physical motion/clearance evidence recorded. Initial turning/guard legs and normal pavement/terrain acceptance remain open.

### R176 · Shared cabin queues without clipping across squads and aircraft

**P** · P0 · Deployment · Phase B · User logs and short-term roadmap 2026-11-08

Implemented bounded cabin steps, rounded aisle turns, aircraft-wide nearest-seat lane planning, separated double-file cabin paths and open-ramp geometry. Native probes reproduce then eliminate a 1.3m catch-up jump. A complete crowd/queue solution across dense loads, late requests and all aircraft/airdrop/rope combinations is still unfinished.

9 November 2026, v0.6.1 player review: A shared route coordinator is proposed for all four operations: ground deploy, rope, parachute and pickup. Queue by actual route/doorway; spread a committed multi-squad batch across eligible exits; maintain cabin continuity and casualties. Dynamic distribution is R218; no implementation authorized by this intake.
Sticky Note intake 9 November: reviewed note 2; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.
Sticky Note intake 9 November: reviewed note 3; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.
Sticky Note intake 9 November: reviewed note 5; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.
0.6.4 intake: Latest report: next rope passenger steps onto the occupied rope before the release delay. R236 adds physical portal admission, shorter interval and headway. Fresh note2.22 requests reducing physical queue headway from2m to1.2m. Check body clearance and rope admission rather than only changing a timer.

### R177 · Tarantula left and right side-door rope insertion

**U** · P1 · Fast rope · Phase B · User logs and short-term roadmap 2026-11-08

Implemented Tarantula left/right native side-door fast-roping, including door motion and physical anchors. 0.5.38 controlled four-squad/32-person rope fixture completes. This does not implement side-door parachute airdrops; that is new R191.
Sticky Note intake 9 November: reviewed note 2; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.
Sticky Note intake 9 November: reviewed note 3; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.

### R178 · Controlled release cadence with seconds between rope occupants

**U** · P1 · Fast rope · Phase B · User logs and short-term roadmap 2026-11-08

Implemented approximately two seconds minimum between departures on each rope, with independently spaced left/right occupants and aircraft-wide scheduling. Native cadence tests pass; final visual/player acceptance remains.
Sticky Note intake 9 November: reviewed note 2; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.
Sticky Note intake 9 November: reviewed note 3; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.

### R179 · Very stealthy recon teams with native GSR

**P** · P1 · Recon · Phase B · User logs and short-term roadmap 2026-11-08

Passive recon stealth is implemented (radar multiplier 0.1, optical multiplier 0.15). Native stationary GSR integration defaults to 3.5km and reports through faction systems; component binding/range verified. Actual battlefield detection, obstruction behavior and emission/stealth balance remain unverified.
Sticky Note intake 9 November: reviewed note 1; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.
Sticky Note intake 9 November: reviewed note 2; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.
0.6.2 GSR restricted to dedicated Recon, Heavy Sniper and Special Forces types, not a sniper member inside a normal squad. Through-terrain gameplay coverage extends to ground vehicles/buildings up to 6km. Native detector callbacks pass; real mission map/HQ/remote acceptance open.

### R180 · Use only native Nuclear Option tracers

**P** · P1 · Visuals · Phase B · User logs and short-term roadmap 2026-11-08

Implemented native Gun/BulletSim tracers only; cosmetic line fallback no longer renders even if its obsolete config key is true. Native firing/damage verified; player visibility preference remains.
0.6.1 combat intake (player feedback): Player reports some guns still lack tracers. Audit every primary/secondary and native tracer source/material/ratio.
Sticky Note intake 9 November: reviewed note 2; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims. 0.6.19 increases native small-arms tracers to every shot and0.6 size by default, migrating only old3/.22 defaults once. Deliberate other values retained. Native bullet/projectile system remains; battle visibility and performance still need player acceptance.
11 November feedback: Bullets appear ineffective especially against aircraft. Check actual native Gun/BulletSim hits and damage as well as tracers.
0.6.31 restored native muzzle/impact effects, kept native tracers, and confirmed four weapons cause native aircraft part damage. Player visual acceptance is pending.

> Notes intake, 11 November 2026 — Audit native tracers on all gun types, including HMG.

### R181 · Improve actual mortar/emplacement models and firing/shell visibility

**P** · P1 · Mortar · Phase B · User logs and short-term roadmap 2026-11-08

Implemented visible mortar tube/baseplate/bipod/sight/ammo case, detailed-LOD retention, native muzzle particles and stronger native shell tracers. Native ballistic flight/impact and model rendering verified. Crew/tube articulation, firing polish and visibility in real battles remain open.
v0.6 / 0.6.0 adds articulated mortar tube and native guided-shell model/flight. Visual firing effects and full crew animation still need player acceptance and further polishing.
v0.6: native tests measure visible tube/sight elevation near 57, 65 and 59 degrees at 180, 600 and 300 metres, and traverse through north/east/south bearings. Full crew operation/reload remains unfinished.
Sticky Note intake 9 November: reviewed note 2; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims. 0.6.89 adds a new mortar mount with a hollow muzzle and sight and distinct round silhouettes at both existing scales. Only the equipment art was reviewed in the new game scene.

### R182 · Research native map-visible interceptable guided mortar support

**P** · P2 · Mortar · Phase B · User logs and short-term roadmap 2026-11-08

Inspected native Gun.guidedProjectile (MissileDefinition) and BulletSim shells: no proven separate map-visible interceptor target class for these ballistic rounds. Per user answer, keep ballistic shells; no guided-missile substitution. Further native feasibility work remains.
v0.6 / 0.6.0 intake: user asks to inspect installed Aryx Chimera mortar vehicle and current native artillery/MLRS/Hexhound support as evidence for targetable guided shell feasibility. Keep ballistic behavior until proven.
v0.6 / 0.6.0 finds actual native support: HLT-MART Gun.guidedProjectile=Shell_155mm_guided and Aryx_CRVL_1_Mortar Gun.guidedProjectile=Aryx_Mortar_81mm. New infantry shells clone the native artillery definition, not the third-party asset. Native launch, guidance class and damage-path checks are distinct from automatic interceptor and tactical-map detection acceptance.
Sticky Note intake 9 November: reviewed note 2; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.

### R183 · Prevent AI aircraft from equipping infantry cargo

**T** · P1 · AI · Phase B · User logs and short-term roadmap 2026-11-08

New AI.AllowAIInfantryLoadouts defaults false and removes infantry cargo from native AI aircraft loadout selection. Player/editor scripted loadouts and ground infantry are unaffected. Separate old AI release switch retained. Ordinary AI mission/loadout acceptance remains.
Sticky Note intake 9 November: reviewed note 2; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.
Sticky Note intake 9 November: reviewed note 8; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.
Sticky Note intake 9 November: reviewed note 9; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.

0.7.31: exact native loadout selector fixture passed for both opt-in and opt-out. Default remains off.

### R184 · Evaluate native game infantry/pilot models

**P** · P2 · Models · Phase B · User logs and short-term roadmap 2026-11-08

0.7.19 refines the stock model with a mesh-surface fit that preserves the shape of the uniform around joints, updates shading across the fitted mesh, and adds a stock-body-specific rifle stance. Native body remains experimental.

0.7.18 adds an opt-in complete Ibis appearance with uniform, body armor, gloves, trousers, boots and head from the live game. The existing animated rig and weapon meshes support it. An isolated host exercised a live standard squad and ground, cabin and airborne clip samples.

0.7.17 adds an optional native Ibis head, helmet and optics using the game material on the existing animated body. Confirmed on a live squad and all five role meshes in an isolated host, with standing, walking and seated pose checks. Stock 23 mm, MG and MANPADS crew meshes were audited.

Native-model feasibility audited: pilotDismounted exists, but no verified drop-in eight-member infantry rig was integrated. Current authored role models remain installed. Native model adoption and further drastic model improvements are not complete.
v0.6 / 0.6.0 intake: specifically inspect the Ibis troop cargo meshes and rigs as a possible visual source; no adoption assumed.
v0.6 / 0.6.0 inspected Ibis troop cargo: soldiersx8 is one static MeshRenderer on each native Troopsx8_UtilityHelo1_F/R mount, without an individual animated rig. It is not a drop-in replacement for the current five-role, seventeen-clip rig. No game mesh is redistributed.
0.6.1 combat intake (player feedback): Try adapting individual native Ibis troop bodies at runtime; combined static cargo mesh is not sufficient. Preserve animation and do not redistribute game meshes.

> Notes intake, 11 November 2026 — Rescued pilot sits too low and clips into aircraft. Requested standing passenger pose.

### R185 · Passengers react physically to cabin impacts/destruction

**P** · P2 · Crash · Phase B · User logs and short-term roadmap 2026-11-08

Existing CrashEjection already simulates independently tumbling/gravity passenger bodies for catastrophic damage to embarked surviving squads. Fresh cargo, nonfatal cabin impulses, full limb ragdolls, casualty/cargo recovery and remote sync are not a completed implementation. Audit prevents rebuilding this as an aircraft-ejection identity workaround.
Sticky Note intake 9 November: reviewed note 5; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.

### R186 · Fix native pylon HUD index exception from extra cargo stations

**U** · P0 · UI · Phase B · Derived from user-supplied 0.5.36 BepInEx log, 2026-11-08

Two native PylonIndicator.UpdateImages index exceptions in supplied logs. Filter synthetic stations only from the fixed physical pylon diagram, retaining all actual cargo manager stations and the native selector. Actual native method regression is included.

### R187 · Ibis final passengers must resume after hover drift

**U** · P0 · Fast rope · Phase B · User 0.5.37 playtest and screenshot, 8 November 2026

0.5.38 removes the permanent three-metre initial-hover lock. Native intact Ibis test completes all 16 passengers after about five metres of hover drift with per-rope cadence and bounded movement retained. User reproduction and complex hover/terrain cases still need acceptance.

### R188 · Keep deployed squads in separate formation areas

**U** · P0 · Regrouping · Phase B · User 0.5.37 playtest and screenshot, 8 November 2026

0.5.38 assigns separate supported airborne/rope assembly areas and preserves each ground-unloaded squad centre through handoff. Native Ibis case measures about 19m between squad centres; four-squad Tarantula cases finish. This fixes shared target locations; distinct base formation shapes are a separate open layout request (R123).
Sticky Note intake 9 November: reviewed note 3; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.

### R189 · Disable soldier-to-soldier blocking during reboarding

**P** · P0 · Boarding · Phase B · Latest consolidated user roadmap request, 9 November 2026

New requested option: remove soldier-to-soldier collision/blocking during reboarding where appropriate. First distinguish physical hitbox collisions from Embark.Crowded software avoidance and CanUseRamp reservations, which still exist. Keep terrain/aircraft safety, damage, casualties and cargo accounting intact. A smoother traffic solution is preferred if it solves the problem better. Cabin-phase hitboxes are already disabled for some boarding phases; that is not a complete soldier-to-soldier ignore policy, and scripted blocking still applies.
v0.6: removes hard controller blocking in cabin aisle/seat phases (physical cabin hitboxes were already disabled), fixing a real 0.60m avoidance versus 0.55m seat-row deadlock. Doorway reservations and outside avoidance remain. This does not claim a blanket outside soldier-collider waiver.

9 November 2026, v0.6.1 player review: Use route/headway ownership and soft infantry avoidance for parallel reboarding, rather than global removal of aircraft/building/terrain collision. Door choice must also work during pickup. Existing collision complaint remains covered here.
Sticky Note intake 9 November: reviewed note 3; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.
0.6.17: native8-person SF side-door pickup found a below-fuselage start and crossing exterior approach deadlock. Members now walk outward below cabin height and can sidestep/back away with frame-size-independent separation; doorway reservations and unique seat routes retained. See exact native CSAR/mixed-cargo reports; exhaustive dense/remote traffic remains acceptance. 14 November 2026, 0.6.48: native csarside regression found the pilot already aboard but one SF escort stuck at the fuselage edge. NeedsFlank now tests the exact starting point before its coarse samples, entering the existing below-hull outward escape stage. The final native Ibis rear-cargo/side-door fixture passes: original pilot and eight-member team board, selector/capacity stay consistent, explicit friendly-base handover completes and pilot cargo clears. Dense/Tarantula/ordinary/remote acceptance remains separate.

### R190 · Restore fast concurrent entry when multiple squads reboard

**T** · P0 · Boarding · Phase B · Latest consolidated user roadmap request, 9 November 2026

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

### R191 · Toggle rear-ramp versus left/right sliding-door parachute exits

**U** · P1 · Airdrop · Phase B · Latest consolidated user roadmap request, 9 November 2026

New feature: selectable side-door parachute airdrops for both Ibis and Tarantula, with appropriate doorway opening, cabin queue, exit-facing/jump animation, horizontal separation, individual parachutes and cargo accounting. Existing side-door fast-rope support is not this feature. Normal rear-ramp airdrop remains available.
0.6.1 combat intake (player feedback): Keep earlier selectable side-door airdrop request; coordinate with new per-insertion door selection and ready-up.

9 November 2026, v0.6.1 player review: Latest request expands door selection to all insertion/pickup operations; preserve this side-door parachute subtask under R217. Side-door jump orientation, safe paired separation and aircraft-specific clearances remain unimplemented.
Sticky Note intake 9 November: reviewed note 3; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.
0.6.6: shared five-mode per-operation F6 routing implemented. Ground side pickup/unload exercised on native Ibis and Tarantula; separate side-air and three-rope fixtures. Exact results/hashes in RELEASE_STATUS.json. Dense, slope, single-door and remote acceptance remain; cargo-bay restrictions separate.

### R192 · Optional Aryx MC-260 Chimera cargo compatibility

**U** · P1 · Transport · Phase C · L

Installed mod inspected: Aryx_CargoPlane1, actual cargo floors/ramp and native cargo stations identified. Optional late registration, capacity/cabin/ramp profile, pickup and deployment still need integration and native validation. Do not redistribute Aryx assets or claim fixed-wing fast-rope support.
v0.6 / 0.6.0 optional exact-key adapter for Aryx_CargoPlane1 supports late Blueprint registration, measured CargoBay_Floor/Aryx_Cargo1_Ramp geometry, configurable 32 seats, shared cargo selectors, cabin continuity, pickup and ground unload. Controlled Chimera pickup/dismount/native-selector test passed. Fixed-wing fast rope is explicitly excluded; normal player flight/loadout and remote acceptance remain.
User explicitly confirms no fixed-wing fast rope. Rope commands are rejected and hidden in F6. Native pickup, cabin continuity, ground unload and normal cargo selection pass; final parachute-specific acceptance remains under validation.
Final v0.6 controlled native tests passed for two-squad pickup, continuous cabin/ramp unload, fresh native selector release and individual parachute landing/regrouping. Ordinary pilot/mission and remote acceptance remain separate.

### R193 · RPG-like full-speed unguided rockets and dedicated launcher visuals

**U** · P1 · Weapons · Phase C · L

Latest user request: replace reskinned AT-145 infantry behavior with fast unguided arcing rockets, correct off-axis aiming and visible RPG equipment. v0.6 / 0.6.0 includes native rocket definitions, emission-time alignment, wake-up fixes, predictive low-arc aim, finite supplies and a new Blender/Unity RPG asset. Controlled primary/secondary launch at 230 m/s and target damage observed; ordinary player/balance acceptance pending.
0.6.1 combat intake (player feedback): Player reports RPG terrain strikes, high overshoot and direct vehicle hits without detonation; investigate with native collision/damage evidence. Add native motor, warhead mesh, launch/smoke effects and distinct sound.
0.6.1 root cause: replacing the native seeker with empty MissileSeeker also removed arming and vehicle collision activation. RPGFlight now arms after 12m safe separation, enables native tangible collision, retains unguided flight and a short native motor. Moving Linebreaker at ~300m damaged in native controlled tests; normal player acceptance remains.
Final strict native checks empty the primary rifle and require actual armed native detonation, preventing rifle damage from masking an RPG miss. Motor-aware numerical intercept and 120ms motion observation passed both approximately 300m, 8m/s side-moving Linebreaker cases.

9 November 2026, v0.6.1 player review: Player confirms RPGs still overshoot both stationary and moving targets. Reopened normal-game behavior. Measure actual launch position/vector/velocity, inherited platform velocity, native motor/gravity/drag and impact, then match the numerical solution to those values. Prior strict moving-Linebreaker tests remain historical evidence, not player acceptance.
0.6.3 explicitly enables native rigidbody gravity to match the motor-aware ballistic aiming equation, checks whole launch/flight path and permits moving gunner fire in suitable ground state. Native armed-impact regression covers moving and stationary targets; real combat acceptance remains open.

### R194 · Respect the native sixteen-entry aircraft loadout limit

**U** · P1 · Transport · Phase C · D

Derived reliability requirement discovered during real Chimera spawn testing: nine native selections plus eight extras exceed the native network serializer limit (17 > 16). Shared extension now caps extras to the actual remaining native capacity. Ibis/Tarantula defaults remain within the limit; Chimera receives seven extras.

### R195 · Mortar elevation and traverse follow target range and height

**U** · P1 · Weapons · Phase C · L

User clarification: no permanent 60-degree angle. Native guided mortars choose a discrete propellant charge, then the ballistic solution determines elevation from range/height. Tube and sight follow the actual muzzle in pitch and yaw. Controlled three-range/traverse test passed; player and broader terrain/balance acceptance pending.
0.6.1 combat intake (player feedback): Bipod must move with the mortar during yaw and elevation; solve target lead before firing and choose charge for the predicted intercept, not the current position.
0.6.1: charge selection now tries the predicted intercept before committing a charge; native turret, muzzle and safety use shared solution. Tube-support bipod rods articulate in yaw/elevation.

9 November 2026, v0.6.1 player review: Source Solve explicitly uses the plus-square-root ballistic solution, i.e. the higher root. No permanent fixed 60-degree angle, but high-arc preference is real. User requests a shallower useful shot at roughly 1km. Proposed full-path arc/charge selection is R228; maintain visual tube/bipod coupling.
0.6.3 lower-branch, range-dependent mortar aim and charge drive native turret and visible tube. Native pose evidence covers 180/300/600m and multiple bearings; no fixed 60-degree policy.

### R196 · Custom 81mm and 120mm mortar-bomb projectile

**U** · P1 · Weapons · Phase C · L

User requests a custom mortar projectile. Original runtime mesh has a tapered olive body, impact fuze, yellow HE band, narrow tail and six fins; 81/120mm definitions have their own calibre, mass, damage, name and cost. Native projectile physics/guidance/collision/interception remain in use. Spawned-mesh and impact checks are separate from normal map/automatic interception acceptance.
Final live rendering was visually inspected: the original mortar-bomb body replaces the retired artillery meshes on the spawned native round. Native launch, guided impact, finite ammo and direct native damage/destruction checks passed.

### R197 · Squad destruction appears in native killfeed

**U** · P1 · Combat · Phase C · L

Use native casualty/kill attribution exactly once when the whole squad is destroyed.
0.6.1: last casualty calls native ReportKilled exactly once before disabling squad; native damage attribution retained. Native killfeed presentation requires normal mission acceptance.
Sticky Note intake 9 November: reviewed note 1; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.

### R198 · Pickup search radius defaults 100m; configurable up to 300m

**U** · P1 · Transport · Phase C · L

Use the same radius for keybind and F6 pickup; retain safe ground boarding.
0.6.1: declared pickup default 100m, configurable 10–300m. Existing personal radius remains unchanged by installer.

### R199 · Selectable deployed-squad list in F6

**U** · P1 · UI · Phase C · L

Choose individual squads for compatible commands; one manifest across fresh/recovered squads.
0.6.1: F6 Squad Orders / F7 native-style selection list supports individual fresh and existing squads, selected ground/air/rope insertion, per-squad hold/objective policy and mortar controls. Server validates squad/faction/aircraft ownership.

9 November 2026, v0.6.1 player review: Player finds F7 cluttered and context insensitive; duplicate manual/automatic buttons should become one stateful toggle. Keep squad selection and fresh/recovered identity, expose only relevant commands and current order state, and isolate persistent map rendering regression R221.
Sticky Note intake 9 November: reviewed note 1; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.
0.6.2: F7 hides irrelevant action groups based on selected aboard/ground/mortar states; one mortar Manual/Automatic/Mixed toggle, corrected fresh-selection count. Code built; controlled common UI factory/callback pass, actual F7 player acceptance remains open.

### R200 · Manually open and close aircraft side doors

**U** · P1 · UI · Phase C · L

F6 controls use real supported doors and must not interfere with active insertion.
0.6.1: F6 manual side-door toggle for supported rotorcraft with active rope protection. No Chimera side-door or rope promise.

### R201 · Ready-up order before any insertion

**U** · P1 · Transport · Phase C · L

F6 troops stand and queue safely before deploy, independent of insertion method.
0.6.1: F6 Ready / Seat troops makes passengers stand in assigned seats and skips completed stand-up on insertion. Not pre-shuffling all passengers into aisles, which would conflict with queue spacing.
Sticky Note intake 9 November: reviewed note 1; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.
0.6.18: airborne/rope seat reconstruction preserves completed aircraft ready-up, and ground preparation respects already-standing passengers. Native48-member ground test confirms zero stand duration after ready-up.

### R202 · Choose fast-rope exit combination

**U** · P0 · Transport · Phase C · L

Ramp, left, right, both sides, or both sides plus ramp; validate actual aircraft door/rope geometry; Chimera remains excluded.

9 November 2026, v0.6.1 player review: Unified per-operation Ramp / Side doors / Both control is R217. Retain advanced left/right side selection as optional detail; honour actual aircraft geometry, payload obstruction and fixed-wing Chimera exclusion.
Sticky Note intake 9 November: reviewed note 1; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.
0.6.4 intake: Include ramp only, left only, right only, both sides and sides+ramp where the actual aircraft supports those rope routes. No fixed-wing Chimera rope.
0.6.6: shared five-mode per-operation F6 routing implemented. Ground side pickup/unload exercised on native Ibis and Tarantula; separate side-air and three-rope fixtures. Exact results/hashes in RELEASE_STATUS.json. Dense, slope, single-door and remote acceptance remain; cargo-bay restrictions separate.
0.6.16: occupied-aircraft loadout/respawn safety and unknown-anchor rejection; native mixed ground, fresh ramp-rope/side-parachute, UI/reset, recovered/fresh rope and CSAR fixtures passed in recorded scope. Pilot side entry, arbitrary geometry, remote and real mission acceptance remain.

> Notes intake, 11 November 2026 — Reported: normal side-door fast rope opens the ramp. Only open doors selected and used for the operation.

### R203 · Shift-right-click waypoints and broader deployment routines

**P** · P2 · Commands · Phase C · L

0.6.38 implements the movement subset: Shift + right-click queues up to 16 destinations for deployed ground squads. Normal right-click replaces the route; HOLD, objective delegation or transport cancels it. Existing native road/obstacle navigation runs between points. Controlled three-point arrivals, HOLD/native replacement, malformed and foreign ownership rejection checked. This does not implement timed waits, capture steps, fresh-cargo pre-deployment routines or mission-editor authoring. Those parts remain open; R322 is separate.

### R204 · Three live mortar shells per enemy vehicle across faction

**P** · P1 · Weapons · Phase C · L

Approved: maximum three in-flight mortar shells per vehicle shared by friendly mortar teams; release reservation on impact/despawn; other target types exempt.
0.6.1: native guided mortar rounds tracked by live missile instance, target and HQ. Up to three in flight per vehicle; deaths/impact/despawn free capacity. Buildings and infantry exempt. Legacy BulletSim fallback still needs equivalent live-round accounting.
Final native test tracks three real shells from two friendly mortar teams against one vehicle, blocks another round, destroys one shell and verifies the released capacity. A fresh live building is exempt.
Sticky Note intake 9 November: reviewed note 1; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.
0.6.68 shared IF queues/automatic selection use coverage and reservations; cap3actual live infantry indirect shells per target now includes all target types. Other native vehicles unaffected. Final native5crew/5target and one-crew concurrent-target checks pass; remote/casualty acceptance separate. SeeR371.

### R205 · Manual mortar fire missions by default

**U** · P1 · Weapons · Phase C · L

Approved: manual fire missions default, automatic optional per team; player target designation using native map/target selection where practical.
0.6.1: new MortarManualFireByDefault=true; selected teams can switch manual/automatic and receive current hostile target via F7 fire mission. Manual permission gates native firing, not just fallback acquisition.

9 November 2026, v0.6.1 player review: Use one contextual mortar mode toggle (Manual/Automatic; explicit Mixed state for multi-selection) instead of two permanent buttons. Manual remains default. The current toggle does not clear an assigned target; consider a contextual Cancel fire mission action as a proposed usability addition, not an already implemented feature.
Sticky Note intake 9 November: reviewed note 1; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.
0.6.17: production server manual-command path exercised against unreported/reported enemy contacts. Native supply restored an empty mortar to20finite shells and a custom shell damaged a target at approximately5km in a controlled native flight. Ordinary F7 picker interaction and native automatic truck dispatch remain mission acceptance. 0.6.19 accepted manual mortar missions stop autonomous marching and hold the designated target. Active explicit map move is not overridden; a new map move clears the fire mission. Native F7 contact-picker dispatch and6km impact/supply covered in separate controlled checks.

### R206 · Two-person .50 sniper and spotter team

**U** · P1 · Squads · Phase C · L

Low rate of fire, longer reach and stealthier than MG team; shooter plus spotter.
0.6.1: appended 2-person Heavy Sniper Team, native .50 1,400m low-ROF shooter and recon spotter, lower radar/optical visibility than MG; both carry RPG secondaries. Native catalogue/save lookup checked; balance/player acceptance pending.
Sticky Note intake 9 November: reviewed note 1; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.

> Notes intake, 11 November 2026 — Dedicated heavy sniper team should have the best precision weapon. Give embedded squad snipers weaker rifles. Give the spotter a spotting scope while stationary and not firing.

### R207 · Player helicopter designation for mortar support

**U** · P1 · Weapons · Phase C · L

Cricket/Chicane and other player platforms can call strikes from eligible limited-ammo deployed mortar teams.
0.6.1: any player aircraft including Cricket/Chicane can designate its normal selected hostile ground target to selected mortar teams through Squad Orders. Not a new laser/map cursor targeting UI.

### R208 · Sling-loaded infantry-manned weapon emplacements

**P** · P2 · Emplacements · Phase C · L

0.6.73 expands mixed pad selection/native sling weapons to23mm AA,HMG and AT145, distinct prices/hashes/finite ammunition; old AA config migrates, max4total. Exact field073 mixed UI/host/cost/placement and field071 native hook pass. Additional artillery/recoilless/other variants, normal flight/remote/persistence remain partial.

Previous scope/history:
0.6.72: separate Emplacements cargo page saves 0–4 native23mm guns per aircraft; real player+Hangar departure places guns at clear supported sites beside pad, outside aircraft, $180000 each only after successful spawn. Native sling hook retains/lifts/releases actual dynamic gun and finite ammo. Exact workflow072/field071 native checks pass. More weapon choices, ordinary manoeuvres, remote and persistence remain partial.

Previous scope/history:
0.6.71 first playable slice: separate native600kg sling-loadable23mm weapon vehicle, native hook attachment/joint/lift/release and retained identity/ammo. Engineers build120materials/20s;200-round native bullets and finite rearm. Two living dedicated crewmen required. Read final field071 receipt; carrier fixture stationary, actual player manoeuvres/remote controls pending. Additional emplacement types/loadout ergonomics and mapped manning visuals remain.

Previous scope/history:
Transport emplacements as actual cargo/sling equipment; riflemen can crew after deployment; preserve native weapon ownership.
Latest approved design: use a new dedicated crewman squad/soldier to operate sling-loaded emplacements; do not borrow or split ordinary rifle squads.
Sticky Note intake 9 November: reviewed note 1; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims. Fresh notes2.57–58: separate emplacement section in infantry loadout, AT gun/recoilless rifle/TOW/Javelin/AA/artillery choices; aircraft must have a cargo hook. Drop weapon and crewman team; crew automatically uses nearest compatible emplacement with an exit command.

### R209 · Laser-guided dual-purpose ATGM/SAM capability

**N** · P2 · Weapons · Phase C · L

Investigate native dual targeting/laser guidance and balance; preserve finite ammo and specialist target filters.
Latest approved design: reuse existing Nuclear Option laser designation. Compatible players, spotting teams or other existing designators may lase targets; no separate automatic targeting replacement.
Sticky Note intake 9 November: reviewed note 1; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.

### R210 · RPG boost, shaped warhead and native impact detonation

**U** · P1 · Weapons · Phase C · L

Original visible rocket/warhead; native propulsion, launch smoke/flash, distinct rocket sound and direct-hit explosive damage.
0.6.1: original runtime shaped-charge warhead mesh, short native motor, native smoke/trails/startup and distinct rocket sound, safe arming and native collision/detonation. Moving-vehicle native fixture passes; effects visibility/normal-game sound acceptance pending.

### R211 · Individual animated native Ibis troop mesh adoption

**P** · P1 · Assets · Phase C · L

0.8.31. Fitted native torso and head with a separate articulated garment. Captured six weapon setups. See R426.
Earlier record. 0.7.19 refines the stock model with a mesh-surface fit that preserves the shape of the uniform around joints, updates shading across the fitted mesh, and adds a stock-body-specific rifle stance. Native body remains experimental.

0.7.18 isolates and skins a single complete Ibis cargo soldier at runtime. The mod uses mesh-surface distances to keep the seated hands separate from the knees when assigning weights. The package includes authored gear variants and preserves the earlier head-only appearance. Ordinary gameplay and joint refinement remain open.

0.7.17 separates an actual Ibis head from the native combined cargo mesh in memory and binds it to the existing Head bone. The supported variant retains the authored body and role gear. The 23 mm emplacement has a static two-crew mesh and the MG and MANPADS have individual static crew donor meshes. Full-body skinning remains open.

Runtime extraction/splitting plus rig adaptation; retain authored fallback. No proprietary mesh redistribution.
Native Ibis static mesh inspected and rendered privately: eight seated bodies, weapons and seat racks, 53,874 vertices, 3 submeshes, read-disabled. Runtime buffer readback attempted; no animated native body integrated or proprietary geometry packaged.
Runtime GPU vertex-buffer readback succeeded (53,874 vertices, stride 52); no native geometry exported. Native pilot rig also inspected: generic pelvis/chest/neck/head/upperarm/forearm/thigh/shin/foot hierarchy, not Humanoid. Body splitting, seat-rack removal and skin weights remain required.
Sticky Note intake 9 November: reviewed note 1; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.
0.6.4 intake: Native Ibis body remains a combined static cargo mesh; investigate runtime splitting/rigging or reuse with proof of animation before claiming adoption. Latest request retained as next model priority.

### R212 · Mortar bipod articulated with yaw and elevation

**U** · P1 · Weapons · Phase C · L

Visual legs attach ground base to tube support under traverse and aim.
0.6.1: actual articulated bipod rods attach grounded feet/crossbrace to tube support as it pitches and traverses; baseplate remains on ground.
Sticky Note intake 9 November: reviewed note 1; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims. 0.6.89 refreshes the mesh on the existing moving bipod linkage. The focused render covers the deployed appearance.

### R213 · Cohesive squad loadout, gun and effects overhaul

**P** · P1 · Combat · Phase C · L

0.7.16 restores the stock 40 mm grenade launcher muzzle flash. The controlled native check covers five catalogue launchers, live particle playback and one-round consumption. The 0.7.15 HMG and core combat regressions also pass on this build.

0.7.15 trades the inherited grenade-turret presentation on infantry 12.7 mm HMGs for stock HMG audio, muzzle flash and impact effects. The controlled native check covers nine catalogue members and a live damaging shot. Broader specialist weapon work remains open.

0.7.5 first combat checkpoint adds reactive cover and posture, native return-fire preference, sniper acquisition, limited-ammo target allocation and distinct shot-driven recoil. Targeting, poses, projectile behavior and existing balance settings retain their other tracked items.

Prioritize shared weapon behavior, grips, recoil, accuracy and real native firing effects across all existing types.
0.6.1: shared primary/secondary loadouts, clear shoulder muzzles, secondary grip/switch presentation, improved small-arms dispersion and native tracer color. Controlled scope and remaining reload/effects balance listed in notes.

9 November 2026, v0.6.1 player review: Combat rework stays a planned cohesive update after current regressions. Include specialist-only launchers, restored AT-145s, actual RPG accuracy/detonation, native tracers on all guns, launch sound/smoke/recoil/grips, mortar trajectory/leading/range, existing sniper/recon work and finite ammo. Existing models/CSAR/crewman/laser requests remain tracked, not cancelled.
Sticky Note intake 9 November: reviewed note 1; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.

### R214 · Four-person AT team: two AT-145 and two RPG operators

**U** · P1 · Weapons · Phase C · L

Latest user clarification: AT_SQUAD becomes four soldiers, two native guided AT-145 and two unguided RPG secondaries; all four retain primary rifles. Existing definition key/hash unchanged; team size intentionally changes from three to four.

9 November 2026, v0.6.1 player review: Latest user reconfirms keep the dedicated four-person AT team with two AT-145 and two RPG specialists, all retaining primary guns. This roster is not revoked by reducing launchers elsewhere.
0.6.3 preserves four-person AT team with two AT-145 and two RPG specialists, primary guns for all. Catalogue validates actual native launcher types and finite ammunition.

### R215 · Every soldier carries primary weapon and secondary launcher

**U** · P1 · Weapons · Phase C · L

User explicitly answered every soldier, not specialists only. Shared launcher bindings, finite supplies and native primary weapon retained across all ten squad/team types; mortar operators retain crew-served mortar as primary.

9 November 2026, v0.6.1 player review: SUPERSEDED by R227: user now explicitly rejects literally every soldier carrying an RPG. Retain this row only as history of the prior confirmed direction and current 0.6.1 implementation; no longer the desired loadout target.

### R216 · Dedicated crewman unit for manning emplacements

**P** · P1 · Emplacements · Phase C · L

0.7.20 binds separate gunner and loader stations to the standalone 23 mm emplacement. Crew aim posture follows traverse and elevation, and the loader reacts to the native reload progress. Normal gameplay acceptance remains open.

0.6.73 shared crew support now gates ballistic guns and MissileLauncher, finite AT reload/rearm and actual native autonomous targeting. Fixed empty shooter role that made native opportunity score zero for every target, including old AA. Exact autonomous HMG damage/AT launch and retained AA fire/crew/sling pass. Custom operating hand poses/remote/persistent crew links remain partial.

Previous scope/history:
0.6.72 player approach-without-operation reproduced. Root arrived then HOLD froze member footprints and idle maintenance suppressed the explicit task. TakingPositions now drives surviving members to actual slots without root teleport, requires two crew within0.9m and releases safely on movement/casualty/sling. Client slot presentation derives from replicated ownership/root. Actual F7 55m approach, positions, real native bullet damage, exclusive crew, movement/casualty shutdown, finite rearm and native sling lift/release pass field071. Bespoke operating poses, remote/late-join and saved links remain partial.

Previous scope/history:
0.6.71 appends a three-rifleman Crewman Team at index22; existing22 IDs preserved. F7 MAN WEAPON/LEAVE WEAPON, host/faction validation, exclusive ownership, walking approach/crew slots, movement/transport/casualty/sling shutdown. Squad stays intact as its own casualty/cargo identity. Two survivors required; no universal RPG. Controlled native assignment/combat checks; full crew aircraft transport, remote and save-link restoration pending.

Previous scope/history:
User explicitly selects a new crewman squad/soldier as the operator for sling-loaded emplacements. Preserve unit identity, casualty, pickup and multiplayer ownership; existing rifle squads remain intact.

### R217 · Choose ramp, side doors or both for each transport operation

**U** · P0 · Transport · Phase C · F61

After 0.7.4, the user confirmed simultaneous pickup from opposite sides already works. This covers the pickup follow-up. Other door operations retain their separate evidence.

Separate configurable route policy for ground deploy, fast rope, airdrop and pickup. Modes Ramp / Side doors / Both (with optional Auto and advanced left/right choices). Only offer physically supported/clear exits; show unavailable reasons. Shared route definitions and actual passenger/cargo state, not four conflicting implementations. Chimera remains fixed wing without ropes. Ground side entry needs verified walkable stairs/ground clearance.
Sticky Note intake 9 November: reviewed note 1; repeat/history merged. Latest chat and observed source/testing outrank old status lists and quoted assistant claims.
0.6.4 intake: Highest-priority next feature: per-operation ramp / side doors / both for ground unload, parachute, rope and pickup. Side-door pickup is explicitly included. Use physical portals and shared queues; balance multiple committed squads dynamically.
0.6.6: shared five-mode per-operation F6 routing implemented. Ground side pickup/unload exercised on native Ibis and Tarantula; separate side-air and three-rope fixtures. Exact results/hashes in RELEASE_STATUS.json. Dense, slope, single-door and remote acceptance remain; cargo-bay restrictions separate.
0.6.16: occupied-aircraft loadout/respawn safety and unknown-anchor rejection; native mixed ground, fresh ramp-rope/side-parachute, UI/reset, recovered/fresh rope and CSAR fixtures passed in recorded scope. Pilot side entry, arbitrary geometry, remote and real mission acceptance remain.
0.6.18: shared committed manifest assigns whole squads to least-loaded usable doors, choosing nearest remaining squad/door pairs. Six8-member Tarantula squads tested at16passengers per ramp/left/right with overlapping streams. Rope members balance across lanes using distance for ties. Pickup retains nearest permitted entrance. Ordinary dense/remote acceptance remains. 0.6.19 fixes ground side-door regroup anchors/slot orientation to remain outside chosen fuselage side, preserving balanced distance-based exit assignment. Six-squad all-door and mixed-cargo route fixtures retained; normal mission and remote acceptance remain.

### R218 · Dynamically split a committed multi-squad batch across exits

**P** · P1 · Transport · Phase C · F61

When multiple squads are selected and both routes are enabled, roughly half the squads use side doors and the remainder ramp. Balance actual surviving counts/queue loads, nearest seat and clear routes; define the committed batch before initial guards leave. Keep original squad identity, separate assembly areas and guards returning last. Replan waiting passengers on obstruction without teleporting or reassigning a soldier already crossing an exit.
0.6.51 source audit corrects stale Not started status: shared DoorAssignments.Plan/Pick already balances committed passengers across usable doors by actual load/seat distance; Pickup and Rope have shared load arbitration too. These were existing code, not newly rebuilt this patch. Full live-obstruction replanning remains unverified/partial.

### R219 · Physical cargo bays reduce troop space and restrict usable exits

**U** · P1 · Cargo expansion · Phase C · F61

Research aircraft-native front/rear cargo occupancy, footprint and walkway obstruction. Quoted proposal: each occupied bay takes 50% infantry capacity; front cargo permits ramp, rear cargo permits sides. Quote duplicated front bay; user answered not sure, so NO blanket 50% or door restriction is approved. Measure Ibis/Tarantula/Chimera profiles first and propose actual rules. Never strand existing passengers, duplicate payload or silently discard squads.
Latest user decision confirms cargo restrictions: front non-infantry cargo reserves the front half and forces infantry to rear/ramp; rear cargo reserves rear half and forces front/side doors. One occupied bay removes half troop capacity. Allow mixed native cargo plus multiple custom squads in the other bay. Geometry and mass accounting must be validated.
10 November2026 recovery0.6.15: see PATCH_NOTES_0.6.15.md and exact-DLL RELEASE_STATUS.json. Controlled native validation remains separate from ordinary player/remote acceptance. Physical native Ibis/Tarantula bay mapping, free-section seat slots, capacity/exit enforcement and mixed ground unloading/pickup implemented; airborne/rearm/remote limitations remain explicit.
0.6.16: occupied-aircraft loadout/respawn safety and unknown-anchor rejection; native mixed ground, fresh ramp-rope/side-parachute, UI/reset, recovered/fresh rope and CSAR fixtures passed in recorded scope. Pilot side entry, arbitrary geometry, remote and real mission acceptance remain.
0.6.17: pilot rescue and explicit base walk-out now use free-section seats and allowed ramp/side portals with native cargo retained. Regression reports name tested physical loadouts. Unknown third-party geometry and exhaustive dense/max mixed manifest acceptance remain open. Fresh notes2.25–26: changing front/rear cargo should reset incompatible saved infantry and automatically remove enough squads to meet the halved capacity, with clear visible feedback.

> Notes intake, 11 November 2026 — Requested: front cargo including missiles blocks side doors and leaves ramp access; rear cargo blocks the ramp and leaves front/side doors. Recompute half-capacity on selection and trim infantry only as needed. User also requested reset on changing native bays; prefer trimming overflow for the new workflow.

### R220 · Contextual F7 layout with one mortar mode toggle

**U** · P1 · Interface · Phase B · F61

Replace permanent wall of buttons with a squad list and a contextual action area. Show aboard transport actions only for aboard selection, movement for deployed squads, support actions for mortar teams. One Manual/Automatic toggle with clear mixed-selection handling. Show selected count including fresh cargo, current task versus default policy, action outcome and unavailable reasons. Reuse native visual style without altering game UI/camera state.
0.6.2 contextual F7 actions and single mortar toggle implemented. Uses isolated visuals, no cloned native settings-controller subtree. UI factory callbacks passed; full F7/native-map interaction awaits player testing.
0.6.3 retains contextual layout, one Manual/Automatic/Mixed toggle; when no squads or fresh cargo entries are selected it visibly targets ALL friendly mortar teams. Selected teams retain their limited scope; no-target fire-mission button is hidden with no selection.

### R221 · Fix tactical map remaining washed out after opening F7

**P** · P0 · Interface · Phase B · F61

Screenshot shows grey/white layered tactical-map rendering. User confirms appears after F7 and persists after closing it. Reproduce from clean normal launch, compare map before/open/close, inspect cloned UI styling/material lifetime, input/cursor flags, canvas state and camera/render-texture state. Other installed rendering/map/VR mods exist; compatibility is a test dimension, not established blame. Do not modify those mods or settings during planning.
0.6.2 removes native settings-button/controller cloning and shared style-applier registrations from mod UI creation. Native game font/sprite/colour appearance retained. This is a targeted isolation change, NOT a proven fix of persistent map washout; reproduce normal player F7/map sequence next.

### R222 · Special Forces reach pilots and escort them into transport

**P** · P1 · CSAR · Phase C · F61

User confirmed workflow: Special Forces dismount, reach a friendly downed pilot, then escort that original pilot physically aboard and return to a friendly base. Connect to existing squad movement/cargo/native rescue rather than a separate complex AI or duplicate pilot. Handle reachability, casualties, abort, reserved capacity, interruption, pilot animation/kinematic ownership and exactly-once native completion. Current direct-call implementation does not fulfil this workflow.
0.6.3 implements SF reach, native-route escort and animated original-pilot boarding, team boarding, actual cargo, duplicate rejection and return-to-base completion. Native workflow evidence is not normal-player or remote acceptance. 0.6.47 pilot side-door boarding report: final-doorway arrival distinguished from flank waypoint, collision disabled before stair crossing, shared doorway ground geometry reused. Compiled only, awaiting player test. 14 November 2026, 0.6.48: native csarside regression found the pilot already aboard but one SF escort stuck at the fuselage edge. NeedsFlank now tests the exact starting point before its coarse samples, entering the existing below-hull outward escape stage. The final native Ibis rear-cargo/side-door fixture passes: original pilot and eight-member team board, selector/capacity stay consistent, explicit friendly-base handover completes and pilot cargo clears. Dense/Tarantula/ordinary/remote acceptance remains separate.

> Notes intake, 11 November 2026 — Reported: pilot walks too slowly. When no suitable helicopter is landed, escort the pilot back to the squad’s first regroup point and wait for pickup.

### R223 · Revalidate terrain and friendly clearance at actual weapon release

**U** · P0 · Combat · Phase B · F61

Player observes direct fire at tanks through terrain. Current RocketFireControl.Acquire early-returns a cached native target before its explicit LOS check; LauncherLoadout.Clear checks at most the first 18m and may not represent the full projectile arc. Validate the actual shot path at emission, use native targeting/hostility, and check terrain/buildings/friendlies along the relevant direct/ballistic path. Mortars still allow legitimate indirect fire when their arc is clear. Bounded cached checks must invalidate on target/muzzle movement.
0.6.3 launchers require full direct view to the intended hull plus sampled ballistic path, even when GSR/native contacts know targets through hills. Mortars sample their whole chosen arc. Friendly/terrain live-mission acceptance remains open.

### R224 · Permit safe RPG fire during infantry movement

**U** · P1 · Combat · Phase C · F61

User reports infantry cannot fire RPGs while moving. Current LauncherLoadout.Clear explicitly rejects squad WalkingSpeed greater than 0.4m/s. Replace the blanket gate with member-state, actual shoulder/aim stability, full shot clearance and moving-launch velocity handling. Keep fire inhibited in cabin, rope, freefall and other unsafe states. Do not delete safety checks just to enable firing.
0.6.3 removes the blanket walking-speed prohibition for RPG operators; deployment-state, shoulder-height and trajectory safety still apply. Moving-shooter normal combat test remains open.

### R225 · Native spectator camera attachment and normal infantry statistics

**U** · P0 · Interface · Phase B · F61

Selecting an infantry squad from native spectator/map UI fails to attach the camera correctly and show standard unit stats. Investigate native unit/camera/controller binding and root displacement; test independently of F7 and the map washout. Preserve GroundVehicle identity, target/HMD names and native info panels; do not substitute a custom camera/stats system.
0.6.3 native statistics weapon list is grouped and bounded to available rows; avoids the old many-launcher metadata overflow that interrupted SetFollowingUnit. Living-member camera bounds and native speed reporting retained. Native callback/orbit test is separate from actual spectator/map input.

### R226 · Explain failed or paused insertion conditions and permit reliable retries

**P** · P1 · Transport · Phase B · F61

Show clear HUD/menu reasons for fast-rope rejection or pause: actual height/rope reach, drift, attitude, missing or blocked door, ground corridor, occupancy or cooldown. Share the check/result between normal selector/fire, F6 and F7; queued squads must resume/retry after conditions recover without consumption, duplication or stuck slots. Warn during an active insertion when conditions become unsafe, with bounded notification frequency.
0.6.4 intake: Show ongoing warnings when speed/tilt/height/surface/rope alignment leave safe or ideal envelope during an active insertion; retain waiting passengers and resume rather than corrupting the queue.
0.6.4 adds local in-progress warnings when speed/tilt margin is low or the rope envelope is unsafe, and a recovery notice when steady hover returns. Controlled/normal-player warning acceptance remain separate.

### R227 · Role-based launchers with AT-145 and RPG specialists

**U** · P1 · Squads · Phase B · F61

Supersedes R215 universal secondaries. User selects one AT-145, one RPG specialist and one MANPADS in the standard eight-person squad. Practical roster replaces one prior rifleman: 2 rifle, 2 MG, AT-145, RPG, MANPADS, sniper. Everyone retains a suitable primary gun; ordinary riflemen do not automatically receive RPGs. Four-person AT squad keeps 2 AT-145 + 2 RPG. Apply specialist rules sensibly to other existing types; peripheral exact rosters remain to be discussed.
0.6.3 current standard eight: two riflemen, two MG, one AT-145, one RPG, one MANPADS, one sniper. AT squad stays 2+2. All carry primary guns; only assigned operators carry launchers. Supersedes R215 universal-launcher request.

> Notes intake, 11 November 2026 — Prevent duplicate launcher assignments within a squad unless roster explicitly calls for them.

### R228 · Choose practical mortar charge and shorter clear arc before firing

**U** · P1 · Weapons · Phase B · F61

User saw excessive high-arc miss against a moving MBT around 1km. Current solver always selects upper ballistic root and tries low charge first. Evaluate feasible charges/roots with predicted intercept and full terrain arc, prefer shorter useful flight within mortar elevation limits, reserve high arc for cover/terrain, and decline impossible shots. Match native projectile physics/guidance, visible tube/bipod, finite ammunition and faction-wide 3-live-shell cap. Retain configured 5km goal but fix physical reach honestly.
0.6.3 lower feasible ballistic branch first, high branch fallback if obstructed, 25–85-degree mechanical limits, shared aiming/emission solution, whole-path clearance and maximum charge scaled for saved range. Native impacts and long-range limits recorded explicitly.
Final native 1km moving-target result passed; lower arc about 32.34 degrees. Test surface is elevated to isolate trajectory choice from real preview-scene terrain. Actual obstructed lower paths may correctly select the high branch.
0.6.17: actual approximately5km native custom-shell impact supplements the prior1km moving-target/lower-arc tests. Configured range overrides remain deliberate; isolated range fixture explicitly requests5km. Broad moving target/terrain acceptance remains. 0.6.19 targets supported native hull/centre aimpoint and checks alternate feasible charges on low and high branches when one arc is blocked. Expensive arc tests bounded to four per branch, eight per search; blocked cache backs off. Observed6km native impact tested; complex map obstructions/moving targets still require acceptance.
12 November request: Evaluate valid low/high trajectories with adjustable charges and the full terrain path. Reproduce no-arc failures across range, slope, height differences and blocked paths. Report an actual obstruction when all physically possible paths fail. 0.6.35 checks eight charges spanning the full usable range per low/high branch instead of stopping after the first four low-charge candidates. Fire authorization uses that same solution. Native manual/supply/6km impact fixture passes; difficult terrain and moving-target arc scenarios remain.
13 November2026: 0.6.37 uses 25–85 degree candidates with range-matched charges and leading, shallow first, physically validated trajectories and terminal-impact distinction. Native point salvo, real Opal-terrain automatic shot and long-range supply/impact checks are recorded separately. User mission acceptance remains. 14 November2026, 0.6.49: user reports blocked by Radar Station. Reproduced the exact native point-fire bug with RadarStation1 (25.79m x47.23m x25m): named target clear at25deg, marked point inside it rejected all13 arcs by the station itself. Descending hostile-unit contact now accepts the actual unit covering the marked point, checked by real solid-collider raycast geometry; no name matching/global collision bypass. Named targets and terrain logic retained. Obstruction diagnostics include blocker ID and intended unit/point. Final native mortar049 verifies point and named native station damage, exactly three point shells/stop, plus refusal of intervening same-name station, friendly impact and a broad TerrainCollider ridge. Wider mortar/terrain/remote acceptance remains separate.

> Notes intake, 11 November 2026 — Reported intermittent mortar refusal at some ranges/elevations. Try high arc when low arc is blocked or infeasible.
> New Sticky Note reports continued no-arc errors. Reproduce terrain/charge failures and try other valid arcs and charges.

### R229 · Per-Special-Forces toggle: rescue nearest pilot or act as normal troops

**U** · P1 · CSAR · Phase C · ST

User now requests a toggle between active search/rescue of nearest friendly downed pilot and normal troop behaviour. Active mode must reach and escort the same native pilot into transport and credit safe return. Normal mode must not acquire or override orders for rescue. Explicit map orders retain priority; handle abort, casualties and reservation.
Recorded for the next CSAR implementation; not included in the 0.6.2 stability/GSR checkpoint. No cosmetic nonfunctional toggle was added.
0.6.3 F7 per-SF ACTIVE RESCUE / NORMAL TROOPS toggle plus SpecialForcesAutoRescueDefault=false. Active mode seeks nearest eligible friendly grounded pilot within 6km. Manual map orders override; Hold cancels active rescue.

### R230 · Green Light teams: historical U.S. concept, gameplay to define

**N** · P2 · Squads · Phase C · ST

Recovered Sticky Note: Green light teams. User clarified the U.S. teams during the Vietnam era. Keep as a future fictional game squad/mission concept; specific equipment, gameplay role and balance need discussion. Do not infer a new feature is already approved or implemented from this terse note.

### R231 · Take appropriate cover when fired upon

**P** · P1 · Combat · Phase C · ST

0.7.5 implements reactions to confirmed hostile damage, short supported cover movement for autonomous infantry, crouch presentation, and F7 status. Hold, explicit movement and specialist work retain priority. 0.7.14 adds brief pressure from nearby hostile bullet impacts with cover screening. The controlled native fixture confirms that exposed impacts set Under fire and preserve Hold and manual destinations. Ordinary firefight and remote co-op acceptance remain open.

Proposed next gameplay feature after 0.7.4. Start with a short reaction for infantry under fire, reuse nearby usable in-game cover, respect Hold and explicit movement orders, and keep the squad together. Implementation is pending.

Recovered Sticky Note: Cover if shot at. Shared reactive cover behaviour for deployed infantry using native threat/target information and reachable cover where feasible, preserving map orders and squad cohesion. Distinct from the existing aircraft exit guards; cover selection/animation needs design.

### R232 · GSR only on dedicated sniper/scout and Special Forces teams

**U** · P1 · Recon · Phase C · ST

Latest user: remove GSR from normal infantry squads. Grant only dedicated Heavy Sniper Team, Recon/scout teams and Special Forces. A sniper member inside a standard squad does not grant the whole squad a radar. Audit inherited native chassis sensors, not only the named ReconGSR component.
0.6.2 strips inherited native Radar components from every infantry prefab, then grants GSR only to RECON, SNIPER_TEAM and CSAR_SF. Native check verifies all ten team prefabs. Ordinary mission acceptance open.

### R233 · Six-kilometre ground surveillance for ground vehicles and buildings

**U** · P1 · Recon · Phase C · ST

Latest user requests a real ground-surveillance role: detect ground vehicle/building targets up to 6km, no aircraft/missile air-search contacts. Use native detector/LOS/reporting where practical and bounded spatial queries. Verify actual faction reports including stationary vehicles/buildings and range boundary, not a range label or CheckIsTarget-only patch.
Latest correction: GSR deliberately sees THROUGH TERRAIN. 0.6.2 uses a shared bounded 1s registry snapshot plus native Radar detector reporting every scan, explicit ground/building and exact range filters; no air radar/LOS request. Native callbacks detect a 5.9km vehicle and building through a solid blocker, exclude 6.1km vehicle. Fixture suppresses only absent mission-HQ client RPC; ordinary map/shared/remote reporting still requires acceptance. New GroundSurveillanceRangeMeters defaults 6000m, leaving old saved GroundRadarRange separate.

### R234 · No-selection mortar mode applies to all friendly mortar teams

**U** · P1 · Commands and UI · Phase C · D

Latest direct request: F7 with zero squads/fresh cargo selected applies its mode toggle to every existing friendly living mortar team. Label ALL MORTARS; Manual/Mixed -> Automatic, Automatic -> Manual. Selecting a squad restricts scope. Enemy teams and dead mortar operators excluded. New/future teams keep configured manual default. Controlled scope/action checks included in 0.6.3.
Controlled scope/action checks passed: two friendly teams affected with empty selection, enemy excluded, explicit single-team selection retained, fresh cargo selection not mistaken for none.

### R235 · F6 deployment and pickup speed slider

**U** · P1 · Transport and deployment · Phase C · D/ST

Expose the existing DeploymentTempoMultiplier (0.5x–2x) as a native-style F6 slider. Persist the setting; reflect host authority. It controls existing walking/release/boarding timing, not parachute/rope physics.
0.6.4 implements native-style F6 0.5x–2x slider bound to existing tempo setting; host controls it in multiplayer. Native UI test verifies updates/clamping.

> Notes intake, 11 November 2026 — Show deployment and pickup speed controls in F7 when the player is outside an aircraft.

### R236 · Fast-rope queue holds behind the portal until admission

**U** · P0 · Transport and deployment · Phase C · D/ST

Keep the next soldier physically behind the doorway while the prior occupant has not cleared safe vertical headway or their release interval. Shorten the default interval from two seconds while preserving physical separation. No pre-positioning on the occupied rope.
0.6.4 stages the next rope passenger at least 0.75m behind the exit until their scheduled admission and safe per-rope headway. Default base cadence is 1.2s, with a physical 2m headway floor; no whole-rope occupant cap.

> Notes intake, 11 November 2026 — Requested: try reducing physical fast-rope headway from 2 m to 1.2 m while maintaining clearance.

### R237 · Close airdrop ramp after the final jumper clears

**U** · P0 · Transport and deployment · Phase C · D/ST

Release the aircraft door hold when the last living waiting passenger physically exits. Falling, parachuting and ground regrouping must not keep reopening the ramp. Respect deliberate manual-open commands and other active cargo users.
0.6.4 stops AirDrop.Tick holding the rear ramp open once Waiting reaches zero. Descending/regrouping members no longer refresh the door hold. Native automatic close/manual-open policy remains. 0.6.35 fixes AirDrop.Render unconditionally renewing ramp openTimer during descent; see R320 and native airdrop regression. Ordinary door-closing animation acceptance remains.

### R238 · Fast-rope insertion onto tall building roofs

**P** · P1 · Transport and deployment · Phase C · D/ST

Latest Sticky Note: cannot insert onto high buildings. Validate attachment-to-roof height and actual roof support, rather than sea/terrain altitude. Preserve slope, obstruction, rope reach and safe landing checks.
11 November feedback: DeepSeek 0.6.31 FactoryTall roof test fails left rope attachment landing validation. Keep fixture and investigate actual roof geometry.

> Notes intake, 11 November 2026 — Reported: tall rooftops still reject fast-rope insertion. Reproduce on a walkable building roof.

### R239 · Investigate front-heavy transport mass and balance

**U** · P1 · Transport and deployment · Phase C · D/ST

Latest Sticky Note: aircraft becoming front-heavy. Audit passenger count, native cargo/weapon mass, added mass, centre-of-mass application and double accounting across pickup/release. Compare Ibis/Tarantula baseline loads without changing aircraft balance blindly. 0.6.19 replaces cockpit-only passenger centre-of-mass placement with seat-weighted moments for native fresh cargo, returning survivors and seated pilots. Native mass totals preserved; controlled seat-moment, no accumulation and unload restoration tested. Actual flight handling across Ibis/Tarantula loads remains acceptance.
0.6.69: Tarantula custom/recovered infantry receiver corrected to main structural body,not detachable cockpit. CoM policy follows same receiver; dense native dynamics/mass restoration checked. SeeR372 for player report and acceptance scope.

> Notes intake, 11 November 2026 — Reported again: aircraft become front-heavy. Measure center of mass through load, pickup, and release.

### R240 · CSAR requires explicit physical pilot drop-off at a friendly base

**U** · P0 · Current priorities · Phase C · D

Explicitly disembark via rescued-pilot cargo/fire or F6 Drop Off. Landing alone must never award credit. Native pilot walks out before Capture completes.
0.6.17: base walk-out uses permitted ground door selection, including side-only rear-cargo configurations. Landing alone still never credits rescue. Native Capture runs only after physical disembark; same pilot/seat/cargo cleanup retained. 0.6.19 uses friendly-base centre and horizontal capture radius, retaining a parked handover briefly through native speed/radar-altitude jitter. Each original pilot still physically disembarks before native Capture. Two real pilots sequentially delivered in controlled fixture; moving away invalidates parked cache. Original player-session refusal not reproduced end to end.

> Notes intake, 11 November 2026 — Reported: rescued-pilot cargo entry can remain after successful base delivery. Verify UI removal and prevent duplicate rescue credit.

### R241 · Normal ground unloading uses no guards

**U** · P0 · Current priorities · Phase C · D

Only Hot Drop assigns shared security guards. Ordinary ground deployment walks directly out and regroups.

> Notes intake, 11 November 2026 — Reconfirmed: normal ground unload is unguarded. Keep security behavior gated behind Hot Drop.

### R242 · F7 matches F6 color theme

**U** · P0 · Current priorities · Phase C · D

Both menus use the same native donor selection and background theme style; retain contextual commands.

### R243 · Continuous supported mountain travel up to 50 degrees

**U** · P0 · Navigation · Phase B · User-adopted10 November recovery handoff

Consistent terrain support windows, connected steps, local path layers/cost and effective50-degree default with one-time old-default migration. Controlled flat/25/36/40/45/50 directional tests, rejection55/60 and native manual uphill movement; ordinary maps, large load and remote acceptance remain.

### R244 · Rescue additional pilots within1km and retain multi-pilot escort

**U** · P0 · CSAR · Phase B · User feedback10November2026

After first pilot is secured, active SF searches within1km; previous pilots follow while another is reached. Manual map orders keep all secured pilots attached and leave the group at the chosen point awaiting pickup. Native two-pilot acquisition and45m escort fixture passed; ordinary missions/remote acceptance pending. 0.6.19 adds sequential two-pilot boarding/delivery regression to prior two-pilot map-escort fixture. First delivery must not remove or invalidate second; seats and selector slots released independently. Ordinary mission reward/large rescue/remote acceptance remain.

### R245 · Six-kilometre mortar default with live F1 range/charge slider

**U** · P0 · Combat · Phase B · User feedback10November2026

Default6000m; existing5000m default migrates once. F1 Weapons/Mortar range slider200–12000m updates existing crews, target requirements, maximum muzzle speed and trajectory cache. Native6km impact and finite rearm tested;12km charge solution tested mathematically, not a12km impact. Existing deliberate nondefault ranges retained.

### R246 · Side-door ground exits regroup on the chosen side

**U** · P0 · Transport · Phase B · User10November2026 and diagnostic17:19:45UTC

Ground deployment no longer sends side-door squads toward the rear-ramp regroup region. Anchor beyond the chosen side plus safe formation radius, orient slots outward and stagger multiple squads. Controlled three-door and mixed-cargo coverage; ordinary geometry acceptance remains.

> Notes intake, 11 November 2026 — Reported: side-only release can open the ramp and assign ramp-based regroup points. Recheck native door actuation and side-specific rally positions.

### R247 · Fast-rope limits use horizontal speed only

**U** · P0 · Transport · Phase B · User10November2026 and diagnostic17:19:45UTC

Ignore vertical velocity in drift gate and near-limit warnings; keep altitude, tilt, water and landing-corridor checks. Controlled vertical-only acceptance and horizontal overspeed refusal.

### R248 · Refresh normal cargo selector after F6 deployment

**U** · P0 · Transport · Phase B · User10November2026 and diagnostic17:19:45UTC

After native fresh or returning cargo release, select an available weapon and refresh native station info/icon/ammo callbacks. Preserve the native remaining ammo crate and avoid the infantry safety guard selecting a spent squad. Mixed front/rear cargo fixture verifies actual native station/index/info.

### R249 · Forty-second safe regroup fallback

**U** · P0 · Navigation · Phase B · User10November2026 and diagnostic17:19:45UTC

After40seconds recover only living blocked or separated ground members to supported free slots; grounded airborne assemblers and cleared dismount passengers have corresponding fallback. Never recover soldiers still descending or in cabin, never revive casualties. Protocol27 carries reliable ground recovery events; remote acceptance remains.

### R250 · All-weapon native infantry resupply

**U** · P0 · Combat · Phase B · User10November2026 and diagnostic17:19:45UTC

0.6.42: native ground resupply discovery used proxy radarAlt<=1m, which can remain stale after landing. Infantry now checks every living member against registered friendly Rearmer.GetPosition/Range in 3D and performs native ProcessRearmRequest, preserving stock/costs/casualties and all station types. Bounded 2s polls only scan stations when ammo is missing. Actual DMR/AT145/LATGM/MANPADS refill with deliberately stale 50m altitude and out-of-range rejection passed; native mortar manual/range/supply regression also passed; player truck/container/slope and cannon footprint acceptance pending.
0.6.51 balance checks exercise real native full Rearm for every constructed primary/secondary type under recommended and legacy capacity profiles; optional half-ammo applies to charges too. This inventory test does not establish every player supply-container/range interaction.

> Notes intake, 11 November 2026 — Rearm all weapons including mortars. Reproduce failures on slopes.
> New playtester note reports container replenishment still fails. Native truck rearm evidence is separate.

### R251 · F7 refresh retains buttons without flashing

**U** · P0 · UI · Phase B · User10November2026 and diagnostic17:19:45UTC

Reuse existing row buttons and callbacks instead of destroying/rebuilding the list every second. Controlled repeated refresh and actual reported-target contact-picker click pass; ordinary player visual acceptance remains.

### R252 · Walk onto supported raised helipads and low curbs

**U** · P0 · Navigation · Phase B · User10November2026 and diagnostic17:19:45UTC

Walking probes choose exposed support instead of the floor underneath a low platform. Supported upward/downward lips limited to0.55m with body clearance; tall walls, unsupported gaps and slope limits remain blocked. Controlled0.4m curb ascent/descent/1m wall and continuous-slope regression coverage.

> Notes intake, 11 November 2026 — Recheck walking over raised helipads in actual missions as part of pathfinding pass.

### R253 · Pickup queues wait clear of the doorway

**U** · P0 · Transport · Phase B · User10November2026 and diagnostic17:19:45UTC

Increase ramp stand-off from0.7m to2.5m and side-door stand-off by1.5m so pending arrivals wait outside the exit. Existing per-lane admission still permits concurrent approaches. Larger dense-traffic acceptance remains.

> Notes intake, 11 November 2026 — Special Forces returning with a pilot can walk into and damage the ramp. Stage the escort and pilot farther back.

### R254 · Respect saved mission-editor Hold Position

**U** · P0 · Navigation · Phase B · User10November2026 and diagnostic17:19:45UTC

Preserve saved hold flag through actual native TrySpawnVehicle and delayed infantry initialization. Block automatic objective acquisition/reissues until an explicit map move or FOLLOW OBJECTIVES delegation. Controlled saved-spawn/AI refusal/manual release regression.

### R255 · 103-squad idle simulation and visual budgets

**P** · P0 · Performance · Phase B · User10November2026, friend103-squad stream and airdrop-preparation lag

Playtester saw poor FPS with103mostly idle squads even looking away. Settled threat-free squads run heavy maintenance near2Hz; orders/damage wake immediately, nearby reported threats wake within sensor poll, reloads/sensors/capture/identities remain active. Main-camera frustum skips offscreen explicit bone sampling. F1 exposes performance toggles and interval. Controlled103/759 ABAB results and wake/reload tests recorded; exact friend mission unavailable.
11 November feedback: Operation Broomstick has repeating CPU spikes above 100 ms. Compare measured exact-mission frame timings and isolated idle/deployment paths.
Broomstick archive has 105 infantry squads, 99 authored on HOLD, zero with authored waypoints, and 25 native landing craft. GSR scan load is now staggered; exact mission before/after timing is open.
0.6.31 and 0.6.32 offline probes used the actual unmodified Broomstick mission. Both had 101 live infantry squads at end. Replacing the repeated aircraft search cut the instrumented transport/rescue peak from 18.90 ms to under 0.6 ms. Overall 24-second frame tails did not improve, so the game-wide stutter remains open.
0.6.33 skips duplicate quiet fixed-step pose work and spreads combat wake checks. Matched 101-live-squad Broomstick timing: 879 to 654 ms total squad fixed-step work with similar call count. 17 frames still exceeded 100 ms in the 0.6.33 sample. Native Gun.FixedUpdate hit 43.4 ms. Continue profiling native first-shot and job costs.

> Notes intake, 11 November 2026 — Reconfirmed 103-squad mostly idle performance issue. Reproduce with a representative mission and measure simulation work.

### R256 · Reduce airdrop preparation lag before first jumper

**T** · P0 · Transport · Phase B · User10November2026, friend103-squad stream and airdrop-preparation lag

Player reports major lag from deployment start until first soldier jumps. Native ramp/door hierarchy was rediscovered repeatedly until path pinning. Cache transforms/doors and mesh corner geometry per aircraft, refresh discovery at2s or destroyed references; reevaluate live hinge/aircraft transforms each query. Instrument airborne staging and record before-first-jumper discovery count. Original stream/mission FPS reproduction remains acceptance.
15November latest user explicitly states airdrop lag has been fixed. Mark recorded player acceptance; do not reopen preparation/performance work as the next priority.

### R257 · Existing F6/F7 HOLD cancels manual and objective movement

**U** · P0 · Navigation · Phase B · User 2026-11-10 latest HOLD request and existing-button clarification

0.6.20.1: existing F7 selected HOLD and F6 faction button cancel manual/objective movement, pending destinations, root/member routes and retries. Native real-button callback checks, navigation/road and editor-hold/UI/supply regressions passed on exact DLL. F6 also offers HOLD during map-only manual movement. Ordinary player/remote acceptance remains.

> Notes intake, 11 November 2026 — Reconfirmed: F7 HOLD must cancel an existing manual map order as well as objective movement.

### R258 · Ten-man dedicated paratrooper infantry squad

**P** · P1 · Paratrooper and combat update · Phase C · User 2026-11-10 paratrooper concept and approved design answers

0.6.21 airborne checkpoint implements ten-member manifests/catalog/formation/cargo; current native rifle/MG/MANPADS/RPG weapons retained. Full carbine/LMG/GL/light AT/demolition kit remains an unreleased separate combat draft; not delivered in this checkpoint. 0.6.25 extends the ten-person roster with carbines, LMGs, MANPADS, light RPG, grenadier and demolition specialist. See exact test receipts.
0.6.26 verified the expanded native paratrooper roster and equipment alongside the controlled ten-member airborne and cargo regression. Ordinary mission and remote validation remain open.

### R259 · Five-man airborne mortar/AA support presets

**P** · P1 · Paratrooper and combat update · Phase C · User 2026-11-10 paratrooper concept and approved design answers

0.6.21 airborne checkpoint reworks MORTAR at stable index5 to five soldiers and appends five-man PARA_AA preset, selectable in native loadout/custom cargo/mission editor. Current native weapons retained. Engineer/charge/light kit work remains in separate draft.
0.6.29 air-defense checkpoint: the AA team's machine-gun slot is now a crew-served 23 mm cannon and the MANPADS operator uses the paratrooper missile allowance (see R289).

### R260 · HALO/HAHO, stealth and tactical-map marked LZ

**P** · P1 · Paratrooper and combat update · Phase C · User 2026-11-10 paratrooper concept and approved design answers

0.6.50 LATEST USER OVERRIDE (14 Nov): parachute-equipped squads may release at any height. Accepted aircraft/map LZ selects HALO toward it, superseding automatic HAHO and altitude bands. HAHO remains a deliberate mode choice. Default Ctrl+L at the native map cursor saves a shared reusable LZ with a native-map label; released flights retain their copied plan; remove marker and next-release plan after the committed flights land. Native/hardware/remote scope recorded in final0.6.50 receipts.

Previous checkpoints (history):
0.6.21 implements F6 standard/HALO/HAHO, native tactical-map Ctrl+left-click LZ marking, terrain-relative180m HALO opening, early HAHO canopy,18m/s glide steering,5m/s sink with2.8m/s low flare, individual offsets/landings and real existing regroup. Seven-cell procedural canopy.20m native optical/zero radar signatures; airborne infantry excluded from ground GSR. Controlled native profiles passed; ordinary map mouse, terrain/long-range/remote acceptance open.
0.6.28 adds HAHO body glide, a turning approach with terrain checks, separated touchdown lanes and a forward flare. Existing automatic HAHO on LZ mark and HALO opening are retained. See the focused HAHO receipt for measured cases.
0.6.50 focused native workflow050 passed on the candidate; final exact-hash receipt/package scope is in RELEASE_STATUS.json. Ordinary player and remote acceptance remains open.
0.7.38: AI HALO/HAHO computes a terrain-checked release point and altitude using the mod's glide model and reported AA. Standard chute loads use a forward-pass landing prediction. Mixed chute loads receive separate passes. Controlled moving entry into the native cargo-release flow passed. Ordinary missions and multiplayer remain open.

### R261 · Stronger 12.7 mm aircraft engagement

**P** · P1 · Paratrooper and combat update · Phase C · User 2026-11-10 paratrooper concept and approved design answers

0.6.50 adds primary native-gun opportunity for reported hostile aircraft, including parked aircraft, only with ammunition, in native range and a clear penetrable aircraft-part ray. Native turret/cone, aim solver, Gun/BulletSim and final fire checks remain. No separate combat AI or scripted damage. Cached physical visibility probes bounded to16 candidates.

Previous checkpoints (history):
12.7air-target changes exist only in separate NOInfantry-0.6.21 combat draft; not shipped in airborne checkpoint. Need actual native moving-aircraft firing/damage validation.
0.6.50 focused native workflow050 passed on the candidate; final exact-hash receipt/package scope is in RELEASE_STATUS.json. Ordinary player and remote acceptance remains open.

> Notes intake, 11 November 2026 — Requested: test engagement against game aircraft below 500 km/h, including 7.62 mm small arms and visible HMG tracers.

### R262 · Blender role models and outside-vest stock

**P** · P1 · Visuals · Phase C · User 2026-11-11 approved visual overhaul plan and weapon clipping feedback

Five reworked Blender rigs with fitted helmets and head/neck geometry. Authored shoulder pocket and palms confirmed in the 0.6.22 rifle fixture and reviewed in front and side captures. Review all roles in a regular mission.

### R263 · Weapon handling and animation overhaul

**P** · P1 · Visuals · Phase C · User 2026-11-11 approved visual overhaul plan and weapon clipping feedback

0.8.31. See R426. Remaining visual inspection covers all rare combinations and camera angles.
Earlier record. Twenty-one clips, movement-rate gait, stance exclusions, magazine animation, recoil and native shot flashes. 0.6.22 authored shoulder and launcher clips resolve the hand transfer. Native fixture and front/side render verify light RPG grip and slung rifle; additional launcher variants await regular play.

### R264 · Over-water parachute release

**P** · P1 · Air deployment · Phase C · User 2026-11-11 approved visual overhaul plan and weapon clipping feedback

Native selector, F6 and F7 share an over-water envelope. Existing casualty outcome on splashdown. Candidate 0.6.22.

### R265 · Map LZ defaults HALO, explicit HAHO and guided touchdown

**P** · P1 · Air deployment · Phase C · User 2026-11-11 approved visual overhaul plan and weapon clipping feedback

0.6.50 supersedes automatic HAHO: aircraft map LZ now defaults HALO; explicit HAHO remains. Existing dynamic guidance, terrain checks, flare and canopy presentation are retained rather than rebuilt.

Previous checkpoints (history):
Accepted map mark selects HAHO. Terrain probes, alternate approaches, flares and detached canopy fabric. Candidate 0.6.22.

### R266 · Paratrooper light RPG target rule

**P** · P1 · Paratrooper and combat update · Phase C · User 2026-11-11 approved visual overhaul plan and weapon clipping feedback

Candidate 0.6.22 native fixture confirms separate light projectile launch, finite ammunition, reported building fallback and a fresh armed-vehicle veto. The visual hand transfer is tracked separately in R263.

### R267 · Transit formation smoothing

**P** · P1 · Movement · Phase C · User 2026-11-11 approved visual overhaul plan and weapon clipping feedback

Stable slot assignments and blended offsets as squads compress for route recovery and spread again. Candidate 0.6.22.

> Notes intake, 11 November 2026 — Walking formation changes still jitter or teleport. Prefer stable slots or continuous interpolation.

### R268 · Support-team payload preset and save on close

**U** · P1 · Cargo · Phase C · User 2026-11-11 development follow-up

Mortar and AA presets share a native cargo row. Independent quantities. Close commits edited cargo.

### R269 · Distinct HALO and HAHO envelopes over water

**U** · P1 · Air deployment · Phase C · User 2026-11-11 development follow-up

0.6.50 latest any-altitude request removes all standard/HALO/HAHO minimum-release-height gates across native selector/F6/F7. Speed limits still apply; over-water splashdown/casualties remain. Old minimum-height config keys are retained as legacy references, clearly labelled as not release limits. Very low jumps may not open in time.

Previous checkpoints (history):
Accepted dry LZ selects HAHO. Separate configurable release heights and speeds, and over-water releases in both modes.

### R270 · Categorized F6 controls and scrollbar

**U** · P1 · UI · Phase C · User 2026-11-11 development follow-up

Deployment and pickup, airborne plan, aircraft doors, rescue and passenger sections.

### R271 · Clear squad selection when closing F7

**U** · P1 · UI · Phase C · User 2026-11-11 development follow-up

Clears the deployed and fresh squad selections when F7 closes.

### R272 · Balance pickup across ramp and side doors

**U** · P1 · Transport · Phase C · User 2026-11-11 development follow-up

Assign whole squads to the least loaded physical entrance when all three are enabled. Distance breaks ties.

> Notes intake, 11 November 2026 — Reconfirmed: distribute pickup across all three usable portals with ramp plus both sides selected.

### R273 · Track falling squads on the map and in spectator view

**U** · P1 · Air deployment · Phase C · User 2026-11-11 development follow-up

Track the living formation from first release through landing in standard, HALO and HAHO. Verify UI and remote behavior.
0.6.28 adds a shared presentation center from live airborne members to native tactical-map, HUD and orbit tracking. Standard, HALO and HAHO use the same source. Ordinary mission mouse input and remote acceptance remain open. 0.6.36 independent F7 map positions an airborne squad icon from its living released soldiers rather than the stale vehicle origin. Native tactical-map icon and spectator-camera tracking still need their separate acceptance/fix.
13 November2026 latest user explicitly confirms this is already in the mod and excludes it from the next work. Preserve existing airborne tracking/spectator implementation; do not rebuild it. Further defects need new evidence.0.6.41 does not change that system.

### R274 · Separate interactive F7 command map

**U** · P2 · UI · Phase C · User 2026-11-11 development follow-up

Independent infantry multi-select, other units dimmed, last-sortie deployments highlighted, commands above and below, middle-click mortar target point and paratrooper LZ marking. No cockpit targeting changes.
12 November request: After this reliability update implement the separate F7 map and low-UI mode. Support own multi-selection without aircraft target-lock changes, last-sortie highlighting, squad move/HOLD/objective commands, mortar point fires, demolition/building selection and multiple per-team LZs. Keep native map available. 0.6.36: separate native-terrain F7 map, own multi/box selection, zoom/pan, dim reported context, native right-click movement with separated squad destinations, contextual commands, individual recovered/fresh cargo LZs, LZ pins, last local transport highlights and list fallback. Native world fixture checks independent selection/material and fresh-cargo transfer. Arbitrary mortar ground-point fires, editable multi-waypoint routines and complete map UX/remote acceptance remain unfinished. Reported hostile unit targeting reuses existing mortar orders.
13 November2026: 0.6.37 completes the cut-short core map point-mission control: middle-click supported land for three shells per selected team, repeat point button, existing demolition building orders, selected-team/mortar sidebar, scaling icons, ownership refresh and landed-LZ cleanup. Controlled native world checks cover these paths. Ordinary mouse/mission/remote and late-join acceptance remain open. R203 multi-step routines and R322 editor authoring remain distinct, not claimed implemented.

> Notes intake, 11 November 2026 — F7 map should also accept custom mortar aimpoints and unit targets; middle click with mortars selected marks the aimpoint.

### R275 · Per-squad parachute equipment and ammo tradeoff

**U** · P2 · Air deployment · Phase C · User 2026-11-11 development follow-up

Regular infantry can equip parachutes individually in custom cargo, reducing ammunition and launcher rounds. Start balance testing at two-thirds; exclude dedicated paratroopers.
11 November feedback: User confirmed half normal ammo, including rockets. Non-steerable optional parachutes per ordinary cargo squad. Dedicated paratroopers retain their ammo and jump modes. Preserve the kit and cap through pickup and rearm.
0.6.32 implements per-squad CHUTES count with native cargo mount keys and standard fixed chutes, half normal ammo on the deployed squad and its native rearm capacity, and persistence through returning squad state. Dedicated paratrooper kits unchanged. Controlled Ibis/Tarantula loadout and air release checks; ordinary gameplay, native truck resupply and remote acceptance remain open.

### R276 · Dedicated three-person SAR and field-credit mode

**U** · P2 · Rescue · Phase C · User 2026-11-11 development follow-up

RPG specialist, MANPADS operator and rifleman. Operation switch for immediate credit once the team rescues a pilot in the field or existing transport to base. 14 November 2026, 0.6.48: appended SAR_TEAM at index14 with primary rifles for all three, one RPG specialist and one MANPADS operator, $22,000, normal visibility/no GSR, native cargo/mount registration and preserved fourteen legacy IDs/hashes. Shared rescue pipeline now supports this team and CSAR_SF. Contextual F7 ACTIVE/NORMAL and AT BASE/IN FIELD controls, roster mode labels and F1 new-team defaults implemented. Field mode physically reaches friendly grounded pilots, checks obstructions excluding the target pilot capsule, completes native Capture and native player rewards once without pilot cargo. Existing escorted pilots may switch to field rescue; already boarding/embarked pilots retain their cargo/base workflow. HOLD/manual orders retain priority. Per-team mode synchronized via protocol40; all peers need0.6.48. Native sar048 exact-build fixture verifies the kit, UI host callbacks, codec, actual native player score, duplicate rejection, second-pilot auto rescue and negative eligibility cases. Ordinary/remote/crowded aircraft acceptance remains open.

> Notes intake, 11 November 2026 — Reconfirmed dedicated SAR roster and operation toggle for field credit without transporting pilot.
> New Sticky Note reinforces a two- to three-person pilot-rescue squad with a toggle for instant field credit versus physically returning the pilot. Earlier three-person RPG, MANPADS and rifleman composition remains recorded.

### R277 · STABO specialist extraction

**T** · P2 · Rescue · Phase C · User 2026-11-11 development follow-up

0.6.98: STABO automatically sets the team down when an Ibis or Tarantula lands on clear ground. Lifting off during set-down keeps the team attached for another landing. Escorted pilots are handed over at a friendly base once they reach the ground.

0.6.97: The normal infantry pickup shortcut (7 by default) starts STABO from an Ibis or Tarantula in a steady low hover. Landed pickup still boards personnel. Use the F6 STABO control to set an attached team down.

0.6.78: Ibis and Tarantula can extract one friendly SAR, Special Forces or dedicated airborne squad and its escorted pilots through F6. The external load retains squad and pilot identities, costs aircraft payload mass, occupies no cabin seats and has a separate visual state. Set down and use normal pickup to board. An explicit friendly-base drop-off lowers the group and hands over its pilots. Exact native stabo078 verified F6 activation, two pilots with the Ibis, mass and seating, synchronized phase round trips, and a nine-survivor Tarantula paratrooper set-down and normal reboarding. Ordinary flight, remote peers and save/reload acceptance remain.

15 November2026 user approved STABO as the SECOND substantial feature after crewed/sling-loaded/engineer-built emplacements. Preserve planned eligible SAR/SF/paratrooper identities and external suspension until boarding/return. No STABO implementation in0.6.71.

Previous scope/history:
In-game external extraction for CSAR, Special Forces and paratroopers. Keep squad state until internal boarding or base return.

### R278 · Pilot-only Fulton extraction

**N** · P2 · Rescue · Phase C · User 2026-11-11 development follow-up

Evaluate Tarantula and CJ-1 pilot pickup with limited balloons carried by the rescue team.

### R279 · Chicane and Vagrant EXINT pods

**N** · P2 · Transport · Phase C · User 2026-11-11 development follow-up

Evaluate game pod deployment and recovery, passenger restrictions and flight stress consequences.

### R280 · Engineering squads and constructible FOBs

**P** · P1 · Engineering · Phase C · User 2026-11-11 development follow-up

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

> Notes intake, 11 November 2026 — Latest preference is 12 engineers mainly carrying supplies. Start construction in F7 and make the helipad a usable spawn base.
> Sticky Note reiterates a twelve-person engineer squad carrying supplies and building spawnable helipad FOBs from F7.

### R281 · Moving fire and stationary launcher presentation

**U** · P1 · Combat · Phase C · Notes intake, 11 November 2026

Priority now. Enable RPGs, AT-145s and other appropriate weapons to fire while moving. Show launcher held when stationary and slung during transit when not actively firing.
0.6.27 verified native RPG fire while walking against stationary and 8 m/s crossing vehicles at roughly 300 m. A native AT-145 damaged a crossing target at roughly 625 m after the shoulder-launch ejection correction. The launcher ready/sling poses and RPG transitions have controlled coverage. Ordinary missions and remote visual acceptance remain open. Fresh note2.40 explicitly wants shoulder launchers visibly held while stationary and slung while moving; do not confuse this with rope-only sling poses.

### R282 · Optional anti-vehicle engagement behavior

**U** · P1 · Combat · Phase C · Notes intake, 11 November 2026

F1 toggle. When a squad spots a vehicle within launcher range, pause its move and find a clear engagement position. Respect explicit HOLD and avoid unsafe fire.
0.6.27 adds the off-by-default F1 host setting. Autonomous squads can pause or use a bounded local approach for a reported vehicle and resume the pending objective. Explicit map movement and HOLD take priority. Ordinary missions and remote acceptance remain open.

### R283 · Coordinate multiple deployed Special Forces teams

**N** · P2 · Rescue · Phase C · Notes intake, 11 November 2026

Improve ordering and organization for multiple deployed teams. Recheck pilot assignment and prevent duplicate escorts.

### R284 · AI aircraft hover loop over infantry

**N** · P1 · Combat · Phase C · Notes intake, 11 November 2026

Reproduce AI aircraft hovering indefinitely while attempting to engage infantry.

### R285 · F1 paratrooper ammunition settings

**U** · P1 · Paratrooper and combat update · Phase C · User 0.6.27 follow-up

Per-soldier carbine magazine, LMG belt, 40 mm grenade, light RPG, MANPADS and demolition capacity settings. Restart applies them when native squad prefabs are built. Airborne support carbines share the carbine setting; mortar and HMG remain under their existing settings. Controlled native testing distinguishes starting capacities, snapshots and resupply from live UI and remote acceptance. Native controlled testing covered changed counts, zero charges, exact snapshot ammunition and partial rearm.

### R286 · HAHO body glide and terrain-aware forward landing

**T** · P1 · Paratrooper and combat update · Phase C · User 0.6.28 airborne follow-up

Controlled overhead and ridge-inbound ten-person approaches. Retain forward motion during the flare, reserve distinct touchdown slots and avoid occupied footprints. Ordinary missions and remote acceptance remain open.
11 November feedback: Vary forward speed, sink and approach angle continuously with distance, height and terrain remaining. Avoid circular descent as the planned approach and keep separate touchdown lanes.
0.6.31 controlled native HAHO test passed near-overhead and ridge approaches. Both ten-person squads regrouped; minimum within-squad spacing 6.6/7.9 m, maximum LZ slot error 1.3/0.3 m.

### R287 · Ram-air canopy, harness risers and live hand controls

**U** · P1 · Paratrooper and combat update · Phase C · User 0.6.28 airborne follow-up

Rebuilt nine-cell canopy and dynamic suspension with brake lines and visible toggles on both rigged palms. Banking and touchdown collapse retained. Controlled rendered rig checks; ordinary mission visual acceptance open.

### R288 · Show active map movement separately from HOLD policy

**U** · P1 · Controls and UI · Phase C · User 0.6.28 airborne follow-up

F7 shows Moving (map order) during a right-click move and Hold when cancelled or completed. A blocked map order has its own status. The active move flag is mirrored in protocol 31 for remote UI.

### R289 · Crew-served 23 mm airborne AA cannon and aircraft lead

**U** · P1 · Paratrooper and combat update · Phase C · In-progress 0.6.29 air-defense checkpoint

0.6.72: PortableAAView shares standalone native23mm mesh hierarchy with PARA_AA, visual-only copy without duplicate logic/collision/network unit; old placeholder tripod hidden when deployed. Muzzle follows copied barrel tip and actual gun direction. Exact workflow072 checks mesh identity, stable muzzle and no duplicate weapons/colliders. Player combat appearance/aim and remote acceptance remain open.

Previous scope/history:
PARA_AA keeps its stable index and five-soldier roster; its machine-gun slot is now a deployed 23 mm cannon (970 m/s, 105 pierce, 1.5 blast, two 50-round belts, 500 rpm, 1,700 m, -8/+82 degrees, anti-air 1.0) and the MANPADS operator keeps the native launcher with the paratrooper missile allowance. The cannon fires only while dug in and stationary, packs up for a native map order and redeploys on HOLD, and the crew uses the existing emplacement pose. Infantry bullet fire adds a bounded acceleration lead (24 m cap) for an aircraft that is still turning or climbing, while native lead, drag, gravity and observed-shot correction stay in the native AimSolver; steady flight adds no lead and the sniper restriction now accepts aircraft. Exact-DLL check aa029 passed with the para, moving and hold regressions in 0.6.29. Ordinary mission, player mouse and remote acceptance remain open.
0.6.30 AA focus pack: cannon resupply, spread-fire reservations and an AA-prefers-aircraft rule added on top of the cannon (see R126/R250).
12 November request: Improve native 23 mm muzzle, smoke, tracer and impact feedback and use the existing 23 mm emplacement firing audio. Set total carried ammunition to 200 and verify native resupply/cost, loaded belt plus reserves, UI counters and effects performance. 0.6.35 23mm full inventory200 rounds (50 loaded plus3 reserve belts), native supply consumption/refill checked. Native23mm audio/effect donor and improved smoke/tracer polish remain queued.
0.6.41: uses actual native Emplacement1_23mm firing clips/loop and muzzle particle systems, native-pitch audio, every-shot native tracers (size>=0.5) and reused per-gun native muzzle gas on confirmed ShotSound emissions. Existing200-round inventory, ammo cost, projectiles and damage unchanged. Native aircraft impact and muzzle-feedback counters/material references checked; source sound is verified as the real23mm emplacement asset, not a renamed rifle clip. Ordinary audible/visual feel and remote effects acceptance remain.

### R290 · Continue the DeepSeek working version

**T** · P1 · Current reliability checkpoint · Phase C · 11 November 2026 player feedback

DeepSeek released 0.6.29 and 0.6.30. Its unfinished 0.6.31 roof draft is the working base. Preserve the 23 mm/MANPADS, native cannon resupply and target reservations.
DeepSeek 0.6.31 provenance verified from local session tool records and a source archive diff. Production 0.6.30 AA changes retained.

### R291 · Mortar teams hold position by default

**U** · P1 · Current reliability checkpoint · Phase C · 11 November 2026 player feedback

Default newly spawned mortar teams to HOLD even with faction autonomous movement enabled. Preserve explicit player and authored mission movement. F6/F7 and fire-mode choices remain independent.
Implemented default HOLD for newly spawned mortar teams, with explicit native editor waypoints and player orders available. Existing HOLD fixture passed.
12 November request: Fresh mortar squads hold by default. Other squad types follow faction objectives by default, with explicit mission-editor HOLD and waypoints honored. Mortars default to automatic fire missions. Update descriptions and provide a migration path for existing settings. 0.6.35 declared defaults: non-mortars follow objectives, mortar teams hold (except explicit authored waypoints), automatic mortar fire. Existing settings preserved; upgrade instructions explain required F1 switches. 0.6.91 extends the Hold default to specialist and support types. Mobile infantry still follow the objective setting. Authored and explicit orders take priority.

### R292 · HALO/HAHO release sometimes stops partway

**P** · P1 · Current reliability checkpoint · Phase C · 11 November 2026 player feedback

Inspect blocked paired-jumper reservations, door readiness and safe-release pause/resume on multiple squads. Preserve remaining passengers and log why a queue is blocked.
0.6.31 paired reservations expire when their jumper cannot reach the exit; dead passengers cannot block staging. Controlled low-altitude pause/resume, HALO/HAHO and native cargo passed. Live intermittent case remains open.

### R293 · Stable editable status and resume file

**T** · P2 · Current reliability checkpoint · Phase C · 11 November 2026 player feedback

Project-root WORK_STATUS.md tracks installed, published and working builds, exact evidence, in-progress state, next checks and an inbox the player can edit.
Project-root WORK_STATUS.md is editable and links the current source and roadmap. It records exact checks, next steps, and a player notes inbox. 0.6.36 source, checkpoint, current roadmap and exact next steps recorded in rootWORK_STATUS/LATEST_WORKING_STATE and the new handoff; all339 previous IDs/user_notes retained. 14 November 2026 roadmap audit: current selection metadata and renderer now describe 0.6.47 instead of hardcoded 0.6.45. Detailed temporary view restored visibility of legacy roads, pilot/door traffic, ramp and animation work. Historical snapshots remain unchanged. Documentation consistency is separate from game acceptance. 14 November 2026, 0.6.48 active development: SAR checkpoint and exact evidence/remaining checks recorded; shared current roadmap pointers advance together, historical snapshots retained. 14 November2026,0.6.49: current source/short-term inventory/notes updated together for targeted mortar patch. Previous SAR checkpoint retained; all361 IDs/user notes preserved.

### R294 · Operation Broomstick exact-mission performance

**P** · P1 · Current reliability checkpoint · Phase C · 11 November 2026 player feedback

Unity recorded repeated 100–164 ms update stalls and longer aggregates. Mission archive has 169 vehicle entries, 39 ships and 94 buildings. Compare the same mission, profile infantry phases, and separately investigate native landing-craft/pilot errors.
Added frame percentiles and per-frame peak section timings. Staggered GSR, skipped out-of-range contact/weapon loops, and removed repeat AA reservation allocations. Exact same-mission A/B remains open.
0.6.31 and 0.6.32 offline probes used the actual unmodified Broomstick mission. Both had 101 live infantry squads at end. Replacing the repeated aircraft search cut the instrumented transport/rescue peak from 18.90 ms to under 0.6 ms. Overall 24-second frame tails did not improve, so the game-wide stutter remains open.
A private no-infantry control measured p99 16.9 ms and no frame above 50 ms. The full mission still stalled with GSR off. Next capture Unity job waits and allocations while checking native Gun.FixedUpdate and Squad.FixedUpdate peaks. This remains partially implemented.
0.6.33 skips duplicate quiet fixed-step pose work and spreads combat wake checks. Matched 101-live-squad Broomstick timing: 879 to 654 ms total squad fixed-step work with similar call count. 17 frames still exceeded 100 ms in the 0.6.33 sample. Native Gun.FixedUpdate hit 43.4 ms. Continue profiling native first-shot and job costs.
12 November request: User reports the repeating sawtooth/jagged frame-time and 1% low spikes also occur with zero infantry. Revise prior attribution. Measure same game, map, mods and settings with zero squads, inspect always-running mod work, native first-shot setup, GC, physics/job waits and other mods. Do not claim infantry removal isolated the root cause. 0.6.35 audit acknowledges zero-squad stutter and does not isolate root cause. Empty cargo-refresh, CSAR and reservation maintenance avoid needless empty snapshots. Latest installed log shows 122.1ms Update warning, several other installed mods, no clear repeating exception. No FPS improvement claim. Need empty mission versus Broomstick and identical mod-set comparison. New isolated instrumented no-infantry Broomstick sample:1436 frames/24s, median16.67ms,p99 16.80,max136.31, one frame>=100ms. Did not reproduce repeating spikes. No root cause established; fixture has a different mod mix. Raw evidence in Review/Performance035/zero-infantry.txt. Latest user confirmation12 November: the periodic hitch also occurs in a completely empty mission. Investigate global/always-running code, native jobs/GC and the full installed mod mix; do not frame it as Broomstick-only. Next controlled comparison should use a genuinely empty mission with the installed six-mod set, followed by isolated reversible controls in owned fixtures. 0.6.36: true empty native mission with six installed mods and zero active aircraft/ground vehicles did not reproduce periodic hitches.35s raw sample2100frames,p99 16.74ms; first raw delta2088ms includes profiler setup and must not be treated as a gameplay spike. Last2048frames max29.4ms. Root cause remains open. Added F6 TRACE30S to capture actual player-session frame/Unity counters, GC counts, heap and Plugin maintenance timing into bounded CSV.
15November latest: user reports60FPS highs/25FPS0.1% lows in free flight with no infantry, from start before F6/F7/cargo. Not specific to Broomstick; seeR368. Two same-mod fixed-render controls show variable tails and long native wait times, no reliable FPS gain/root cause established.
15November0.6.60: cached shared native field lookup/typed access preserves reflection fallbacks; Unity Mono semantic check and helper benchmark. Corrected owned unmodified Broomstick101-squad/504-soldier30s comparison: mean27.1→22.8ms,median21.4→18.8ms,p9989.9→93.8ms,max156.9→145.5ms. Single pair, inclusive test hooks/static1280x800/companions DLLs but not all companion assets; native gameplay counts differ. Large hitches persist; sustained player improvement not proven. Per-callback attribution/raw traces saved. Next investigate main-thread work outside sampled callbacks, native jobs/render and airdrop-preparation stalls. See PERFORMANCE_INVESTIGATION_0.6.60.md.
15November latest user explicitly declines performance work for this update; leave it deferred and prioritize map ownership, boarding, supply/cannon teams and engineers.

### R295 · Native gun damage to aircraft

**P** · P1 · Current reliability checkpoint · Phase C · 11 November 2026 player feedback

0.6.50 adds aircraft-acquisition opportunity alongside retained native bullets; native parked-Cricket acquisition and intervening-obstacle refusal checked in workflow050. Actual moving-aircraft battle/remote acceptance remains separate.

Previous checkpoints (history):
Verify native small-arms and 23 mm rounds reach real aircraft parts and reduce HP. Check ground controls, stationary and moving aircraft, native aiming, armor and tracer behavior.
Controlled native Gun/BulletSim against stationary targets: 7.62 damaged Cricket; 12.7, .50 and 23 mm damaged Chicane parts. Moving/full-AI encounters are pending.
0.6.50 focused native workflow050 passed on the candidate; final exact-hash receipt/package scope is in RELEASE_STATUS.json. Ordinary player and remote acceptance remains open.

### R296 · HALO body steering and variable descent

**U** · P1 · 11 November Sticky Notes follow-ups · Phase C · 11 November 2026 live Sticky Notes and follow-up

HALO remains a late-opening jump. Steer the body before opening, vary forward speed and descent angle with the remaining approach, steer around terrain, reserve individual landing positions and flare. 0.6.33 candidate implements the controller.
Exact 0.6.33 native fixture: 18.8 m/s forward body glide, 2.6–8.9 m/s canopy sink, minimum 5.7 m between HALO touchdown points. All ten HALO and all ten HAHO soldiers regrouped. Ordinary mission and remote acceptance remain open.
12 November request: Continue HALO/HAHO flight system. Use height and range to control pitch, sink and airspeed, with steeper descent for overhead marks and a visible slower flare near the ground. Replace persistent circling/tornado descent. Match body/canopy bank and pitch, arm pull and line/harness positions to actual turns and control inputs. Include terrain avoidance, speed bounds and separated touchdown slots. Full dynamic pitch/bank/brake-line animation and overhead-descent update remains queued. Prior glide system retained, without claiming the newest request complete.
0.6.41: canopy horizontal speed follows remaining distance/descent time, including flare; stronger early-opening braking, bounded single outbound leg and braking at the slot prevent repeated high-altitude orbits. HALO freefall speed/sink adapt to remaining range/height. Canopy/body pitch derive from actual descent angle, while native authored clips/palm suspension remain. Native155m/long-ridge/600m overhead tests land all10;600m case includes3 lower/behind members, ~170deg total leader canopy turning and <0.6m max slot error. Varied terrain/wind, real cargo-release geometry, normal/remote acceptance remain.

### R297 · Loose varied formation under HALO and HAHO canopies

**P** · P2 · 11 November Sticky Notes follow-ups · Phase C · 11 November 2026 live Sticky Notes and follow-up

Let airborne members form up with slight variation while keeping safe spacing, separate touchdown slots and approach corridors.
12 November request: Form up in air or choose nearby reachable landing slots so late jumpers do not land isolated too early or low. Consider actual release altitude, separation, glide budget and squad LZ. Avoid teleporting or collisions.
0.6.41 landing-cohesion subset: reserve assigned slots for unreleased members, keep validated alternate goals stable, allow flatter reachable final paths for lower/late arrivals, and retain separate per-member landings. Ten-person600m overhead/lower-late case stayed near shared LZ with <0.6m maximum slot error; two other groups retained about8m spacing. Formal in-air formation keeping is not implemented. Impossible altitude/range cannot guarantee reaching a selected LZ; actual queued mixed release and remote acceptance remain.

### R298 · Regular and advanced infantry UI modes

**U** · P2 · 11 November Sticky Notes follow-ups · Phase C · 11 November 2026 live Sticky Notes and follow-up

0.6.38: actual F6 LOW UI MODE / SHOW ADVANCED changes the controls and reflows categorized scrolling content. Low mode retains normal pickup/deploy/jump/LZ and supported door choices. Advanced reveals readiness, transport tempo, manual doors, detailed manifest and diagnostics. Unsupported rope controls are hidden; live rope release and rescued-pilot delivery remain contextual. Preference is local F1 Interface/F6LowUIMode. F6 and F7 close each other to avoid overlap. F7 already has simple/contextual and Advanced modes. Native callback/reflow/screenshots checked; ordinary mouse/resolution/remote acceptance remains.

### R299 · Dedicated ground AA squad

**N** · P2 · 11 November Sticky Notes follow-ups · Phase C · 11 November 2026 live Sticky Notes and follow-up

Playtester asks for a four- to six-person, roughly 2 km AA team with cannon or special 12.7 mm HMG/minigun and MANPADS. User note also says five to six people. Clarify the playtester’s S1 reference if needed. Separate from the existing five-person airborne 23 mm team.

### R300 · Two launchers and target splitting for MANPADS teams

**U** · P2 · 11 November Sticky Notes follow-ups · Phase C · 11 November 2026 live Sticky Notes and follow-up

0.6.42: both MANPADS retain native launchers; native friendly missile launches reserve already-covered aircraft, and actual IR flare-induced lock defeats bias the next launcher toward another reported, in-range unobstructed aircraft for 8 seconds. Only suitable target remains engageable. Native launch/flare/alternative/fallback fixture passed; real battle and remote acceptance pending.

### R301 · Infantry loadout rebalance and assault kit

**U** · P2 · 11 November Sticky Notes follow-ups · Phase C · 11 November 2026 live Sticky Notes and follow-up

Discuss infantry loadout balance. Give Assault grenade launchers, demolition charges and HEDP grenades. Review existing specialist roles before adding duplicate weapons.
12 November request: Add functional grenade launchers, carried demolition charges and HEDP grenades to Assault using native finite ammunition, damage, switching, effects and resupply. Preserve its eight-person limit and remove any mortar. 0.6.35 eight-member Assault roster has HEDP grenadier, demolition specialist, AT-145 and RPG, two HMGs, rifleman and sniper. Shared grenade/charge implementations and finite inventory types verified in catalogue/native AA fixture. Ordinary explosive engagement and resupply acceptance pending. Late0.6.35 check: arbitrary180pierce/3blast override launched but failed damage. It was removed to preserve the native40mm profile. Shared native grenade test then fired2 rounds, consumed6→4 ammo and damaged100→0HP; native partial refill and timed demolition also passed. Dedicated HEDP balance remains acceptance work.

### R302 · Supply team and cargo container replenishment

**U** · P1 · 11 November Sticky Notes follow-ups · Phase C · 11 November 2026 live Sticky Notes and follow-up

Playtester proposes a three- to six-person supply and replenishment team. Diagnose and fix infantry replenishment from containers independently of native supply trucks.
15November selected for next implementation. A paratrooper-capable supply/replenishment team, finite real supplies, primary weapons and native container/native Rearmer accounting. Provide separate variants where crew sizes or parachute requirements differ. Independently diagnose container replenishment, not only supply trucks; prevent free/infinite ammo and keep mortar/launcher ammunition supported.
15November 0.6.62 implementation: airborne6-person600kg supply team and non-parachute4-person400kg team, native Rearmer,45m ground radius and stowed/airborne service guard. A living crew member reaches the real3D service radius; no all-members-small-radius requirement. Actual MunitionsPallet1 container and native finite stock verified with25x15.5kg cannon replenishment. Existing truck logistics retained. Remaining stock included in recovered carrier mass/COM. Native recorded scope; ordinary mission/remote logistics acceptance remains.

### R303 · Paratrooper anti-tank cannon team

**U** · P1 · 11 November Sticky Notes follow-ups · Phase C · 11 November 2026 live Sticky Notes and follow-up

0.6.88 replaces the shared 120 mm team cannon mesh with a detailed carriage and an elevating barrel aligned to the existing muzzle.

Explore a dedicated air-droppable AT cannon squad, including packaging, setup, native targeting and balance.
15November explicit design: six paratroopers with a120mm anti-tank cannon,25 rounds. Use existing mortar variable-charge/arc/leading/point-mission system so the gun can also fire as artillery. Functional custom shell/native damage, visible deployed cannon/elevation/traverse, finite ammo/rearm, cargo mass/capacity and actual HALO/HAHO compatibility required. More support teams with other weapons/structures, larger/smaller crews and airborne/ground-only variants; use separate cargo entries when size or airborne eligibility differs. Exact additional variants/balance remain to choose; do not count a changed weapon name as implementation.
15November 0.6.62 implementation: six-person HALO/HAHO120mm gun team with exactly25 real shells, plus an eight-person non-parachute ground120mm team. Shared mortar variable charges, leading, shallow-to-high arc obstruction search, native target/point missions and custom120mm shells; generated carriage/shield/wheels/barrel visibly emplaced and traverses/elevates. Actual custom projectile emission and finite native full rearm verified. Crew sizes/airborne availability and new cargo rows are distinct. Ordinary moving-armour combat, model polishing, actual new-team airborne/remote acceptance and further weapon/structure variants remain.
15 November0.6.63 correction: dedicated120mm gun artillery shell from native artillery definition/model/collision/contact fuse, independent of custom mortar bombs.650m/s full-charge low fire with leading; shared elevation/variable-charge indirect fallback. Corrected close-target rejection caused by the old high-branch eligibility check. Native measured649.9997m/s flight/actual vehicle damage and exactly3-shot point salvo pass.25rounds/shared rearm retained. Field/remote acceptance still pending.
15 November log follow-up: native InertialSeekerShell.SlowChecks can call IsTargetLased(null) for a point-fired shell. Separate from engineer state failure, not repaired/qualified by0.6.64; investigate independently. Dedicated gun artillery correction from0.6.63 retained.
15November0.6.66 explicit user range30km: both120mm gun profiles use30000m independent of ordinary mortar setting,including runtime range refresh. Gun/shell650m/s shared constant already gives sufficient reach. Final native cannon063 PASS both profiles/mortar5000refresh separation/clear30km solver49.80532s flight and retained actual short-range native impact/3-shot salvo. Full-distance live30km impact/ordinary combat balance still unqualified.25rounds and mortar ranges unchanged.
0.6.68 cannon correction: actual muzzle/barrel model share breech and tip; emission re-solves there. Native startup/integration vertical bias compensated; shell nose follows velocity. Exact native isolated cannon impacts/source/flight tests pass at300m,1.5km,3km,10km with other crew weapons disabled.30km nominal range/25rounds retained; live30km,moving armour,terrain and remote acceptance pending.

### R304 · Four-person standard mortar team with MANPADS

**U** · P1 · Infantry squad roster · Phase C · 11 November player request

Adds a separate ground mortar team with mortar gunner, spotter, rifleman and one native MANPADS operator. Defaults to HOLD and uses existing mortar orders, native cargo and optional standard chutes. The dedicated airborne mortar team keeps its existing identity. Compile-only checkpoint.

### R305 · Restore F7 squad selection

**P** · P1 · 12 November reliability and roadmap intake · Phase C · 12 November 2026 full user prompt

User confirmed F7 opens but the squad list is empty. Reproduce faction/player binding, native UI layout, initialization and list refresh in aircraft and spectator modes. Preserve selection commands and avoid periodic flashes. 0.6.35 controlled HOLD/UI fixture renders two clickable friendly rows and three read-only spectator rows without a faction. Missing faction no longer silently empties the list; neutral commands are disabled. Screenshot recorded. Original player mission acceptance remains open. 0.6.47 player regression: first-open F7 unreliable. Prior fixture scope does not establish current player acceptance. See R360; candidate compiled but no tests run.

### R306 · Airborne AT ambush squad

**U** · P1 · 12 November reliability and roadmap intake · Phase C · 12 November 2026 full user prompt

Approved six-person specialist composition: two AT-145, two L-ATGM, one MANPADS and one scout/marksman, all with 7.62 DMR primaries. Appended PARA_AT/index13, hash1280198253, $68,000, finite native ammunition and HALO/HAHO/LZ capability; existing roster IDs and sizes retained. Native catalogue/loadout/save lookup and actual spawned composition passed; player insertion and remote acceptance pending.

### R307 · Airborne 7.62 DMR capability

**U** · P1 · 12 November reliability and roadmap intake · Phase C · 12 November 2026 full user prompt

0.6.42: airborne riflemen (four in existing ten-man squad) and the six-person Airborne AT Team receive distinct native BulletSim 7.62 DMRs: 840m/s, 20-round magazines, configurable airborne magazine count, 176rpm deliberate fire, 1km range, lower base spread with existing range falloff, no explosive damage, native supply, recoil profile and an authored runtime optic on existing rifle rig. This is a rifle/loadout addition, not a new Blender bundle. Native live ammunition/profile checks passed; normal visual acceptance pending.

### R308 · Manual map orders revoke objective following

**T** · P1 · 12 November reliability and roadmap intake · Phase C · 12 November 2026 full user prompt

When a player gives an explicit map destination to an objective-following squad, switch that squad to manual movement and disable autonomous objective resumption. Both menus must display this and explicitly restore delegation when requested. 0.6.35 native player map destination clears autonomous following and cached objective at the actual ground dispatcher. Native HOLD/map/UI regression passes. Removed conflicting legacy re-cache of previous objective.

### R309 · Range-bounded AA aircraft preference

**T** · P1 · 12 November reliability and roadmap intake · Phase C · 12 November 2026 full user prompt

Interpret aircraft preference as active when an eligible known aircraft is within weapon range plus 500 m. Aircraft outside that envelope should not suppress ground opportunities. Apply the same rule when selecting alternative spread-fire targets. 0.6.35 AA preference and alternate-target eligibility share aircraft-range+500m gate. Native AA fixture verifies nearby aircraft veto and distant aircraft no longer suppressing ground fire.

### R310 · Nonexplosive 12.7 HMG ammunition

**T** · P1 · 12 November reliability and roadmap intake · Phase C · 12 November 2026 full user prompt

Every infantry 12.7 mm HMG uses a nonexplosive native projectile and matching effects, including donor/inherited explosive state. Keep 23 mm cannon ammunition separate. Verify a real shot. 0.6.35 inspection confirms 12.7 HMG has zero blast damage and no guided/explosive projectile. This damage profile already existed; no new HE ammo removal claimed. 0.7.15 assigns stock 12.7 mm muzzle, impact and audio assets from the native HMG emplacement to all nine infantry HMGs. The controlled host verifies a native damaging shot, ammo consumption and the stock impact callback. Ordinary audio balance and remote effects remain open.

### R311 · Road detour comparison

**T** · P1 · 12 November reliability and roadmap intake · Phase C · 12 November 2026 full user prompt

Compare native route distance/cost with a checked direct route. Choose cross-country when significantly shorter, including a 3 km direct destination with a long sideways/twisty road. Preserve obstacle and steep-slope checks, native orders and bounded path planning. 0.6.35 compares native route length with direct distance. A road detour over 1.5x and over 100m longer can be replaced after bounded terrain/grade/body-clearance sampling (up to5km). Existing per-step movement checks remain. Native U-route obstacle course passes: blocked direct stays on road; removing wall allows shortcut. 3km normal mission acceptance pending.

### R312 · Sniper 2.7 km range

**U** · P1 · 12 November reliability and roadmap intake · Phase C · 12 November 2026 full user prompt

Increase the intended dedicated sniper range to 2700 m with matching targeting, ammunition lifetime, lead, and visual feedback. Consider shared squad snipers separately in the balance stage. 0.6.35 sniper range2700m, native bullet lifetime7s. Configuration checked; live normal-mission hit testing at2.7km pending.

### R313 · Sniper infantry engagement and one-hit accuracy

**U** · P1 · 12 November reliability and roadmap intake · Phase C · 12 November 2026 full user prompt

Fix sniper refusal against infantry. User clarified perfect accuracy and one-hit kills apply to infantry with native bullet travel and terrain obstruction. Validate moving targets, target member selection, native armor/tolerance, casualties and retargeting. 0.6.35 explicit reported/exposed infantry opportunity for snipers, zero dispersion against infantry through primary native fire, ordinary dispersion against aircraft. Native simulator hits kill surviving spotter at300m; one-shot count/ammo instrumentation inconsistent in Encyclopedia fixture, so perfect accuracy/one-shot guarantee remains unverified. See Review/SNIPER035_LIMITATION.md.
0.6.45: native target-body visibility selection and authoritative member velocity now feed AimSolver. Dedicated heavy sniper uses zero infantry dispersion and a separate immutable native BulletSim infantry damage profile; ordinary vehicle/aircraft profile stays72. Native mission fixture now includes real MissionStatsTracker so shot accounting can finish (old syntheticHQ threw after bullet emission). Controlled native stationary and moving surviving-spotter single-shot/ammo checks in combat045; final exact evidence will be recorded in release status. This proves these exposed300m cases, not perfect hits at every distance/obstruction or remote acceptance.

### R314 · Damage-aware building targets across weapons

**U** · P1 · 12 November reliability and roadmap intake · Phase C · 12 November 2026 full user prompt

0.6.42: shared live building-part armor gate in native turret assessment and last-moment firing across infantry primaries and secondaries, plus mortar designation and charge placement. Missile/guided-shell damage is read from actual native projectile rather than launcher label. Ignore detached/dead parts; preserve useful AT/HE/demolition targets. Corrected reversed native demolition owner/target arguments. Native armor checks passed; broader actual-building battle acceptance pending.
0.6.45 shared damage-aware target acquisition/prefire gate also rejects fully immune native ground vehicles, using live armor/HP and real projectile damage. Existing aircraft/missile targeting remains unchanged; damageable weak parts and appropriate anti-armor launchers remain eligible. Wider battlefield balance/acceptance pending.

### R315 · Invulnerable sniper spotter

**U** · P1 · 12 November reliability and roadmap intake · Phase C · 12 November 2026 full user prompt

Reproduce a sniper team whose shooter dies but spotter survives incoming fire. Check hitbox state, correct UnitPart on colliders, inherited tolerance, target selection and casualty synchronization. 0.6.35 surviving spotter retained live collider after shooter casualty, native aim selected its body, and native bullets killed it. Invulnerability not reproduced in this controlled setup. Original mission/counterfire/remote reproduction remains open.
0.6.45: living spotter remains damageable/targetable after shooter casualty; body-aware native AimSolver retargets it and native bullets kill it. Controlled stationary/moving cases cover this casualty arrangement. Original player mission/counterfire/remote reproduction remains open.

### R316 · Longer-range small-arms firefights

**U** · P1 · 12 November reliability and roadmap intake · Phase C · 12 November 2026 full user prompt

Increase rifle and applicable gun reach for fights around 1 km, with a range-dependent native accuracy model. Balance dispersion, hit probability, native lead and bullet lifetime so engagements depend on accuracy and cover as well as range. 0.6.35 declared rifle reach1100m, seven-second bullet lifetime, native per-fire angular spread increases with distance from250m through1100m. Existing F1 range override retained. Ordinary1km engagement/balance acceptance pending.

### R317 · Complete mortar target picker

**U** · P1 · 12 November reliability and roadmap intake · Phase C · 12 November 2026 full user prompt

List all valid faction-reported ground targets and accurate availability reasons. Inspect observed/stale contacts, terrain/charge checks, range and team selection. Avoid doing full trajectory searches for every row each frame. 0.6.35 shared contact snapshot now retains previously reported fixed buildings after native four-second observed window, including mortar list. General missing mobile contacts, stale reports and picker UX remain to reproduce; no live hidden unit scan added.
13 November2026: 0.6.37 retains the advanced reported-contact picker and adds independent map target/ground-point controls, selected mortar shell/mode/arc status and a three-shell-per-team area mission. Captured-unit affiliation refreshes; normal mission/remote acceptance remains. 14 November2026, 0.6.49: user reports blocked by Radar Station. Reproduced the exact native point-fire bug with RadarStation1 (25.79m x47.23m x25m): named target clear at25deg, marked point inside it rejected all13 arcs by the station itself. Descending hostile-unit contact now accepts the actual unit covering the marked point, checked by real solid-collider raycast geometry; no name matching/global collision bypass. Named targets and terrain logic retained. Obstruction diagnostics include blocker ID and intended unit/point. Final native mortar049 verifies point and named native station damage, exactly three point shells/stop, plus refusal of intervening same-name station, friendly impact and a broad TerrainCollider ridge. Wider mortar/terrain/remote acceptance remains separate.

### R318 · Reported building picker

**U** · P1 · 12 November reliability and roadmap intake · Phase C · 12 November 2026 full user prompt

Fix no reported buildings when known eligible buildings exist. Align UI and server knowledge checks and demolition capability, retain native faction reports and paging. 0.6.35 known fixed buildings remain eligible in shared UI/server contact filters after native Observed expires at4s. Previously known hostile building must still exist in faction report database. Ordinary demolition UI acceptance pending.

### R319 · Special Forces capability rework

**P** · P1 · 12 November reliability and roadmap intake · Phase C · 12 November 2026 full user prompt

Give Special Forces paratrooper-like special capabilities, especially demolition charges. Rework roles, equipment and settings while preserving rescue toggles, escort identity, finite ammo and transport. 0.6.35 Special Forces gain shared HEDP grenade launcher, demolition charges and AT-145 within eight members. Rescue system retained. Full capability/settings and airborne parity overhaul is queued. 14 November 2026, 0.6.48: Special Forces can select field completion or existing escort/base handover per team using shared SAR controls. Eight-person roster and default base-return mode retained; broader capability/balance rework remains partial.

### R320 · Close ramp after final airborne exit

**U** · P1 · 12 November reliability and roadmap intake · Phase C · 12 November 2026 full user prompt

Release only the doors used by a drop as soon as the final passenger clears the aircraft. Do not wait for landing or regrouping. Keep manual-open and other active door users respected. 0.6.35 found unconditional ramp hold in AirDrop.Render despite correct waiting-only tick logic. Render now holds only while waiting passengers/active ramp ropers remain. Automatic door idle grace/manual-open/other users retained. New native airborne regression checks no ramp timer renewal after last exit.

### R321 · Two guided lightweight airborne launchers

**U** · P1 · 12 November reliability and roadmap intake · Phase C · 12 November 2026 full user prompt

0.6.38: two existing riflemen in the unchanged ten-man Paratrooper Infantry Squad gain secondary L-ATGM launchers; all existing primary guns and specialist roles stay. Own lightweight missile definition clones the native AT-145 seeker/motor/fuse/damage with mass-matched motor and prompt native guidance; vehicle-only filtering at selection and firing, native LOS/safety checks, finite rounds and rearming. Default 1 round per operator; F1 Paratrooper Ammunition/LightGuidedATRounds (1-4, restart). Existing light-RPG shoulder model reused. Actual native 300m vehicle impact/damage, emission and rearm checked. This is gameplay-oriented native optical guidance, not NLAW PLOS or top-attack. Normal moving-target/terrain/multiplayer acceptance remains. Top attack requested separately inR352; not enabled in0.6.39.

### R322 · Mission editor infantry waypoints

**U** · P1 · 12 November reliability and roadmap intake · Phase C · 12 November 2026 full user prompt

0.6.50 extends native saved-waypoint handling: airborne editor units use individual normal parachutes; compatible teams take the first Unit Spawn waypoint as an explicit HAHO LZ, consume it, and retain subsequent mission points. Editor airborne spawn does not require buying an optional parachute kit or halve ammunition. Regular ground editor routes and HOLD remain.

Previous checkpoints (history):
0.6.42: use existing native SavedVehicle.waypoints/VehicleWaypoint and native mission objective names. Event-activated points execute in saved order through shared ground navigation; waiting editor routes prevent generic objective replacement. HOLD pauses; explicit player movement cancels editor route ownership. Native serialization and actual two-point travel/HOLD passed; editor ordinary UI and objective-trigger/remote acceptance pending.
14 November user clarification: this preceding work is already finished; move to the next roadmap item. Retain its recorded evidence/scope and do not repeatedly select it as new work without fresh feedback.

### R323 · Squad, weapon, ammunition, cost and default balance overhaul

**U** · P1 · 12 November reliability and roadmap intake · Phase C · 12 November 2026 full user prompt

0.6.52 implements the explicit15November agreed settings and final relative price table after the user's Add all instruction. Standard8-person squad500000; full approved input in BALANCE_DECISIONS_2026-11-15.json. Native ammo/ranges/prices, SAR-only instant rescue, ordinary objectives/mortar hold-auto, opportunistic vehicle engagement, capacities20/50/60/40, pickup300,35m rope/30m height/3m/s drift/0.9s cadence, default all usable doors, advanced F6/debug ON/tracers every shot at1.2/animation500/corpses45/road corridor10. Fresh defaults only; existing saved values retained, old value-based migrations retired, schema preserves previous profile semantics. Explicit full or weapon-only adoption backs up/sanitizes action flags; restart applies catalogue changes without refilling/recreating current units. Export/native79-value audit and final exact defaults052/upgrade052/adopted052/workflow050/rope052 PASS. Fifteen identities/compositions stable, full native inventory/rearm/price parity; actual restart and35m physical multi-portal insertion exercised. Field balance, dense optional airframes, remote/multi-crew and sustained FPS remain acceptance work. No player installation.

Previous discussion/draft history:
15 November2026: user supplied explicit new-install ammo/range/behavior/transport/UI/performance values, clarified MANPADS3400/mortar6000 and kept mortar damage/fire rate2x. Approved standard8-person price anchor500000 after rejecting higher tables. Relative prices still under discussion. See BALANCE_DISCUSSION.md and BALANCE_DECISIONS_2026-11-15.json for exact accepted values/assumptions and proposed prices. Preserve existing saved settings. No code/DLL/game changes this discussion;0.6.51 remains an unapproved draft.

LATEST USER CLARIFICATION14 November2026: discuss default settings and other balance choices in this chat FIRST, agree on the values, then implement them as new-install defaults. Existing players retain saved settings.0.6.51 prices/ammo/ranges were chosen prematurely by the assistant and are an UNAPPROVED DRAFT. Native tests do not approve the balance. R323 is not complete; no more balance implementation/install/promotion until the values are agreed. Preserve the draft and its mechanical evidence as reference. See BALANCE_DISCUSSION.md and DRAFT_STATUS_0.6.51.md.

Previous draft/history (not an approval):
0.6.51 implements the first complete recommended profile across the existing15 approved squads. Real native total-magazine capacities,5-round dedicated.50 magazines, separate ground/airborne grenade/charge/mortar/AT-145 budgets, carbine/LMG ranges,15 role-based squad/cargo prices and an infantry-only price multiplier. Existing approved roles/counts/keys/hashes and specialist capabilities preserved. Cargo UI/weapon descriptions show actual constructed equipment and current cost; misleading launcher/operator/ammo descriptions corrected. New installs use the profile; existing CFGs stay legacy until explicit F1 opt-in. One-shot preset backs up the CFG, sanitizes its own trigger, preserves transport/navigation/rescue/UI/keybind/tracer/experimental choices and applies catalogue changes only after restart. Optional ordinary parachutes now halve charges too; natural airborne squads exempt. Final exact native balance051/legacy051/workflow050 passed, including spawned15-team capacities, native full rearm across all types, cost parity/base-price invariance, old profile and scoped opt-in. Battlefield cost-effectiveness, normal cargo-menu text and remote acceptance remain open. This is a playable tuning baseline, not a claim that subjective balance is final. New capability systems remain their own separate roadmap features.

Original request: After tactical map release, overhaul squads, weapons, loadouts, capabilities, balance, costs and declared settings for new downloaders. Audit migration so existing players can opt into the new preset.
0.6.54: F7 had a separate simple-mode initialization despite F6 already defaulting advanced. Set F7 advanced on first open and exercise rendered advanced controls/simple/advanced toggles. Existing saved F6 preferences retained.

### R324 · Higher airborne deployment speed

**U** · P1 · 12 November reliability and roadmap intake · Phase C · 12 November 2026 full user prompt

0.6.50 preserves independent standard/HALO/HAHO maximum speeds while removing minimum heights per latest user instruction. No new arbitrary6000m compatibility cutoff or4000-6000m forbidden gap.

Previous checkpoints (history):
Increase maximum paratrooper release speed with independent HALO/HAHO envelopes, safe aircraft exit separation, copied plan, and correct warnings. Verify real high-speed multi-squad exit. 0.6.35 declared HALO and HAHO release speeds250m/s with configurable ceiling300m/s. Retains saved user limits; real high-speed multi-squad release acceptance pending.

### R325 · Held fire during cargo release

**U** · P1 · 12 November reliability and roadmap intake · Phase C · 12 November 2026 full user prompt

15 November 2026 fresh regression: empty cargo plus held Fire still shoots aircraft missiles. 0.6.70 reproduces the old exhausted-index infantry state selecting IRM-S1 and reaching one combat LaunchMount dispatch (terminal intercepted). Stable native Cargo/info/content classification now survives index past final mount. Cargo refresh retains empty selection instead of choosing armed combat, still prefers other remaining cargo and arms local combat guard. Local Rewired Fire is observed before native controls, scoped to owning pilot; unrelated player states cannot clear it. Exact native cargo070 checks infantry and stock Munitions Pallet, repeated empty refresh/manager Fire, explicit combat switch while guarded, release restoring intentional combat, remaining cargo, actual input prefix with fixture button state. Workflow050 retains native release regression. Hardware/VR/remote acceptance remains pending. No release required between cargo items. Earlier dispatch-only checks did not cover this exhausted-index fallback.

Previous checkpoints (history):
0.6.50 investigates actual dispatch beyond Pilot.Fire: gates native WeaponManager.Fire, WeaponStation.Fire/LaunchMount and linked-gun FireGuns for the local pilot; reads actual PilotPlayerState Rewired Fire input to release combat latch. Cargo remains eligible while held. Cargo/menu starts clear already queued native Gun trigger state and active combat salvo flags. Focused native dispatch and real cargo release checks; hardware and remote/multi-crew remain pending.

Previous checkpoints (history):
Prevent native guns or launchers firing unintentionally when holding the fire button while infantry deploy. Inspect active station changes, selector state, queued trigger, fallback weapons and next cargo. Preserve deliberate weapons use after release.
0.6.40 arms a local trigger-release latch when attempting infantry MountedCargo.Fire and when closing infantry menus. Subsequent Pilot.Fire calls are blocked until the native Fire input is released, avoiding held-trigger spill into another cargo or weapon. Direct F6/F7 manifest orders remain usable; the first deliberate native cargo shot is retained. Pure latch transitions plus native menu action gates checked. Full ordinary held-button/ammo and remote/multi-crew acceptance remains.
13 November user correction supersedes0.6.40 blanket trigger latch: cargo should remain droppable while holding Fire; the bug was aircraft missiles firing during cargo deployment.0.6.41 allows cargo stations during the same gesture, blocks only spillover into combat stations, prefers remaining cargo after a slot empties, and prevents cargo from entering the native multi-target missile-salvo path. Controlled native WeaponManager.Fire called twice with two locked targets: one LaunchMount per invocation, no salvo and exact target-list restoration; terminal launch was intercepted in that routing-only fixture. Actual fresh/recovered release remains exercised by map/transport tests. Normal mixed-cargo/hardware and remote acceptance open.
0.6.50 focused native workflow050 passed on the candidate; final exact-hash receipt/package scope is in RELEASE_STATUS.json. Ordinary player and remote acceptance remains open.
14 November user clarification: this preceding work is already finished; move to the next roadmap item. Retain its recorded evidence/scope and do not repeatedly select it as new work without fresh feedback.

### R326 · Aircraft three-tube drone pylon

**P** · P1 · 12 November reliability and roadmap intake · Phase C · 12 November 2026 full user prompt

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

### R327 · Optional event and meme content

**N** · Future · Future · Phase C · Sticky Notes 2026-11-12

Optional themed/event or funny meme content with individual F1 settings. Obtain examples and clarify cosmetic versus gameplay changes before design. Keep optional content disabled by default and separate from core reliability.

### R328 · P220 Primrose compatibility

**P** · P1 · Compatibility · Phase C · Sticky Notes 2026-11-12

0.6.43: installed P220 Primrose1.0.2 airliner optional adapter. Real embedded Blueprinter definition, two verified native internal bays/doors and <=16 loadout entries. Approved airborne-only infantry payloads use native cargo selections, F6/F7 release and existing parachute/landing plans. Default capacity20 configurable in F1; no ground unload, pickup or fixed-wing fast-rope. Two native six-person payloads actually released twelve living airborne soldiers and consumed both cargo entries in controlled test. Capsule is an in-bay cargo visual; a separately falling whole capsule and passenger-cabin marching are not implemented or claimed. Third-party binaries/assets excluded. Eleven exact-DLL groups pass, including optional P220 and Ibis/Tarantula insertion regressions. Ordinary player/high-speed/remote acceptance pending.

### R329 · Embedded snipers below dedicated heavy sniper team

**U** · P2 · Weapons · Phase C · Sticky Notes 2026-11-12

Use less powerful precision weapons for sniper roles embedded in ordinary squads. Keep the dedicated two-person Heavy Sniper Team clearly superior in long-range precision, while balancing roles and costs. Coordinate with R312/R313 and the planned loadout overhaul.
0.6.45: embedded Role.Sniper in standard/assault/SF squads now uses distinct7.62 DMR:26 native pierce,840m/s,1400m,20-round magazine/four reserves,finite reload and normal range-dependent spread. Uses rifle mesh with existing DMR optic/handling. Dedicated SNIPER_TEAM keeps2700m low-rate.50 and exclusive precision-infantry damage profile. No indices/hashes/types changed; broader balance/cost overhaul R323 remains planned.

### R330 · Stationary spotter spotting scope

**U** · P2 · Visuals · Phase C · Sticky Notes 2026-11-12

Give the sniper spotter a visible spotting scope while stationary and not firing its primary. Restore gun handling during movement/combat, align hands, preserve native sensors and avoid making the spotter invulnerable.
0.6.45: sniper-team spotter unfolds an actual optical telescope/tripod mesh after0.8s stationary, slings the rifle and solves both hands to scope controls. Scope packs on movement, firing target or reload; native sensor/GSR and hitboxes unchanged. Fixed legacy animation render resampling that visually undid the late pose. Native close render and sub-millimetre palm/target checks exercised; general player/remote visual acceptance pending.

### R331 · Scope correction: no on-foot F7 speed sliders

**U** · P2 · UI · Phase C · Sticky Notes 2026-11-12

Latest user correction 13 November: they did not request on-foot speed controls in F7. Candidate sliders have been removed completely. Keep existing F1 settings and F6 transport tempo only. This row preserves the audit history; it is not a new feature request and is not planned for later reintroduction.

### R332 · CSAR pilot smoke within five kilometres

**U** · P1 · CSAR · Phase C · Sticky Notes 2026-11-12

Friendly downed pilots deploy visible smoke when a friendly player aircraft carrying CSAR or Special Forces is within5km. Define cooldown and eligibility, use native smoke/effects where possible, preserve knowledge and multiplayer authority, and avoid continuous smoke spam.
0.6.40 adds local visual pilot signals using native GameAssets.contactSmoke particles: living, grounded, uncaptured friendly pilot within5km of the local player aircraft carrying Special Forces. Smoke emits20s with120s cooldown; stops on boarding, loss of eligibility, leaving range or destruction. No new contacts or rescue credits are generated. One-second staggered checks and shared2s receiver/cargo cache limit repeated work. Native emitters/materials, actual carried rescue-team detection, range/stop/cooldown checked. This is local cosmetic presentation; shared trigger visibility to other players and ordinary weather/distance readability remain open.
15November0.6.61: user specifically requests more visible SAR pilot signal smoke. Increased native particle density5→20/s, size1.4→2.8–4.2m with growth, lifetime7→10–13s and rise1.3→2.2m/s. Existing native materials,5km gate,20s signal and120s cooldown retained; distance/weather/player readability still awaits acceptance.
15November 0.6.62 native visual fixture confirms active larger20/s green pilot signal emitters, materials and screenshots.5km/20s signal/120s cooldown retained. Distant/night/weather readability and ordinary multi-pilot/remote acceptance remain.

0.6.77 replaces the intermittent native pilot particles with a persistent mesh plume. Enemy pilots are red and friendly pilots green within 5 km. The isolated game rendered enemy red and recovered after the display was disabled.

### R333 · Sling wreck salvage for base reward

**N** · Future · Future · Phase C · Sticky Notes 2026-11-12

Recover eligible destroyed vehicles and aircraft fuselages with an actual cargo hook, transport and physically deliver to a friendly base for a substantial reward. Define wreck ownership, mass/hook limits, safe attach/detach, one-time credit and multiplayer authority without duplicating rewards or interfering with CSAR.

### R334 · Anti-drone jammer squad

**N** · Future · Future · Phase C · Sticky Notes 2026-11-12

Dedicated Dronebuster-style game squad for the planned drones. A charged short-use jammer can disable/zap an eligible drone, then needs approximately one minute to recharge. Define range, knowledge, targets, effects, charge count, network authority and counterplay; no implementation yet.

### R335 · Medic role

**N** · Future · Future · Phase C · Sticky Notes 2026-11-12

Add a medic role. Clarify healing versus casualty recovery/revival, supply costs and native health support before design. Preserve casualty and transport identity, do not silently revive confirmed dead soldiers, and include balanced configuration and multiplayer behavior.

### R336 · Uneven-ground assembly goes underground

**U** · P1 · Reliability · Phase C · Sticky Notes 2026-11-12

0.6.42: grounded idle soldiers periodically validate individual feet against nearby real support, with bounded layer-local correction and body clearance; moving presentation never blends below the next supported curb footprint; airborne client assembly smoothing stays at least at its authoritative supported height. No global ramp/rope/flight ground clamp and no extra per-render-frame physics scan. Raised/sloping native scene fixture passed; full uneven ground/remote acceptance pending.

### R337 · Airborne mortar team gains two-round MANPADS

**U** · P2 · Weapons · Phase C · Sticky Notes 2026-11-12

0.6.38: existing five-man Paratrooper Mortar Team is Mortar / Rifle / Rifle / MANPADS / Recon. Replaces the fallback RPG with a MANPADS operator, retaining a primary carbine and the recon spotter. Up to 2 missiles, bounded by existing paratrooper specialist-ammo setting. Native roster/primary/launcher/ammo checks passed. Separate four-person standard mortar team and five-person AA preset are unchanged. Normal deployment/combat acceptance remains.

### R338 · Horizontal paratrooper pose after uneven landing

**U** · P1 · Visuals · Phase C · Sticky Notes 2026-11-12

Covered by the 0.6.37 grounded-pose correction, not rebuilt as a new feature: stationary ground facing keeps yaw but clears freefall pitch/roll; quiet animation throttling waits until upright. Native loaded-rig 82deg/17deg recovery checked. Overlaps R342; both IDs retained to preserve the Sticky Note and screenshot intake. Normal uneven-landing acceptance remains.

### R339 · Improve AI use of infantry

**P** · P2 · AI · Phase C · Sticky Notes 2026-11-12

0.8.15 resumes interrupted delivery orders and lets Automatic flights reserve separate alternate sites. The local Altercation ground run delivered 16 soldiers about 2 km from the markers. Check the subsequent walk, exact editor methods and co-op. See PATCH_NOTES_0.8.15.md for test scope. Earlier work in 0.8.14 restores saved aircraft infantry loads when only empty trailing infantry slots are missing, corrects the final airborne approach and opens the ramp early for standard ramp-only helicopter drops. Two offline runs each delivered four squads from two Ibises. The final DLL delivered all four squads in AI Infantry Testing. In 0.8.14, both Automatic flights in Altercation were lost before unloading. Verify live multiplayer, side doors and other aircraft separately. Improve AI aircraft/ground-faction use and deployment of infantry, coordinated objectives and safe insertion. Preserve the existing setting that prevents AI equipping infantry; do not silently enable it. Distinguish aircraft hover/attack loop R284 and test in real missions and large battles.

0.7.31: Native automatic loadout selection and opt-out, mixed rescue/ground/parachute loads, two-squad cabin release in all three modes, and three freely flown native AI Ibis sorties on real terrain. A freely flown optional Chimera ran a fixed-wing parachute sortie. Aircraft select a site based on terrain and reported threats, reserve separate sites, choose a role mix, preserve manual priorities and share the normal deployment queues. Campaign and remote acceptance, AI escort/pilot extraction, and the broader AI ground-faction follow-up remain open.

0.7.33 raises helicopter HAHO to a configurable 3,000 m above LZ. Native Ibis climbed to a HAHO release at 2983.3 m above the LZ, cleared its payload and resumed native flight. Ground unload, fast rope and Chimera drop also passed.

### R340 · Bounded player-session frame hitch capture

**T** · P0 · Performance · Phase B · Derived from empty-mission stutter R294

0.6.36 F6 TRACE30S captures at most16384 frames over30seconds with last-frame Unity counters, previous Plugin maintenance time, GC collections, sampled heap, squad count, F7 state and concurrent game-process count. Automatic CSV export under mod Diagnostics, no per-frame file writes and no idle profiler recorders. Native fixture verifies bounded completion and CSV output. A real hitch reproduction from the player is still required; this is not itself an FPS fix.
13 November2026: Player provided a30s/2202-frame trace containing the visible repeating graph pattern. Unity samples quantize near10/20ms; main peak58.8235ms, maintenance max0.3263ms, one GC. No root cause identified. Added independent Stopwatch wall_ms for future captures. User describes playable approximately60FPS but sharp exact graph dips; recurring pacing remains open.
0.6.59: added frame-cap/present waits, FrameTiming CPU/GPU/resolution/focus metadata and allocation-counter calibration. Runtime zero-valued allocation stub marked unavailable(-1); GPU0 is missing data. New foreground free-flight trace needed. Existing101/6-squad player traces do not prove zero-squad root cause.
15November: real player0-squad VSync-on/off and101-squad Broomstick captures successfully recorded foreground CPU/GPU/waits/GC data; led to user-accepted VSync-off empty-flight resolution. Allocation API unavailable(-1) remains explicit; GPU/frame telemetry delayed and may be unavailable in owned tests. Capture works in recorded scope; no universal attribution claim.

### R341 · Map icons scale with zoom and avoid overview label clutter

**U** · P1 · UI · Phase C · User13November2026 map/mortar/pose feedback

Shrink/grow F7 markers and click tolerance with zoom, retain a small readable minimum and suppress overlapping overview labels. Controlled map scale assertion and screenshots; normal dense-mission acceptance remains. 0.6.38 also scales the text, label rectangles, LZ buttons and waypoint labels with zoom. Unit labels remain upright and hide below overview threshold; ordinary dense-mission acceptance remains.

### R342 · Unexpected flattened living soldier pose after airborne deployment

**U** · P1 · Animation · Phase C · User13November2026 map/mortar/pose feedback

User screenshot shows living paratroopers lying flat; timing uncertain. Ground-idle view retained freefall pitch/roll after culled landing. Preserve yaw, level the body and delay quiet-pose throttling until upright. Loaded-rig82deg pitch/17deg roll recovery checked in native world; actual screenshot scenario still needs player acceptance.

### R343 · Captured-building command-map affiliation refresh

**U** · P1 · UI · Phase C · User13November2026 map/mortar/pose feedback

Invalidate F7 on native Unit.HQChanged, accept current friendly affiliation from still-present reports, reject stale faction list ownership. Native reported building enemy->friendly without reopening checked. Do not recolor unchanged enemy units merely because their base is captured.

### R344 · Remove individual LZ markers when soldiers land

**U** · P1 · Air deployment · Phase C · User13November2026 map/mortar/pose feedback

Only carried plans or members still waiting/falling/chuting/roping draw LZ pins. Landed/regrouping members do not keep a pin; consume stored team plan at ground handoff. Native state transition check passed; remote acceptance remains. 0.6.38 distinguishes live airborne/team pins from reusable saved destination buttons: live pins clear on touchdown; deliberately saved LZ buttons remain available until REMOVE ACTIVE LZ or mission reset.

### R345 · Three-shell manual ground-point mortar missions

**U** · P1 · Combat · Phase C · User13November2026 map/mortar/pose feedback

User-approved THREE SHELLS PER SELECTED TEAM, not indefinite bombardment. Middle-click supported land, contextual repeat button, native gun ammo/reload/projectiles, copied shell aimpoint, host faction/range/friendly proximity validation, actual-emission countdown and automatic stop. HOLD/move/automatic cancels. Targeted-vehicle in-flight cap remains separate; no fake target Unit. 14 November2026, 0.6.49: user reports blocked by Radar Station. Reproduced the exact native point-fire bug with RadarStation1 (25.79m x47.23m x25m): named target clear at25deg, marked point inside it rejected all13 arcs by the station itself. Descending hostile-unit contact now accepts the actual unit covering the marked point, checked by real solid-collider raycast geometry; no name matching/global collision bypass. Named targets and terrain logic retained. Obstruction diagnostics include blocker ID and intended unit/point. Final native mortar049 verifies point and named native station damage, exactly three point shells/stop, plus refusal of intervening same-name station, friendly impact and a broad TerrainCollider ridge. Wider mortar/terrain/remote acceptance remains separate.
0.6.68 F7stale fire-point marker fixed: render current queued/inflight missions and clear retained mortarPoint when complete. Native-map andF7MMB share additive/toggle queues and natural cleanup; final native real F7area mission and marker expiry pass. Area budgets3perselected crew,shared3inflight cap; target strikes3perbattery. Native point-shell null laser lookup guarded; point counts require confirmed emissions. SeeR371.

### R346 · Mortar supply must count a shell reserved during reload

**U** · P1 · Reliability · Phase C · Derived from13November native point-fire validation

Remove conflicting mortar-only inventory formula. Reuse SquadSupply.GunAmmo including the in-progress reload reservation; prevents temporary phantom ammo loss and conflicting logistics reports. Native three-shell finite-ammo/stop plus existing native supply cases validate scope.

### R347 · On board and all Available squads in separate F7 lists

**U** · P1 · UI · Phase C · 13 November 2026 latest F6/F7 and reusable-LZ prompts

Split right sidebar into independently scrolling ON BOARD above AVAILABLE SQUADS. On board includes fresh cargo and surviving embarked teams on the current aircraft. Available includes all live friendly squads not on the current aircraft, not only selected teams. Ownership/mode gating still determines which orders are usable; no duplicate rows. Native unselected/fresh/recovered list checks and screenshot reviewed.

### R348 · Clickable reusable LZs marked before choosing squads

**U** · P1 · Air deployment · Phase C · 13 November 2026 latest F6/F7 and reusable-LZ prompts

0.6.50 LZ marking/selection defaults HALO (latest override), not HAHO. Reusable F7 markers and native-map Ctrl+L share one book and landing cleanup. Explicit HAHO after selection persists on release; every flight keeps its original destination/mode.

Previous checkpoints (history):
ADD LANDING ZONE works before selecting squads. Saved buttons say SELECT LZ n / ACTIVE LZ n, with hover/active styling. Click one, then select fresh or recovered cargo and deploy; next group can use another LZ. New selection sets HAHO while explicit HALO override remains. Every release copies its plan; changing markers does not redirect existing flights. Up to 16 faction-local mission-only presets. Advanced REMOVE ACTIVE LZ removes a saved destination. F7 mixed fresh/recovered, normal cargo rail and immutable-flight checks passed; ordinary/remote acceptance remains. 0.6.40 preserves explicitly assigned team LZs across active destination changes. Unassigned teams keep the quick-drop fallback; USE ACTIVE LZ clears selected assignments.

### R349 · Map symbols display live unit heading

**U** · P1 · UI · Phase C · 13 November 2026 latest F6/F7 and reusable-LZ prompts

Rotate the icon and heading chevron with unit yaw; keep labels/rings upright. Airborne heading uses released living members velocity. Stale enemy contacts retain their last confirmed heading, rather than gaining hidden orientation information. Native 95-degree icon versus upright text check passed; ordinary dense/airborne acceptance remains.

### R350 · Improve tactical-map feel after player elaboration

**T** · P2 · UI · Phase C · 13 November 2026 latest F6/F7 and reusable-LZ prompts

0.6.80 reworks F7 with a fixed map viewport, metric grid and zoom-aware scale, filterable roster, contextual orders and feedback. Native-map short commands are tracked in R391.

User requests a further map-feel pass and will elaborate after trying the current map. Preserve this as a pending design request; do not invent controls or treat current map functionality as final feel acceptance.

### R351 · Command map icon contrast and overview visibility

**U** · P1 · UI · Phase C · 13 November2026 latest user feedback

0.6.39: stronger cyan/red colors, other-unit opacity raised from19/23 percent to85/90 percent, dark icon outlines, larger unit sizes and overview minimum. Infantry remains prominent; existing contact/faction rules are unchanged. Normal dense-map readability acceptance remains.

### R352 · L-ATGM top attack

**P** · P1 · Weapons · Phase C · 13 November2026 direct request

0.6.42: native OpticalSeeker TopAttack profile now active and reinitialized for each custom L-ATGM. Restored appropriate short-range angular response and physical fin area for the scaled 3.5kg missile. Controlled 300m native launch climbed about5.9m, descended about10.7m/s and actually damaged Linebreaker; finite ammo/rearm passed. Direct approach under85m, no new damage cheat. Native top-attack flag/trajectory is proven; roof armor-face, moving/long/close shots and remote acceptance remain unverified.
0.6.45: stricter native PenetrateObject armor-contact probe added for70/160/350/850m and moving target. Experimental fin/torque/loft/hull-aim changes failed some short/moving roof contacts and were withdrawn. Production LightGuidedLauncher stays identical to0.6.44. Do not infer a roof hit from a later ground detonation normal. Strict top045 remains unfinished acceptance; see Review/R352_TOP_ATTACK_TRIALS_0.6.45.md.
0.6.46 plain-DLL FCS candidate: native steering clamp/damping fixed; real roof collider point for launch aim, obstruction checks and optical guidance; dynamic intercept/curve acceleration/gravity/wind and live motor/fin authority. User explicitly requested no further tests at5% and a plain DLL. Final changes compile but are NOT runtime-validated; earlier trial roof contacts do not validate this DLL. Installed0.6.45 remains rollback. Native launch/ammo, short/moving roof contacts and remote acceptance remain open.

### R353 · Coordinated multi-LZ airborne insertion planning

**U** · P1 · Air deployment · Phase C · 13 November2026 user feedback; roadmap-only at2% usage

0.7.4: F7 Plan Airdrop links squad numbers to saved LZ markers, assigns groups with one map click, and releases the whole assigned plan through the existing aircraft queues. The Tarantula fixture verified three fresh and three recovered teams, three destinations and a preserved HAHO override. Ordinary and remote acceptance remain open.

Current reusable active-LZ workflow is cumbersome for large coordinated insertions: e.g. six LZs require activating each destination, selecting its squad, pressing airdrop and repeating. Design a faster workflow that preserves BOTH reusable clickable active-LZ destinations and distinct per-squad/per-group landing assignments. Candidate approach for discussion: preassign squads/groups to saved LZs, show assignments clearly, then release all assigned/selected squads with one coordinated deployment action through the existing safe aircraft exit scheduler. Keep a simple active-LZ quick-drop path for unassigned squads. Define assignment precedence, selection/reassignment, partial selection, multiple aircraft, fresh/recovered cargo and failure handling; released troops retain copied plans. Coordinated means one planned launch action with normal safe sequencing, not forcing everyone through doors in the same frame. Exact interaction design remains to discuss; no code, build or installation authorized by this roadmap-only request.
0.6.40 implements assign-now/release-later: select carried airborne teams or fresh airborne cargo, click a reusable LZ, ASSIGN ACTIVE LZ; repeat for more groups. On-board rows show explicit LZ, saved buttons show assignment counts. SELECT ON BOARD + AIRDROP SELECTED sends the combined selection through existing safe exit scheduling. USE ACTIVE LZ clears assignments only for the selected airborne teams. Explicit assignments survive active-LZ switches, menu closing and jump-mode changes; released flights retain copies. Batch host validation is atomic across up to128 entries. Ordinary dense/multi-aircraft/remote acceptance remains; assignment books are not shared plan-editing or persistent mission files.

### R354 · Disable flight controls while mod menus are open

**U** · P1 · UI · Phase C · User13November2026 roadmap addition

Prevent menu interactions from controlling the aircraft while an interactive mod menu is open, including F6 and F7. Suppress flight-axis and aircraft action inputs that conflict with menu clicks, scrolling or shortcuts, using native input/UI gating where possible. Restore normal input on menu close, Escape, destruction or mission transition without leaving controls stuck. Preserve intentional menu commands and existing pause/autopilot state. Check keyboard/mouse and controller input. Exact other-menu coverage to confirm during implementation; this is a roadmap request, not an implemented fix.
0.6.40 guards native PilotPlayerState axis/actions while F6, F7 or the custom infantry cargo panel is open. Neutralizes pitch/roll/yaw and virtual joystick, holds current throttle/collective/brake and leaves native assists/global flightControlsEnabled untouched. Closing/Escape/destruction restores normal sampling; a held closing click cannot fire until trigger release. Native patched F6/F7 callbacks checked in owned fixture. External BepInEx F1/third-party menus are not hooked; controller/mouse feel remains normal-player acceptance.

### R355 · Auger-power demolition charge with compact effects and wall placement

**U** · P1 · 13 November0.6.44 feedback · Phase B · 13 November2026 user screenshot and feedback

0.6.50 retains native Auger-power charge and compact blast effect/wall placement; mandatory retreat validation removed per latest request. No arbitrary planting through inaccessible terrain.

Previous checkpoints (history):
Copy native GPO-2P Auger explosive yield/penetration, retain artillery-shell warhead effects; plant3cm inside exact target wall using collider raycast, not nearest AABB/ground fallback. Validate actual native fused damage, correct faction owner and target, safe withdrawal; no full Auger presentation. Implemented0.6.44; final focused/native workflow evidence is recorded in RELEASE_STATUS.json. Ordinary player/remote acceptance remains separate. Actual native donor values are explosive yield800 and penetration3000, not weapon-card500/700. Native warhead power>200 requires Shockwave; copying numbers into small VFX alone caused zero damage. New composite keeps native invisible Auger shockwave damage and compact155mm presentation. Native target HP200→about100 observed. Normal planted charges extend fuse based on ~111m withdrawal and configured movement speed (~57s at3.4m/s); existing fuses continue under HOLD FIRE. Nine exact-DLL native groups pass: workflow044, map038, light, haho, hold, allrope, para, water, camera. Player and remote acceptance not claimed. 0.6.89 refreshes the planted charge case artwork. The attached prefab mesh was inspected in the focused visual check.

### R356 · Hold fire command

**U** · P1 · 13 November0.6.44 feedback · Phase B · 13 November2026 user screenshot and feedback

F7 selected-squad HOLD FIRE / WEAPONS FREE button. Host-authorized state blocks every owned primary/secondary at native fire gate and stops RPG controller attempts; native trigger queues released. Do not cancel navigation. Replicate new state with protocol39. Existing planted fuses continue. Candidate0.6.44 implemented; focused native workflow evidence passes; exact final-build scope is recorded in RELEASE_STATUS.json. Ordinary player/remote acceptance remains separate. Nine exact-DLL native groups pass: workflow044, map038, light, haho, hold, allrope, para, water, camera. Player and remote acceptance not claimed.

### R357 · Clear active LZ after all committed squads land

**U** · P1 · 13 November0.6.44 feedback · Phase B · 13 November2026 user screenshot and feedback

Latest clarification: remove the completed LZ marker itself, not just ACTIVE status.0.6.44 tracks friendly flight IDs per saved zone, including inactive used zones, waits for every member/squad Landing/Assembling/Ready/Dead phase, then removes its saved map-marker/button and old squad assignment. Future matching aircraft plan clears; released immutable plans remain. Unused planned zones stay visible. Guard squad assignment overlay by aboard/unlanded state so completed targets cannot reappear. Focused native two-flight/button-removal check passed; remote/player acceptance pending. Nine exact-DLL native groups pass: workflow044, map038, light, haho, hold, allrope, para, water, camera. Player and remote acceptance not claimed.

### R358 · HALO/HAHO controls in F7

**U** · P1 · 13 November0.6.44 feedback · Phase B · 13 November2026 user screenshot and feedback

Add visible STANDARD / HALO / HAHO cycle in F7 for current supported transport. Preserve existing LZ when explicitly changing mode. Selecting a new LZ still selects HAHO automatically; released flights retain captured plans. Candidate0.6.44 implemented; focused native workflow evidence passes; exact final-build scope is recorded in RELEASE_STATUS.json. Ordinary player/remote acceptance remains separate. Nine exact-DLL native groups pass: workflow044, map038, light, haho, hold, allrope, para, water, camera. Player and remote acceptance not claimed.

### R359 · Oversized held launcher visuals, including L-ATGM and unconfirmed shared model

**P** · P0 · 13 November0.6.44 feedback · Phase B · 13 November2026 user screenshot and feedback

User clarified held L-ATGM, not projectile or AT145. Normalize real authored launcher bounds to physical held length: LightRPG/LATGM0.82m, AT1451.1m, MANPADS1.45m. Scale grips/shoulder anchors with mesh. Inspect actual native held render and both weapon switches; preserve projectile scale/ballistics. Candidate0.6.44 implemented; focused native workflow evidence passes; exact final-build scope is recorded in RELEASE_STATUS.json. Ordinary player/remote acceptance remains separate. Nine exact-DLL native groups pass: workflow044, map038, light, haho, hold, allrope, para, water, camera. Player and remote acceptance not claimed. 0.6.47 player reports another oversized launcher across several squads. Added skinned-mesh bounds, animation/parent-scale guard and grenade-launcher coverage; DMR optic scale corrected. Compiled only; exact pictured object not yet identified and normal-player acceptance remains open.

### R360 · F7 Escalation pooled rows and scene rebuild corruption

**P** · P0 · 13 November0.6.44 feedback · Phase B · 13 November2026 user screenshot and feedback

Player log on0.6.42 repeatedly throws NullReferenceException in AboardRow.GetComponentInChildren because pooled button/label is inactive. Include inactive text for pooled/sidebar/header access; clear destroyed row/control pools when a persistent controller rebuilds a scene canvas. Initially disable unresolved map terrain Image to prevent white rectangle. Test hide/reuse, simple/advanced controls and destroyed-canvas rebuild; inspect recovered screenshot. Candidate0.6.44 implemented; focused native workflow evidence passes; exact final-build scope is recorded in RELEASE_STATUS.json. Ordinary player/remote acceptance remains separate. Nine exact-DLL native groups pass: workflow044, map038, light, haho, hold, allrope, para, water, camera. Player and remote acceptance not claimed. 0.6.47 player reports first-open F7 overlapping controls/white map again. Local layout now precedes network requests; not-ready networking guarded; dark independent background, initialized/hidden controls, incomplete-squad filter and invalid terrain texture rejection added. Explicit construction/refresh errors now logged. Compiled only; original exception/root cause not captured; awaiting player reproduction.

### R361 · Disable passenger physics aboard transports

**U** · P0 · 13 November0.6.45 urgent stability · Phase B · 13 November2026 Anykey Tarantula breakup report

Disable independently simulated infantry bodies, collisions and force-transmitting joints while inside Ibis/Tarantula and supported cargo transports. Cover fresh native MountedCargo previews, recovered squads, late child physics and deployment/pickup transitions. Preserve real aircraft physics, native payload mass, passenger health/crash handling and outside vulnerability.0.6.45 candidate isolates only owned passenger hierarchy; cache scans at0.5s and enforce cheap fixed-step state. Transition leaves authored outside hitboxes to deployment controller while ignoring the real carrier. Restore ground/ejection physics and remove stale external joints. Controlled48-person mixed fresh/recovered Tarantula dwell: passive full hierarchy, dynamic cockpit retained, unchanged hullHP, negligible angular velocity;32 recovered add3040kg once. Actual player flight/remote breakup reproduction and acceptance remain open.

### R362 · Context-sensitive native cargo and AUTO deployment

**U** · P1 · 14 November deployment workflow · Phase C · 14 November user Patator/editor request and any-height/HALO clarification

Patator suggestion, revised by latest any-height request. Landed and stopped selects ground unloading; airborne parachute-equipped squads select parachutes at any height; without parachutes choose native-safe fast rope only when its conditions/aircraft profile permit. Fixed-wing never fast-ropes. Add DEPLOY AUTO to F6/F7 and resolve authoritative methods for fresh/recovered cargo. Existing explicit ground/rope/parachute controls retained. Mixed AUTO batch prioritizes eligible parachute squads and clearly leaves unequipped squads aboard for separate insertion; no silent gear addition.
0.6.50 focused native workflow050 passed on the candidate; final exact-hash receipt/package scope is in RELEASE_STATUS.json. Ordinary player and remote acceptance remains open.
14 November user clarification: this preceding work is already finished; move to the next roadmap item. Retain its recorded evidence/scope and do not repeatedly select it as new work without fresh feedback.
0.6.56: latest user removes maximum aircraft speed from all standard/HALO/HAHO parachute releases. Legacy config entries unused; rope/ground limits retained. Compilation only, no tests run.
0.6.57 latest feedback supersedes parachute-first AUTO: valid low-hover fast rope takes priority regardless of parachute equipment, after landed ground unload. Shared batch/native fresh/recovered paths updated. Explicit parachute action retained.

### R363 · Mission-editor mid-air spawn uses real individual parachutes

**U** · P1 · 14 November deployment workflow · Phase C · 14 November user Patator/editor request and any-height/HALO clarification

All infantry spawned mid-air in an authored mission use the existing individual normal parachute/landing pipeline, instead of legacy whole-squad falling vehicle. HALO/HAHO-capable editor squads given a first Unit Spawn waypoint use it as an explicit HAHO LZ; preserve later waypoints and hold/manual-order ownership. Avoid changing aircraft cargo activation and preserve full existing ammo. Test genuine saved-unit link/GetMissionWaypoints callbacks and ordinary mission-editor loading separately.
0.6.50 focused native workflow050 passed on the candidate; final exact-hash receipt/package scope is in RELEASE_STATUS.json. Ordinary player and remote acceptance remains open.
14 November user clarification: this preceding work is already finished; move to the next roadmap item. Retain its recorded evidence/scope and do not repeatedly select it as new work without fresh feedback.

### R364 · Group and sort the infantry cargo list

**U** · P1 · Interface · Phase C · User15November2026 during agreed-default implementation

0.6.52 groups the actual retained cargo list: Ground (standard/Rifle/Assault); Weapon teams (AT/MG/MANPADS/ground Mortar); Reconnaissance & rescue (Recon/Sniper/SF/SAR); Airborne (Infantry/AT/shared mortar-AA support). Standard shown first. UI-only index order6,0,7,1,2,3,12,4,9,8,14,10,13,5; AA remains preset11. No catalogue reorder/hash change or saved-loadout migration. Native hierarchy and actual button callbacks/preset switch passed on final build; captured UI screenshot inspected. Ordinary player scrolling/layout acceptance at other resolutions remains.

### R365 · Replace and shortcut-delete native-map landing zones

**U** · P1 · Interface · Phase C · User15November2026 native-map LZ request

0.6.53: native-map marks replace the previous native-origin mark; pressing the configured shortcut while hovering a visible native-map marker removes it and the matching pending aircraft plan. Uses rendered marker rectangle/canvas camera at any zoom. Invalid new terrain retains the prior valid mark. F7 reusable presets remain separate; already released flights and explicit team assignments keep their plans. Native workflow050 verifies real released-flight retention, new/invalid marker behavior, zoomed hover/delete and unrelated F7 preset preservation. Normal player hardware/rebinding/remote acceptance remains.
0.6.54: latest user explicitly selects HAHO automatically for newly marked native-map LZs, superseding earlier HALO; explicit mode override and released copies retained. Native cargo/F6/F7 inheritance checked.
0.6.55: default native-map mark/delete shortcut changed to middle mouse (Mouse2) per user. Pickup default top-row7 (Alpha7). Existing saved binds retained. Compilation only; user explicitly requests no checks.

### R366 · Six-rider motorbike infantry squads

**U** · P1 · 15 November motorbike and deployment requests · Phase C · User15November2026

0.6.88 replaces the motorcycle geometry for both sizes and reuses it in the mounted cargo preview. Ordinary handling and audio acceptance remain open.

User restores motorbike sticky-note request; no prior entry found in inherited365-item canonical source. Six-rider mixed team confirmed: four rifles,MG,RPG with primary guns. Store mounted facing ramp, drive out; mounted transport footprint24 spaces/1261kg, ground ramp pickup only. Native terrain/navigation travel at12m/s for orders over500m, immediate non-animated HOLD/arrival/combat dismount and remount. Collisionless bike meshes, normal native weapons/identity/casualties; appended index15, protocol41 rider state. Actual cabin/native cargo/deployment/navigation/combat/pickup fixture motor057; final result in RELEASE_STATUS. Ordinary/remote/dense-load acceptance and polished bike models/audio remain.
0.6.58 user update:100km/h mounted top speed; six changes to2rifle/MG/RPG/HEDP/demo assault loadout, existing key/index retained. Add Ibis four-rider rifle/RPG/HEDP/demo version,16 spaces/841kg, appended index16. Both use shared assault RPG/ground grenade/charge inventory. One focused native Ibis/loadout/speed smoke check; previous broad suites not repeated. Current exact result in RELEASE_STATUS.

### R367 · Unrestricted walking distance for demolition approaches

**U** · P1 · 15 November motorbike and deployment requests · Phase C · User15November2026

No total distance cap found; fixed60-second demolition order expiry removed so long walks do not time out. Keep specialist/target/ammo validity and real wall placement checks; fuse lifetime still exists intentionally. Reported hostile targets and supported approach staging retained. Source audit plus native demolition-order regressions; ordinary long routes remain field acceptance.

### R368 · Fix zero-infantry free-flight frame pacing and low-percentile FPS

**T** · P0 · Performance · Phase C · User15November2026 free-flight performance report

60FPS highs/25FPS0.1% lows in free flight with no infantry, from start before menus/cargo. Verified installed0.6.58.0.6.59 replaces global registry cargo scans with event-driven carriers, reuses mass buffers, early-outs empty work, suppresses idle timing-log spam. Native tests verify fresh/recovered mass/COM tracker lifetime. Two35s same-installed-mod rendered-world comparisons with0infantry show variable/reversed tails; initial slow control waits mostly in WaitForTargetFPS with0GC and<0.5ms mod maintenance. No proven sustained FPS improvement; exact player scenario/root cause still open. Expanded calibrated trace required from foreground free flight with original settings. Do not silently change graphics/VSync/fps cap or disable user mods. Private owned fixture configurations/foreignDLLs not redistributable.
15November0.6.60 investigation: actual paired player0-squad free-flight traces at1920x1080,VSync1→0,targetFPS-1 show >25ms intervals14→2,worst44.6→32.3ms and frame-cap waitmean6.91→0ms. User confirms “No more choppieness and higher max FPS counts.” Reported regular empty-flight choppiness resolved for this setup by VSync off; no mod code/driver root-cause or universal hardware fix claimed. Mod did not change graphics settings. Occasional spikes and101-squad CPU load remain separate R294.

### R369 · Neutral buildings use neutral affiliation/color in F7

**T** · P0 · Command map · Phase B · User15November2026

0.6.61 adds an explicit neutral marker state when native HQ is null. Grey-white neutral icons, cyan friendly and red enemy contacts; reported contact knowledge unchanged. Actual native building enemy→neutral→friendly updates tested without reopening map037. Ordinary/player/remote acceptance remains separate.

### R370 · Warnings above the F7 map

**U** · P1 · Interface and reliability · Phase C · 15November2026 explicit user request

Render mod warnings/notifications on top of F7.0.6.67 adds dedicated notification canvas order100 above F7order90,retains F6root75,disables notification background/text raycasts and CanvasGroup input blocking. Existing timeout/placement/style/inlineF6 retained. Compiled; in-game visual/input acceptance pending.

### R371 · Shared native/F7 fire queues,allocation and strike-marker lifecycle

**U** · P1 · Indirect fire and tactical maps · Phase C · 15November2026 user request and marker-cleanup clarification

16November0.6.72 latest clarification: KEEP enemy-target queues and deconfliction; ONLY arbitrary point orders replace prior orders for each accepted selected unit. Other units unaffected; three shells per point per team. Invalid replacement keeps prior order; precise own-cross click cancels. Host validates before mutation; snapshots include ownerIDs. Native direct pointer+polled fallback deduplicated; inverse actual map transform handles zoom/pan; tight enemy glyph hit and separate centeredX/caption fix offset/stale-label selection. Immediate accepted updates and lifecycle cleanup on both maps. New limits200missions/faction,2048owner references,128crews/request under24000-byte packet, protocol45. Exact indirect072 passes independent3unit/10replacement/invalid/retainedenemyqueue cases, native pointer projection .7/1/3 zoom+pan, <0.1px cross center, F7 replacement and real native3shell completion/cleanup. Ordinary input/remote/casualty-heavy acceptance remains open.

Previous scope/history:
Native-map selected indirect crews,spawned or unspawned: MMBarea/enemy,additive target queue,repeat-click cancellation,properly scaled indicators without changing existing map icons. Same shared commands inF7; completed marker must disappear. Crews may retarget while prior shells fly; faction deconfliction prioritizes first-round coverage,up to3live shells per target.0.6.68 implementation uses bounded host/faction queues,actual shell emission/lifecycle,existing native targeting/arc/ammo/safety,network requests/snapshots,owned non-blocking markers and live F7state instead of stale point. Target budget3/battery;area3/selected crew. Native indirect068 PASS5crews/5targets,cross-interface toggles,unspawned selection,cap,natural cleanup,single crew simultaneous targets and real F7area completion. Actual spawned/cockpit/remote/terrain/zoom/casualty-heavy acceptance pending. Optional BulletSim fallback uses ammo confirmation/predicted retirement,not fully runtime-qualified. Queues mission-local;32missions/faction,128crews/request. Protocol43.

### R372 · Tarantula cockpit detaching with dense infantry loadouts

**U** · P1 · Transport reliability · Phase C · 15November2026 explicit user bug report

User: multiple all-infantry Tarantula loadouts,no other cargo,many squads suspected,cockpit detaches while flying.0.6.69 diagnostic confirms custom slots assigned multi-tonne payload to700kg cockpit and shifted itsCoM12–16m aft. Repair routes custom/recovered/CSAR infantry mass/moments to native main structural UnitPart; native floor fallback,other aircraft unchanged. Occupied locally simulated Tarantulas use24/8minimum solver iterations with original restore; no increased break force/damage immunity/frozen aircraft. Exact native airframe069 PASS empty/48standard/48engineers/48gun-crew dynamic stress; cockpit retains mass/CoM/attachment.48recovered add4560kg once,maintenance no accumulation,unload restores mass/solver. Engineer064 actual transport regression passes. Original short baseline did not reproduce intermittent event; floor-only intermediate failed heavier stress; final main route passed. Ordinary pilot/remote/custommod/extreme-load acceptance pending.

### R373 · Deployable12.7mm HMG

**U** · P1 · Emplacements · Phase C · 16November2026 user requests more emplacements/engineering; chosen implementation

0.6.73 implemented; focused native evidence only. 600 native ballistic/nonexplosive rounds,100loaded+5belts, crew2/3,180kg/native sling, $90000 pad purchase or80engineer materials/15s. Generated receiver/barrel/ammo-box/pedestal; native firing/rearm and actual autonomous infantry damage verified in field073. Broader aircraft/armor balance, crew poses, ordinary and remote acceptance remain.

### R374 · Deployable native AT-145 launcher

**U** · P1 · Emplacements · Phase C · 16November2026 user requests more emplacements/engineering; chosen implementation

0.6.73 implemented; focused native evidence only. Native AT-145 turret/model/guided missile,4finite missiles,250kg/native sling, $240000 pad purchase or160materials/25s. Shared actual crew/safety; native autonomous armored target launch and real missile instance, no free reload and bounded rearm verified in field073. Full terrain/impact/remote balance and operating poses remain.

### R375 · Engineer-built finite ammunition cache

**U** · P1 · Engineering · Phase C · 16November2026 user requests more emplacements/engineering; chosen implementation

0.6.73 implemented; focused native evidence only. 120materials/20s builds native Rearmer with100kgstock/45m range. Weapons only: construction stations excluded during synchronous cache rearm, FullAmmo restored in finalizer; normal logistics still replenishes materials. Field073 tests actual600HMG-round refill with finite stock loss and disabled service. No build-material multiplication. Ordinary automatic logistics/remote/save acceptance remains.

### R376 · Engineer-built protective barricade

**U** · P1 · Engineering · Phase C · 16November2026 user requests more emplacements/engineering; chosen implementation

0.6.73 implemented; focused native evidence only. 40materials/10s,4.4m-wide physical cover with native damageable body and anchored chassis. Solid collision/line blocking and disabled-state cover removal verified in field073. Rotated footprint checks; faces builder orientation. Custom rotation, automatic troop cover occupation, broader terrain/damage/remote qualification remain.

### R377 · Universal emplacement operators

**T** · P1 · Emplacement overhaul · Phase C · User16November2026 full emplacement/engineer overhaul

Any living infantry soldier can operate; dedicated crewmen retained, cheap and more efficient traverse/aim/reload/operation.

0.6.74 checkpoint: 0.6.74 controlled native host: standard infantry and trained crew assigned and reached operating positions; native PIVADS fire. Dedicated crew cost15000 and faster handling. Ordinary/remote acceptance pending.

0.6.75 adds multi-operator crews, vacancy replacement and contributed operators from separate squads. AA guns need two and the howitzer needs three.

Controlled 0.6.75 test verified 2-person AA and 3-person howitzer operation, casualty shutdown and a replacement from a second squad.

### R378 · Detached operators with independent parent squad

**T** · P1 · Emplacement overhaul · Phase C · User16November2026 full emplacement/engineer overhaul

Choose least valuable available members, riflemen before specialists/leaders; original membership/health/ammo/equipment retained; remaining squad moves/fights independently; multiple guns and squads.

0.6.74 checkpoint: 0.6.74 native host: two different original members occupy separate guns, leader protected, parent retains map movement; original count/health/ammo retained and distant recall passes. No independent AI units created.

0.6.75 selects the least specialized available operators and lets multiple squads staff one emplacement without changing their underlying membership.

Controlled 0.6.75 test verified that a reinforcement from another parent squad fills the single vacant slot.

### R379 · Safe operator recall including aircraft

**P** · P1 · Emplacement overhaul · Phase C · User16November2026 full emplacement/engineer overhaul

Walk back within20m; instantly rejoin if farther, including exact reserved aircraft seat/passenger state; no duplicates/overcapacity; handle deaths/destroyed parent/unavailable seats.

0.6.74 checkpoint: 0.6.74 native host passes distant recall into original ground squad and reserved seat of an embarked parent, with no duplicate member. Nearby return walks toward original slot. Blocked return paths, unavailable seats, casualties/destroyed-parent and remote edge cases need further acceptance.

0.6.76 retains original membership and rear-hatch approach and recall for the engineer-built defenses. Transport seat restoration remains in the previous host evidence. Remote, unavailable-seat and destroyed-parent edges remain open.

### R380 · 155mm guided-shell howitzer

**T** · P1 · Emplacement overhaul · Phase C · User16November2026 full emplacement/engineer overhaul

0.6.88 adds a distinct 155 mm carriage, shield attached to traverse, and an elevating barrel aligned with the native muzzle.

Native/shared fire missions and targeting; custom155mm projectile with adjusted ballistics/damage/model; crew-required, finite ammunition.

0.6.74 checkpoint: 0.6.74 native host: separate155mm guided shell definition,36 finite rounds/30km configured range, shared point mission accepted and actual shell spawned with ammo consumed. Full30km impact, three-shell completion, enemy queue deconfliction and remote gameplay remain unqualified.

0.6.75 adds F7 roster selection and howitzer commands, fixes stale movement rejection and restores the native flight controls on the guided 155 mm projectile.

Controlled 0.6.75 test verified F7 map/roster selection, movement-to-fire transition, all three rounds and marker cleanup, and damage to a moving reported vehicle at short range. Long-range and remote behavior still need qualification.

0.6.76 controlled host: assigned crew no longer push the gun out of position. Verified new crew limits, casualty replacement, accepted movement-to-fire transition and complete three-round fire mission. A 155 mm round damaged a moving reported vehicle at an initial 12 km range. Full 30 km and remote confirmation remain open.

### R381 · Native infantry bunker construction

**T** · P1 · Emplacement overhaul · Phase C · User16November2026 full emplacement/engineer overhaul

Engineer builds native Nuclear Option infantry bunker asset/weapons; proper infantry occupancy/entry/exit/damage/destruction.

0.6.74 checkpoint: 0.6.74 native gabionBunker1 cloned/registered/spawned with original weapons; engineer recipe320supplies/40s. Individual operator assignment accepted. Complete doorway approach, physical occupation, firing/destruction and player acceptance still need qualification.

0.6.76 controlled host verifies two soldiers approach a service hatch, occupy the native bunker work positions, fire the original weapons, and return to their squad. Uses the native model and a short transfer at the hatch.

### R382 · Native pillbox construction

**T** · P1 · Emplacement overhaul · Phase C · User16November2026 full emplacement/engineer overhaul

Engineer builds native pillbox assets/weapons; ordinary infantry and efficient crewmen occupy/leave safely.

0.6.74 checkpoint: 0.6.74 native pillbox cloned/registered/spawned with original weapons; engineer recipe280supplies/35s. Individual operator assignment accepted. Complete entry, firing/destruction and player acceptance remain.

0.6.76 controlled host verifies separate operating positions for both pillbox guns, native firing, and operator recall. Access is through a rear service hatch on the buildable variant.

### R383 · 20mm PIVADS replaces field HMG

**T** · P1 · Emplacement overhaul · Phase C · User16November2026 full emplacement/engineer overhaul

0.6.88 adds a detailed PIVADS optical head, barrel cluster and pedestal, plus shared carriage and wheel refinements.

Replace emplacement only, preserve carried12.7mm weapons;3000APHE rounds, ground/air native target acquisition/aim/fire/ammo/damage.

0.6.74 checkpoint: 0.6.74 native host: field HMG key/hash preserved but replaced by20mm PIVADS/3000APHE; autonomous native acquisition of a lightly armored UGV and actual rounds consumed. Native BulletSim retained; ground damage and airborne engagement acceptance remain. Carried12.7mm unchanged.

0.6.75 requires two operators at the PIVADS.

Crew requirement applied to the PIVADS. The 0.6.75 casualty and replacement checks used the 23 mm and howitzer.

### R384 · Hands-on emplacement operating poses

**T** · P1 · Emplacement overhaul · Phase C · User16November2026 full emplacement/engineer overhaul

Stow carried guns, sit/lean/reach actual controls, appropriate weapon-specific operator placement and smooth entry/exit.

0.6.74 checkpoint: 0.6.74 adds operator-specific pose and weapon-stow hooks, but inspected runtime capture still shows a held rifle; do not call poses finished. Need correct primary renderer suppression, control grip calibration, weapon-specific seating/leaning and visual recheck.

0.6.76 uses hand targets and shared weapon-specific postures. The game test verifies that the rifle skinning bone is suppressed while occupying the original defense guns.

### R385 · Sling/internal transport selection

**T** · P1 · Emplacement overhaul · Phase C · User16November2026 full emplacement/engineer overhaul

Per-emplacement menu toggle like support preset; real internal loading/position/footprint/capacity/cargo/infantry compatibility, no overlapping geometry.

0.6.74 checkpoint: Full detailed internal carry request preserved in REQUEST_0.6.74.md. Next checkpoint: per-kind Sling Load/Internal Carry menu switch; physical footprint/capacity/seat/cargo reservations and real load/unload state; no overlap.

0.6.76 adds per-kind carry mode with geometry and native-cargo clearance checks. The game test checks a mixed Tarantula load, physically secured guns, incompatible Ibis width and native rear cargo rejection. Remote acceptance remains open.

0.6.77 replaces the fixed half-bay passenger cap with measured staggered and aft-facing seating. Tested a four-person manifest with the 155 mm howitzer and verified the side-door floor clearance and retained seat layout. 0.6.91 makes departure emplacements free and clears each quantity after spawning. Internal emplacements can be unloaded one at a time with the native Fire input; ramp support accepts mild grades and alternate rollout lanes.

### R386 · Physical reverse-wheel internal unloading

**T** · P1 · Emplacement overhaul · Phase C · User16November2026 full emplacement/engineer overhaul

Open ramp, slow smooth reverse through cabin/down ramp until clear; rotating wheels/ground contact, stable stop; shared queue with infantry, multiple emplacements; unsafe/moving/airborne rejects without wedging retries.

0.6.74 checkpoint: Next checkpoint: shared aircraft ramp lane, smooth reverse rolling along actual cabin/ramp support, wheel spin and full clear/braking; multiple equipment queue; reject unsuitable aircraft states without wedging retry. Not in0.6.74.

0.6.76 controlled host verifies landed reverse rollout through the native ramp, rejected airborne retries, and side parking for a tandem load of two guns. 0.6.91 makes departure emplacements free and clears each quantity after spawning. Internal emplacements can be unloaded one at a time with the native Fire input; ramp support accepts mild grades and alternate rollout lanes.

### R387 · Slow tactical-map field-gun repositioning

**T** · P1 · Emplacement overhaul · Phase C · User16November2026 full emplacement/engineer overhaul

Wheeled mounts accept native map orders even unmanned;2–4km/h terrain-dependent speed, smooth acceleration/braking/turning, avoidance/contact and wheel rotation; disabled when slung/carried; bunkers/pillboxes static.

0.6.74 checkpoint: 0.6.74 implements FieldMobility native/F7 movement handlers, dynamic force-based2–4km/h movement, acceleration/braking/turning/obstacle/local-path foundation and wheel pivots. Native actual repositioning/terrain/HOLD acceptance not yet tested; stationary transported-state integration awaits internal carry.

0.6.75 filters out native AI movement orders, clears stalled relocation and adds Hold Position for selected wheeled emplacements.

Controlled 0.6.75 test verified native player relocation, F7 Hold Position, and cancellation by an accepted fire mission. Sling and terrain-motion acceptance remain open.

0.6.76 controlled host verifies an unmanned gun yawing and physically rolling 7.4 m toward an assigned map point, with its dynamic contact intact.

### R388 · Stable physical sling/release dynamics

**T** · P1 · Emplacement overhaul · Phase C · User16November2026 full emplacement/engineer overhaul

Investigate footprint/wheels/chassis collisions, COM/inertia/hook orientation/velocity/angular momentum/release impulses; stable flat/uneven ground with physical extreme tipping; no rotation freeze or upright teleport.

0.6.74 checkpoint: 0.6.74 native-code inspection identifies root BoxCollider disabled by hook release. Compound chassis/wheel/trail footprint, friction/no-bounce material, low COM, dynamic inertia, angular damping and disabled native UGV propulsion implemented. Actual native hook lift/release/uneven/extreme tipping still need testing; no rotation freeze/upright teleport.

0.6.76 game test verifies the native physical sling joint, lift and stable release on both flat and sloped ground. Extreme impacts and flight envelopes remain to qualify.

### R389 · Engineer landmine construction roadmap only

**N** · Future · Future landmines · Phase C · User16November2026 full emplacement/engineer overhaul

Future individual mines/minefields; DO NOT IMPLEMENT in this overhaul.

0.6.74 checkpoint: Roadmap only by explicit instruction: engineer minefields/individual mines. Do not implement yet.

### R390 · Portable infantry landmines roadmap only

**N** · Future · Future landmines · Phase C · User16November2026 full emplacement/engineer overhaul

Future squad-carried/deployed landmines; DO NOT IMPLEMENT in this overhaul.

0.6.74 checkpoint: Roadmap only by explicit instruction: portable infantry landmines. Do not implement yet.

### R391 · Infantry quick orders on the native map

**T** · P1 · Interface · Phase C · User 23 November 2026 UI upgrade request

V7 command interface: V7 adds native click-to-move and queued waypoints, native group drone strike and patrol pickers, a responsive F7 map toolbar, roster search, and selection handoff both ways. Host receipts report accepted, partial, and rejected movement and fire orders.

0.6.81 adds host-confirmed batch receipts for native squad and artillery orders, explicit partial/rejected feedback, and waits for the mirrored aircraft plan before calling a remote landing zone active. The INF panel stays within the screen bounds.

Use an unused native tactical-map side button for an INF screen. Apply orders to native selection, mark validated landing zones or fire missions, and pass selection explicitly into F7. Keep native controls and existing command paths in place. Controlled UI080 checked real MFD click callbacks, native squad commands, LZ and point fire, and retained friendly selection on F7 handoff. Additional resolutions and live multiplayer are open. 0.6.90 adds native INF advanced controls for selected drones and preserves that selection when opening F7.

### R392 · Automatic squad occupation of city buildings

**P** · P1 · Infantry navigation · Phase C · 5 December 2026 user request

User requests autonomous entry when stationary near a city building, explicitly excluding factories and vehicle depots. 0.7.28 prototype occupies supported stock city scenery, reserves one squad per scenery object, reports the state in F7 and returns survivors outside after a move order, pickup, or loss of the building. Stationary entry, move and destruction exits, reservation reuse, factory and depot exclusions, and packet positions passed in the controlled native host. 0.7.29 adds up to three marked firing apertures to a suitable occupied street-facing façade. The controlled native fixture confirms fire origin, ammo consumption, hostile damage, obstacle screening and Hold Fire. Occupants take 40% less native piercing, blast, fire and impact damage. The fixture measured 13.2 HP indoors versus 22 HP after exit. Timed transitions, match-up with painted scenery windows, and combat-aware building selection remain open. Ordinary missions, occupied pickup and live co-op remain open.

0.7.34 adds threat-triggered shelter choice and walking up to the facade while the objective is paused. Stock scenery uses the existing shelter slots and firing positions. Authored entries and interiors remain follow-up work.

0.7.35 expands searches for solid cover and eligible city shelter to 100 m. Longer approaches use infantry ground movement and remain interruptible by player orders.

0.7.37 discovers nearby civilian collision geometry by proximity and supports idle approaches with objective-following off. Facade slots use exterior ground height and remain under the same building shell.

0.7.39: Sheltered friendly map markers show a house badge at the actual shelter position. Spectating uses the living members' centroid.

### R393 · Mission-editor transport landing zones

**P** · P1 · AI · Phase C · User request 2026-12-06

Set LZ opens the native map for middle-click placement. Each supported transport saves its LZ and deployment mode. Options are Automatic, ground deploy, hot drop, fast rope, standard parachute, HALO, and HAHO where supported. The AI uses authored insertions. Native editor fixture and player airdrop regression passed. Hardware mouse input and full authored mission playback await in-game acceptance.

0.7.33 raises helicopter HAHO to a configurable 3,000 m above LZ. Native Ibis climbed to a HAHO release at 2983.3 m above the LZ, cleared its payload and resumed native flight. Ground unload, fast rope and Chimera drop also passed.

0.7.39: HAHO release planning weighs climb time, travel time and early release away from the LZ.

### R394 · Combat reactions, prone and squad flanking

**P** · P1 · Combat · Phase C · User request 2026-12-06

Native hostile hits drive prone posture, lower hitbox and muzzle, and retain HOLD. A split flank moved around a reported threat while its covering element held, then regrouped and kept its waypoint. Infantry under pressure took cover in stock city scenery and left on an explicit movement order. An observed armored vehicle triggered a detour for a squad without suitable weapons, and an even rifle matchup kept its original route. Existing cover, sniper and native window firing passed. Cross-squad tactics, authored building interiors and live co-op acceptance are open.

0.7.35 expands searches for solid cover and eligible city shelter to 100 m. Longer approaches use infantry ground movement and remain interruptible by player orders.

0.7.39: Infantry can stop advancing on nearby confirmed turret contact and resume its objective after the engagement. Explicit movement orders retain control.

### R395 · Urban firefights with individual cover and building roles

**P** · P1 · Combat · Phase C · User request 2026-12-06

Build on R392 and R394. In city firefights, let soldiers in the same squad reserve different nearby positions based on obstruction, combat exposure and available firing angles. Some can take cover at corners or wrecks while others use supported building positions. Keep squad cohesion, native targeting and explicit orders. Test varied street layouts and check that movement and poses look good from spectator view.

0.7.41: Individual cover reservations and mixed indoor/outdoor shelter implemented. Full urban missions and interactions across multiple squads remain to validate.

### R396 · Individual spacing and obstacle awareness in tight spaces

**P** · P1 · Navigation · Phase C · User request 2026-12-06

Extend the existing movement probes with better awareness of nearby soldiers, vehicle hulls and wrecks, small scenery, building walls, tight gaps and uneven terrain. Make soldiers yield or walk around obstructions without crowding, clipping, jitter or teleporting. Use bounded local checks and preserve native movement orders and cover recovery.

0.7.41: Adds same-squad movement clearance in tight cover, alongside existing terrain, collider and obstacle checks. Cross-squad congestion and larger missions remain open.

### R397 · Cover-height stance and corner leaning

**P** · P1 · Combat · Phase C · User request 2026-12-06

Choose standing, crouching or prone per soldier using nearby cover height and usable fire lanes. Example target appearance: a rifleman crouches at a wreck edge, leans to fire, then pulls back while teammates use other cover or a building. Match the rendered pose, hitbox, hands and native muzzle. Check body and muzzle clearance and restore stance on movement or a change of weapon. Existing suppression-driven prone is a foundation.

0.7.41: Uses a lowered collision capsule and gun while in cover. A lateral peek requires a clear shoulder-to-muzzle and target line. Explicit movement restores normal posture. Co-op and varied props remain to validate.

### R398 · Stationary watch poses, sectors and binoculars

**T** · P1 · Visuals · Phase C · User request 2026-12-06

Give idle or HOLD squads stable outward watch sectors, with a mix of standing and crouched soldiers. Some periodically raise binoculars and scan. Use smooth turns and return to weapon-ready when needed. Preserve HOLD, firing eligibility and aircraft or crew-served poses. Build sectors and idle poses first, then add a binocular prop and animation.

0.7.40 implements stationary watch headings and rotating crouch poses. Native model and combat/move transitions passed. Binocular scan is still in development.

0.7.41: Idle lookout sectors, alternating crouches and binocular scans implemented. Native pose, interruption and movement checks cover this behavior.

### R399 · Soldier and weapon model overhaul

**P** · P1 · Visuals · Phase C · User request 2026-12-06

Improve all relevant mod models, with soldier bodies, head and helmet fit, role silhouettes, gear and weapon models first. Correct hand grip, shoulder fit and muzzle placement through standing, crouching, prone, leaning and reload animations. Check silhouettes and weapon alignment in-game from several angles, with shared rig and attachment changes reused across squads.

0.7.41: Five Blender rigs and four carried launchers exported. Updated held-gun details and Ibis equipment overlays use bundle 0.6.27. Remaining non-infantry model passes and ordinary visual acceptance are open.

### R400 · Grasshopper disposable supply glider

**T** · P1 · Logistics · Phase C · Live Sticky Note and user clarification, 7 December 2026

The note called this the US resupply glide bomb. The user identified the AFRL/DZYNE Grasshopper and requested the winged wooden shell and padded cargo that survives touchdown. The 0.7.43 implementation uses the native Ibis/Tarantula rear cargo bay, a separate INF map designation, ramp rollout, folding wings, terminal parachute and a breakaway shell. Landing leaves one friendly 100 kg native ammunition cache. The first release is scoped to ammunition delivery. Live co-op and regular player sorties still need acceptance. Controlled native host check covers both rear-bay loadouts and actual Tarantula ramp release, map designation, chute, shell break, one cache and native rearm.

### R401 · Targetable Grasshopper supply flight

**T** · P1 · Logistics · Phase C · City battle feedback, 7 December 2026

0.7.45 uses a native targetable munition with RCS 0.0005, exactly half the clean FS-20 Vortex, and no IR source. The offline native fixture verified the map icon, orbit tracking, weapon-ray collision and hostile damage without cache delivery. Live co-op remains open.

### R402 · Urban cover on manual orders and blocked routes

**T** · P1 · Navigation · Phase C · City battle feedback, 7 December 2026

A squad with a manual waypoint or blocked retry takes temporary member cover, enters nearby buildings where practical and resumes the same order. New orders interrupt reactions. Physical search keeps narrower city gaps and bypasses blocked native road segments. Passed the matching scenario in a controlled native offline host. Ordinary battles and live co-op remain open.

### R403 · Infantry footsteps and distinct prone and fatal poses

**T** · P1 · Visuals · Phase C · City battle feedback, 7 December 2026

0.8.31. Standing and prone death paths, five footfall categories, weapon returns and recorded movement reviewed on the native host.
Earlier record. Gait-synced positional hard-surface and grass clips. Braced aim, raised head and asymmetric legs in prone. Fatal hits use a separate collapse that supports both standing and prone starts. The native shelter badge scales to the squad icon. The controlled host decoded all six clips and passed the visible prone-to-upright transition. Subjective audio mix and the death pose still need player verification.

### R404 · Proximity-driven APC and IFV dismount

**T** · P1 · Transport · Phase C · City battle feedback, 7 December 2026

Use reported ground contacts to begin automatic dismount before exchanging fire. Vehicle proximity 325 m and infantry proximity 180 m. Keep objective staging, no airborne contact trigger, safe rear exits, and threat-aware recovery. Passed the matching scenario in a controlled native offline host. Ordinary battles and live co-op remain open. 0.7.45 adds separate F1 vehicle and infantry contact ranges, objective distance, approach look-ahead and reboarding quiet time. The approach allowance scales with closing speed and caps at 90 m.

### R405 · Gun audio and missing-target firing faults in city battles

**T** · P1 · Combat · Phase C · City battle feedback, 7 December 2026

Live logs show repeated native bullet-spawn exceptions and missing aim targets. A gun with broken audio can still emit projectiles. Missing aiming references cancel that aim cycle. Passed the matching scenario in a controlled native offline host. Ordinary battles and live co-op remain open.

### R406 · Grasshopper Fire-to-LZ workflow and powered glide

**T** · P1 · Logistics · Phase C · Grasshopper follow-up, 7 December 2026

Press Fire to open the native tactical map. A clear LZ commits one rear bay release. An invalid LZ keeps the store aboard. The powered approach extends range, banks, uses a terminal parachute and creates one cache. The controlled native fixture verified the release and resupply chain and a 3 km plan from 150 m above the LZ.

### R407 · Grasshopper visuals, vertical parachute descent and touchdown audio

**T** · P1 · Logistics · Phase C · Grasshopper visual and sequence feedback, 7 December 2026

Rebuild the airframe, animate actual ramp wheel contact and clean separation, carry forward release velocity, and retain native targetability. Brake over the LZ, deploy the parachute from the rear and descend vertically. Remove the flame, use a native cruise-missile engine loop and add soil/stone impact and plywood break sounds. Animate the shell and canopy settling around the cache. Passed the controlled native fixture, including release on both carriers, vertical descent, positional audio and camera handoff. Live co-op and player audio balance remain open.

### R408 · KAR APC and IFV infantry cargo

**T** · P1 · Ground transport · Phase C · L

0.7.47 adds an Infantry Cargo page for NOMM-installed KAR 1.1.2 AFV8 and Linebreaker. The APC loadout has nine seats and the IFV turret configuration has six. The native ammo-box rack must be empty. Stop on solid ground for rear dismount and pickup. Cargo remains selectable through the normal in-game selector. Verify ordinary driving and remote co-op with matching mods. Offline native host tests loaded KAR 1.1.2 with Blueprinter 2.1.2 and verified both ground deployments, IFV reboarding, loadout UI, and capacity enforcement.

### R409 · Ground transport unload clearance and contact retention

**T** · P1 · Ground transport · Phase C · L

0.7.48 avoids stopping on narrow elevated routes, requires enough connected ground for the squad to assemble, checks nearby reported infantry and vehicles, remembers real combat past a bridge, and favors routes away from contact. Verify in Reprisal with multiple convoys and on normal terrain. The bridge fixture verifies unload-site clearance and retained contact. Wider combat judgment is tracked in R413.

0.8.4 (14 December 2026). See RELEASE_STATUS.json for controlled mission evidence. Live multiplayer and KAR remain open.

### R410 · Momentum-based Grasshopper glide and chute braking

**T** · P1 · Logistics · Phase C · L

0.7.48 models inherited speed, thrust spool and burnout, drag, descent and a smooth forward-to-vertical parachute transition. Continue varied-height release and live multiplayer acceptance.

### R411 · Distinct and stationary cache and barricade map entities

**T** · P1 · Field construction · Phase C · L

0.7.48 adds dedicated symbols and a Field Structures category, disables native heading rotation, and rejects map movement orders while preserving damage, construction, and rearm behavior.

### R412 · Prevent cargo trigger spillover to weapons and sling hooks

**T** · P1 · Cargo · Phase C · L

0.7.48 separates payloads from the hook when retaining or advancing the cargo selector after release. Held cargo Fire keeps missile, gun and hook dispatch blocked until a fresh press outside payload selection. Include KAR and the native hook in acceptance.

### R413 · Combat-aware AI APC and IFV dismount decisions

**T** · P1 · Ground transport · Phase C · L

Decide when and where to unload from the ground fight around the vehicle. Weigh known hostile infantry and vehicles, their strength and direction, recent incoming and outgoing fire, friendly infantry and vehicle support, and the convoy’s objective and progress. Decide whether to dismount now, keep moving to a better position, or keep troops aboard when unloading would expose them without helping. Coordinate nearby carriers so they avoid crowding or unloading every squad in response to the same contact. Keep the existing exit and muster-area clearance checks as one input to that decision. The bridge was an example, alongside open ground or airstrip assaults where the local fight matters even with ample room. Acceptance: compare multiple APCs and IFVs in Reprisal under uneven enemy pressure, friendly support, and open and constrained approaches. Verify they dismount when their infantry can help and keep moving when dismounting would expose the squad.

0.8.4 (14 December 2026). See RELEASE_STATUS.json for controlled mission evidence. Live multiplayer and KAR remain open. The final build passed coordinated dismount, clearance retry, player override and objective recovery checks. An earlier candidate completed 23 of 23 started exits in Reprisal. Repeat on the packaged DLL. In 0.8.11 a carrier’s ground engagement has no distance cap. Multiple carriers can unload together through separate lanes. Manual orders and exit checks remain active.

### R414 · Squad SOS: dynamic pickup and resupply requests

**N** · P1 · Ground transport · Phase C · User request 2026-12-11

Start with friendly pickup requests: a stranded squad radios for help and gets a temporary map marker. Allow the player to accept or ignore it. Resolve only when the squad actually boards; clear expired or invalid requests with no stale marker. Reuse existing pickup and boarding behavior. Add low-ammo supply requests as a follow-up, resolving on delivery. Prevent duplicate requests and let mission authors disable them.

### R415 · Squad Cam: soldier-height view from F7

**N** · P1 · Command map · Phase C · User request 2026-12-11

Open a soldier-height spectator view from a selected friendly squad in F7. Cycle through living soldiers and return to the previous aircraft or spectator view with one action. Reuse native following where practical; handle losing a tracked member, boarding, building shelter and a mission restart without leaving the camera stuck. Keep flight controls unaffected, and respect faction visibility in multiplayer.

### R416 · Field Workshop: fly-in vehicle recovery

**N** · P1 · Field construction · Phase C · User request 2026-12-11

Deliver engineers and a repair crate by aircraft to recover a disabled friendly ground vehicle in the field. Start with one supported vehicle type and a timed repair that consumes parts once and returns the same vehicle to drivable condition. Give clear progress and completion feedback. A subsequent lift can bring parts for another recovery or bring more personnel instead. Verify cargo delivery, interruption, supply consumption, and whether the native disabled state can be reversed; exclude destroyed wrecks unless separately supported.

### R417 · SF-08 RHIB integration

**U** · P1 · Transport · Phase C · 0.8 series review, 2026-12-14

Integrated source and packed model. Verify departure, waterline and recovery in a player mission.

### R418 · Round parachute lines and tracking

**U** · P1 · Transport · Phase C · 0.8 series review, 2026-12-14

Check in-flight camera and suspension lines through touchdown.

### R419 · Sheltered infantry tracking and building impacts

**U** · P1 · Urban infantry · Phase C · 0.8 series review, 2026-12-14

Check marker, camera, damage and exit behavior after a building changes state.

### R420 · Carrier pickup and convoy route ownership

**P** · P1 · Transport · Phase C · 0.8 series review, 2026-12-14

The 0.8.4 host checks covered objective recovery, preserved passenger identity, player overrides and blocked exits. Repeat in live co-op. In 0.8.11 each walker can independently detour during pickup. Check live and destroyed vehicles, following traffic and abandoned pickups in long sessions. In 0.8.12 verify independent regroup timers, catch-up after arrival and explicit HOLD during catch-up. In 0.8.13 test vertical support, existing overlaps with live and destroyed vehicles, route reuse after fresh obstructions, and diagonal ramp reservations on slopes. Reprisal during 0.8.29 development had zero timeouts on one run and two regroup plus two boarding timeouts on another. Follow up on wrecks, uneven ground, escape paths and vehicles lost during pickup in the individual pathfinding pass. In 0.8.30, tested individual walking and pickup in an isolated host, with 20 full squads and separate seven-vehicle and four-vehicle checks. See PATHFINDING_TESTS_0.8.30.md for delays in the actual combat mission. Track field reliability separately from the short courses.

### R421 · Parallel exits for large airborne transports

**T** · P1 · Transport · Phase C · 0.8.29 local transport review

Single-pass Mercator with four files on a measured wide ramp. Tarantula uses faster available doors. First-to-last exit and touchdown errors recorded in TRANSPORT_TESTS_0.8.29.md. Single and alternating settings retained.

### R422 · Keep AI deliveries on their original objective under combat pressure

**P** · P1 · Transport · Phase C · 0.8.29 local transport review

Automatic approaches use faction reports and alternatives. The final two-Ibis check delivered both squads and observed the following minute. Continue testing attrition, rescues, low fuel, mission changes and return flights in combat.

### R423 · Large transport turnaround and remote-client acceptance

**P** · P1 · Transport · Phase C · 0.8.29 local transport review

Verify actual editor save and reopen, rearming, pickup, seat identity and weight above eight squads with a piloted Mercator. The 12-team parked test unloaded successfully but the aircraft was disabled before pickup. Check a real remote client and the separate 0.35.2 assembly.

### R424 · Individual routes and blocked approaches

**P** · P1 · Transport · Phase C · 0.8.30 user request, 2026-12-20

Parked, moving and destroyed vehicles, new wreck over a soldier, narrow or offset doorways, other walkers, steep terrain, curbs and sealed routes. All 20 squads completed the controlled 0.8.30 course. Stress-test dense wreck fields and long detours at crowded road junctions with other players.

### R425 · Aircraft ground transfer matrix

**P** · P1 · Transport · Phase C · 0.8.30 user request, 2026-12-20

Ibis and Tarantula ground deployment and recovery on the flat, actual terrain, mountainsides and helipads. Test the ramp, sides and automatic routing. Repeat with a human pilot, a slope with a moving aircraft, mixed loads, fresh cargo and multiple clients. Give a clear warning when no portal is reachable. Check a clear side with a blocked rear staging lane.

### R426 · Soldier fit, weapon handling and movement

**T** · P1 · Visuals · Phase C · Visual and sound overhaul, December 2026

Five regenerated Blender rigs, 30 clips per rig, supported glove shapes and separate seated/moving poses. Check the actual barrel, hand and stock anchors, limb lengths, garment triangles, prone versus fatal transitions, motorcycle controls and aircraft and vehicle transfers on the offline host.

> 0.8.31 native host and scene checks.

### R427 · Recorded sounds and space

**T** · P1 · Audio · Phase C · Visual and sound overhaul, December 2026

Load all 82 clips. Test several contact surfaces and spatial weapon voices in Unity. Expose report choice, boot, gun, reflection and equipment gains. Keep the hardware mix and real battle balance as separate acceptance.

> 0.8.31 source recordings, classification and offline capture.

### R428 · Gunners, loaders and section support

**T** · P1 · Equipment · Phase C · Visual and sound overhaul, December 2026

Check four field weapons, portable mortar, airborne AA and 120 mm crews, carriage visibility, hand contact before and after the camera renders, and stowing on a movement order.

> 0.8.31 posed and deployed crew checks.

### R429 · Presentation with a pilot and remote client

**U** · P1 · Acceptance · Phase C · Visual and sound overhaul, December 2026

Test the final master mix at the player camera, multiple vehicle types switching seats, casualty cleanup and distant model transitions. Check a client joining mid-transfer and a long battle on minimum graphics. Compare occasional clipping against the exact saved pose.

> Preserve standard game audio and user settings.

### R430 · Legacy rope and escort checks

**P** · P1 · Transport · Phase C · Visual and sound overhaul, December 2026

Repeat the bare PhysicalRopes.Ensure call with no deployment, solid FactoryTall roof validation, and the long objective escort passing test. These failed on both the 0.8.30 baseline and development build. Keep successful two-squad Ibis insertion and normal recovery cases as controls. Avoid turning a failed legacy setup into a looser test.

> See 0.8.31 test report and the original failures.

### R431 · Urban gameplay overhaul

**P** · P1 · Urban · Phase C · Urban gameplay, December 2026

0.8.32 covers tight streets, individual movement into and out of building shells, partial occupation, held exits, status and character posture. See R432–R436. The broader request for additional autonomous flanking and room-level movement remains open. This build preserves the previous engagement rules.

> Keep the intentional visual prone and crouch distinct from changes to AI behaviour.

### R432 · Pass other squads in crowded streets

**T** · P1 · Urban · Phase C · Urban gameplay, December 2026

Check nearby character positions, let the front of a stopped group clear the last opening and move out of shallow box overlaps in small steps. Tested with the existing 20 walking courses and five new two-squad layouts.

> See URBAN_TESTS_0.8.32.md for the tested scope.

### R433 · Walk through city entrances and retry blocked exits

**T** · P1 · Urban · Phase C · Urban gameplay, December 2026

Stage separate approach positions. Preserve occupancy only for members who arrived. Keep a building reserved until the last departing group is outside. Retry a closed frontage, reverse an interrupted entry, and preserve the original waypoint.

> See URBAN_TESTS_0.8.32.md for the tested scope.

### R434 · Readable indoor status and individual poses

**T** · P1 · Urban · Phase C · Urban gameplay, December 2026

Show progress and counts on F7. Keep idle views clear of walls, reject prone poses without body space, use actual collider faces, and release the lean on a new order. The native house badge, spectator follow, gesture triggers and stance clearance have offline checks. Visual review across all rigs remains open.

> See URBAN_TESTS_0.8.32.md for the tested scope.

### R435 · Second-client review of crossings and pickups

**U** · P1 · Urban · Phase C · Urban gameplay, December 2026

Join during entry and exit, check both clients agree on occupants, then issue pickup from inside. Verify a changed aircraft seat count, takeoff, destruction or cancellation during the walk out cannot create a passenger. Test a permanently blocked frontage and a porch blocked by a moving vehicle.

> Packet round trips on a host do not substitute for a second player.

### R436 · More occupied streets and building geometry

**P** · P1 · Urban · Phase C · Urban gameplay, December 2026

Test alternate openings with irregular facades, stairs, steep curbs and intermittent obstacles during the crossing. Inspect lean, binoculars, prone clearance and recovery on every character rig. Track residual interpenetration, stalled time and path cost separately from host tick rate.

> Keep restrictions of the stock city shells visible in the test report.



### R437 · Restore infantry bullet impact effects

**T** · P1 · Effects · Phase C · Controls polish, December 2026

Remove blast effects from ordinary bullets. Retain grenade effects and normal weapon damage. Inspect dirt, concrete, armour and water by reference. Exercise live rifle and machine gun contacts.

> fx9 verified 137 guns and seven grenade launchers. Live water contact is still a visual check.

### R438 · Filter infantry cargo by actual available space

**T** · P1 · Interface · Phase C · Controls polish, December 2026

Use one loadout button, running cost, seat and cargo capacity, categories and loaded review. Hide unaddable empty rows, keep removals available, add Shift bulk actions and reset recovery.

> cargo9 and stock9 covered Ibis and Tarantula native loadout callbacks, equipment and commit on close.

### R439 · Make INF the main native-map workspace

**T** · P1 · Interface · Phase C · Controls polish, December 2026

Find and select units, give orders, manage gun crews, construction and fire missions, set deployment options, assign landing zones to individual teams and deploy on the existing game map. Retain native side buttons.

> inf9 exercised the real virtual MFD callbacks and native team assignment. plan9 checked six teams and three landing zones in the airborne planner.

### R440 · Make secondary F6 and F7 controls contextual

**T** · P1 · Interface · Phase C · Controls polish, December 2026

Keep existing shortcuts. Adapt transport options to the aircraft and its passengers. Search by ID, filter selections, keep map selection visible and avoid stale command feedback.

> cargo9 and inf9 covered transport, search, group selection and shared command-map state.

### R441 · Check native-map workflows on other clients and screens

**U** · P1 · Interface · Phase C · Controls polish, December 2026

Run INF without F6 or F7 with two live clients, remapped input, low and ultrawide resolutions, P220 and KAR loads, actual APC boarding and an engineer build to completion. Inspect map overlay visibility during a normal sortie and test water impacts.

> Record any extra clicks, hidden or clipped actions and command feedback that is missing or unclear.

