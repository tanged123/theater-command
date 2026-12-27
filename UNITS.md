# Unit reference

Every unit's default price and role. Prices are in millions, so 1000 is 1 B. You can change them in
your own price profile.

Tier is the depot level needed to buy a unit. **Auto** means tier 2 if the game's own value for the
unit is 10 or more, and tier 1 if it is less.

## How prices are made

A unit costs its price in the game times one factor for its kind. A unit from another mod follows the same rule, so
two units of one kind keep their order of worth. The numbers below are for the Maximum Yield modpack; without it the
game's own prices are the base.

| Kind | Factor |
| --- | --- |
| Light vehicles and AFVs | 2.5 |
| Tanks | 3 |
| Infrared SAMs | 3 |
| Radars | 3 |
| Guns and lasers against aircraft | 4 |
| Artillery and missile launchers | 5, nuclear ones 12 |
| Radar-guided SAMs | 8 |
| Ships and submarines | 1.25 |
| Aircraft sent from the command view | 3 |
| Standing guns | 4 |
| Standing missile launchers | 4 |
| Superweapons on the ground | 6, after the Superweapon Programme |

Supply trucks and the M12 Jackknife cost 20 and fire control trucks 15.

Everything armed costs its side 0.5% of its price a minute to hold.

## How much a side can field

Every unit takes points from one of three pools, and a side has more points the more bases it holds. The rule is the
same for players and AI commanders. Losing a base takes no units away; nothing more can be bought until there is room.

| Pool | Points | Most | What a unit takes |
| --- | --- | --- | --- |
| Ground | 60, and 20 for each base | 200 | Light vehicles, AFVs, radars and fire control 1; tanks, artillery, infrared SAMs, guns against aircraft and standing guns 2; radar SAMs, nuclear launchers and standing missile launchers 3 |
| Air | 16, and 8 for each base | 48 | Drones and helicopters 1, other aircraft 2, bombers and superplanes 4 |
| Sea | 12, and 6 for each base | 36 | Boats 1, corvettes and frigates 2, destroyers and submarines 3, carriers and battleships 6 |

Supply trucks, builders and aces take no points, and neither do the standing weapons a map starts with.

## Ground

| Unit | Price | Tier | Role |
| --- | --- | --- | --- |
| `LCV25 AA` | 1.3 | 1 | Weakest IR SAM, with a chaingun. |
| `AFV6 AA` | 5.4 | 1 | IR SAM with a chaingun. |
| `Linebreaker SAM` | 28.5 | 2 | IR SAM, no gun. |
| `AFV8 Mobile Air Defense` | 22.5 | 2 | IR SAM that can intercept several missiles at once. |
| `FGA-57 Anvil` | 36 | 2 | Gun air defence. |
| `AeroSentry SPAAG` | 32 | 3 | Gun air defence. |
| `T9K41 Boltstrike` | 100 | 2 | Radar SAM. |
| `MSV R9 Stratolance Launcher` | 107 | 3 | Longest-range ground missile. Needs radar trucks. |
| `Type-12 MBT` | 33.6 | 2 | Main battle tank, anti-ground only. |
| `Spearhead MBT` | 45.8 | 2 | Main battle tank. |
| `HLT Mobile Artillery` | 70 | 2 | Artillery. |
| `MSV MLRS` | 55 | 3 | Rocket artillery. |
| `MSV Ballistic Missile Launcher` | 79 | 2 | Fires Piledrivers, two before reloading. |
| `MSV Nuclear Ballistic Missile Launcher` | 188 | 3 | Fires nuclear rounds. Each round also costs uranium. |
| `MSV CRAM` | 80 | Auto | Gun defence against incoming munitions. |
| `MSV LADS` | 80 | Auto | Laser point defence. |
| `HLT Radar Truck`, `MSV Radar` | 60 | 2 | Mobile radar with the range of a radar station. |
| `HLT Fire Control`, `MSV Fire Control` | 15 | 3 | Aims radar-guided launchers parked nearby. |
| `M12 Jackknife` | 20 | Auto | Repairs vehicles and builds every construction site. Drives 1.5x its stock top speed. |
| Munitions and fuel trucks | 20 | 2 | Resupply. |

## Stationary launchers

Towed by a truck. They deploy where you leave them and can't move after that.

| Unit | Price | Tier | Mobile equivalent |
| --- | --- | --- | --- |
| `HLT-CRAM` | 42 | 2 | `MSV CRAM` |
| `HLT-HEL` | 74 | 2 | `MSV LADS` |
| `Boltstrike RAM45 Launcher` | 56 | 2 | `T9K41 Boltstrike` |
| `StratoLance R9 Launcher` | 100 | 3 | `MSV R9 Stratolance Launcher` |

## Aircraft

| Aircraft | Spawns from | Price | Role |
| --- | --- | --- | --- |
| `CI-22 Cricket` | Revetment | 34.5 | Slow support plane, 100 m takeoff, no radar. Fits a carrier deck. |
| `T/A-30 Compass` | Revetment | 65.4 | Trainer and light strike, 300 m takeoff, no radar. |
| `A-19 Brawler` | Revetment | 108 | Main close air support plane, slow and easy to see, 500 m takeoff. |
| `VT-7 Vagrant` | Revetment | 86.7 | VTOL, 35 km radar, 100 m takeoff. |
| `FS-12 Revoker` | | 195 | Fighter, 40 km radar, 1200 m takeoff. |
| `FS-20 Vortex` | Hardened Aircraft Shelter | 270 | VTOL fighter, light stealth, 50 km radar. |
| `KR-67 Ifrit` | Hardened Aircraft Shelter | 378 | Fragile multirole, 50 km radar, 1200 m takeoff. |
| `EW-25 Medusa` | Medium Aircraft Hangar | 435 | Electronic warfare and radar picket. |
| `SFB-81 Darkreach` | | 675 | Heavy bomber, eight Piledrivers. |
| `Alkyon AB-4` | Medium Aircraft Hangar | 900 | Fast deep-strike bomber with a jammer pod, 1200 m takeoff. |
| `UH-90 Ibis` | Helipad | 88.5 | Utility helicopter, 3 cargo bays, sling lifts. |
| `SAH-46 Chicane` | Helipad | 93 | Attack helicopter. |
| `VL-49 Tarantula` | Helipad | 354 | Tiltwing transport and gunship, 3 cargo bays. |

## Ships

Bought in the NAVAL window. The naval dock's level decides which ships you can buy.

| Ship | Price |
| --- | --- |
| `Surf Class Patrol Boat` | 32.5 |
| `Shard Class Corvette` | 237 |
| `Argus Class Frigate` | 937 |
| `Cursor Class LFD` | 1000 |
| `Dynamo Class Destroyer` | 1687 |
| `Annex Class Carrier` | 4375 |
| `Hyperion Class Carrier` | 4375 |

## Buildings

Bought in the BUILD window. Any other building that is no weapon costs the game's own value, with a minimum of 25.

| Building | Price |
| --- | --- |
| Radar station | 50 |
| Research lab | 600 |
| `Helipad` | 100 |
| Ammunition bunker | 300 |
| `Hardened Aircraft Shelter` | 500 |
| `Medium Aircraft Hangar` | 750 |
| Enrichment plant | 2000 |

