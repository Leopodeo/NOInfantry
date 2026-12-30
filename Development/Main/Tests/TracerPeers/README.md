# SPAAG tracer replication

The private mission provides one AeroSentry (SPAAG1) and two parked Ibis aircraft. The host claims the gunner seat, shoots into a clear patch of sky and releases it. The client then claims the same seat, fires and releases it. Both sessions use 100 ms of added latency and 1% packet loss.

The probe uses normal VCS assignment and handback calls. It supplies steady aiming and a timed trigger at the gunner input boundary. It observes the game's firing mask, `Gun.SpawnBullet`, `BulletSim.AddBullet`, the initial native trajectory step, and enabled native tracer renderers. Only the server may run authoritative trajectories. The client must be in visual-only mode during both bursts. The probe checks one ammunition debit per actual host trigger cycle, a quiet trigger and mask after each burst, and preservation of the aircraft and original vehicle owner.

The game sends a firing state for automatic guns, so the two frame clocks can produce different counts of visual rounds. Only the host's shot count is authoritative. The probe never synthesizes weapon messages, bullets, tracers or damage.

| Profile | Observable behavior |
| --- | --- |
| TracerMP | Two rendered game processes. The client records **01-ClientObserves** from a one-frame side view while the host fires and **02-ClientGunner** through its own gunner camera. The observer changes only the test camera's render matrix for that frame. |
| TracerNet | Rendered host and headless client. Checks client requests for native tracers and visual-only trajectories in both roles. There is no client image on the null graphics device. |

With the intended VCS and NOInfantry pair staged in Build/Expansion, run the private probe build, then select the profile appropriate for available memory.

```powershell
./Tests/TracerPeers/Build.ps1
no-agentic run ./Tests/TracerPeers/TracerMP.scenario.jsonc --realtime --no-activate --game-arg -noaudio --digest
no-agentic run ./Tests/TracerPeers/TracerNet.scenario.jsonc --realtime --resolution 960x540 --no-activate --game-arg -noaudio --digest
```

These scenarios cover the gunfire path and game authority. They do not measure sound quality, remote impact placement, the exact number of visible pixels or internet latency. See the [release record](../../TESTS.md) for completed runs.
