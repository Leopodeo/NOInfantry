# Private AFV8 transit check

`Transit.scenario.jsonc` pairs a rendered driver host with a rendered infantry client on `../MP/PeerMotion.mission.json`. Both peers use the same staged candidate with 100 ms of added latency and 1% packet loss. Keep this probe and its Blueprinter folder out of the player package.

Build the fixture with PowerShell 7 from the VCS project directory. Close the game before running the scenario.

```powershell
./Tests/Transit/Build.ps1
$scenario = './Tests/Transit/Transit.scenario.jsonc'
no-agentic lint $scenario
no-agentic run $scenario --realtime --resolution 1280x720 --no-activate --digest --game-arg -noaudio
```

The host buys the loaded AFV8 IFV, takes its driver station and unloads the initial AI squad through the rear ramp. The fixture assigns that dismounted team to the guest once. Each ride then requires a passenger request in Transport and fresh host consent. The client controls the same rifleman through both rides. The driver brakes after the motion sample and stays at the wheel for the transfer.

Driver input goes through the normal station controls. Passenger input enters before the normal client transmitter. The fixture supplies the two F edges for standing and sitting, walking axes and look direction, and invokes the ordinary passenger dismount action. The return approach stays with native pathfinding until the rifleman is close to the sill. The fixture neither moves actors directly nor substitutes a camera. The minimized test allows menu input without window focus.

## Reviewing the ride

The client saves PNG frames and matching JSON samples in its run’s shots folder. Review `Transit-01-Moving` for the seated ride, `Transit-02-Aisle` for the walk forward, and `Transit-03-Ramp` for the exit looking aft. Their combined `shots` value is 7. Both sides report `mods.leo.vcs.transitproof`.

- Compare `teamId`, `vehicleId` and `link` across peers. The host checks both transfers against its driver’s authorization. The initial scripted squad handoff is setup for this test.
- `trace`, `reason`, `mode`, `phases` and `hatch` identify a stalled step. `x`, `y` and `z` are metres relative to the rear sill. Positive z points into the cabin.
- `steps` counts legs with successive intermediate positions. `alignment` records agreement between the synchronized feet and the actual soldier, plus the client’s first-person eye. Both use a mask of 1 for the aisle, 2 for the exit and 4 for the return. All three are required.
- The host records `early` when the controlled rifleman reaches the ground ahead of another squad member. Both peers require six living, separated soldiers with active hitboxes on the ground, then a manual return while others are still boarding. The host checks both native six-person boarding completions in `allSeated`. Replicas may skip the last intermediate phase.
- `minSpacing` includes brief crossings. The overlap check rejects sustained contact outside the ramp and excludes concealed seated models. The fixture samples local alignment on each peer under simulated lag. It does not compare positions at a common wall-clock instant.
