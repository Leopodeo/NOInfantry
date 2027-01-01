# NOInfantry 0.9.39 and BattleSpace 0.16.0

This checklist covers the field controls, multiplayer and drone update. The features below are implemented unless marked as deferred. The named checks identify where to look in [the test record](TEST-RESULTS.md). That record separates the packaged binaries from earlier candidates. A scenario covers a particular sequence of actions. It cannot certify every combination of maps, aircraft and players.

## Command and multiplayer

| Feature | What to expect | Checks and limits |
| --- | --- | --- |
| Context controls | Q opens orders. Q and E lean while aiming a firearm. G selects frag then smoke. Ctrl+Tab switches soldier. Tab is for crew seats and weapons. The active role claims conflicting native inputs. | Actions, Remote, command routing checks. Some keyboard and gamepad inputs are simulated. |
| Loadout numbers | Available items start at 1. The receiver follows the other items. Empty pouches keep their numbers. | KitNumbers checks every inventory mask. Squad and weapon identifiers on the network are unchanged. |
| Follow and Hold Fire | The wheel and Q offer Follow. Players can bind a separate shortcut. Followers hurry and tighten spacing. Hold Fire persists across changes of soldier or controller. The platoon's Weapons Free order preserves an individual hold. | Sprint, HoldFirePeers, MedFollow and 94 offline Follow checks. Unreachable terrain can still interrupt a route. |
| Passenger access | Select a squad on the manifest by mouse, wheel or arrows. Boarding, control and LZ decisions coexist. The pilot sees pending requests and can accept or decline. | PilotRequests, Concurrent and ConcurrentReverse. Two real game processes plus simulated additional requests. |
| Passenger motion | Seated soldiers follow the helicopter through turns. You can still stand in the aisle, walk, sit down and switch members. | SeatMotion checks steady flight and SeatReturn covers switching and sitting down. FastSeats, FastAisle and PeerPilot cover high-speed multiplayer. See the test record for results by role. |
| Landing and delivery | L opens the landing map. Pan to place a point and choose an available insertion. Middle mouse pings the pilot. The pilot can use a safe touchdown or hover elsewhere. Passenger information includes the crew, destination and ETA. | PilotRequests and JumpLink. Aircraft capabilities, cargo access, speed and height still matter. |
| Parachuting | A pilot's LZ carries into the jump. Without one you see an estimated landing point. During HALO or HAHO, look at clear ground and click middle mouse to redirect the squad. Hands, harness, canopy, steering, touchdown and wind follow the jump. | JumpSight and JumpLink. Estimated arrival changes with steering. Audio was not assessed by ear. |
| Reinforcements | Compact field dispatch and full Ground Forces share LZ, redirect and order functions. Edit saved formations or aircraft loads before confirming. You can stay with your present squad. | PresetPeers, IbisPeers and GroundPeers cover authority, drafts and destinations. |
| Air support | Buy an AI flight with a loadout through Reinforcements. Use N with binoculars for an area or E to mark contacts before N. The dispatcher prioritizes your suitable purchased flight. Cancel with X. | SupportPeers, Area support and Selected contacts. Native AI still decides how to execute a task. |
| Tracking | Q → Missions groups active operations and shows purchased passenger transports. U opens transport status. | Tracker checks the mission strip and clicks through the return confirmation. |

## Cargo, treatment and vehicle costs

| Feature | What to expect | Checks and limits |
| --- | --- | --- |
| Cargo Delivery | Use Q or the wheel, choose an aircraft, mix compatible stores, save a load and review the bill. Pay 20% of the aircraft price plus the cargo. Auto follows you until final approach unless you place a fixed mark. | CargoService and CargoMixed. Stores depend on real hardpoints, stock, faction and mission restrictions. |
| Release method | Use airdrop for parachute-capable cargo. An eligible landing aircraft unloads other cargo on the ground. A fixed-wing delivery with incompatible cargo is rejected before purchase. | CargoAuto, CargoMark, CargoLand and CargoArmor. The landing test simulated an unavailable parachute. Unregistered third-party cargo can be unavailable. |
| Supply | The general supply carried by a pallet depends on tonnage. Compatible supply restores drone inventories and launcher ammunition. A drone pallet releases its own recon drones. Each Grasshopper is delivered separately. | CargoDrone, CargoMixed, ResupplyPeers. Rearming still needs a compatible, stocked source. |
| Medical evacuation | When no eligible free aircraft can help, request another search or buy a quoted helicopter. Healthy soldiers remain in the field. The rescue payment follows delivery. | MedPurchase and MedFollow. The cargo discount does not apply to a medical flight. |
| Passenger transport returns | Recall an empty, released vehicle in Q → Missions → Purchased transports. The server refunds the original buyer after the vehicle stops at a friendly base. A destroyed vehicle cannot be returned. | ClientBuy, ReturnAir, ReturnRide. The receipt belongs to the current session, buyer and vehicle. |

## Drones and emplacements

| Feature | What to expect | Checks and limits |
| --- | --- | --- |
| Stock squads | Aircraft with suitable seats offer FPV, Kestrel, Green Light and Davy Crockett teams. AI pilots work in stock NOInfantry. Both new drone teams have three soldiers and a MANPADS. FPV carries four quadcopters. Kestrel carries two fixed-wing aircraft. | Picker, StockCargo and Drones run without BattleSpace. |
| Flight | Hold the quad or Kestrel transmitter. Left-click or Enter launches. W applies power. S reverses the quad or cuts power on the wing. Mouse controls pitch and roll. A and D yaw in body axes. The craft retains its bank. AI pilots vary their pace and corrections. | Wing, WingPeers, FpvPeers, FpvHandoverPeers, FpvAiPeers and WingAiPeers. Offline checks cover the motion model and replay of delayed inputs. |
| Camera and optics | The Kestrel has a matte shell and dedicated instruments, contact identifier and day or thermal video. Drone controls stay active with the map open. Hold Alt to use the map pointer. | KestrelSight, FpvAcroPeers and FpvClientView. A bracket identifies a reported contact. The pilot remains responsible for steering. |
| Detection | The drone uses native aircraft reports. Its optical range and magnification are set to two thirds of the game's Cricket sensor. Other units can intercept the drone. The map can show it when detected. | FpvPeers and interception checks. Weapon effectiveness is simulated and depends on whether the drone has been detected. |
| Engineer defenses | Build or crew the VR-96 position. Use F at a bunker or pillbox to operate the guns. The bunker has three choices and the pillbox has two. Leave with F to release the station. | RifleWorksPeers, Fortifications, PortSurvey and PortView. The survey captures each port at the hip and aimed. |
| Indirect fire | The plot shows projectiles from the selected piece while they are airborne. Tracks clear on expiry or when control changes. | Shell positions exercises a client switching between two mortars. |
| HUD scope | The launcher no longer displays the steady-up popup. The regular walking HUD and weapon selection **visual redesign remain deferred** at the player's request. | The equipment numbering and dedicated drone and station screens have changed. |

See [Controls](CONTROLS.md) for role-specific shortcuts and [Start here](START-HERE.md) for installation.
