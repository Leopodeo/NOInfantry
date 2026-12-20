# NO Infantry 0.8.32
## Streets and buildings

20 December 2026 · Nuclear Option 0.35

### Moving through town

- Soldiers account for people in nearby squads as they pass each other, share a doorway or cross a street. The game checks nearby feet in small sections of the map.
- A soldier at the front of a stopped formation can step farther into open space when their position blocks the people behind them.
- Walkers can ease free when a small, upright box appears over them. They move toward its nearest face. The normal route checks still apply to walls, vehicles and wrecks.
- Nearby walls and parked objects can block one approach while leaving another open. Squads check the actual ground connection to the building.
- A squad using outdoor cover keeps its assignment when the idle building search runs. Members can split between a building and nearby cover.

### Entering and leaving buildings

- Members approach separate places outside a façade and walk across the threshold into their assigned positions. A late member can stay outside. Only actual occupants get indoor protection.
- A move order during entry turns the arriving members back. When already indoors, they check the exit, look for a usable opening along the same wall and wait if it is blocked. The order resumes when the exit clears.
- The squad retains the building reservation during the crossing. Losing the last indoor occupant releases it without moving outdoor survivors.
- Ground vehicles and aircraft wait for occupants to come out before boarding. Aircraft check seats and pickup conditions again.
- F7 displays approach progress, entry, indoor and outdoor counts, blocked exits and departures. Fixed stale map visibility after an embarked unit's native icon was recreated.

### Posture and animation

- Idle soldiers look away from nearby walls. They use the existing standing, crouching and binocular animations.
- Cover positions follow the surface of rotated objects. Leaning bends the upper body while the feet stay planted. A new move order releases the old pose.
- Going prone requires room along the body and ground support at the middle and end of the pose. Nearby soldiers can keep someone crouched instead.

### Compatibility

- Guarded a game 0.35 crash when an infantry target disappears during a native update.
- Uses the 0.8.31 visual pack and 82 audio clips. The complete playtester ZIP includes them. No settings reset is required.
- Existing city scenery uses simulated indoor positions behind a façade. There is no room-by-room navigation. Use matching versions for multiplayer.

[Recorded checks and limitations](URBAN_TESTS_0.8.32.md) · [Editable roadmap](ROADMAP_EDITOR.html)
