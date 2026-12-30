# Native wing separation during a physics change

These two private Agentic Framework scenarios share a single airborne CI-22. Build only the disposable probe with `pwsh -File Tests/AeroHandoff/Build.ps1`. Its dependencies are BepInEx, Harmony and the game assemblies. It has no reference to either infantry DLL. The production scenario loads the current staged expansion separately.

## Why this test exists

In the affected game build, `AeroPart.MergeWithParent` calls Unity's deferred `Destroy` on a part's local Rigidbody and points the part at the aircraft body. If the wing breaks before the old component is removed, its children also break. The simple-physics path attempts a second Rigidbody on each affected GameObject. A failed component addition stores null in `UnitPart.rb` and the registered aerodynamics jobs continue reading the missing body.

The VCS guard records IDs only on a real handoff from a local body to the aircraft. It delays a split only when that same retiring body still occupies the part in the same frame. The native local break is replayed with the original velocity and relative position before the next frame's physics. It does not send damage or a second network request, change Unity component lifetime, or catch or disable aerodynamic job failures.

## Verification

1. Run `AeroBaseline.scenario.jsonc`. With the probe alone, require a merged body reference and the three original local bodies still present. Let Unity remove them before calling native Break. This proves the hazardous overlap and the normal control without deliberately corrupting the aircraft.
2. Run `AeroHandoff.scenario.jsonc`. With the staged candidate, issue a real wing break in the overlap frame. The parent must remain intact during the conflict. By the next Update, its detach event must have fired once and both it and its child must each have one new, independent Rigidbody. A separate branch must then break immediately, without delay.
3. Both scenarios require three completed native job updates and applications on the child and three applications on the control. Check the subsequent log for duplicate component errors and null references. The `parts`, `tree`, `phase` and `reason` fields identify fixture issues if the stock aircraft hierarchy changes.

The test invokes the local damage callback directly. It does not simulate a fuel fire, a multiplayer damage RPC, or the separate one-off map unload exception.
