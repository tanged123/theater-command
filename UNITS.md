# Unit reference

Every unit's default price and role. Prices are in millions, so 1000 is 1 B. You can change them in
your own price profile.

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
| Superweapons on the ground | 6 |

Supply trucks and the M12 Jackknife cost 20 and fire control trucks 15.

Everything armed costs its side 0.5% of its price a minute to hold.

## Tech tree

Every unit belongs to a programme. A side has to finish it before it can buy the unit or build the factory that makes it.
AI commanders and the assist follow the same rules. Units a map starts with, aces, and the aircraft a player flies need no research.

| | Tier I, free | Tier II, 3 min | Tier III, 5 min | Tier IV, 8 min | Tier V, 13 min |
| --- | --- | --- | --- | --- | --- |
| Ground | Motor Pool | Main Battle Tanks, Field Artillery, Radar SAMs, Infantry Support | Heavy Armour, Long-Range Fires, Layered Defence, Missile Teams | Superguns | |
| Air | Light Wing | Frontline Fighters, Strike Wing, Air Support | Modern Fighters, Bombers, Airlift and Jamming | Air Dominance, Heavy Bombers | Superplanes |
| Sea | Coastal Force | Escorts | Surface Fleet, Submarines | Carriers, Battle Line, Missile Submarines | Superfleet |
| Strategic | | Recon Satellites | Tactical Nuclear, Launch Site | Strategic Nuclear | Strike Satellites |

- A side works on one programme at a time. It costs no money. The minutes are for one lab.
- Speed is x0.5 without a lab, x1 with one, x1.25 with two, x1.38 with three, and never more than x1.5. Labs make research points for the upgrades at the same rate, but none without a lab.
- A programme that an enemy has already takes 30% less time.
- Superplanes need Air Dominance or Heavy Bombers. The Superfleet needs Carriers, the Battle Line or Missile Submarines.
- Infantry Support and Missile Teams are only there with the mod NO Infantry.
- The other side is warned when a tier V programme begins.
- `Gameplay / ResearchSpeed` in the settings file makes all of it faster or slower, for both sides.

A unit's place comes from its own record, so units of other mods have one too: rank and jobs for aircraft, class and price for
ships, kind and price for vehicles. The rules are in `Economy/CommanderProgrammes.cs`. The upgrades under Research > Upgrades are separate and
cost research points.

## Supply

Ground, air and sea each have a supply. Every unit takes some of it, and bases and buildings raise it. The rule
is the same for players and AI commanders.

| Supply | Start | Each base | Buildings |
| --- | --- | --- | --- |
| Ground | 40 | 20 | Supply Depot 20 a level, vehicle depot 10 a level |
| Air | 12 | 4 | Medium Aircraft Hangar 4, Hardened Aircraft Shelter 2, Helipad 1, those built in the match |
| Sea | 4 | 2 | Naval dock 5 a level |
| Infantry | 6 | 4 | Vehicle depot 2 a level, the upgrade Barracks 2 a level |

| Takes | Ground | Air | Sea |
| --- | --- | --- | --- |
| 1 | Light vehicles, AFVs, radars, fire control | Drones, helicopters | Boats |
| 2 | Tanks, artillery, infrared SAMs, guns against aircraft, standing guns | Other aircraft | Corvettes, frigates |
| 3 | Radar SAMs, nuclear and standing launchers, superweapons | | Destroyers, submarines |
| 4 | | Bombers, superplanes | |
| 6 | | | Carriers, battleships |

The infantry supply is only there with the mod NO Infantry. Every squad you buy takes one of it and no ground supply. The
squads that come with APCs and IFVs take nothing. It ends at 30 a side, whatever bases and depots give
(`Performance / InfantryPerSide`, 0 for no end), and arrives at once.

Supply trucks, builders, aces and the standing weapons a map starts with take nothing. A side that starts with more units
than its supply gets the difference for the whole match.

A Supply Depot costs $150m, its second level $250m and its third $350m. It holds nothing else: no ammunition, no fuel.
AI commanders and the assist raise a supply once less than 15% of it is free (30% while they hold five minutes of income and at least $5b), and strike the enemy's Supply Depots and
naval docks right after its income.

