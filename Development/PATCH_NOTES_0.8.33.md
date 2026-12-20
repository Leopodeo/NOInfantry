# NO Infantry 0.8.33 · Controls and impact effects

For Nuclear Option 0.35 with BepInEx 5 and Blueprinter 2.2.0.

## Native tactical map · INF

Open the game map and select **INF** next to the standard map buttons. You can stay on this map for transport, team orders, fire missions and construction. F6 and F7 remain available.

- **Orders** follows the current selection. The header shows the unit, ID, surviving personnel and current orders. Select a gun to check its operators, engagement status and compatible orders. Transport controls no longer cover the gun controls while you fly.
- **Roster** filters troops, guns, carriers and drones. Search names or a complete ID such as **#119** and press **Enter** for a single match. Select multiple rows or all matches. Above 128 matches the bulk action selects just the visible page. Searching reported contacts keeps your friendly filter intact.
- **Aircraft** shows commands for the current transport and cargo. Pick up nearby troops, use supported extraction, choose doors, set the jump mode or deploy all. Without a selected ground unit, Orders also has a shortcut to cargo.
- **Aircraft > Cargo and airdrop plan** keeps selections across pages of four teams. Choose teams, click **Save + assign LZ** and mark a point. Use **Next team** to give another team a different destination, then **Drop assigned**. You can also use existing zones and deploy only selected teams. The counters show how many can use each method.
- **Engineers** have nine choices under Build. Check the supplies and time needed, click a project, then click the map. You can cancel before placing.
- **Ground transport** supports right-click boarding and a visible Board APC / IFV command. Transport orders now keep their pending ID until the host responds.
- **Indirect fire** has current mode, point missions, reported targets and clear orders together. With nothing selected, Support offers an explicit mode switch for all friendly mortar teams. Selecting a unit never silently turns that command into a faction-wide order.
- **Support** includes specialist actions, faction settings and diagnostics. Routine actions appear directly under Orders where applicable. Mixed squad and emplacement orders share hold and weapons controls. Completed feedback expires and active tools have a cancel button.

## Infantry Cargo

- See the load on the Infantry Cargo button before opening the picker. The header shows aircraft, squad slots, personnel, cargo space, remaining capacity and the estimated squad cost.
- Squads disappear from the available list when they no longer fit. Loaded types stay visible so you can remove one or change its parachutes. Review everything together under **Loaded**.
- Jump directly to ground squads, weapons, support, reconnaissance and rescue, or airborne teams. Airborne mortar and AA teams each have a row.
- Click **+** or **−** for one squad. **Shift-click +** fills the remaining space with that type. **Shift-click −** removes all copies of that type. **Shift-click CHUTES** equips all or none of that type. A regular click cycles through individual counts. Standard parachutes still halve ammo.
- **Undo Reset** restores a cleared load and its parachutes before the next change or close. **Done** and **Esc** save changes.
- Motorbike teams show riders and cargo space separately. Saved teams no longer take up space twice in the motorcycle fit check.
- The P220 drop-only preset filters ground equipment and adds standard parachutes to eligible ordinary squads. KAR ground transports keep ground-only controls.
- The Emplacements page shows crew, ammunition, carry mode and quantity together. Passenger protection covers equipment edits too.
- Pickup, auto-deploy and command shortcuts are suppressed while editing cargo.

## F6 · Transport

- The panel adapts to aircraft, cargo, passengers, available doors and deployment equipment. Airdrop and fast rope show eligible team counts. Pickup changes to STABO on supported aircraft in flight.
- The manifest and controls scroll together. A passenger update keeps your place. The main actions and status stay accessible.
- The transport panel uses the same dark controls and highlighted actions as the cargo picker. Compact mode keeps immediate commands in view.

## F7 · Command

- Filter by infantry or equipment, search by name or enter an exact **#ID**. Press **Enter** to find a result on the map. A list selection also has a map shortcut.
- Select the displayed group in the onboard or available section. The selection indicator leaves the unit icon visible.
- Advanced mode shows compatible deployment choices directly. The airborne planner assigns a newly placed LZ to the teams already selected. Reusable LZs remain available for other teams.
- Selection feedback clears when it expires. Simple mode hides advanced framing controls.

## Bullet impacts

- Small arms and handheld heavy machine guns use the game's bullet effects for dirt, concrete, armour and water. Ordinary bullet impacts no longer trigger grenade fireballs. Explosive launches retain their effects.

Use the complete playtester ZIP for a fresh install. The DLL alone is for an existing install with the 0.8.31 visual pack and Audio folder. No configuration reset is required.
