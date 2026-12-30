# Private deployment checks

Use the staged candidate in `VCS/Build/Expansion`. Run `VCS/Tests/Deployment/Build.ps1` to prepare a private Blueprinter copy and the shared probe. Keep these out of the installation.

## Single player

`Deployment.scenario.jsonc` uses the parked aircraft in the Tube mission. The fixture opens the native tactical map. The framework presses I, T and Space to add an MRAP carrying a rifle squad, then Down Arrow and Space to add an AT section on foot. Return submits the formation.

The probe checks both new native squad identities, living members, command ownership, the carrier's player assignment, the deployment charge and the passenger relationship. The camera check requires a live local cabin with the other five troops present. F9 returns to the parked aircraft. The fixture maximizes the map again, then Page Down selects the second element and F8 takes its leader. A second F9 must restore aircraft controls with the first squad still loaded.

The scenario records the deployment panel, passenger interior and formation map. The test-only focus adaptation lets minimized synthetic key presses reach the deployment controls, view and input sampler. The stock permission, placement, cost, mission and map checks remain active.

## Private multiplayer loopback

`DeploymentPeers.scenario.jsonc` uses the MP test mission and a headless client with 100 ms of added latency and 1% packet loss. Because the client has no menu, the probe supplies its two menu selections and site, then invokes the ordinary client submission method. It requests a hostile airbase first to exercise host rejection. A second request uses the nearest valid friendly base.

Both peers must observe the purchased squads, including the rifle section inside the MRAP. The host verifies the resolved caller and the vehicle reservation. The headless client requests the passenger directly. The host attempts to take the squad while occupied and after release. Both attempts must be denied. The run records whether player platform IDs are distinct, shared or unassigned, without logging those IDs.

This tests loopback authority and replication. It does not establish interoperability across separate computers or graphical operation of the client menu. Use the actual framework run logs to determine which checks passed.

## Optional mixed formation

`FormationPeers.scenario.jsonc` uses the same mission with two rendered peers, 100 ms of added latency and 1% packet loss. The client buys an AFV8 APC with six riflemen, plus an AT team of four on foot. It briefly takes a passenger, checks the other five occupants and returns to the parked Ibis camera. The two shorter scenarios retain their existing MRAP setup.

The client calls the normal `SendFormation` entry used by **Ctrl+H**, **Ctrl+O** and **Ctrl+T**. The fixture supplies the command and an open terrain mark directly. It does not inject keys or click the map. The server verifies the sender, the original passenger and carrier IDs, and both accepted orders. It checks the AI driver's native command and the separation between the vehicle destination and the infantry waypoint. Both peers must see the dismounted squad's route, actual movement of both elements and a final halt.

To check authority, the host reuses the first valid hold payload under its own player identity and a fresh request ID. The normal host dispatcher must reject both targets without changing either route. The client must retain its aircraft view and the purchased units. The host checks the native vehicle hold flag and final physical stop. Both peers record the gains toward the mark as `hullGain` and `footGain`.

From the VCS project directory, after staging the intended candidate, use PowerShell 7 with the game closed.

```powershell
./Tests/Deployment/Build.ps1
no-agentic lint ./Tests/Deployment/FormationPeers.scenario.jsonc
no-agentic run ./Tests/Deployment/FormationPeers.scenario.jsonc --realtime --resolution 1280x720 --no-activate --digest --game-arg -noaudio
```

## Lower-memory formation test

**FormationNet.scenario.jsonc** runs a rendered host and a headless client with the same 100 ms delay and 1% packet loss. Use this version for the replication, order authorization, route and halt checks on machines with limited memory. It cannot verify the headless player's rendered view.

```powershell
no-agentic run ./Tests/Deployment/FormationNet.scenario.jsonc --realtime --resolution 960x540 --no-activate --game-arg -noaudio --digest
```
