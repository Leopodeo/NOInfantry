# Cabin geometry checks

The offline run on 28 December 2026 passed. Both non-driver stations were enclosed. The gunner and commander could see the entire upper sight surface from each sampled eye position. The driver retained the original glazing and had a clear dashboard through full steering lock.

| Check | Result |
|---|---|
| Vehicle definition mapping | 49 of 49 rows matched the expected series in `Stock.tsv`, including RadarSAM1 as Boltstrike |
| Vehicle configurations | All 44 mobile vehicles, including variants within each chassis series, and two fallback cabs |
| Geometry | No degenerate or non-finite triangles in driver, commander, gunner, steering or switch meshes |
| Main display clearance | 966 projections, 84,756,840 sample points, zero obstructions or missing backing |
| Upper sight clearance | 276 projections, 48,276,540 sample points, zero obstructions or missing backing, including the edges |
| Physical controls | 8,556 clear lines of sight to the key centers, dimmers and lever positions |
| Enclosure | 1,656 cube faces, 6,996,600 sampled directions, no exposed exterior in a commander or gunner station |
| Steering clearance | At least 15.06 mm between the projected steering envelope and the bottom of the active glass |
| Focused control visibility | Projected keys, toggle caps and rotary pointers inside the viewport at 4∶3, 16∶10, 16∶9, 43∶18 and 32∶9 |

The test uses the cabin construction code in the VCS sources and the shape primitives from NOInfantry. A small System.Numerics substitute evaluates the Unity vector operations in memory. For each structure it checks the driver at 0°, ±62° and ±94° of steering and the two crew positions without a wheel. Each pose is projected from the focused console and the two extremes of the seated camera's 4 mm vertical shake. A separate calculation bounds the full rotation of every steering vertex.

The crew sight check reads the live panel's dimensions and the four physical pushbutton meshes from `VehicleMonitor.cs`. It checks the view to the mounting plate behind the glass. The enclosure check projects each bare crew compartment in six directions using a 65 × 65 grid per cube face, including shared edges. Neither a live camera image nor moving hardware can conceal gaps during this check.

The control check casts a ray from each eye position to the center of every main display key and dimmer, to each lever at both stops, and to each upper sight key in the enclosed positions. This detects a static equipment rack or casing blocking a control even when the display itself remains visible. The test models all three positions for every vehicle, including those for which gameplay permits only the driver.

## Reproduce

Run from the root of the development tree with PowerShell 7.2 or newer.

```powershell
pwsh -NoProfile -File ./VCS/Tests/Fleet/Check-CabGeometry.ps1
```

For separate source trees, supply `-CoreModels` with the full path to NOInfantry's `Source/Models.cs`. The test reads the VCS sources and fleet inventory relative to its own directory. It neither launches the game nor writes plugin files.

This check covers geometry and projected clearance. The [fleet survey](README.md) covers the running game, including vehicle possession, live instruments and physical control input. Neither check establishes remote multiplayer behavior.
