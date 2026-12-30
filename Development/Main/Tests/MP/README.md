# Private multiplayer check

Run from the VCS project directory with PowerShell 7, NO Agentic Framework on the command path and the installed Blueprinter plugin. Build the player package first. Leave the game closed until the runner starts it.

```powershell
./Tests/MP/Build.ps1
no-agentic lint ./Tests/MP/Peers.scenario.jsonc
no-agentic run ./Tests/MP/Peers.scenario.jsonc --realtime --resolution 1280x720 --no-activate --digest --game-arg -noaudio
```

The test uses the runner's private UDP group, a rendered host and a headless client. The host simulates 100 ms delay and 1% packet loss on inbound traffic. The mission contains one friendly rifle squad and holds the formation steady to measure independent member movement.

The probe asks the normal control service to take the leader, attempts a conflicting takeover from the host, walks and fires upward, switches members, sends a waypoint followed by hold via NOInfantry, releases, then requests the squad from the host. It checks replica poses, control assignments, changes in the deployment owner, ammunition and the native server shot counter. The runner records both peers' observations.

Both players start in parked Ibis helicopters at Sandrift. The probe waits for each aircraft to stop before requesting control and checks that both are still parked after release. It calls the takeover service directly and substitutes scripted input samples. The aircraft guards stay enabled. To keep the framework's hardpoint reply small, the probe omits the optional mount lists for the Ibis without changing its saved loadout.

The test does not cover human input, map hit targets, rejection of airborne players, Steam matchmaking or two physical machines. Keep the Probe and Blueprinter test folders out of the player package.
