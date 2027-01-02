# Build NOInfantry and BattleSpace

The archive contains both source trees, seven training missions, the previous training files for the upgrade check, scope material inputs, embedded audio and the test source. It ships without the game, its assemblies, BepInEx, Blueprinter, test probes or the NO Agentic Framework.

## Local build

Use PowerShell 7 on Windows. The defaults expect Nuclear Option at `C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option`, with the game's Managed assemblies, BepInEx and an existing NOInfantry model package including `BepInEx\plugins\NOInfantry\NOInfantryVisuals_0.8.35.nobp`. The development build used Nuclear Option 0.35.4, build 27635720. Extract the archive in an ordinary project folder outside the game.

From the extracted folder run

```powershell
Set-Location Main
pwsh -NoProfile -File ./Build-Command.ps1 -Core
```

Look in **Main/Release/Command** for the pair. The build references one infantry assembly and checks the dependency, bindings, embedded assets and training mission upgrades. The core and the optional add-on are separate assemblies. The add-on's legacy internal name and existing configuration identifiers are retained. Only install it as NOInfantry.BattleSpace.dll. The copies under Build are test inputs.

For an add-on rebuild after a core build omit `-Core`. Use a separate PowerShell process for each build. To check another compatible core, run `pwsh -NoProfile -File ./Verify-Expansion.ps1 -Cores "X:\Folder\NOInfantry.dll"` in Main with the current game installed. Binding checks do not certify behavioral compatibility.

## Checks without opening the game

```powershell
pwsh -NoProfile -File ./Tests/Garrison/Check-WindowRockets.ps1
pwsh -NoProfile -File ./Tests/Garrison/Check-Loaders.ps1
pwsh -NoProfile -File ./Tests/Platoon/Check-Orders.ps1
pwsh -NoProfile -File ./Tests/GroundConsent/Check-Handoff.ps1
pwsh -NoProfile -File ./Tests/SupportDesk/CheckOrders.ps1
pwsh -NoProfile -File ./Tests/Tactical/Check.ps1 -Dll ./Release/Command/NOInfantry.BattleSpace.dll
pwsh -NoProfile -File ./Tests/Check-Smoke.ps1
pwsh -NoProfile -File ./Tests/Check-Grenades.ps1 -Dll ./Release/Command/NOInfantry.BattleSpace.dll
```

## Optional isolated game tests

The game tests also require Blueprinter in BepInEx/plugins/com.nikkorap.blueprinter and the local NO Agentic Framework at %USERPROFILE%\Documents\Codex\NO-Agentic-Framework. Use an available test window and close the game before a live test. The test scripts use clean profiles. Keep every test probe and the startup guard outside the live plugin directory.

```powershell
pwsh -NoProfile -File ./Prepare-Tests.ps1
pwsh -NoProfile -File ./Test-FlightGroup.ps1 -Cases 'GroundConsent/GroundConsent,NativePlatoon/NativePlatoon,NativePlatoon/Transfer'
pwsh -NoProfile -File ./Test-FlightGroup.ps1 -Cases 'SupportDesk/Peers,SupportDesk/Tracks,SupportDesk/Mixed,StockPilot/Client'
pwsh -NoProfile -File ./Test-FlightGroup.ps1 -Cases 'FieldRepair/Stock,FieldRepair/Peers,Music/InfantryMusic,SmokePeers/SmokePeers'
pwsh -NoProfile -File ./Test-FlightGroup.ps1 -Cases 'Transport/JumpFloor,Transport/PersistentPing,InputRoute/FactionFocus'
pwsh -NoProfile -File ./Test-Command.ps1 -Case TwinLens/TwinLens -Resolution 1600x900 -Rebuild -Lint
pwsh -NoProfile -File ./Test-Command.ps1 -Case TwinLens/TwinLens -Resolution 1600x900 -Rebuild
pwsh -NoProfile -File ./Test-Command.ps1 -Case TrackPeers/ManualCrew -Resolution 1600x900 -Rebuild
```

