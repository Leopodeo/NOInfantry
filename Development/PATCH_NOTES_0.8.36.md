# NO Infantry 0.8.36

- Removed the old eight-squad cargo cap for aircraft. The picker allocates slots based on the carrier's seating capacity and the smallest team it supports. Cargo space and the game's loadout serialization bound still apply. The original slot indices are retained for existing manifests.
- Renamed the loadout button to **INF CARGO**. The clickable area is now 26 UI units high with a preferred width of 132. It keeps its height when the stock layout stretches the surrounding row.

The 0.8.35 visuals and audio are included. An existing 0.8.35 installation can be updated by replacing the DLL.

## Verification

- [Native loadout checks](Evidence/cargo36b.txt). Verified the entry size and modal callbacks on the Ibis, Tarantula and Mercator. The Mercator filled, saved and restored 48 two-person squads with 96 seats used. The small button stayed 26 units high after expanding its parent slot to 70.
- [Mercator checks](Evidence/merc36r.txt). The initial 0.8.36 build round-tripped 55 native loadout entries, including 48 two-person squads. The separate rear-ramp test unloaded and recovered the same four soldiers. The final build only changes the UI layout from that initial build.

These were controlled offline checks. The final game window and live multiplayer were outside the fixture.
