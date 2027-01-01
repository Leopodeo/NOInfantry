# Documentation audit — 1 January 2027

Reviewed the public guide, quick start, controls, release notes, verification report and duplicated source notes against the latest published NOInfantry 0.9.37 / BattleSpace 0.14.1 source (release commit [246769f](https://github.com/Leopodeo/NOInfantry/tree/246769f1249d0c5011a762c3e2765144d950342a)) and [release metadata](https://github.com/Leopodeo/NOInfantry/releases/tag/noinfantry-v0.9.37). This is a documentation-only correction, not a gameplay update.

| Finding | Correction | Evidence |
| --- | --- | --- |
| Lobby instructions named BattleSpace 0.14.0 even though the release is 0.14.1. | Match the current pair and activation state across peers; retain earlier version headings only for historical tests. | [Core metadata](Development/Main/Core/Plugin.cs), [expansion metadata](Development/Main/Source/Vcs.cs) |
| The README simultaneously described Super Ibis side-door/rope support and declared it ramp-only. | Document the loadout-specific exits and two-rider patrol; distinguish the Behemoth and VL-85. | [Helicopter transport adapter](Development/Main/Core/HelicopterTransport.cs), [cargo occupancy](Development/Main/Core/CargoBayOccupancy.cs), release notes |
| Q menu headings and paths conflicted; some implied clicking the map alone dispatched a transport. | Identify the Controls tab (screen title Display & keys), Orders/Support and Orders/Destination, and require an eligible insertion method to send a request. | [Command headings](Development/Main/Source/CommandDisplay.cs), [settings](Development/Main/Source/CommandGuide.cs), [orders](Development/Main/Source/CommandOrders.cs) |
| The 120 mm core spotter requirement was presented as universal. | Distinguish core squad orders from BattleSpace's separate manual single-shot display. | [0.14.1 release changes](PATCH-NOTES.md) |
| The public guide only mentioned three core missions. | Document the seven separately installed BattleSpace training missions and preservation of edited copies. | [Training installer](Development/Main/Source/Training.cs), [activation and startup](Development/Main/Source/Vcs.cs) |
| Installation and dependency advice could imply broad compatibility or merging old files. | Specify the target environment, optional F1 configuration UI, backup, clean extraction, removal of duplicates, and matching peer versions. | [Build instructions](Development/BUILD.md), [compatibility checker](Development/Main/Source/Compatibility.cs), [test report](TESTED.md) |
| KAR support description omitted role-dependent seats and ground-only constraints. | Clarify adapter eligibility, capacity and restrictions without promising compatibility with untested releases. | [KAR adapter](Development/Main/Core/KarTransport.cs) |
| Historical test results were easy to confuse with verification of the latest release. | Label earlier runs and state current release limits up front. | [Test report](TESTED.md) |
| README had corrupted trademark characters and missing direct quick-start/testing links. | Repair characters and add navigation. | [README](README.md) |

## Verification boundary

This audit is based on publicly available release metadata, release notes and static code. It does not certify fresh installation, live gameplay, multiplayer, public internet lobbies, antivirus clearance or third-party combinations. Existing release assets and tags are unchanged; use the current online documents if older packaged notes differ. The release-specific evidence is preserved in [TESTED.md](TESTED.md).
