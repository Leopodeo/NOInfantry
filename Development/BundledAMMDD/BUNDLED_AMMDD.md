# NOInfantry 0.9 — with AMMDD

Install: close Nuclear Option. Replace the old NOInfantry folder in BepInEx/plugins with the single NOInfantry folder from this archive. Keep BepInEx and Blueprinter 2.2.0 installed. Population, Extraction and Operation Broomstick are included and copied only when absent. NOInfantry.dll is unchanged (0.9.0).

AMMDD 0.6.11 is already inside NOInfantry/MissionModChecker. BepInEx recursively discovers the plugin on the very first game launch; no extra download, installer, or restart is needed to enable AMMDD itself. Its restart helper is beside its DLL and resolved from the active plugin location. The plugin config and approved package-install flow are unchanged. AMMDD does not automatically install unrelated mods without the usual player approval.

If AMMDD is already installed separately, BepInEx selects one plugin for the shared identifier, preferring the highest version. For a clean single-copy install, move the older separate MissionModChecker folder out of BepInEx/plugins after backing it up. Do not remove a newer standalone version; it can remain the active copy. No files are automatically deleted or overwritten by this bundle.

Mission authors: use the original NOInfantry-0.9-Playtest.zip for the dependency URL, not this all-in-one archive. AMMDD's strict package validation deliberately disallows unrelated plugins and executable helpers in automatic dependency downloads.

AMMDD 0.6.11 was compiled against Steam build 27560655 and passed 72 manifest/editor tests, 48 package checks (including five restart-path checks) and the existing native hook signature audit. No fresh native end-to-end installation or gameplay run claimed. Source for AMMDD is in the matching complete source archive.