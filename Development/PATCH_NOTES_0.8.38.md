# NO Infantry 0.8.38

- Raised the recorded effects mix. Footsteps start at 2x their previous level, gun reports and reflections at 1.6x, parachute sounds at 1.8x, and equipment sounds at 1.5x. The numbers are gain multipliers before distance, occlusion and final volume limiting. Footsteps and parachutes also stay clearer at nearby camera distances.
- Existing F1 Audio settings still scale the mix. A slider at zero still mutes the associated effects.
- Raised the C-75 Mercator's default and maximum capacity to 120 soldiers. The cabin fits 30 four-seat rows. The loadout supports 60 two-person teams. Main-bay cargo, internal emplacements and the actual seat count still restrict mixed loads.
- Updated existing 96-seat settings to 120 on the first launch. Other custom seat settings are preserved, subject to the existing one-time migration for old 56-seat profiles.

The playtester ZIP includes the 0.8.35 visual pack and audio. Existing installations with those files can replace only NOInfantry.dll.

## Verification

The native loadout serializer round-tripped 67 entries, including 60 infantry teams. The Mercator spawned all 120 animated passengers in distinct seats with underfloor cargo installed. The loadout screen saved and restored the full manifest.

[Mercator spawn and serialization test](Evidence/merc38.txt) | [Loadout test](Evidence/picker38.txt)

The offline test runtime loaded all 82 audio clips. The gain changes were checked in code. The new mix still needs a listening comparison with the player's sound settings.
