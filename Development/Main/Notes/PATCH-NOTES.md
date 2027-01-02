# NOInfantry 0.9.43 • BattleSpace 0.18.2

- Choose an approach when placing a helicopter LZ. The pilot can enter a tight J-hook, flare in a straight line, follow terrain at low level, descend vertically into a confined site or roll to a stop on a clear strip.
- Set an AI preference under Transport → DefaultApproach in NOInfantry. Auto keeps the wider J-hook for clear Ibis approaches, checks the surrounding terrain and uses straight approaches for heavy transports.
- The approach selector filters choices by aircraft. Fast rope and parachute drops never use a rolling touchdown. Another player's aircraft remains under their control.


- Fast Ibis flights start shedding cruise speed earlier to prevent climbing sharply while transitioning into hover.
- On clear transport approaches, the assisted pilot now controls braking through Nuclear Option’s native hover loop. The Ibis can carry more speed into the turn. Larger aircraft receive a smaller adjustment on straight approaches.
- An invalid destination keeps the tactical map open so passengers can pick another location immediately. The picker waits for the host to accept an order before closing. No second Q press is needed.
- Restored highlighted action keys. Passenger actions such as landing, fast rope, dismount and setting an LZ stay above the regular control reference. Available actions depend on the aircraft and its flight state.

# NOInfantry 0.9.41 • BattleSpace 0.18.0

## Helicopter approaches

- Transport pilots start descending sooner and plan the slowdown around the remaining height and distance. This includes assisted flights while you are riding as infantry.
- Compatible light helicopters check both sides of the route for a clear turning approach. Heavy transports, obstructed approaches and threatened flights stay on the direct profile.
- Fast rope is available when you ride with your own Ibis crew. A planned insertion deploys automatically. A nearby stop with Shift + E waits for the second E press.
- Fast ropes wait for the aircraft to steady. The pilot checks readiness more frequently close to the landing zone. Pilots flying manually keep control.

## Map and fire control

- Native unit icons now appear on infantry and vehicle minimaps, vehicle fire-control plots, air-defence displays and artillery maps. The forward display uses the game's friendly and hostile HUD symbols.
- Aircraft turn with their heading relative to the chart, including heading-up maps. Last known reports keep their last position without revealing live turns. Unidentified contacts and units missing usable artwork retain a fallback symbol.

## FPV and Kestrel

- In the Kestrel, wait for the **E LOCK** prompt. Press **E** to commit to the bracketed unit. Press **E** again to return to manual flight. A lost or destroyed target releases the lock. The drone can still hit intervening obstacles.
- Reduced the quad and Kestrel detection signatures. Their direct visual detection caps are 360 m and 540 m respectively. The change leaves their own scouting sensors intact.
- MANPADS and radar or infrared guided missiles reject both types. Optical gunfire and physical collisions can still bring them down. Recon drones keep their previous behavior.

## Infantry

- Individual enemy deaths give the shooter a red cross, **KILL CONFIRMED** and a distinct two-part sound. Recoverable casualties show **DOWNED**. A later bleed-out can still confirm a kill. The existing reward rules are unchanged.
- Light infantry bullets deal 70% more direct damage to soldiers. Direct head hits are fatal. Vehicle armor, blast damage and fire are unchanged.
- The 7.62 DMR has tighter dispersion and a trajectory scale through 2,500 m. Its last mark takes priority at low magnification. Zoom out if the mark falls below the lens. The 20 mm rifle is unchanged.

## Logistics and deployment

- Friendly supply sources heal nearby ground squads at 0.1 kg per missing HP, up to 10 kg per soldier. Returning a dead squadmate costs **1,000 kg**. Health gets priority. The squad needs a survivor within the supply radius and a clear spot for the returning soldier.
- Open Ground Forces and select **+ Chutes** on an eligible squad, or **+ Parachutes** in Reinforcements. Optional kits halve carried ammunition. Issued teams and parachute flights keep automatic kits.
- The host validates parachute selections, Kestrel locks, damage and supply charges. The shared infantry simulation also works without direct control. See [Test results](TEST-RESULTS.md) for what was verified.

## Also included since the last public build

### Squad command and support

- Select a teammate’s deployed squad on the map to request command. The commander can approve or decline without leaving their seat. Active players cannot be displaced. A transferred squad leaves its former formation. If the recipient disconnects on the ground, command returns to the previous owner when available or to friendly AI.
- Engineers repair damaged friendly equipment and eligible structures with construction supplies. Use the INF map or F7 in NOInfantry, or use the kit or Q menu in BattleSpace.
- The binocular **N** menu lists friendly pilots, AI aircraft and available weapons. Choose up to six aircraft. Pilots can accept or decline even if they only use stock NOInfantry. Press **N** twice for automatic AI support.
- Infantry combat now drives Nuclear Option’s built-in music. The game controls playback, volume and transitions.

### Tracks and fire control

- Player-controlled guns can track aircraft without the old speed cutoff. ATGMs can lock aircraft. Range, line of fire, weapon limits and seeker requirements still apply.
- Added reported missiles to infantry and vehicle displays, including vehicle maps with a non-interceptor selected. Missile visibility and interception eligibility are independent.
- Added ordinary mapped buildings and retained reported positions to the tactical picture. Stale moving reports fade and cannot provide a live lock. Artillery can use a reported ground position as a fixed point.
- The small gun display now includes contact marks alongside your rounds. Numeric track suffixes have been removed from player-facing labels.
- Infantry and vehicle minimaps now read the faction picture directly. Turning away or filtering a fire-control screen no longer hides reported contacts on the minimap. Nearby friendly missiles and timely threats draw over the player symbol.
- Tap middle mouse on terrain to mark it for friendlies. Middle-click an enemy, including through binoculars, to show FOCUS to all friendlies and keep your squad on target. Shift + left click through binoculars still saves a separate artillery mark and refreshes a confirmed contact without sending a ping. Other squads and pilots decide whether to engage.
- Smoke defaults to gray. Cycle through red, green, purple and yellow in Q → Equipment. The selected color appears beside the smoke count. All five colors provide the same concealment.
- Recon ground radar progressively loses range through terrain. Other sensors can still contribute their own reports.

### Deployment and support

- Aircraft with multiple infantry squads have an onboard platoon roster. The first active infantry player leads eligible unclaimed teams after landing. Other players keep their own squads. The pilot controls deployment.
- Restored the squad roster on Tab while on foot. Ctrl+Tab still switches soldier. Passenger, crew and map controls stay contextual.
- Added fixed-wing and rotary filters and compatible alternate departure fields for Air support.
- Added troop and cargo planning from Reinforcements. The Ibis lets you use individual front and rear bays or a single full-size hold. Rear-only items retain their mounting restrictions.
- Personal air insertions use one destination marker and a private Missions entry. Each incoming status update is checked against the buyer's network identity.
- A passenger’s middle-click ping now appears for the sender, pilot and fellow passengers. It persists beyond the old 12-second timeout. Each sender controls one independent marker and can clear it after dismount.
- Paratrooper exits require at least 50 m above the surface under the aircraft. A descending aircraft pauses subsequent exits until it recovers altitude. Higher configured limits still apply to guided jumps. Fast rope and cargo delivery retain their own rules.

See CONTROLS.md for controls and TEST-RESULTS.md for coverage.
