# What we checked

NOInfantry 0.9.32 and optional BattleSpace 0.11.0 for Nuclear Option 0.35.4 (27635720) on Windows. The gameplay runs used NO Agentic Framework with isolated profiles, Blueprinter 2.2.2, the bundled AMMDD 0.6.12, an unattended startup guard and test probes. No guard, framework or probe ships in the Complete download.

## Complete package

- Single player passed 110 scripted steps covering squad takeover, the Q menu and pointer, soldier selection, equipment, HUD and return to normal control.
- Two local processes in a private game passed 84 scripted steps covering the host, a remote gunner, seat and weapon authority, parking brake, firing, Auto mode and synchronized reload progress. The client was headless.
- Both profiles loaded the expected plugin versions. One AMMDD instance loaded per game. After these tests the version references in INSTALL_MISSIONS.md were corrected. The other 205 files were compared byte for byte with the tested extraction.
- Both ZIP names for the game package have the same SHA-256. The release includes the matching development archive. Use SHA256SUMS.txt to check your download.

## Other evidence and limits

Earlier runs on the same pair of DLLs covered rifle and sniper optics, the first-person interface and range markers. Earlier builds also exercised shared boarding, automatic platoon follow and garrison weapons. Those three scenarios were not repeated with this package.

The tests start directly in a mission with BattleSpace enabled. They do not prove the normal Steam activation flow, all three missions in the native menu, an upgrade from a separate AMMDD install, a public internet lobby, full controller support or performance on another PC. BepInEx logged a Unity writer issue and Unity logged network preload errors during direct mission start. The headless client also logged a cloud rendering error. No error was attributed to BattleSpace by these two scenario verdicts.

These checks are gameplay and packaging checks. They do not establish an antivirus verdict. Report a warning with the version, exact filename, detection and hash. Keep the affected file quarantined.
