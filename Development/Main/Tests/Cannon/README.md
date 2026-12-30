# Off-centre pickup checks

Each pointer path is offset from the control, including the stationary click. The test rejects an initial point within 12 percent of the viewport height of the original grab point. The case still ejects automatically.

# Atlas 120 mm crew and controls

This private single-player scenario exercises the eight-person **CANNON120** team at Sandrift. The saved mission contains a parked Ibis and the native Atlas team. The probe holds Atlas, highlights it on the tactical map and follows the original gunner and his issued gun. It never credits ammunition, writes a weapon state or creates a replacement soldier.

Stage the candidate pair and supporting assets in `VCS/Build/Expansion`. With PowerShell 7 from the VCS folder and the NO Agentic Framework on the command path, run

```powershell
& ./Tests/Cannon/Build.ps1
no-agentic lint ./Tests/Cannon/Cannon.scenario.jsonc
no-agentic run ./Tests/Cannon/Cannon.scenario.jsonc --realtime --resolution 1600x900 --no-activate --game-arg -noaudio
```

The scenario needs rendered frames. F8, 3, left and right clicks, R and F9 come from the framework. For background operation the probe allows its keyboard focus check, aims away from the parked helicopter using synthetic mouse axes and trims optional mount descriptions from the framework hardpoint reply. In the loading view alone it feeds a projected pointer and left-button states to the same input reader over successive frames. The movement rate has a cap. A slow frame cannot compress an entire stroke into one sample.

The check deliberately tries a stationary click, backs out with RMB and waits beyond the ordinary nine-second cooldown before reopening. It measures the transforms of the moving parts and records partial progress on each drag. Two strokes pause at an intermediate position so the runner can capture the actual round and hands while the world keeps moving.

| State | Evidence |
| --- | --- |
| `emitted` | Server-side game shell spawns matching the team's actual vehicle and 120 mm shell definition |
| `shells`, `missiles` | Native carried shell count including any magazine reserved during reload, plus the separate missile count |
| `walkers`, `walked`, `peakCrew` | Original AI helpers observed moving across multiple frames, longest displacement in metres and peak helpers ready near the gun |
| `dragMask`, `movingMask` | 61 records the five manual strokes. 63 records motion across all six phases, including automatic ejection. |
| `pulls`, `peaks`, `turned`, `returned` | One pull per discharge. The handle must rotate more than five degrees, the visible cord and grip must reach 90% travel, and the mechanism must return to rest. |
| `photos`, `framePull`, `rigClear` | The in-frame framework capture requests write an Atlas-Pull PNG and JSON sample for each discharge. Release must clear the rig and its counter. |
| `retained`, `clear`, `restored` | The original team and command owner survived. Helper assignment cleared, native barrel visibility returned and the original aircraft camera resumed |

Use the framework verdict and captures to report actual results. This fixture covers a player shell reload on the standard team. Carrier transfer, remote observers, the airborne variant and missile firing require separate evidence.
