NOInfantry 0.9.5 — Faction Visuals

- BDF: green/grey field clothing and matching helmet and equipment finish.
- PALA: desert sand and earth finishes.
- Both shoulder pads now carry the owning faction's actual in-game roundel.
- Works with the detailed native-body and authored-only model variants, all five specialist visual archetypes, Ibis fresh cargo previews, and transferred squad visuals. RHIB seats track their owner faction.
- Visual-only change: no simulation mechanics changed.

Verification: compiled against the currently installed game assemblies; offline game renderer and native unit/cargo checks with Blueprinter 2.2.1 passed for both factions. Inspected standing, walking, seated, both shoulders and legacy model captures; six cargo previews and visual transfer per faction; ten role/faction combinations. In-game co-op and RHIB seat faction updates have not been independently playtested. The game's own insignia textures are referenced at runtime and are not shipped in the package.

Installation: close Nuclear Option, replace the previous NOInfantry plugin folder files using this archive, and retain your existing BepInEx configuration. Requires BepInEx 5 and Blueprinter 2.2.1. Complete edition retains AMMDD as packaged in 0.9.4.
