# NO Infantry 0.8.31 · Verification report

20 December 2026 · Nuclear Option 0.35 · BepInEx 5 · Blueprinter 2.2.0

## What ran

Ten native game processes completed their scripted, offline checks with exit code 0 on DLL SHA-256 `b91418b62c8f8d68e1b4c739ae9772ec3d5b8d2713447a4dfb11b286ae238c16`. Seven loaded the shipped .nobp through Blueprinter. Three exercised the standalone loader using the same visual pack bytes under the .bundle extension. Only the Blueprinter package ships. Test processes used a separate installation and muted game music. The release archive contains no fixture or launch flags.

| Run | Observed result |
| --- | --- |
| shipPose | All 82 recordings decoded in 38 groups. Turf, gravel, metal, planks and hard material selected their expected groups. The five rig types and six weapon configurations loaded with the native uniform. |
| shipFallen | Five models loaded with 30 clips each. Rifle butt and palms met their targets. A live shot consumed ammo, showed recoil over locomotion and produced a flash, casing and smoke. Reload followed the native timer. Standing death held its final pose. Going prone released and reacquired the grip. Death while prone lowered the head from about 37 cm to 23 cm above the reference plane. |
| shipRope | Two squads with eight and seven survivors used both Ibis side doors. Rope spacing, firing lock, assembly, door closure and surviving identities passed. No duplicate passengers remained. |
| shipChute | Two ten-person groups and a third with three low or late members landed. Final slot errors were below 0.7 m in this fixture. Body glide, flare, terrain avoidance and both hand attachments passed. |
| shipMix | A mono 48 kHz monitor captured 28 voice events, including nine reports and five reflections. The measured output peak was 0.388 and RMS was 0.028. The preview is a sequence recorded from the mod's sound sources before the final listener mix. |
| shipIbis | Eight ramp unload and pickup cycles passed for Ibis and Tarantula, each on level ground, uneven terrain, a mountainside and a native helipad. Each started with eight members. There were zero reported jumps and zero unsupported route samples. Aircraft bodies were stabilized in the two mountain cases to isolate the ramp and foot support from sliding. |
| soleHull | All 51 passengers reboarded their original seven ground vehicles, with zero recorded jumps. The vehicles were a Truck2 MRAP, 6×6 IFV and APC, AFV8 IFV and APC, and Linebreaker IFV and APC. |
| models088ship | Field-gun wheel contacts, barrel alignment and carriage geometry passed. The deployed 120 mm model and four cabin motorcycles used the expected geometry. |
| models089ship | The mortar, mounting hardware, engineer pack and projectile prefabs loaded. |
| motor058ship | Both motorcycle loadouts, Ibis ramp release, 16-space accounting for the four-rider group, rolling wheels, one group emitter and 100 km/h travel passed. |

## Hands, uniforms and ramps

- Measured the left and right grip targets for six loadouts across 17 actions at 19 points each, giving 1,938 sampled poses. The largest recorded contact gap was 0.7 mm at the precision logged. The aimed weapon axes matched the native muzzle direction in the sampled checks. These numbers measure attachment points. They cannot rule out every finger, elbow or sling intersection.
- Four fixed emplacements had 16 measured hand contacts. The largest reported error was 1 mm. Portable controls showed 0.4 mm across six contacts, including a check after rendering. A movement order put the portable controls away.
- The Blender reimport check enumerated each rig's animation set. Inspection of 20 Unity mesh layers checked the split garment geometry. The runtime check loaded the actual Blueprinter assets.
- The initial AFV8 recording caught boots cutting into the moving ramp. The correction tests the boot footprint and adjusts the presentation of the stepping leg. The final recording measured 139 exiting and 108 boarding boot contacts against that vehicle's surface. Worst measured penetration was 0.9 mm on exit and 0.8 mm on entry. These figures apply to the instrumented AFV8 scene.
- The transfer video uses four cuts from the two final 24 Hz camera recordings. It has no soundtrack. The audio demo was recorded separately. The stills include controlled pose inspections as well as running game scenes.

## Limits and open items

- These checks exercise the actual game on a local host. Remote clients, live multiplayer, each modded vehicle, large battles, every supported camera distance and the final balance through a player's audio equipment still need playtesting. The animation set is shared, with live fitting to the vehicle, equipment and terrain.
- Three broader scenarios also failed on 0.8.30. A long escort pass stalled, the isolated rope creation check never reached the ground, and the FactoryTall roof check rejected a landing patch. Development builds reproduced those failures. They are tracked under R430 and remain outside this visual and audio release. The successful Ibis test issued an actual insertion order on open ground.
- An isolated standalone-loader run, models088ship, logged a native InfoPanel_Faction.Initialize exception during faction selection. The same stack appeared on the previous build. Its model checks completed. The isolated host also reported a Unity log writer startup warning while the redirected logs were captured. The cause of the faction panel exception is unresolved.
- The footage and mix are intended for close inspection. They do not measure performance or represent a multiplayer mission.

The source ZIP has the check results under `Evidence`, along with the exact launch switches, source differences and file hashes. See [the build guide](REBUILD_0.8.31.md), [recording credits](RECORDING_CREDITS.md) and [short-term roadmap](SHORT_TERM_ROADMAP.md).
