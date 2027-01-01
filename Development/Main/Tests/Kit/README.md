# Equipment and on-foot display checks

Use a private NO Agentic profile with the chosen add-on and core staged in **Build/Expansion**.

```powershell
./Tests/Kit/Build.ps1
no-agentic run ./Tests/Kit/Kit.scenario.jsonc --realtime --resolution 1600x900 --no-activate --game-arg -noaudio --digest
./Tests/Kit/Build.ps1 -Plot
no-agentic run ./Tests/Kit/Plot.scenario.jsonc --realtime --resolution 1600x900 --no-activate --game-arg -noaudio --digest
```

**Kit** covers the rifle, binoculars, movement and changing to the seventh squad member. The separate **Plot** scenario exercises the 5 km starting width, narrower and wider scales, orientation, a distant contact in two views, the MANPADS caption and release.

The Plot probe spawns two stationary unarmed Cricket aircraft. It steers the camera, refreshes the friendly HQ's knowledge and protects the nearby training aircraft against incidental fire. It compares the drawn symbol center with the reported projection of the 12 km contact, allowing 0.8 pixels of rounding. It checks that the lock points to the nearer aircraft by its internal ID, then verifies that its caption shows only the aircraft type. This scenario uses synthetic reports and control inputs. It does not measure real sensor detection distances or fire a missile.

See [the test record](../../TESTS.md) for run IDs and outcomes.
