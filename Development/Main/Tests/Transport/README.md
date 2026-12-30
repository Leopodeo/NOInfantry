# Private transport checks

## Passenger drop checks

Build the private probe with PowerShell 7 and `./Tests/Transport/Build.ps1 -Jump` after staging the two DLLs in Build/Expansion. Use the installed NO Agentic Framework on an idle machine with no other game running. Use the same clean profiles as the scenarios. Do not copy the probe into the live game.

| Scenario | Objective |
|---|---|
| Jump | Retask an AI Ibis carrying ten paratroopers for a straight drop. Check one accepted order, real chutes, a continuous player assignment and ten surviving soldiers on the ground. |
| JumpGuided | Repeat at altitude with a guided destination. Check the actual landing mark in the flight, an extended glide, the original soldier and all ten survivors. |
| JumpPeers | Two rendered local peers, simulated 100 ms delay and 1% packet loss. Only the client claims the manifest and orders a straight drop. Verify the server assignment, the client view, chute counts and touchdown on both. |

These cases call the passenger command directly. They do not simulate mouse clicks, kit equipping or stick movements. The first two were run before the private peer observer was added. The observer only runs for test steps 10 and higher. Read the packaged ledger for outcomes.

## Player controls

| Context | Input | Action |
|---|---|---|
| Infantry on foot | Hold middle mouse and select Transport, or press U | See the nearest available ground and air carriers, remaining seats, distance and crew type. |
| Transport desk | Up and Down, wheel or pointer | Choose an option. Enter or left click selects it. R refreshes availability. |
| Purchase page | Left and Right or the selector arrows | Change transport type, vehicle and factory loadout. Review the price and confirm separately. |
| Pickup in progress | U | Track the actual vehicle and the pickup separately, or cancel the request. Confirm cancellation a second time. |
| MEDEVAC on the way | U | Track the helicopter and pickup site, then open the tactical map. Use the medical wheel option to cancel. |
| Any desk | Backspace, right click, Esc or U | Backspace and right click go back. Esc and U close the desk. Closing does not cancel an assignment. |
| Human pilot or driver | Alt+Y or Alt+N | Accept or decline the prompt. Alt+Z also accepts on a German layout. Alt+N withdraws a still-pending or active pickup before boarding starts. The transport remains under crew control. |
| Passenger joining a friendly aircraft | Select its icon on the map, use [ and ] to choose a squad, then F8 | An available team on another player's aircraft needs pilot approval. F9 cancels an outstanding request or releases control. |
| Infantry aboard | U | Open passenger controls or view the current request. |
| Infantry aboard | T over the map | Order an AI drop-off or send a proposed drop-off to a player crew. |
| Helicopter passenger | E or Shift+E | Request a landing or fast rope. Press E again after the exit is ready. Backspace cancels a prepared stop. On a parked AI carrying another player's squad, E prepares a ground exit for your own team only. |
| Ground passenger | E | Ask the AI driver to stop, then press E again when ready. With a player driver, wait for a safe stop before pressing E. |

The cyan marker follows the vehicle. The arrow beside its bearing points relative to your view, or north-up while the map is open. The gold diamond marks the pickup. The U desk identifies your squad with a white dot on a north-up locator, separately lists the bearing and range to the vehicle and pickup, and reports ground speed, heading, movement and the remaining distance. In flight, the desk also reports height above ground. ETA is an estimate based on closing speed. It disappears when the vehicle stops, turns away or arrives.

An accepted pickup automatically starts the native boarding sequence once the vehicle stops nearby. Keep the squad near the pickup. A purchase reserves your personal funds for four seconds before a vehicle spawns. Press U, choose Cancel for refund, then confirm. The host can also return the funds during preparation if the vehicle is unused. A late refund request leaves a dispatched pickup active. Cancelling after dispatch ends the assignment and leaves the paid vehicle in the mission. If a player takes over a spawned vehicle, the crew keeps control and the vehicle stays paid for. Available ground packages use the faction's actual permitted chassis variants. Aircraft loadouts exclude cargo, infantry and nuclear weapons.

## Running a check

Run in a private NO Agentic workspace with a matching standalone NOInfantry.dll and candidate VCSInfantry.dll in Build/Expansion. The probe, its Blueprinter test dependency and the authored missions belong only to these isolated profiles.

```powershell
pwsh -File ./Tests/Transport/Build.ps1 -CheckOnly
pwsh -File ./Tests/Transport/Build.ps1
$scenario = (Resolve-Path ./Tests/Transport/Shared.scenario.jsonc).Path
no-agentic lint $scenario
no-agentic run $scenario --realtime --resolution 1280x720 --no-activate --digest --game-arg -noaudio
```

### Passenger-directed paradrops

Build the separate jump probe once for both single-player fixtures. The existing transport profile continues to use the ordinary build command above.

```powershell
./Tests/Transport/Build.ps1 -Jump -CheckOnly
./Tests/Transport/Build.ps1 -Jump
$scenario = './Tests/Transport/Jump.scenario.jsonc'
no-agentic lint $scenario
no-agentic run $scenario --realtime --resolution 1280x720 --no-activate --digest --game-arg -noaudio
```

Run `JumpGuided.scenario.jsonc` with the same probe for the longer guided descent. Both scenarios have a five-minute limit. The player's aircraft starts parked at Sandrift. A separate AI Ibis starts in flight with a real ten-person paratrooper squad and a ground-delivery assignment. The passenger claims the cargo through the manifest and calls `VcsJourney.OrderJump` once. The test selects a clear point on real terrain and leaves route computation, release and canopy control to the game.

