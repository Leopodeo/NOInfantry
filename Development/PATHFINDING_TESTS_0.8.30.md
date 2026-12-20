# NO Infantry 0.8.30 - Ground movement tests

20 December 2026. Nuclear Option 0.35. Scripted offline native hosts. No player saves or active game files were changed. The assembly and tests run in game, with scripted setups. The movement code does not branch on mission names, test locations or vehicle IDs.

DLL SHA-256 57979fafe74366ad81efc95ddad529df2595a9ed7e2b1d19808ef78694918e14

## What failed before

- In the initial 15-lane course, 8 squads arrived and 7 failed. One failure happened in the open after the squad root stopped. Other failures involved narrow or offset openings, peer conflicts, a steep approach and displacement above ground.
- An earlier 0.8.29 Reprisal run counted eight regroup timeouts. Its mission-level arrival condition still passed. That condition alone cannot detect an individual straggler.
- The first ramp tests recorded errors of over a metre on slopes. On side-door pickup, the last walker could stay outside even with the rest of the squad seated. In an intermediate Reprisal run, two members of a nine-person group missed a boarding deadline. The final code checks hull clearance, preserves pending searches and checks whether a path has reopened.
- The first controlled column compressed to approximately three metres behind the stopped carrier. The next iteration exposed a different problem when a follower reversed into its own tail.

## Controlled walking

**20 of 20 squads passed.** Each had eight living members. The test required the root to stop within 0.85 m, all soldiers within 8 m horizontally and 1.25 m vertically of the destination, the correct side of the final wall where specified, and no pending catch-up. It rejected a horizontal step faster than the walking ceiling plus frame tolerance, intersection with the course's instrumented walls, and teammate spacing under 0.39 m. This checks sampled motion and does not prove that no part of a mesh ever clipped.

The sealed lane had to reach a blocked/retry state before it opened at 28 simulation seconds. A separate walker had to enter a waiting state while the rest were able to proceed. That opening was held shut for 54 seconds, past the old 40-second regroup intervention. Both gates were removed by the test. The soldiers had to walk the remaining distance.

| Course | Arrivals | Seconds | Closest pair (m) | Jumps | Wall hits |
|---|---:|---:|---:|---:|---:|
| open | 8/8 | 16.3 | 2.11 | 0 | 0 |
| parked | 8/8 | 17.9 | 0.53 | 0 | 0 |
| crossing | 8/8 | 20.7 | 0.44 | 0 | 0 |
| wrecks | 8/8 | 21.1 | 0.44 | 0 | 0 |
| new-wreck | 8/8 | 16.0 | 1.41 | 0 | 0 |
| street | 8/8 | 38.7 | 0.43 | 0 | 0 |
| offset-doors | 8/8 | 29.8 | 0.44 | 0 | 0 |
| doorway | 8/8 | 17.9 | 0.44 | 0 | 0 |
| curbs | 8/8 | 16.3 | 2.12 | 0 | 0 |
| slope | 8/8 | 16.6 | 2.12 | 0 | 0 |
| steep | 8/8 | 29.8 | 0.43 | 0 | 0 |
| crowded | 8/8 | 19.6 | 0.43 | 0 | 0 |
| sealed | 8/8 | 33.6 | 0.43 | 0 | 0 |
| vertical | 8/8 | 15.8 | 2.33 | 0 | 0 |
| pinch | 8/8 | 30.9 | 0.43 | 0 | 0 |
| cell-opens | 8/8 | 64.3 | 0.43 | 0 | 0 |
| heavy-wrecks | 8/8 | 23.3 | 0.44 | 0 | 0 |
| wreck-on-shift | 8/8 | 16.2 | 0.61 | 0 | 0 |
| narrow-alley | 8/8 | 22.0 | 0.44 | 0 | 0 |
| last-wall | 8/8 | 45.8 | 0.43 | 0 | 0 |

## Aircraft ground deployment and recovery

