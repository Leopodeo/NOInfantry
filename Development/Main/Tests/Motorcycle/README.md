# Motorbike squads

Choose the full Motorbike Assault Squad or the four-person Motorbike Assault Team and deploy without an additional carrier. Each soldier rides the native motorcycle assigned to that member. Mounting or dismounting changes the squad's movement mode. The controlled rider steers their own motorcycle while the other members follow the squad's existing order.

| Input | Action |
| --- | --- |
| E near your bike, or hold X on a controller | Mount. Use Alt + E or hold A + X to prioritize your bike over a nearby transport or field weapon. |
| R, tap X or look down and click the starter key | Start the engine or cut ignition at rest. The key turns in the instrument panel. |
| W / S or left stick | Accelerate or brake. Continue holding back after stopping to reverse. |
| A / D or left stick | Steer while moving. |
| Space or right trigger | Brake without reversing. |
| Mouse or right stick | Look around independently of steering. |
| Hold RMB or left trigger | Recenter the view. |
| E or hold X at rest | Park and dismount. Step back to your parked motorcycle to remount. |
| Hold MMB or left bumper | Brake and open rider orders. Choose move, follow, hold or hold fire and release to send. RMB or B cancels. |
| G, H, T | Use the existing follow toggle, hold or point order. |
| Tab, F9 | Use the existing squad roster or release the unit to AI. |

The tactical map and rider order wheel hold the brakes while open. The lower-right display shows speed, gear, engine state and the motorcycle’s actual heading while you look around. Compact mode hides the extra display. The physical speedometer and starter remain on the handlebars.

The rider's ignition, controls and movement run under the existing soldier assignment on the host. A motorcycle pose adds seven bytes to the regular soldier pose only while mounted. A normal foot or emplacement pose keeps its existing format. When a remote rider takes control on foot or parks, the host sends that player the position and heading of the parked motorcycle. Releasing the squad returns riding decisions to native AI.

Use the native engine recordings or drop a short PCM WAV or Vorbis OGG named BikeKey and BikeStarter into BepInEx/config/VCS/Audio. Press Ctrl + Shift + F5 to refresh local sound overrides.

## Try the training mission

Open **VCS Motor Pool** and leave Ibis One parked. Trail Four is the four-person motorcycle team 28 m south of Atlas Carrier at the end of the vehicle row. Select it on the tactical map and press F8. Existing player missions are preserved by the normal installer. If an earlier copy is already installed, use the updated mission supplied with the expansion.

## Private checks

The host uses a test-only [startup guard](../Bootstrap/README.md) to prevent a menu selection during unattended launch.

From the VCS project directory, stage the intended build in `Build/Expansion` and close Nuclear Option. Use PowerShell 7 with Blueprinter and the NO Agentic Framework installed.

```powershell
./Tests/Bootstrap/Build.ps1
./Tests/Motorcycle/Build.ps1
no-agentic run ./Tests/Motorcycle/RiderSolo.scenario.jsonc --realtime --resolution 1280x720 --no-activate --digest --game-arg -noaudio
no-agentic run ./Tests/Motorcycle/RiderPeers.scenario.jsonc --realtime --resolution 1280x720 --no-activate --digest --game-arg -noaudio
```

The solo fixture loads the actual Motor Pool training file, uses the four-person team and captures the starter and moving view. The two-peer fixture uses the six-person squad, a rendered host and a headless client. Both scenarios test the first ride, braking, ignition shutoff at rest and refusal at speed. They then dismount, restart, reverse, end and resume follow, park from idle and return the team to AI for a long journey. The solo fixture also aims at the physical switch to check the interaction prompt. The multiplayer fixture checks ownership, mounted poses and both dismount reports. It then hands the team back, moves only the unleased client’s parked model 75 m away, and verifies that taking control again restores the original position and heading from the host.

The probe drives the real order and movement paths with scripted inputs. Check `mods.leo.vcs.riderprobe` and the screenshots for each run. These fixtures do not exercise physical keyboard, controller or mouse input, audio balance, a full network reconnect, public servers or two physical machines. Keep the probe and its Blueprinter test folder out of the player package.
