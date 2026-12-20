# NO Infantry 0.8.34 - Aircraft passenger hotfix

- Fixed duplicate low-detail infantry floating outside the Tarantula and Mercator. The game created display meshes of a standing ground formation at cargo attachment time. NO Infantry already supplied the animated passengers but suppressed the extra display meshes only on the Ibis.
- Applied the existing display filter to NO Infantry passenger mounts across aircraft. The filter leaves pre-existing objects and the passenger rigs alone. No cargo, loadout, balance, networking or configuration changes.

## Updating

Close Nuclear Option and replace NOInfantry.dll in the existing 0.8.33 folder. Keep the 0.8.31 visual pack and Audio directory. For a fresh install use the 0.8.34 playtester ZIP and follow README.md.

## In-game checks

Nuclear Option 0.35, isolated offline host. Using Blueprinter 2.2.0, loaded one six-person rifle squad on the Ibis and two on each larger transport, including an optional parachute load. Each squad produced 48 extra renderers. The numbers below count enabled copies, not people.

| Aircraft | 0.8.33 diagnostic | 0.8.34 |
| --- | ---: | ---: |
| Ibis | 0 | 0 |
| Tarantula | 96 | 0 |
| Mercator | 96 | 0 |

All 30 passenger rigs had an active renderer inside the measured cabin. No extra live squad spawned. In a separate direct-bundle Tarantula test the same DLL transferred all 15 fresh passenger objects to their deployed owners. All 30 fresh and recovered jumpers exited across six teams assigned to three destinations.

[Before](Evidence/cloneBase.txt) | [After](Evidence/cloneFix.txt) | [Release check](Evidence/releaseFix.txt)

These checks inspect game objects and renderer flags. No live multiplayer session or third-party helicopter was tested. The isolated installations still reported the BepInEx Unity log writer startup warning. Blueprinter still warns that the reused visual pack targets 0.34.2. It loaded successfully on 0.35.