One previously boarded eight-person squad per aircraft. The aircraft settled on its gear and the test then held its body stationary. The ramp retained physics. The fixture used the ground order and the normal pickup order. It checked the original squad ID, live count, carrier, seats used and a single carried entry. Each run checked for detached feet in the ground state and excessive horizontal displacement while outside. Interior animation and a pilot drifting during a transfer were outside this check.

Both sides were available in the side-door run. Each individual squad used a selected door. The all-exits run allowed the automatic selector to choose a portal and changed the approach to the terrain grade. It did not force simultaneous use of all three doors. The flat fixture was level. The helipad used the native helipad deck. Real game terrain measured 3.5 and 4.2 degrees on rolling ground, 19.5 and 15.6 degrees on the mountains. Ramp-only runs first obstructed the two flat approaches with a 61-degree test bank, then removed the bank and tried again.

| Mode | Site | Result | Out (s) | Back (s) | Largest sampled ground offset (m) | Jumps |
|---|---|---|---:|---:|---:|---:|
| Ramp | Ibis-flat | PASS | 15.38 | 11.10 | 0.04 | 0 |
| Ramp | Ibis-terrain | PASS | 14.86 | 11.13 | 0.04 | 0 |
| Ramp | Ibis-mountain | PASS | 14.86 | 10.90 | 0.04 | 0 |
| Ramp | Ibis-helipad | PASS | 15.38 | 11.17 | 0.04 | 0 |
| Ramp | Tarantula-flat | PASS | 17.64 | 13.81 | 0.04 | 0 |
| Ramp | Tarantula-terrain | PASS | 17.04 | 13.59 | 0.04 | 0 |
| Ramp | Tarantula-mountain | PASS | 17.18 | 13.80 | 0.04 | 0 |
| Ramp | Tarantula-helipad | PASS | 17.64 | 13.85 | 0.04 | 0 |
| Side doors | Ibis-flat | PASS | 12.60 | 11.13 | 0.04 | 0 |
| Side doors | Ibis-terrain | PASS | 12.60 | 11.13 | 0.04 | 0 |
| Side doors | Ibis-mountain | PASS | 12.60 | 11.17 | 0.04 | 0 |
| Side doors | Ibis-helipad | PASS | 12.33 | 11.31 | 0.05 | 0 |
| Side doors | Tarantula-flat | PASS | 15.65 | 12.95 | 0.04 | 0 |
| Side doors | Tarantula-terrain | PASS | 14.85 | 12.64 | 0.04 | 0 |
| Side doors | Tarantula-mountain | PASS | 15.38 | 12.77 | 0.04 | 0 |
| Side doors | Tarantula-helipad | PASS | 15.38 | 12.99 | 0.04 | 0 |
| All enabled | Ibis-flat | PASS | 15.43 | 11.25 | 0.04 | 0 |
| All enabled | Ibis-terrain | PASS | 15.43 | 11.17 | 0.04 | 0 |
| All enabled | Ibis-mountain | PASS | 15.43 | 11.12 | 0.04 | 0 |
| All enabled | Ibis-helipad | PASS | 15.43 | 11.34 | 0.04 | 0 |
| All enabled | Tarantula-flat | PASS | 17.63 | 13.75 | 0.04 | 0 |
| All enabled | Tarantula-terrain | PASS | 17.93 | 13.76 | 0.04 | 0 |
| All enabled | Tarantula-mountain | PASS | 17.63 | 14.12 | 0.06 | 0 |
| All enabled | Tarantula-helipad | PASS | 17.01 | 13.96 | 0.04 | 0 |

2 of 2 test banks rejected the request with all eight still carried.

## Vehicle pickup and spacing

The return course used seven separate carriers. The test gave their squads a walk order after dismount and checked their return with an obstruction on the approach.

| Model | Returned | Boarding (s) | Closest pair (m) | Crowded frames / observed | Jumps |
|---|---:|---:|---:|---:|---:|
| Truck2-MRAP | 6/6 | 8.82 | 0.86 | 0/333 | 0 |
| 6x6_1_IFV | 6/6 | 6.96 | 0.43 | 0/264 | 0 |
| AFV8_IFV | 6/6 | 6.62 | 0.60 | 0/251 | 0 |
| Linebreaker_IFV | 6/6 | 11.46 | 0.44 | 0/439 | 0 |
| Linebreaker_APC | 9/9 | 10.25 | 0.53 | 0/395 | 0 |
| AFV8_APC | 9/9 | 10.83 | 0.43 | 0/419 | 0 |
| 6x6_1_APC | 9/9 | 9.56 | 0.58 | 0/381 | 0 |

