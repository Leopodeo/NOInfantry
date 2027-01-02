# BattleSpace release checks

## BattleSpace 0.18.2 with NOInfantry 0.9.43

[Flight measurements and test coverage](TEST-RESULTS.md) · [Flight profiles](images/ibis-profiles.png) · [Build instructions](Development/BUILD.md)

## BattleSpace 0.18.0 with NOInfantry 0.9.41

[The test record](TEST-RESULTS.md) covers the helicopter approaches, local multiplayer, infantry damage and field care, drone control and map displays. [Build instructions](Development/BUILD.md) include the offline checks and private scenarios.

![Flight paths and heights of the previous and revised Ibis fast-rope approaches](images/ibis-approach.png)

## BattleSpace 0.17.0 with NOInfantry 0.9.40

This intermediate development build was included in 0.18.0. Its [test record](Tests-0.17.0.md) covers the earlier multiplayer and support work. Those results are separate from the current release checks.

## BattleSpace 0.16.0 with NOInfantry 0.9.39

All 51 scenarios passed on their latest runs during development. Of these, 43 used two local game instances and seven ran on the exact packaged pair. Those seven covered three passenger motion cases and four cargo flights. The source archive reproduced both DLLs byte for byte. [Full test record, candidate history and limits](https://github.com/Leopodeo/NOInfantry/blob/noinfantry-v0.9.39/TEST-RESULTS.md).

## BattleSpace 0.14.1 with NOInfantry 0.9.37

Compiled the expansion and checked its plugin metadata, core reference and archive contents. Gameplay and multiplayer remain unverified.

## BattleSpace 0.14.0 with NOInfantry 0.9.37

Compiled both assemblies and checked archive integrity, packaged DLLs and staged source. No single-player or multiplayer gameplay runs were performed for this version. The runs below apply to earlier versions only.

## BattleSpace 0.11.1 with NOInfantry 0.9.33

Both DLLs reproduced from the source archive. The packaged build passed the private host/client ManualCrew scenario (84 steps) and the separate Focus scenario (9 steps). Simulated W and S produced forward and reverse throttle, A and D produced left and right steering with the cabin display focused. The reported public lobby version warning was not reproduced in these tests.

## Previous release

NOInfantry 0.9.33 and BattleSpace 0.11.0 for Nuclear Option 0.35.4 (27635720) on Windows. The Complete ZIP includes AMMDD 0.6.12. Blueprinter 2.2.2 was installed separately.

## Earlier packaged release (0.9.33 / 0.11.0)

The scenarios, checksums and byte-for-byte rebuild results in this section are historical evidence, not tests of 0.9.37 / 0.14.1.

NO Agentic Framework ran isolated profiles with the extracted NOInfantry directory from the Complete download. The framework, startup guard and probes are excluded from the game download. Multiplayer here means two separate game processes in a private local match, with a graphical host and a headless client.

| Scenario | Mode | Scripted steps | What the check covered |
| --- | --- | ---: | --- |
| SharedLift | Multiplayer | 49 | Two squads shared an AI Ibis, boarding blocked premature departure, and both peers retained player assignments and soldier identities. |
| ManualCrew | Multiplayer | 84 | Host and remote gunner, seat handoff, brake, Auto, firing, ammunition and reload progress. |
| Hover | Single player | 110 | Pointer controls, command menu, equipment, HUD layout, roster and release. |

The source archive rebuilt both shipped DLLs byte for byte. The expansion matched 816 core references. The Complete and mod-manager ZIPs match. The checksums file records all three downloads. All three bundled mission folders are present. The separate seven BattleSpace training resources passed the offline update and preservation check.

## Evidence carried forward

The versioned core was built from the combined cargo fix after reproducing that tested DLL and changing the version from 0.9.32 to 0.9.33. The Super Ibis hotfix is its Git parent. BattleSpace itself retains its 0.11.0 binary.

- Super Ibis Hotfix 1 passed five offline scripted scenarios covering side and ramp operations, rope deployments, pickup, redeployment and the two-rider patrol. The test recorded a native radar lookup exception also seen on an earlier core. Its cause is unresolved.
- The combined cargo candidate was tested offline on Inverno Highlands with the Ibis, Tarantula and Mercator. Checks included mixed loads, changing a vehicle while retaining a compatible parachute squad, released capacity, passenger pickup and HUD selection.

These specific aircraft scenarios were not repeated with the version-number change. SharedLift tests an ordinary Ibis with two squads. It does not test the separate AH-90 mod or mixed vehicle loads in multiplayer.

## Limits

The automated runs start in a mission with BattleSpace enabled. Normal Steam activation, all mission menu entries, a separate AMMDD upgrade, public internet play, all third-party mods and full controller coverage are unverified. The direct startup produced BepInEx Unity log writer and network preload messages. The headless client logged a cloud shader error and a disconnect message at shutdown.

No antivirus clearance is claimed. Defender could not start a scan locally. A Windows 10 user reported a warning on an earlier 0.9.31 Discord package. Keep flagged files quarantined and report the exact detection and archive hash.
