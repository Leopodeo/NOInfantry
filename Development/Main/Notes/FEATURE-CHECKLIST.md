# NOInfantry 0.9.43 and BattleSpace 0.18.2

## In this build

- AI transport helicopters have automatic, straight, sweeping and tight J-hook, flare, low-level, confined and rolling approach options. Available choices depend on the aircraft and its orders. A human pilot retains control.

- Aircraft use heading-aware game icons on map displays. The vehicle monitor uses the game’s friendly and hostile HUD symbols.
- Kestrel E commits to a bracketed contact and E releases it. Quad and Kestrel signatures, spotting distances and missile exclusions are handled in NOInfantry.
- Direct infantry rounds hit harder against soldiers, and a direct head hit is fatal. BattleSpace distinguishes hits, wounded and killed soldiers.
- Supply restores health and members for a real stock cost. Deployment offers individual squad parachute kits.
- The 7.62 DMR has tighter dispersion and marks through 2,500 m.

## Carried forward

- On foot, Tab toggles the roster and Ctrl+Tab changes soldiers. Vehicle and passenger contexts keep their bindings.
- Unit names omit numeric track suffixes. Reports retain distinct internal identities.
- Last known positions use the stored faction fix. Moving targets require a current report for a live lock. Unarmed objectives and reported missiles appear on more displays.
- Player-controlled vehicle guns and ATGMs can select aircraft. The previous target speed veto is gone.
- Air support includes fixed-wing aircraft, departure field selection, troop transport and cargo planning. The Ibis supports separate front and rear selections or the full cargo hold.
- Passengers on the same aircraft can form a platoon. The first infantry player leads the available AI teams. Other players retain control of their own squads.
- Personal air insertion uses the passenger LZ marker. Mission cards verify their intended recipient.
- Quick middle-click shares a point or contact focus, including through binoculars. Shift + left click saves a separate artillery reference and can refresh an existing contact. The sender can remove their own mark. Other squads receive information without a change of orders.
- Smoke defaults to gray. Equipment offers red, green, purple and yellow using the same stock.
- Native dynamic music uses local infantry combat intensity.
- Stock and BattleSpace support permission-based transfers of deployed squads and supply-funded engineer repairs.
- Binocular requests offer a choice of AI and player aircraft, including optional weapon preferences for each. Pilots keep control and can reply from stock NOInfantry.
- Everyone aboard receives cabin pings. Each author controls their own mark. Passenger pings remain separate from the LZ.
- Both minimaps use faction reports even outside the camera view. Ground surveillance radar now loses range through cover.
- Parachute drops have a 50 m floor above the current surface, including subsequent exits.

See [the test record](TEST-RESULTS.md) for what was exercised during development. Voice actor recording materials remain separate. The individual confirmation sound is built into the expansion.

## Retained features

The named checks below refer to earlier regression coverage, including 0.9.39. Their presence does not indicate a rerun in this build.

## Command and multiplayer

| Feature | What to expect | Checks and limits |
| --- | --- | --- |
| Context controls | Q opens orders. Q and E lean while aiming a firearm. G selects frag then smoke. Ctrl+Tab switches soldier. Tab opens the roster on foot and remains contextual in crew stations. The active role claims conflicting native inputs. | Actions, Remote, command routing checks. Some keyboard and gamepad inputs are simulated. |
| Loadout numbers | Available items start at 1. The receiver follows the other items. Empty pouches keep their numbers. | KitNumbers checks every inventory mask. Squad and weapon identifiers on the network are unchanged. |
| Follow and Hold Fire | The wheel and Q offer Follow. Players can bind a separate shortcut. Followers hurry and tighten spacing. Hold Fire persists across changes of soldier or controller. The platoon's Weapons Free order preserves an individual hold. | Sprint, HoldFirePeers, MedFollow and 94 offline Follow checks. Unreachable terrain can still interrupt a route. |
| Passenger access | Select a squad on the manifest by mouse, wheel or arrows. Boarding, control and LZ decisions coexist. The pilot sees pending requests and can accept or decline. | PilotRequests, Concurrent and ConcurrentReverse. Two real game processes plus simulated additional requests. |
| Passenger motion | Seated soldiers follow the helicopter through turns. You can still stand in the aisle, walk, sit down and switch members. | SeatMotion checks steady flight and SeatReturn covers switching and sitting down. FastSeats, FastAisle and PeerPilot cover high-speed multiplayer. See the test record for results by role. |
| Landing and delivery | L opens the landing map. Pan to place a point and choose an available insertion. Middle mouse pings the cabin. Click your map pin to clear it. The pilot can use a safe touchdown or hover elsewhere. Passenger information includes the crew, destination and ETA. | PilotRequests and JumpLink. Aircraft capabilities, cargo access, speed and height still matter. |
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
| Camera and optics | The Kestrel has a matte shell and dedicated instruments, contact identifier and day or thermal video. Drone controls stay active with the map open. Hold Alt to use the map pointer. | KestrelSight, FpvAcroPeers and FpvClientView. A bracket identifies a reported contact. Use E to commit to or release the bracketed track. Unlocked flight stays manual. |
| Detection | The drone uses native aircraft reports. Its optical range and magnification are set to two thirds of the game's Cricket sensor. Optical gunfire can still intercept a drone. MANPADS and radar or IR missiles cannot engage FPV and Kestrel aircraft. The map can show it when detected. | Fpv and KestrelLock checks. Weapon effectiveness is simulated and depends on whether the drone has been detected. |
| Engineer defenses | Build or crew the VR-96 position. Use F at a bunker or pillbox to operate the guns. The bunker has three choices and the pillbox has two. Leave with F to release the station. | RifleWorksPeers, Fortifications, PortSurvey and PortView. The survey captures each port at the hip and aimed. |
| Indirect fire | The plot shows projectiles from the selected piece while they are airborne. Tracks clear on expiry or when control changes. | The shell test exercises a client switching between two mortars. |
| HUD scope | The launcher no longer displays the steady-up popup. The regular walking display and weapon selection keep their existing layout. | The equipment numbering and dedicated drone and station screens have changed. |

See [Controls](CONTROLS.md) for role-specific shortcuts and [Start here](START-HERE.md) for installation.
