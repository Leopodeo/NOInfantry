# Ibis door station inspection

Use a rendered, clean NO Agentic profile. This is a private test harness. Keep both the probe and the test mission out of the installation.

```powershell
./Build.ps1
no-agentic run ./Door.scenario.jsonc --realtime --resolution 1600x900 --no-activate --digest
```

The staged pair in `../../Build/Expansion` must contain the expansion and its matching NOInfantry build. The mission uses the inbound training route with one eight-person standard squad. The first soldier carries a rifle and the eighth is a marksman.

The full test selects the airborne Ibis, enters via F8, cycles from the bench to port and then starboard with J, and checks that the original soldier and ammunition survive the switch. It uses E to return to the bench, selects the marksman with Tab, Up and Enter, then opens the port station and checks the scope and both zoom limits. F9 should restore the parked cockpit and leave the AI pilot flying the original route. The Ibis door stations do not give access to flight controls.

The test supplies aim, trigger and wheel samples at the corresponding VCS input reads. It ignores window focus only at the tested input gates. The fixture observes reticle rendering, the projected sight aperture, camera FOV, original gun, ammunition and first-person reload state. It never writes poses, camera parameters, ammo, weapon state, roster, seat grants or pilot orders. The existing inbound adapter also shortens the framework hardpoint summary without changing the saved loadout.

The rifle fires until the first empty-magazine reload. The test checks the lowering animation and return to aim with a fresh magazine. It does not test a manual reload key. `Sights.scenario.jsonc` repeats the seat and sight checks without firing in case the reload needs separate diagnosis.

Review the screenshots for window alignment, model clipping and readability. A passing run establishes the state checks only. This test uses one local host with an AI pilot. It does not measure internet multiplayer, gamepad bindings, the separate heavy sniper team or ground vehicle driver controls.
