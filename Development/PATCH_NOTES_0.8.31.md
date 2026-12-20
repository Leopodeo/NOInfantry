# NO Infantry 0.8.31 · Soldiers, crews and sound

This update changes how infantry and their equipment look, move and sound in Nuclear Option 0.35. It keeps the 0.8.30 squad orders, damage, pathfinding and transport rules.

## Infantry

- Reworked five soldier rigs in Blender. Added fitted sleeves, trousers, cuffs, boots, armour and role-specific equipment. The native Ibis torso and helmet can still be used with the new moving limbs.
- Replaced joint-spanning pieces of the seated Ibis mesh that stretched when a soldier bent or lifted an arm. Added fitted gloves with separate grips for a rifle, magazine, rope and controls.
- Reworked rifles, machine guns, marksman rifles, launchers and carried equipment. The stock meets the shoulder pocket. The support hand follows the rail, and the off hand changes grip when reloading or switching to the sling.
- Added a distinct transition into prone. The soldier braces on one hand, brings the rifle back up and keeps the head raised. A soldier killed while prone slumps from that position. Standing casualties have a separate collapse and a dropped-weapon pose.
- Added a short muzzle flash, smoke and ejected brass for supported small arms. Recoil follows a shot and can play over walking or running. Reload motion follows the gun's reload progress.

## Movement and transport

- Changed walk, run, turn and crouch poses. Steps follow distance travelled, with short foot placement corrections for uneven ground. Vehicle motion alone no longer drives a passenger's stride.
- Added separate climb-in, step-out and sit-down motion. Blended the seated, rising and walking poses around the existing boarding sequence. Soldiers lower themselves under an armoured vehicle hatch.
- Reworked fast-rope, freefall and parachute poses. Hands follow rope and steering lines. Legs extend before landing and absorb the touchdown.
- Refined motorcycle frames, forks, saddles and equipment. Riders stow their rifles, hold the bars and use the foot pegs. Wheels and steering follow movement.

## Field equipment

- Updated the 23 mm, PIVADS, AT-145 and 155 mm field pieces with operating stations. Gunner and loader poses now use the sights, grips, feed trays and foot supports. The PIVADS barrel cluster turns separately from the receiver. The howitzer has a moving breech and loading tray.
- Added a mounted sight for the portable mortar and 120 mm cannon. The airborne 23 mm gun now includes the carriage, wheels, seat and controls. The gunner follows traverse while the barrels elevate independently.
- Added detail to the recon drone, Grasshopper airframe, folded components and recovery canopy. The flight models and release rules are unchanged.

## Sound

- Added 82 cuts in 38 sound groups made from recorded material. The [credits](RECORDING_CREDITS.md) list each source, contributor, licence and use.
- Added separate footfalls for turf, gravel, hard ground, planks and metal decks. Cabin movement, hatches, packs, magazines, bolts, parachutes and crew equipment have their own cues.
- Added rifle, machine-gun, marksman, cannon, mortar and launcher reports. Nearby walls, sheltered positions and open ground produce different returns. The mix limits simultaneous sounds by category.
- Reworked the recon drone, motorcycle, Grasshopper engine, parachute and landing sounds. These are layered field recordings. The fictional engines use recorded aircraft, drone and airflow material.
- Under **F1 → Audio**, adjust gunfire, reflections, boots and equipment separately. Disable **Recorded weapon reports** to use the original gun reports.

## Install

Replace the entire NOInfantry plugin folder. This release needs the new visual pack and Audio directory alongside the DLL. Keep your configuration. See the [installation guide](README.md) and [test report](PRESENTATION_TESTS_0.8.31.md).