A lost building or base takes its supply along, but no unit. A side over its limit buys nothing more of that kind, and what
is over costs double upkeep.

What new bases and buildings add to the ground supply arrives at 4 points a minute (`Performance / GroundSupplyPerMinute`, 0
for at once), so armies grow over the whole match; the frame rate falls with the vehicles. There is no upper end. AI
commanders build no further Supply Depot while 40 points or more are still on their way.

While you command and fly nothing, the game calculates 40 physics steps a second instead of 60
(`Performance / PhysicsStepsWhileCommanding`, 60 for the game's own rate), which gives more frames in large battles. Flying
and matches with other players keep 60.

Behind the air supply, a side has at most 20 aircraft (`Performance / AircraftPerSide`, 0 for no limit), because each one
costs frame rate.

## Ground

| Unit | Price | Programme | Role |
| --- | --- | --- | --- |
| `LCV25 AA` | 1.3 | Motor Pool | Weakest IR SAM, with a chaingun. |
| `AFV6 AA` | 5.4 | Motor Pool | IR SAM with a chaingun. |
| `Linebreaker SAM` | 28.5 | Motor Pool | IR SAM, no gun. |
| `AFV8 Mobile Air Defense` | 22.5 | Motor Pool | IR SAM that can intercept several missiles at once. |
| `FGA-57 Anvil` | 36 | Motor Pool | Gun air defence. |
| `AeroSentry SPAAG` | 32 | Motor Pool | Gun air defence. |
| `T9K41 Boltstrike` | 100 | Radar SAMs | Radar SAM. |
| `MSV R9 Stratolance Launcher` | 107 | Radar SAMs | Longest-range ground missile. Needs radar trucks. |
| `Type-12 MBT` | 33.6 | Main Battle Tanks | Main battle tank, anti-ground only. |
| `Spearhead MBT` | 45.8 | Heavy Armour | Main battle tank. |
| `HLT Mobile Artillery` | 70 | Field Artillery | Artillery. |
| `MSV MLRS` | 55 | Field Artillery | Rocket artillery. |
| `MSV Ballistic Missile Launcher` | 79 | Long-Range Fires | Fires Piledrivers, two before reloading. |
| `MSV Nuclear Ballistic Missile Launcher` | 188 | Tactical Nuclear | Fires nuclear rounds. Each round also costs uranium. |
| `MSV CRAM` | 80 | Radar SAMs | Gun defence against incoming munitions. |
| `MSV LADS` | 80 | Layered Defence | Laser point defence. |
| `HLT Radar Truck`, `MSV Radar` | 60 | Motor Pool | Mobile radar with the range of a radar station. |
| `HLT Fire Control`, `MSV Fire Control` | 15 | Radar SAMs | Aims radar-guided launchers parked nearby. |
| `M12 Jackknife` | 20 | Motor Pool | Repairs vehicles and builds every construction site. Drives 1.5x its stock top speed. |
| Munitions and fuel trucks | 20 | Motor Pool | Resupply. |

### Infantry

Only with the mod NO Infantry. A squad is one unit, takes one infantry supply and walks at 3.4 m/s, so it is best flown to where
it is needed: it fits a transport's cargo bay and lands there or comes down by parachute.

| Unit | Price | Programme | Role |
| --- | --- | --- | --- |
| `Infantry Machine Gun Position` | 1 | Motor Pool | Three soldiers with a machine gun on a tripod. |
| `Infantry Recon Team` | 1.3 | Motor Pool | Four scouts who see far. |
| `Infantry Squad` | 2.5 | Motor Pool | Eight soldiers with a little of everything. Takes bases. |
| `Assault Squad` | 3 | Infantry Support | Eight soldiers with heavier weapons. Takes bases. |
| `Mortar Team` | 3.5 | Infantry Support | Four soldiers with a mortar. |
| `Infantry AT Squad` | 4 | Missile Teams | Four soldiers with anti-tank missiles and rockets. |
| `Infantry MANPADS Team` | 4 | Missile Teams | Two soldiers with short-range missiles against aircraft. |
| `Paratrooper Infantry Squad` | 5.3 | Infantry Support | Ten soldiers who can guide their parachutes. |

Three upgrades under Research > Upgrades > Army are for squads, those in APCs and IFVs included: Body Armour (8% less damage a
level, five levels), Marksmanship (8% more damage a level, three levels) and Barracks (room for two more squads a level, three levels).

## Stationary launchers

Towed by a truck. They deploy where you leave them and can't move after that.

| Unit | Price | Programme | Mobile equivalent |
| --- | --- | --- | --- |
| `HLT-CRAM` | 42 | Radar SAMs | `MSV CRAM` |
| `HLT-HEL` | 74 | Layered Defence | `MSV LADS` |
| `Boltstrike RAM45 Launcher` | 56 | Radar SAMs | `T9K41 Boltstrike` |
| `StratoLance R9 Launcher` | 100 | Radar SAMs | `MSV R9 Stratolance Launcher` |

## Aircraft

| Aircraft | Spawns from | Price | Programme | Role |
| --- | --- | --- | --- | --- |
| `CI-22 Cricket` | Revetment | 34.5 | Light Wing | Slow support plane, 100 m takeoff, no radar. Fits a carrier deck. |
| `T/A-30 Compass` | Revetment | 65.4 | Light Wing | Trainer and light strike, 300 m takeoff, no radar. |
| `A-19 Brawler` | Revetment | 108 | Strike Wing | Main close air support plane, slow and easy to see, 500 m takeoff. |
| `VT-7 Vagrant` | Revetment | 86.7 | Light Wing | VTOL, 35 km radar, 100 m takeoff. |
| `FS-12 Revoker` |  | 195 | Frontline Fighters | Fighter, 40 km radar, 1200 m takeoff. |
| `FS-20 Vortex` | Hardened Aircraft Shelter | 270 | Frontline Fighters | VTOL fighter, light stealth, 50 km radar. |
| `KR-67 Ifrit` | Hardened Aircraft Shelter | 378 | Modern Fighters | Fragile multirole, 50 km radar, 1200 m takeoff. |
| `EW-25 Medusa` | Medium Aircraft Hangar | 435 | Airlift and Jamming | Electronic warfare and radar picket. |
| `SFB-81 Darkreach` |  | 675 | Heavy Bombers | Heavy bomber, eight Piledrivers. |
| `Alkyon AB-4` | Medium Aircraft Hangar | 900 | Heavy Bombers | Fast deep-strike bomber with a jammer pod, 1200 m takeoff. |
| `UH-90 Ibis` | Helipad | 88.5 | Light Wing | Utility helicopter, 3 cargo bays, sling lifts. |
| `SAH-46 Chicane` | Helipad | 93 | Light Wing | Attack helicopter. |
| `VL-49 Tarantula` | Helipad | 354 | Air Support | Tiltwing transport and gunship, 3 cargo bays. |

## Ships

Bought under Buy > Sea, from a naval dock of any level.

| Ship | Price | Programme |
| --- | --- | --- |
| `Surf Class Patrol Boat` | 32.5 | Coastal Force |
| `Shard Class Corvette` | 237 | Escorts |
| `Argus Class Frigate` | 937 | Escorts |
| `Cursor Class LFD` | 1000 | Surface Fleet |
| `Dynamo Class Destroyer` | 1687 | Surface Fleet |
| `Annex Class Carrier` | 4375 | Carriers |
| `Hyperion Class Carrier` | 4375 | Carriers |

## Buildings

Bought in the Build window. Any other building that is no weapon costs the game's own value, with a minimum of 25.

| Building | Price |
| --- | --- |
| Radar station | 50 |
| Research lab | 600 |
| `Helipad` | 100 |
| Ammunition bunker | 300 |
| `Hardened Aircraft Shelter` | 500 |
| `Medium Aircraft Hangar` | 750 |
| Enrichment plant | 2000 |

