# Unattended test bootstrap

Run `./Tests/Bootstrap/Build.ps1` and add `../Bootstrap/MenuGuard` to an adjacent scenario's clean test plugin list. This fixture requires the NO Agentic Framework's `-agentic -agenticLockInput -autoHost -mission` combination. It prevents the default highlighted Missions button from opening a second scene while the first scripted mission is starting and logs any intercepted button events to player.log. It disarms on GameWorld load and leaves all game input and mission logic to the framework.

This test plugin is omitted from the playable package. Do not copy it to a live installation.
