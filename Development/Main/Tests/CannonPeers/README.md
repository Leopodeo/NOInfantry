# Atlas multiplayer controls

The private loopback uses two parked Ibis aircraft at Sandrift and one existing eight-person gun team. The host renders the game. The second player runs headless. Both load the same `Build/Expansion` pair, Blueprinter and the local probe. The scenario requests 100 ms simulated latency and 1% packet loss.

Run in PowerShell 7 from the VCS folder after staging the pair.

```powershell
& ./Tests/CannonPeers/Build.ps1
no-agentic lint ./Tests/CannonPeers/CannonNet.scenario.jsonc
no-agentic run ./Tests/CannonPeers/CannonNet.scenario.jsonc --realtime --resolution 1280x720 --no-activate --game-arg -noaudio --digest
```

The host holds the team once at startup. The remote player uses ordinary take and release requests. A probe supplies device input to the headless player's `VcsLink.Tick` call. The game serializes each sample, authenticates the assignment and runs the crew and weapon simulation on the host. A competing host takeover is expected to fail.

The client must run in Unity batch mode with a null graphics device. The test records the game's headless flag separately. It requires a non-server gunner replica and a matching assignment snapshot. The host independently verifies the authenticated remote player and actual member and cannon simulation calls.

The client can create a driver for the replicated pose through `VcsMotor.Present`, including in a headless session. The probe records that presentation separately and checks that the client never executes `VcsMotor.Step` or `VcsCannon.Tick`, activates a local gun or emits an authoritative projectile. On release both peers must clear the driver.

The probe compares replicated helper identities and the number at work against the received crew bytes. Before reloading, the client tries an out-of-order handle, a previous cycle number and a fresh trigger pull after the native cooldown. Each refusal requires observed input on the host. For every valid stroke, the client waits for a replicated partial movement before sending its endpoint, then waits for the next handle. Both `mid` and `stages` reach 63 after the five manual strokes and the automatic ejection have all been observed.

The host counts native shell spawns from this team's vehicle. The remote observer reads gun inventory and shot counts from its assignment snapshots. The last confirmed client count is retained for comparison after release, and the host reads the actual inventory again. The test checks the original team, owner, helper assignment cleanup and both parked aircraft. See the [rendered control test](../Cannon/README.md) for screen-space dragging and visible model checks.
