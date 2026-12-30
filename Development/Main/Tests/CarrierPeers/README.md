# Private APC multiplayer checks

Both scenarios use the same local NO Agentic mission, rendered host and headless client with 100 ms of added latency and 1% packet loss. Keep the probe and its Blueprinter folder out of the player package.

| Scenario | Coverage |
| --- | --- |
| `CarrierPeers.scenario.jsonc` | 98 steps covering deployment, permissions, exit settings, driving, ramp operation, interlocks, AI dismount and handback |
| `CarrierPickup.scenario.jsonc` | All 98 original steps followed by 55 more covering a second remote driver assignment, return to pickup range, pickup, resealing and final handback |

Use PowerShell 7 from the VCS project directory with the intended core and add-on already staged in `Build/Expansion`. Build the private probe once for that candidate. With the game closed, choose one scenario and let the framework handle both peers.

```powershell
./Tests/CarrierPeers/Build.ps1
$scenario = './Tests/CarrierPeers/CarrierPickup.scenario.jsonc'
no-agentic lint $scenario
no-agentic run $scenario --realtime --resolution 1280x720 --no-activate --digest --game-arg -noaudio
```

The client buys an AFV8 APC with six AI riflemen through the normal deployment writer. The headless probe supplies pedal samples and presses the logical console switches, including the read-only instrument sampling that normally runs during repaint. The host checks refusal cases against the authenticated station. Successful actions go through the client, the network and the native boarding and dismount controllers.

The APC resumes native AI control between leases. In the longer check the original buyer takes the same APC on a fresh station token. If the vehicle has driven away, the client uses the normal steering, accelerator and brake inputs to return. Both peers must see the vehicle stop within the native pickup radius before a pickup can be requested. Compare `furthest`, `distance` and `callRange` in the probe telemetry to see where the APC went and where it stopped.

The host rejects a vehicle ID submitted as a squad. The client selects **SYSTEMS** and **PICKUP**, finds the original squad by its persistent ID and presses **BOARD** then **CONFIRM**. The first press must arm the selected squad locally. Only the second may send a request. The host must accept exactly one pickup and observe all six soldiers reaching the final boarding phase. Both peers must see boarding, a fully open ramp, the same six survivors aboard and a closed hatch. The client then rechecks the manifest, relinquishes the driver seat and the host retries an unauthorized takeover.

For diagnosis, inspect both peers' `mods.leo.vcs.carrierpeers` telemetry. The first leg ends at `pass`. The return leg ends at `pickupPass`. Compare `teamId`, `vehicleId`, `boardBusy`, `boarding`, `rampSeen` and `resealed` across peers. The host alone records the exact `inside` count because network snapshots can skip the last intermediate boarding pose. These fixtures do not evaluate pointer hit testing, camera presentation, Steam matchmaking or physically separate PCs.
