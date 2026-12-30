# MSV defensive laser verification

These are private, local NO Agentic Framework fixtures. Production builds do not need either probe.

| Scenario | Build script | What it exercises |
| --- | --- | --- |
| Laser.scenario.jsonc | Build.ps1 | Local commander and gunner, native emitter and automatic-fire mask, normal stop and release under trigger, independent Spearhead protection beam |
| LaserMP.scenario.jsonc | Build-Net.ps1 | Host plus connected headless client, 100 ms latency and 1% packet loss, native emitter replay on both, control-stream interruption, timeout and replacement |

Both scripts resolve VCS/Build/Expansion and the installed game assemblies. Run them with PowerShell 7 before selecting the matching scenario in a clean framework profile. Use one scenario at a time with the game closed at launch. Use `Audit.ps1 -RunPath '<framework run folder>'` for the postflight log audit. A passing build alone is not an in-game result.

The local probe supplies G, V and pointer input to the VCS handlers and aims into clear sky. Its independent evidence includes actual Laser.Fire calls, rendered beam length, the native weapon mask, release of the command latch and restoration of the previous turret, safety and AI target. It also checks that the Spearhead's native protection device is absent from the manual list.

The network probe uses the same headless intent seam as Crew. Only the test client's outgoing VCS input samples are withheld during the timeout step. The game connection, server lease, replication mask and native peer replay remain live. A stale input stream is distinct from a network disconnect.

These checks do not claim a missile interception, damage against a moving target, hostile-team access, or compatibility with unrelated vehicle mods.
