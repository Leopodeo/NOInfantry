# Rifle movement and handling sound checks

The private probe selects a real infantry unit and samples what the player holds during a sequence of inputs. Use the same game and reference pair as the [build guide](../../BUILD.md).

| Scenario | What it observes |
| --- | --- |
| Stride | Idle alignment, walking carry, sprint transition and variation in the displayed weapon. |
| Handling | Raising the sight, contact with the shoulder, lowering the weapon, returning to the sling and the out, in and action phases of a reload. |
| Playback | The same sequence with sound enabled. This checks nonzero game audio output at the source for each of the seven event types. It cannot measure speaker volume or the quality of the mix. |

```powershell
./Tests/Stride/Build.ps1
no-agentic run ./Tests/Stride/Stride.scenario.jsonc --realtime --resolution 1600x900 --no-activate --game-arg -noaudio --digest
no-agentic run ./Tests/Stride/Handling.scenario.jsonc --realtime --resolution 1600x900 --no-activate --game-arg -noaudio --digest
no-agentic run ./Tests/Stride/Playback.scenario.jsonc --realtime --resolution 1600x900 --no-activate --sound --digest
```

The numerical motion check can also run separately with **Tests/Stride/Check-Motion.ps1**. The private test assembly is excluded from the player installation.
