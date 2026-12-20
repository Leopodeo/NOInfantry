# Controls and impacts - 0.8.33 test record

20 December 2026 | Nuclear Option 0.35 | Offline native host

All six final game processes exited with code 0 on DLL SHA-256 `539518A22DB71E3D0AB8416FCFABDCEA93CD96B62C26ABF9F54BCAA52492FEDB`. Each ran isolated from the installed game. The checks use real mission objects, map panels, native callbacks and component actions. The packaged visual pack ran through Blueprinter 2.2.0 in inf9, cargo9 and fx9. The other three exercised direct bundle loading in a separate game copy. Both use the same presentation assets.

## Passing checks

- [inf9 - INF and command map](Evidence/inf9-ui080.txt). Click INF on the virtual MFD, retain stock side buttons, select by category or exact ID, give movement and fire orders, add a waypoint, dispatch an indirect mission, change mortar mode, assign a team LZ, and release just the selected team. Checked shared selection, modal cancellation and contact list return. Selected a gun and a howitzer, checked their direct controls, opened nine available engineer recipes and armed and cancelled placement.
- [cargo9 - loadout and transport](Evidence/cargo9-cargo-style-validation.txt). On Ibis and Tarantula, show one native loadout entry, filter by capacity, review loaded teams, fill, clear, change parachutes, restore a reset, commit mixed Recon loads, reopen and preserve other cargo. Checked both equipment menus, the F6 passenger scroll area, deployment eligibility, pickup, STABO and compact mode.
- [stock9 - native loadout](Evidence/stock9-cargo-style-validation.txt). Repeated the native cargo component check in the direct bundle installation.
- [plan9 - coordinated deployment](Evidence/plan9-airborne074.txt). In the Tarantula planner, reassigned a team, retained HAHO, then released three fresh and three recovered teams. Thirty jumpers were sent to three destinations, two teams per destination.
- [flow9 - input and transport](Evidence/flow9-workflow050.txt). Covered cargo versus combat input, release envelopes, airborne plan snapshots, completed markers and editor-created airborne units.
- [fx9 - infantry bullet contacts](Evidence/fx9-hmg715.txt). Inspected four effect references for 137 guns and retained explosive effects on seven grenade launchers. Native rifle hits played the dirt, concrete and armour effects. The HMG fired, spent ammunition, caused damage and played its correct impact. Water was checked by asset reference only.

## Limits and warnings

The automated controls checks exercised game callbacks at 1920 x 1080. Physical input, custom bindings, other aspect ratios, P220 and KAR missions, live two-client synchronization and end-to-end APC boarding remain playtests. The construction check covers project selection and placement cancellation. It does not wait for a finished structure. The six-team test covers release plans, not six completed landings.

The logs contain no exception traces in these six runs. Blueprinter warns that the reused visual pack targets game 0.34.2. It registered on 0.35, and 82 of 82 audio clips decoded. Both isolated installations logged a BepInEx Unity log writer startup error. The separate player logs, BepInEx outputs and check records were available throughout.

## Suggested acceptance run

1. Load a mix of ordinary and airborne teams in the spawn screen. Fill to capacity, clear one type and check that newly eligible options return. Reopen after saving.
2. Keep F6 and F7 closed. Open the native map, then **INF > Aircraft > Cargo and airdrop plan**. Assign two teams different landing zones and drop the assigned teams.
3. Find a team by its exact ID under **Roster**. Issue a map order, queue a waypoint and check the response. Select an engineer and a gun in turn. Confirm the actions follow the selection.
4. Repeat on a second client and with remapped controls. Check the smallest display in use and an ultrawide display. Look for clipping and stolen flight or map input.
5. Check rifle and HMG impacts over water and observe grenade impacts separately.

[Run receipts](Evidence/results.txt) | [Changed source files](Evidence/changed-files.txt) | [Patch notes](PATCH_NOTES_0.8.33.md)