In a separate four-vehicle column the selected vehicle stopped to unload. Passing requires a projected bumper gap above 1.5 m, at least 6 m immediately behind the unloading carrier during the stop and at least 45 m of progress after release. These measurements use vehicle lengths projected along the controlled lane.

- Lead vehicle passed with 8.46 m minimum, 15.72 m minimum behind the unloading vehicle.
- Middle vehicle passed with 9.10 m minimum, 15.43 m minimum behind the unloading vehicle.

## Reprisal

The authored combat mission ran with native AI, objectives and hostile fire. The test did not require all carriers to survive or to unload. A start can end in destruction. Delays count periods with a walker over 12 m away and under 1.3 m of displacement between progress resets, excluding several combat or shelter states. Resuming movement or ending a tracked state does not guarantee arrival. Projected gaps flag potential traffic problems, not confirmed physical collisions. The live battle varies on every launch.

- TIGHT 0.0s 236 behind 179 gap=0.5 loading=False speed=0.9/1.8
- TRAFFIC 425 samples, pairs 1651 min=0.53, unloading pairs 165 min=6.35 closePairs=1
- WALK 41455 member samples, delayed8=4, delayed22=1, movedOrEnded=4, max=28s
- Routing events: 0 member blocks, 0 blocked routes, 0 regroup timeouts, 0 boarding timeouts.
- Advancing pairs sampled each second: 639, infantry ahead: 628, centers under 5 m apart: 2.
- Observed 56 carriers; 47 starts, 45 completed (42 distinct), 9 reboards, 1 repeat starts within 10s after 510.0 simulation seconds.

The one flagged close pair was already present at the first sample, before unloading. Among 165 pairs observed while an exit was reserved or a carrier was unloading, the smallest estimated clearance was 6.35 m. Four delays crossed eight seconds. One crossed 22 seconds at an earthwork and reached 28 seconds. A subsequent sample showed that soldier moving again. A repeated deployment and two very close infantry/vehicle centre samples deserve follow-up. Neither a timeout count nor a carrier arrival is proof of perfect pathfinding.

## Test setup and remaining coverage

- The controlled checks ran with Blueprinter 2.2.0 and the .nobp pack. The full Reprisal replay ran in the parallel runtime with the standalone visual bundle and the same DLL. All tests are offline. There was no networked client or direct inspection of piloted handling.
- The archive includes the dedicated mission counters. The standard command map fixture prints a generic pass line. The isolated copies also emitted the BepInEx Unity log writer warning. Test-specific files and normal plugin logs were still written. Use the per-case files in Tests to assess results. A delayed or failed case must be judged separately from that generic message.
- In an isolated test copy, the ground transport test entry point uses --infantry-ground-transport with the existing offline host harness. Add --infantry-walkers030 for the courses, --infantry-return030 for pickup, or --infantry-column030 for the column. Add --infantry-middle030 to put the unload in the middle.
- For transfers use --infantry-airfield030 and optionally --infantry-both030 for sides or --infantry-all030 for all. Add --infantry-grade030 for the alternative aircraft orientation. The full mission observer uses --infantry-reprisal413 with the Reprisal mission. No proprietary game data or user mission files are distributed.
- On the first slope trials, the largest measured foot offset was 1.45 m. Across the final 24 round trips the maximum was 0.06 m. The 8 all-exits trials selected the ramp, with both individual sides exercised in the 8 side-door trials.
- The paths rely on bounded local searches. A permanent obstruction can still require a new order. A long queue, rough ground, a freshly destroyed hull or combat losses may delay or prevent a return. Further checks should cover co-op, several squads sharing all exits at once, an actively piloted moving aircraft, a blocked rear lane with an accessible side entrance, vehicle loss during pickup, and denser city intersections.
