NOInfantry 0.9.6 — Special Ops & Uniform Detail

- Special Forces (CSAR_SF): BDF dark slate-blue, PALA dark earth-brown. Both retain identical shared geometry, role equipment, and native BDF/PALA shoulder insignia. Standard infantry keep their respective green and sand palettes.
- Shared detailed infantry sleeve geometry tailored to a slimmer profile with rounded fabric triangles, cylindrical cloth UVs, smoothed fabric normals and refined gear shading. About 2,950 original sleeve vertices adjusted and 1,783 faces locally subdivided per detailed role mesh (~3,140 additional vertices). Original bones, animation bindings and gameplay remain unchanged.
- 1536 x 2304 faction textile atlases, distinct fine camouflage and shared woven normal detail. No game roundel or native game asset is included separately; insignia and native textures are used from the game at runtime.
- Color variants follow squad faction during Ibis cabin previews and transfer. RHIB crew uses special-ops colors. Authored fallback retains the correct palette; some original unreadable authored meshes retain their legacy geometry.

Verification: compiled against installed game assemblies and passed the isolated current game/Blueprinter 2.2.1 visual fixture. Verified both factions, all ten faction/role combinations, normal-vs-SF shared silhouette, eight SF passengers and visual adoption per faction, six regular passengers per faction, standing/walking/seated and close-up render review. The visual pass is not a full remesh of every gear asset. Live co-op, FPS and RHIB seat faction updates have not been independently retested.

Installation: close Nuclear Option, update the NOInfantry plugin folder using this archive, and keep the existing BepInEx configuration. Requires BepInEx 5 and Blueprinter 2.2.1. Complete edition retains AMMDD as packaged in 0.9.5.
