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

## Supply

Ground, air and sea each have a supply. Every unit takes some of it, and bases and buildings raise it without an upper
end. The rule is the same for players and AI commanders.

| Supply | Start | Each base | Buildings |
| --- | --- | --- | --- |
| Ground | 40 | 20 | Supply Depot 20 a level, vehicle depot 10 a level |
| Air | 12 | 4 | Medium Aircraft Hangar 4, Hardened Aircraft Shelter 2, Helipad 1, those built in the match |
| Sea | 4 | 2 | Naval dock 5 a level |

| Takes | Ground | Air | Sea |
| --- | --- | --- | --- |
| 1 | Light vehicles, AFVs, radars, fire control | Drones, helicopters | Boats |
| 2 | Tanks, artillery, infrared SAMs, guns against aircraft, standing guns | Other aircraft | Corvettes, frigates |
| 3 | Radar SAMs, nuclear and standing launchers, superweapons | | Destroyers, submarines |
| 4 | | Bombers, superplanes | |
| 6 | | | Carriers, battleships |

Supply trucks, builders, aces and the standing weapons a map starts with take nothing. A side that starts with more units
than its supply gets the difference for the whole match.

A Supply Depot costs $150m, its second level $250m and its third $350m. It holds nothing else: no ammunition, no fuel.
AI commanders and the assist raise a supply once less than 15% of it is free (30% while they hold five minutes of income and at least $5b), and strike the enemy's Supply Depots and
naval docks right after its income.

A lost building or base takes its supply along, but no unit. A side over its limit buys nothing more of that kind, and what
is over costs double upkeep.

Behind the air supply, a side has at most 20 aircraft (`Performance / AircraftPerSide`, 0 for no limit), because each one
costs frame rate.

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

