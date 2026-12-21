NOInfantry 0.9.7 — Art & Material Quality Pass

- Shared procedural equipment atlas doubled from 96 to 192 pixels per swatch (3072x192). Distinct matte paint, rubber, fabric, timber, darker metal and optical responses, with shared fine normal and surface maps. Smoothing across matching curved surface vertices preserves hard panel edges; actual gameplay geometry stays untouched.
- Native infantry head/body material responds with 0.24/0.09 smoothness rather than 1.0; authored uniform material capped at 0.09 with cloth microdetail and glossy reflections disabled. Existing 0.9.6 faction/special-ops visuals retained.
- RHIB: corrected URP smoothness property (former 0.5 default), textured paint/rubber/seat surfaces with serviceable metal and optical response, softened surface normals.
- Motorbike: smoother tank, seat, fenders and wheel presentation, with rounded decorative light housing.
- Grasshopper cargo glider: consistent textured timber fairing, matte equipment; both supply and ram-air canopies use dedicated fabric material, finer fabric subdivisions.
- Field storage and barricade: beveled storage boxes, pallet slats, lid ribs and raised markings; fabric-like barrier surface and round visual grid.
- Braided rope texture on the existing rope/extraction visual lines. Stock round pilot canopy is referenced from Nuclear Option unchanged.

Verification: compiled against installed game assemblies; isolated current build + Blueprinter 2.2.1 successfully rendered 11 static views covering the model families and line sample, with matched before/after comparisons. Separate visual fixture verified all ten faction/role combinations and 28 special/regular Ibis cabin previews, with same-faction visual adoption. No NOInfantry exceptions in these runs; actual multiplayer gameplay, FPS and every third-party aircraft/model remain untested. This is presentation-only work, with no alterations to collision, physics, squad logic or weapon behavior.

Installation: close Nuclear Option, update the NOInfantry plugin folder using this archive, and keep the existing BepInEx configuration. Requires BepInEx 5 and Blueprinter 2.2.1. Complete edition retains AMMDD as packaged in 0.9.6.
