# NOInfantry 0.9.39 • BattleSpace 0.16.0

## Stock infantry and aircraft cargo

- Fixed a multiplayer timing issue that let seated soldiers slide and jump relative to a fast helicopter. The cabin uses the aircraft’s final position for that frame, including when a passenger stands in the aisle.
- Added the Kestrel Team, with three soldiers, two fixed-wing drones and a MANPADS. The FPV Drone Team keeps its four quadcopters.
- Fixed the aircraft squad list omitting newer teams. FPV, Kestrel, Green Light and Davy Crockett are available as cargo when the aircraft has room and supports their insertion method.
- Stock AI drone teams fly without BattleSpace. The add-on lets you take the controls. Both draw from the squad’s finite inventory, and compatible supplies replace spent drones.
- Added a matte fixed-wing model, three levels of detail, an animated propeller and a custom motor sound. The Kestrel has its own handheld controller and day and thermal instruments.
- Selecting the FPV slot puts a carbon-frame quad in the soldier’s hands. Left-click or press Enter to launch.
- Drone controls now command rotation around the airframe’s own axes. Short inputs between network sends carry through, and the camera follows the fraction of a turn between simulation ticks.
- The flight model now accounts for motor response, momentum, drag and changing orientation. A bank turns the Kestrel. It glides under low power and loses lift at low speed. Quads retain reverse thrust.
- AI pilots mix steady stretches with irregular corrections in bank, altitude and pace. Each flight gets its own pattern. The host simulates each flight. Other players receive its movement and see the same aircraft.
- Both teams retain the 10-minute flight limit, 30 km link and 7 km AI dispatch limit. Hold Fire prevents new autonomous launches.

## BattleSpace commands and crews

- Squad Hold Fire survives member changes, switching to another squad, handing back to AI and changing operator. A platoon Weapons Free order preserves individual holds.
- Separated crew approvals from navigation. An active landing request leaves other squads free to request control or boarding.
- Added a mission list in Q with actions for active transport, medical, cargo, reinforcement and air support orders.
- Saved formations and aircraft loadouts reopen as editable drafts. The game checks the available units and stores at the current base before dispatch.
- Added first-person crew positions in engineer bunkers and pillboxes. Switch firing ports, reload and leave through the crew access point. The host checks control and tracks ammunition. The pillbox view is centered above the feed box, and the gun crew sees station controls while operating a port.
- Added visible parachute webbing, hardware, steering and deployment animations. Passenger and jumper indicators show the destination and estimated arrival.
- Removed the distracting “steady up” prompt. Items use consecutive numbers for each soldier’s loadout. The walking HUD and weapon selection layouts are unchanged.

## Purchases and pickup

- When a free medical flight cannot take the job, choose another free pickup attempt or buy a quoted helicopter. The healthy part of the squad stays behind. A paid medical flight refunds a failed startup. Rescue payments apply only after delivery.
- Helicopter crews line up with the drop zone before opening the ramp. Their approach now accounts for the time it takes a load to roll out and the distance it drifts under the parachute. Troops requesting a drop at their feet get a small safety offset.
- Cargo Delivery charges 20% of the aircraft value plus the full cargo cost. The dispatch fee is separate from buying a passenger transport.
- You can return a purchased passenger transport after dispatch or after using it. Empty it, release the crew and choose **Q → Missions → Purchased transports**. A refund goes to the buyer after it parks at a friendly base. Occupied or destroyed vehicles cannot be redeemed.
- Cancelling an incoming pickup restores a paused Follow order. Splitting casualties off for evacuation preserves the surviving squad’s orders.

See **CONTROLS.md** for the controls and **TEST-RESULTS.md** for verification and limitations.