The verification report identifies the subset exercised for this revision. Earlier scenarios in the source tree document earlier behavior and may require a different test setup or inputs.

## BattleSpace 0.18.0 checks

From Main, after the build, these groups exercise the new game paths in isolated profiles. Close all other instances before launch. The two peer tests need two local game processes.

```powershell
pwsh -NoProfile -File ./Test-FlightGroup.ps1 -Cases 'Care/CarePeers,Wing/KestrelLockPeers,Fpv/Fpv,ContactPicture/Contacts,Kit/Plot'
pwsh -NoProfile -File ./Test-FlightGroup.ps1 -Cases 'Hangar/Chutes,Care/Marksman,Operators/AirSymbols,Wing/KestrelLock'
```

CarePeers injects a controlled attribution for the individual kill check. It uses real in-game part damage, health and network delivery. See TEST-RESULTS.md for run details.

## BattleSpace 0.17.0 checks

Use an isolated NO Agentic Framework installation and two local game slots for peer scenarios. The build above must finish first. From Main, use a single case or a comma-separated series.

```powershell
pwsh -NoProfile -File ./Test-FlightGroup.ps1 -Cases 'ContactPicture/Contacts,Fleet/AirLock,InputRoute/Actions,Kit/Plot'
pwsh -NoProfile -File ./Test-FlightGroup.ps1 -Cases 'NativePlatoon/NativePlatoon,PersonalLift/PersonalLift,Reinforcements/FixedWingPeers,Reinforcements/IbisBayPeers,Reinforcements/TroopBayPeers'
```

These scenarios use the stock map, the local test mission, native AI and player state, plus probe input or controlled reports for repeatable test cases. The personal flight probe also checks delivery of an unrelated packet by replaying it locally. The platoon probe counts only soldiers in the aircraft’s manifest.

## Earlier BattleSpace and stock cargo checks

These examples run against the extracted candidate and the installed game assemblies. Use a new PowerShell 7 process for each script. Flight and input fixtures use isolated math and input shims. Multiplayer profiles use scripted players, the game simulation, Blueprinter and the compiled candidates. StockCargo, CargoPicker and StockDrones deliberately exclude BattleSpace.

```powershell
pwsh -NoProfile -File ./Tests/Fpv/Flight.ps1
pwsh -NoProfile -File ./Tests/Wing/Inputs.ps1
pwsh -NoProfile -File ./Tests/Fpv/HeldModel.ps1
pwsh -NoProfile -File ./Tests/Fpv/RateNetwork.ps1
pwsh -NoProfile -File ./Tests/Fpv/RatePrediction.ps1
pwsh -NoProfile -File ./Tests/KitNumbers/Check.ps1
pwsh -NoProfile -File ./Tests/Simulation/Run.ps1
pwsh -NoProfile -File ./Tests/MP/Check-Link.ps1
pwsh -NoProfile -File ./Tests/StockCargo/Offline.ps1
pwsh -NoProfile -File ./Tests/PilotMotion/Check.ps1
```

For game checks, first run Prepare-Tests.ps1 and close any other game sessions. The NO Agentic Framework uses temporary profiles. Test-Candidate rebuilds the indicated probe and runs the scenario in real time. The add-on uses the historical filename VCSInfantry.dll in the private test profile. Keep probes out of the game installation.

