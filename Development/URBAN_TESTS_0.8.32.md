# NO Infantry 0.8.32 · Urban gameplay test record

20 December 2026 · Nuclear Option 0.35 · offline game hosts

The ten final runs used one DLL. Its SHA-256 is `cb50ad75ebb8671c75064284d79ffcbddcfc984aeb32edab4568fb0668d49bb3`. Each host started the game, ran its scenario, wrote a result and exited with code 0. The scoped records live in the source archive under `Evidence/`. The application used the previous release's recordings and models.

## Reproduction and changes

- Before the cross-squad change, four of five paired courses brought feet closer than 0.39 m. In one course the recorded distance rounded to 0.000 m. On the final DLL all 80 characters finished. The minimum recorded gap between groups was 0.550 m and the minimum within a group was 0.435 m. See `street032-before.txt` and `street032.txt`.
- One intermediate build left three of eight at a final doorway. The people who had already reached the formation were blocking the opening. The front walkers can now make room. The final doorway finished 8/8 in 26.1 simulation seconds.
- An intermediate Maris run lost a mixed cover assignment. The idle shelter search could begin while an active reaction owned the feet. A separate trace also showed two members starting inside the test props. Idle checks now respect an active assignment. The box overlap correction takes small outward steps. Five soldiers entered the building and three stayed clear of the solids outside in the final run.
- A cleared native target could reach the solver during the next update. The new guard skips that invalid infantry shot. No shot parameters or guidance features changed.
- Older checks used a retired native map call and incomplete fixture headquarters. The map checks now acquire the 0.35 icon and the scenarios use game faction data.

## Final checks

| Record | Observed result |
| --- | --- |
| walker-checks.txt | All 20 eight-person courses finished. Parked, crossing and destroyed vehicles, blocked routes later reopened, curbs, slopes, alleys and narrow doors produced no recorded jumps or wall penetrations. |
| street032.txt | Both eight-person squads finished each of the five layouts. No recorded pair overlaps, wall penetrations or oversized steps. |
| house032.txt | Entry took 116 sampled steps and exit took 111. Maximum displacement was 0.042 m on each crossing. A temporarily blocked wall kept the move order. Reopening it resumed movement. A mid-entry order reversed entry. Both directions passed the packet round trip. |
| urban716.txt | Stock city occupation, F7 status, exclusive reservation, indoor damage factor, window operation, Hold Fire, safe exit and destruction passed. Nearby factories and depots stayed excluded. |
| maris037.txt | The stock residential building and high-rise accepted occupants. Camera tracking, native badge scaling, embarked map visibility, hatch movement, restored map icon, outdoor survivors and release of the building after casualties passed. |
| city044.txt | A manual waypoint survived shelter and resumed. HOLD stopped the restored route. The solver handled a missing target. Native audio fallback, an obstructed route, automatic APC dismount and command rejection checks passed. |
| cover041.txt | Four separate cover reservations with a rotated obstacle in the scene. The host observed the lowered stance, lean state and release on a manual order. |
| lookout040.txt | Loaded rigs showed separate headings, a changing standing/crouched mix, binocular use and release on a casualty or movement order. An obstruction redirected the view and a neighbour invalidated the prone footprint. |
| ground-battle.txt | All 51 passengers boarded their original seven ground vehicles. No recorded jump on the return trips. |
| path-observer.txt | All eight rear-ramp cases passed. Ibis and Tarantula each unloaded and recovered infantry on flat ground, natural terrain, mountainside and helipad. Zero recorded jumps and zero unsupported samples. |

## Boundaries of these results

- The scenarios run in the actual game with scripted orders, controlled props and stock terrain. They exclude a live multiplayer client, unscripted mission play and comprehensive manual inspection of every animation. The pose checks include geometry tests and game state. They cannot rule out every garment or hand clipping issue. The lookout image uses the rig inspection camera with the fixture floor hidden.
- A paired street test samples member positions each fixed step, checks for neighbours closer than 0.39 m, checks the chest against the test walls and flags horizontal steps over 9.2 m/s times the step duration plus 0.045 m. Its completion condition requires all members within 8 m of their respective destinations with no outstanding catch-up or route for 1.5 s. These measurements do not certify every building or crowd layout.
- The city shells have no navigable room layouts. Entrances use checked parts of a façade. A completely obstructed frontage keeps its occupants and retries. The aircraft and APC regressions exercise normal transfers, not every combination of building, moving carrier and simultaneous pickup.
- The isolated Blueprinter 2.2.0 host used the shipping .nobp file. The second host used the same asset bytes through the legacy bundle loader. Both ran with audio output disabled. The logs show the BepInEx Unity log writer startup error and the earlier visual pack's 0.34.2 target warning on Blueprinter. The separate player and BepInEx logs were captured, the pack loaded, and neither log set showed an exception in the final ten runs. The offline game also logged its existing mission-folder and Steam connection warnings.
- The existing escort, empty-rope and factory-roof work remains on the tracker. Use the same mod build for everyone in a multiplayer session.

## Developer reproduction

Use an isolated game copy with the opt-in self-test gate and an empty two-faction fixture. The tests launch temporary missions and can exit the game. The exact host flags are in `Evidence/results.txt`. The two host modes are recorded as `nobp` for the packaged Blueprinter file and `bundle` for the legacy loader. See [the build guide](REBUILD_0.8.32.md).
