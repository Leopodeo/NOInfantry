# NOInfantry 0.9.32 and BattleSpace 0.11.0

## AH-90 Super Ibis hotfix 1

Install the **Complete ZIP** with the separate SolFaith Super Ibis 1.0.0 aircraft. The aircraft is optional and is not bundled. This Windows build includes BattleSpace 0.11.0 and requires BepInEx 5 and Blueprinter. It was tested with Nuclear Option 0.35.4 and Blueprinter 2.2.2.

- Clear stock troops from the Infantry Bay and use **INF CARGO** for up to eight soldiers.
- Leave the missile bay empty for side-door pickup, dismounts and dual fast ropes. With a launcher fitted, use the rear ramp for ground operations and fast roping.
- Select **Motorbike Patrol (2)** for two riders. They use all eight spaces and require the rear ramp on the ground.

**Multiplayer** — The DLL still reports 0.9.32. Match this exact hotfix on every peer because the squad catalogue changed. Multiplayer has not been tested with this hotfix.

**Verification** — Five scripted offline scenarios passed, including both rope paths, pickup and redeployment, and mounted movement. One run logged a radar lookup exception in the game’s FireControl.SearchForRadar and FactionHQ.TryGetRadar. The same trace appeared during a 0.9.30 test. The triggering unit remains unknown. This hotfix leaves radar behavior unchanged.

## Command menu and platoons

Press **Q** once for a cursor. Hover over a category, then click an action. **Right click** backs out. **Q** also closes the menu. Use **Tab** for Orders, Platoon and Controls, the arrows and Enter for menu navigation, or scroll long lists. The game continues while the menu is open.

- The Platoon tab lets you select the group or a named element, change formation and spacing, give orders, select a unit on the tactical map, take an available seat, or return command to AI. A map selection alone leaves the driver and gunner in place.
- An airbase purchase now puts eligible AI followers in formation immediately. If the lead seat is temporarily unavailable during deployment, the handoff waits briefly instead of silently abandoning it. Player drivers retain their own vehicles.
- Orders include your current crew equipment, squad actions and transport options. Select Destination and click the map to send a landing or stop request. Right click cancels. **T** stays free for chat.
- The deployment page keeps its existing layout with revised tones. You can scroll and click the list. The Ground Forces launcher stays clear of the command menu.

## Infantry and sights

- **Field**, **Minimal** and **Section** offer different levels of map, status and loadout detail. Choose one in **Q → Controls → Interface**. Compact information groups use soft, darker backing under the text and a feathered edge. The palette and information density are separate choices.
- The HUD uses the game's own datalink symbols where available, including their transparency. Vehicle sights retain their existing layout.
- Rifle optics start at 4×. Scroll to 6× or 8× and use Mouse 4 for the 1× top dot. Switching back restores the previous power. The sniper reaches 20×. The surroundings keep a normal field of view while the lens magnifies the target.
- Each scope has a mounted range display, cable and battery. The display measures the surface under the sight. Marks inside the glass are weapon-specific aiming references and change spacing with magnification. The glass has edge distortion and shading. There is no floating zoom strip inside either lens.
- Sight controls appear briefly the first time you use each sight. Routine reminders expire. Specialist instructions, nearby interactions, critical warnings, reload steps and the available parachute action remain contextual.
- Squads in buildings can fire supported launchers through usable windows. Obstructions beyond the window still block the shot. Unguided window shots use the motor's trajectory for the clearance check.
- Engineers see build progress from the active job. Completing the physical service steps on supported emplacements now ends the artificial wait. Feed, ammunition and genuine firing-cycle limits still apply.

## Vehicles

- Vehicle weapons no longer have an extra arming step. A valid station, ammunition, crew authority and the weapon's physical firing conditions still matter.
- A reload bar follows the active weapon. The FCS explains denied launches. R9 checks the low-altitude envelope at the actual target distance. A vertical launcher such as Boltstrike no longer waits for an impossible forward-barrel alignment.
- The cabin has a separate role-specific instrument, working bezel controls, driver controls and equipment-specific switches. Air defence emphasizes contacts and engagement conditions, artillery emphasizes the firing solution, and direct-fire stations offer store and sight controls. Use Alt to reach controls, or F for a closer view.
- The main vehicle scope and crew instruments remain separate from the infantry HUD settings.

## Transport

- An air pickup can search up to 750 m, including usable uneven ground. The ground pickup search is unchanged. Terrain, obstacles, water and landing clearance can still rule out an area.
- The Ibis begins its descent earlier and can turn through a curved final when conditions permit. A Tarantula uses its tiltwing controller and a direct final.
- From the map, select another squad and right-click a compatible friendly transport on the ground. Boarding uses the existing capacity, faction, ownership and mission checks. Lowering the gear alone no longer stages a controlled squad at the doors.

## Compatibility

Use the paired core and add-on on all participating machines. BattleSpace remains optional and uses the installed NOInfantry assembly. It includes no second infantry core. The 0.9.31 core passed a separate assembly reference check. Features that require changed core behavior, including the transport flight profile, garrison firing and building progress, need 0.9.32.