```powershell
pwsh -NoProfile -File ./Test-Candidate.ps1 -Case StockCargo/StockCargo -Rebuild
pwsh -NoProfile -File ./Test-Candidate.ps1 -Case StockDrones/Drones -Rebuild
pwsh -NoProfile -File ./Test-Candidate.ps1 -Case CargoPicker/Picker -Rebuild -Resolution 1600x900
pwsh -NoProfile -File ./Test-Candidate.ps1 -Case Wing/Wing -Rebuild -Resolution 1280x720
pwsh -NoProfile -File ./Test-FlightGroup.ps1 -Cases 'Fpv/FpvAcroPeers,Fpv/FpvClientView'
pwsh -NoProfile -File ./Test-FlightGroup.ps1 -Cases 'SeatMotion/SeatMotion,SeatMotion/SeatReturn,SeatMotion/FastSeats,SeatMotion/FastAisle,SeatMotion/PeerPilot'
python ./Tests/SeatMotion/Compare.py
pwsh -NoProfile -File ./Test-FlightGroup.ps1 -Cases 'CargoDelivery/CargoAuto,CargoDelivery/CargoMark,CargoVehicle/CargoArmor'
pwsh -NoProfile -File ./Test-FlightGroup.ps1 -Cases 'Wing/WingPeers,Reinforcements/HoldFirePeers,Fpv/WingAiPeers'
pwsh -NoProfile -File ./Test-FlightGroup.ps1 -Cases 'Wing/KestrelSight,Fortifications/PortSurvey,Fortifications/PortView'
pwsh -NoProfile -File ./Test-FlightGroup.ps1 -Cases 'MedPurchase/MedPurchase,Transport/ReturnAir,Transport/ClientBuy'
pwsh -NoProfile -File ./Test-FlightGroup.ps1 -Cases 'Concurrent/Concurrent,Concurrent/ConcurrentReverse,Fortifications/PortView'
```

**SeatMotion** compares the passenger with the helicopter at render time. **SeatReturn** repeats that check after changing seats and using the aisle. **FastSeats** and **FastAisle** use a two-squad Ibis and log both peers during a scripted high-speed bank. Their pilot remains under native multiplayer ownership. The passenger records the game frames in the run’s peer outputs folder. **PeerPilot** reverses the roles for a client pilot with a standing host passenger.

**PilotMotion** writes a comparison chart and two CSV files to Tests/PilotMotion. The earlier series represents the periodic pilot in an early 0.16 development build. Both use the same gravity, motor response, speed limits, simulated time and seed. Baseline.cs is only used by this comparison script.

These are runnable examples. See Main/Notes/TEST-RESULTS.md for completed checks, revisions, and known limits.


## Transport controller checks for 0.9.42 and BattleSpace 0.18.1

Run the following from Main after building the paired plugins. The flight tests require the local NO Agentic Framework.

```powershell
pwsh -NoProfile -File ./Tests/Test-RotorArrival.ps1
pwsh -NoProfile -File ./Test-FlightGroup.ps1 -Cases 'Arrival/FiveLand,Arrival/FiveRope,Insertion/Insertion'
```

The two Five missions use an Ibis with six riflemen, 5,000 m horizontally from the same LZ. The trace is keyed by leo.vcs.arrival. Subtract lift from arrive (inside 20 m), touch (wheels down) or valid (first actual rope release for fast rope), and complete (the squad is on the ground). Use game seconds. Wall time includes scene loading and simulation acceleration. The insertion probe uses real map and order handlers, including an out-of-map pin, a rejected footprint and a retry without reopening the map.

## Landing profiles

Run the following groups separately from Main with no other game sessions open.

~~~powershell
pwsh -NoProfile -File ./Test-FlightGroup.ps1 -Cases 'Arrival/Straight,Arrival/ArrivalLand,Arrival/Tight,Arrival/Flare,Arrival/Combat,Arrival/Confined,Arrival/Rolling'
pwsh -NoProfile -File ./Test-FlightGroup.ps1 -Cases 'Arrival/ArrivalRope,HeavyLift/Delivery,Insertion/Insertion,Arrival/AutoRim,Arrival/BlockedRunout,AirPeers/FlarePeers'
~~~

The short arrivals share one mission and change the Transport setting in the isolated test profile. The arrival probe records pitch, bank, flight path, first suspension compression, release and squad survival. Use wheelSpeed rather than the native low-speed IsLanded flag to check whether the aircraft rolled on touchdown. The insertion probe checks the passenger order and verifies that parachute choices discard a helicopter approach.
