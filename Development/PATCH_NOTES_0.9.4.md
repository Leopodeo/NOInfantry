# NOInfantry 0.9.4 (private Early Access candidate)
- Cumulative 0.9.2: stable multiplayer infantry cargo slot layout independent of local passenger limits, with older saved loadout normalization. A real two-peer Linebreakers V2 session on 0.9.2 confirmed 52 matching slots and the selected cargo on both peers.
- 0.9.3: retain remote dismount animation progress through repeated snapshots; hold the physical ramp on the aircraft-owning client; prevent duplicate structure names and remove stale cloned visual particle references. Add diagnostic logging for blocked walking, not a pathfinding fix.
- 0.9.4: hide stale cabin preview models when cargo is spent or the matching real squad begins dismounting; preserve adopted soldiers and handle delayed snapshots and rearming.
- Compiled against Steam build 27560655. Focused checks: 441 cargo checks, 100 snapshot transfers, 60 ramp frames, 10 structure checks, 108 preview ownership checks passed.
- The 0.9.4 live remote dismount, ramp, structure and walking behavior still need verification. Do not interpret the 0.9.2 cargo pass as a complete multiplayer pass.
- Bundled AMMDD 0.6.11 and all three existing missions are unchanged. Existing mission copies are preserved.