Inspect `mods.leo.vcs.jumpproof` for the order receipt, aircraft progress, release height and range, actual jump mode, observed open parachutes, leader's canopy descent, landing distance and retained infantry assignment. Mode 0 is straight and mode 2 is guided HAHO. The player must retain the original leader and assignment through two seconds of ground control with all ten soldiers accounted for. The four screenshots show the cabin, approach, canopy and ground. The probe invokes the normal passenger order writer directly and does not exercise pointer selection on the tactical map.

### Scenario inventory

The checks below are test definitions. A run counts as a pass only when its framework verdict and final assertions confirm it. See the run folder for the story, logs, screenshots and recorded values.

| Scenario | What it exercises |
|---|---|
| `Jump` | Redirect an airborne AI Ibis to a straight paradrop, verify all ten canopies and preserve the passenger assignment after touchdown. |
| `JumpGuided` | Repeat from higher altitude with an offset marker. Check the HAHO aim point, glide and landing distance. |
| Buttons | Actual framework keyboard presses for U, arrow selection, purchase review, backing out, refresh and confirmed cancellation. |
| Dispatch | Nearby AI APC dispatch, cancellation, repeat request, physical pickup, dismount and handback. Captures include the live HUD, status desk and moving vehicle. |
| Air | Nearby AI Ibis dispatch, landing, boarding, independent dismount and handback. |
| ReturnFlight | Prepare a passenger exit, cancel it after the AI's assignment check, then release the soldier. Verify the loaded AI helicopter flies the same team to a friendly base and unloads it. |
| MixedCabin | The native spawner creates an empty AI Ibis after both peers take their infantry, keeping the aircraft available during slow joins. The host requests nearest air transport. A client tries to board the Ibis held by a public squad, then boards after its release. The host reclaims the first team. Confirm that only the client sees, cancels and uses its parked exit. The other player cannot redirect the pilot or confirm the client’s exit. |
| MixedReturn | Repeat the two-squad setup, release one operator and wait through a return check. After both release, require an automatic flight and delivery of both original six-person teams at a friendly base. |
| DriveExam | Diagnostic only. Compares measured suspension and engine behavior of the pickup vehicle against two nearby APCs spawned at different elevations. |
| Purchase | Ground package, insufficient funds after review, restored allocation, real vehicle, repeated confirmation, boarding and dismount. |
| PurchaseAir | Same checks using a helicopter and a native airbase hangar. |
| Remote | Client-issued ground pickup through the host with real passenger boarding and dismount. Verify the client HUD track against the AFV6's motion, including a separate zero-velocity estimate from replicated positions. |
| Refund | Purchase, cancel in the four-second hold before spawn, replay the cancellation and the spent quote, then verify F9 refunds a second uncommitted reservation. |
| ClientBuy | Client purchase, reservation countdown, host dispatch, rejected late refund, intentional client cancellation, spent quote replay and personal allocation checks. |
| Convoy | Host drives the APC. The client controls a private team and checks a map order cannot override the driver. After consenting, the driver operates the ramp on both peers. Passenger deployment and auto-exit changes remain private. The driver accepts the passenger’s destination and retains their seat through dismount. |
| PublicConvoy | The same APC carries an unowned public squad. The client uses E immediately after consent. Require a successful order receipt, host driver rights, and both ramp animations. Reject cabin, map and squad overrides, including during F9 and reclaim. The passenger exits and the driver retains their station. |
| Shared | Host pilot and client infantry. Decline an initial fresh cargo request, accept a second one, reject a pilot attempt to take the passenger's soldier, accept a destination, deploy with the recovered cargo weapon, reboard, dismount independently and release to AI. |
| Window | Hold the guest at the last selection step after pilot approval. Cancel on the client and repeat until the host reservation expires. Confirm the same native team remains with the pilot, then join, release, reclaim and deploy. |
| LandingRace | The pilot deploys while the guest is still awaiting the onboard team. Resume selection during unloading and verify the original six soldiers, passenger control and AI handback. |
| Reverse | Client pilot and host infantry. Begin with an already materialized pilot-owned squad, transfer it with consent, check that the pilot cannot change the passenger's hold-fire order, deploy the selected squad through the native cargo panel command, reboard and exit as the passenger. |
| PilotZone | The client pilot assigns an airborne team its own landing zone and selects HAHO with a different aircraft destination. The host requests the fresh cargo. Both peers verify the pilot can decline, approve, keep both marks, then clear the team mark to use the aircraft destination. The pilot can still deploy the squad while its passenger retains command. |
| CabinLoss | Disable the parked test Ibis with both players aboard and an accepted passenger destination. Check ejection, cleanup, survival, continuity of soldier control, and release to the AI. |
| LateJoin | Host activates its rail and releases the team while the second game is loading. The test verifies the absence of other players and remote infantry peers at activation. A joining passenger observes the spent rail and recovered team, lets an offer expire, cancels another, accepts a grant, switches soldiers and deploys through the pilot’s native automatic insertion command. |

The two-peer profiles request 90 ms simulated latency and 1% packet loss. They use independent local connections and private missions. The minimized test harness bypasses the OS focus check only in the probe. Most scenarios call the same command methods as the menu and inspect their resulting network state. Buttons exercises key events. In the solo purchase tests the private host sets the player's allocation to zero after quoting and restores it before retrying. Convoy assigns the authored team to its current controller before pickup, simulating a private deployment. PublicConvoy leaves the authored team public and checks the E action's actual order receipt before automatic boarding can satisfy the test. Window and LandingRace suspend the guest's final manifest selection only. Both connections and the real host, cabin and cargo systems keep running. Remote reads the same carrier and track functions used by the HUD on its headless client. Its separate zero-velocity sample leaves the live rigidbody unchanged. None of these test-only setup changes belong in a release.

