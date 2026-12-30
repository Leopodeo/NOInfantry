# Logistics console checks

These are private NO Agentic Framework scenarios. Build only the fixture against the matching core and expansion already staged in `Build/Expansion`. Keep this directory out of the player package.

From the VCS directory in PowerShell 7, with the game closed, choose one scenario.

```powershell
./Tests/Service/Build.ps1
$scenario = './Tests/Service/Service.scenario.jsonc'
# For two peers use './Tests/Service/ServicePeers.scenario.jsonc'
no-agentic lint $scenario
no-agentic run $scenario --realtime --resolution 1600x900 --no-activate --digest --game-arg -noaudio
```

| Scenario | What it exercises |
| --- | --- |
| Service | A rendered host uses the real projected physical keys. The probe checks the player HOLD interlock, the active equipment display and its labels, then captures Requests, Dispatched and Rearmed. |
| ServicePeers | The host owns the simulation while a remote driver controls the same truck. The framework adds 100 ms latency and 1% packet loss. A headless client invokes the real console switch handler and instrument sampling. The reported job list, dispatch, acknowledgment, driver release, supply consumption and ammo updates must cross the normal network path. |

Both fixtures start on the existing parked-aircraft missions. The host spawns a stock MSV Munitions truck and two friendly tanks beyond the fitted service radius. Following the native mission editor's procedure, the host sets one gun station on each to 65% with `WeaponStation.SetAmmoLevel`, then mirrors that fraction to remote clients with `Unit.RpcSetStationAmmoLevel`. The latter skips the host. The fixture checks the gun and inventory counts before calling the native rearm request. Both peers must see both ammunition deficits and both HQ entries before dispatch. The fixture refuses to begin inside an unrelated supply zone. It never writes a destination, driver intent, request-list contents, stock, replacement ammunition or service result.

The driver opens SYSTEMS and the SERVICE mission page, changes range and previews a dispatch. Selecting another request must cancel confirmation. A second preview and confirmation on the original tank must put the native driver in charge and issue a route attributed to the authorized player. The truck must move over four metres and enter service range. A pass requires the truck's own rearm callback for the selected tank, a full gun station, reduced supply stock and removal of the completed job from both HQ and the driver's page. Release must retain the original vehicle owner and parked aircraft.

The probe substitutes pointer input and focus only in the expansion's input readers. It lets the headless driver keep the logical page open between packets. The rendered fixture also hides the profiling overlay temporarily. No vehicle physics, queue, routing, permission or service calls are patched.

These scenarios target ammunition delivery. They do not establish aircraft refueling, building repairs or service by other vehicle variants. Inspect the screenshots and game logs after a run. Creating this source does not establish a pass.
