# Field uniform inspection

Run the private probe from a clean NO Agentic profile with the staged NOInfantry and VCS pair. Build the probe using `./Build.ps1`. Its files belong only in this test directory.

```powershell
no-agentic run .\Uniform.scenario.jsonc --realtime --resolution 1600x900 --no-activate --digest
```

The test observes a living, unpossessed rifle leader on a parked player’s side. It uses the game camera with the existing scene light, original renderer culling, real animation and normal character LOD. It does not create a display dummy or set any of the subject’s transforms. A map waypoint starts movement. The test records the actual distance and speed, checks that no player has taken the squad members and restores the parked aircraft camera.

The outputs are a standing view, matching close-ups of both helmet palettes, a perpendicular side profile, a three-quarter shoulder view and two frames in motion. The camera uses a horizontal 90-degree angle for the side view. The actor remains under normal AI control.

The PALA view uses the actor’s assigned uniform. For the BDF image, the test briefly applies the BDF appearance to the same actor using the game’s uniform selection function, then verifies that its original helmet material returns. This isolates material differences under the same lighting. It does not test BDF faction assignment, ownership or networking.

The probe checks the two objectives and centre sensor using positions and texture coordinates from the live head mesh. It verifies a single opaque material and looks for distinct faction atlases. It also records bind pose, bounds and triangle comparisons for fitted clothing and the carried weapon. Review the rendered optics, head fit, seams, shoulder straps, elbow and knee folds, glove overlap, boot contacts and weapon placement separately.

## Head revision

The revised helmet, mask and neck have 11,808 triangles up close and 1,960 at intermediate level. The change adds 1,716 and 428 triangles respectively to the previous inspection below. The intermediate model uses the same covered jaw outline and retains both lowered optics. The later uniform pass also records an 81 degree profile and a three-quarter view on the restored PALA palette.

## Geometry accounting for the 04:29:41 inspection

The 0.9.25.1 baseline used the 0.8.35 bundle and the standard baked trim. The following counts cover the separate head and fitted clothing meshes in run `20261228-042941-Uniform` before subsequent strap fitting. The original torso, role pack, badges, gloves and weapons are excluded. Compare whole actors using the independent performance scenario.

| Mesh | Baseline triangles | New near triangles | New intermediate triangles |
| --- | ---: | ---: | ---: |
| Head and lowered NVG | 984 | 10,092 | 1,532 |
| Fitted clothing and gear | 17,805 | 19,676 | 14,924 |
| Combined | 18,789 | 29,768 | 16,456 |
| Change | | +10,979 | −2,333 |

The old clothing mesh contains 1,460 head accessory triangles, 8,805 arm triangles and 2,264 replaced trouser triangles. The retained 5,276 triangles join 14,400 new clothing triangles at close range or 9,648 at intermediate range. The intermediate kit omits fine stitching and hardware while retaining the same sleeve, leg, hip and pocket surfaces with their original weights. Both helmet levels use one opaque material for the shell, optics, headset and mask. All five baked role variants have the same triangle counts.

The intermediate helmet applies once the projected vertical span exceeds 13 m at the soldier. The full model returns below 11 m. Zoom changes the effective distance. The original distant walking proxy and its LOD thresholds remain intact. Explicit native head and fallback visual settings use other meshes.
