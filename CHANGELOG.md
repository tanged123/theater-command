# Changelog

## Theater Command 0.36.61

- The versions of one vehicle, ship or aircraft share a row in the Buy lists: its name, how many versions, and what they cost. A click lists them under it, and a search opens what it finds. Each version is still bought, researched and ordered by itself.
- The research window names such a vehicle once: "AFV8 (4 versions)". Hovering a programme still lists every unit.
- Which units belong together comes from Modpack Balance 1.88.32 or later and, for aircraft, from NOWT. Without them the lists are as before.

## Theater Command 0.36.60

- Helicopters on a cargo run settle over their landing spot. The heavy CAH-621 Behemoth swung about it at up to 10 m/s all the way down, because the game's hover steers too sharply for a helicopter that is slow to tilt.
- AI sides fly a builder out with the cheapest helicopter that has room for it, no longer with the first in the list, which was a $660m Behemoth.

## Theater Command 0.36.59

- An aircraft you fly yourself takes a base too: land inside the capture ring and stand still. Until now only aircraft sent there from the RTS view, or carrying troops, had any capture strength, so a player's helicopter could sit on a neutral runway for ever. The mission's "Aircraft Capture Strength" applies, and 0 turns it off.

## Theater Command 0.36.58

- FQ-102 Hydras of a commander get off the ground. Their rocket sled pushed some of them along flat on their belly until they stopped about 400 m from the hangar, because it is too weak to lift the nose of a drone that lies on the ground. Once clear of the hangar the nose now gets a push until it is up.
- The log line for a Hydra's launch also says whether it was flown as one body, which the game does far from the camera.

## Theater Command 0.36.57

- A base is taken from anywhere inside its capture ring. The game only looked at part of the ring, often not its eastern or northern side, so a helicopter, a squad or a vehicle standing there was not counted and the base stayed neutral. At Punta Ceniza on Marisol that was about 40% of the ring.
- An AI plane on its way to land at a neutral base and take it is no longer given a bombing target on the way.
- The log says when the capture of a base starts.

## Theater Command 0.36.56

- The log follows the first 45 seconds of each FQ-102 Hydra an AI side launches, up to 12 a match. At one field they stop 400 m from the hangar on open ground, and the log couldn't say why.

## Theater Command 0.36.55

- A base that never had a building for ammunition no longer asks units for any. In The Strait no vehicle could leave Marisol Main and no aircraft could launch from it, so the assist, the AI commander and the player were all stuck. Fuel is still needed, and a base whose bunker was destroyed still needs ammunition.
- A side whose only stores are ships can still launch and deploy after they have sailed.

## Theater Command 0.36.54

- "Unlocked" beside "Can buy" in Buy and Build lists only what needs no more research, also what you can't pay for yet. It is there while research still locks something on the list.

## Theater Command 0.36.53

- Helicopters lift only what their hook can hold. AI commanders bought the BT-01 Thunderbolt to fly builders out because it was the cheapest helicopter with a hook, but it has a light rescue hoist, and every M12 Jackknife broke off at once. They now take one with a strong enough hook, such as the UH-90 Ibis, and a player who picks a load that is too heavy is told so. Rescues with the hoist work as before.

## Theater Command 0.36.52

- FQ-102 Hydras launch only from shelters with a clear way out. Their rocket sled pushes them straight ahead, and at some bases every one of them was stopped right outside the doors and given up. The log names what stands in the way, and the computer tries another base after one failure instead of three.
- An AI commander's turn is spread over three frames: orders, transport flights and purchases. Together they froze the game for up to 0.8 seconds at the start of a match. A part that takes 30 ms or more is named in the log.

## Theater Command 0.36.51

- Infantry has a shape of its own on the large maps, a head over shoulders, with the number of squads beside it. Squads were drawn as tanks, and MANPADS teams as SAMs. Needs Vanilla Markers 1.7.7.
- A squad that rides in a vehicle is no longer counted as a unit beside it on the maps.

## Theater Command 0.36.50

- AI commanders buy squads of soldiers in the modpack too. Equalizer has no entry for squads, which was read as a vehicle that no side may have, so they never bought or flew in any, and saw no use in Infantry Support and Missile Teams.
- A base with a depot gets its squads also when nothing seen so far can be hurt by them.

## Theater Command 0.36.49

- Infantry has a supply of its own, beside Ground, Air and Sea, and takes no ground supply any more. Headquarters support 6 squads, each base 4 and each level of a vehicle depot 2, up to 30 a side (`InfantryPerSide` under Performance, 0 for no end; it replaces `SquadsPerSide`). The squads that come with APCs and IFVs take nothing, as before. AI commanders go on buying squads while their ground supply is used up.
- Infantry in the tech tree: Infantry Support opens assault squads, paratroopers and mortar teams, and Missile Teams after it the squads with anti-tank and anti-aircraft missiles. The plain squad, the machine gun and the scouts need no research. Three upgrades for all squads: Body Armour, Marksmanship and Barracks. AI commanders research them too.
- Without NO Infantry none of this is shown.

## Theater Command 0.36.48

- A squad that rides in a vehicle can be picked in Forces again: a click selects the vehicle and a double click takes the camera there. The row says which vehicle it is in, instead of an old move order.
- Squads inside a vehicle no longer have a mark of their own on top of the vehicle's, and the key for the next idle unit skips them.
- With the Winchester plugin installed, a fighter that has only its gun left goes home to rearm instead of circling until it is shot down. A target, a route or hold fire from you comes first.

## Theater Command 0.36.47

- Squads of soldiers from the mod NO Infantry can be bought at a depot, under Infantry, ordered like any vehicle, flown in by helicopter and dropped by parachute. Each takes one ground supply and belongs to the Motor Pool. The setting `SquadsPerSide` under Performance limits them for both sides, 0 for no limit. Without that mod nothing changes.
- AI commanders keep up to three squads at each base with a depot, chosen against the enemies they have seen. Squads walk to a base that can be taken within two kilometres, and are flown to empty bases that no known enemy stands near. The free squads in APCs and IFVs take no ground supply and stay with their carrier.
- An AI commander's builder now takes off from the field nearest to where it is needed.

## Theater Command 0.36.46

- Shorter single frames in large battles. Every five seconds each depot compared its walls with every vehicle on the map, which took over 8 ms in one frame late in an 88-minute match; the vehicles are now read once for all depots. The look for vehicles that left the ground is spread over 24 frames instead of taking one.

## Theater Command 0.36.44

- Fewer long frames in long matches: when a side has no ground supply left, its depots no longer look over every waiting vehicle every five seconds. That took up to 39 ms in one frame late in an 88-minute match.

## Theater Command 0.36.42

- Fewer single long frames while the assist or a base commander works for you: it no longer reviews the battle and launches an aircraft in the same frame, nor in the same frame as the other side's commander.

## Theater Command 0.36.41

- More frames late in large battles: while you command and fly nothing, the game calculates 40 physics steps a second instead of 60. The battle runs at the same speed. By calculation, 15 frames a second become about 24; this has not been measured in the game yet.
- Flying always has the game's own 60, and so has a match with other players.
- `PhysicsStepsWhileCommanding` under Performance changes it, from 30 to 60. 60 switches it off, at once and during a match.

## Theater Command 0.36.40

- Brings 0.36.38 (a carrier's drones) and 0.36.39 (the map's labels and buttons) together. Nothing else changes.

## Theater Command 0.36.39

- The map's grid letters and numbers stay at its left and top edges, whatever its shape, and keep one size on the small map too. The game placed them for a square map, so on the wide one the letters stood somewhere in the middle. The square under the cursor is in the bottom right corner.
- The map's Radar, Routes and size buttons look like buttons, lit while they are on, and stand inside the map below the numbers instead of hanging over its edge. The large map has one button to shrink it instead of two that did the same.
- The map fills its frame and ends in a straight edge instead of a faded one.

## Theater Command 0.36.38

- Drones that a carrier aircraft launches take no supply and cost no upkeep of their own, and AI commanders leave them to their carrier. A click on a drone selects its carrier. They still count toward the most aircraft a side may have in the air, because they cost as much frame time as any other. Needs the pack's Drone Orders plugin. Nothing changes without it.
- A carrier's drones work for the task its carrier has: they hunt in its patrol area, fight aircraft, go for ground targets or stay aboard, and the carrier keeps its distance. There is nothing to order for that.
- The unit bar has three more buttons for a carrier with drones: Send drones, then a click on an enemy or a place, Keep close and Recall drones. A second click on the same button lets the drones follow the task again. Only the host of a match has them.
- The command feed for other mods has these orders as "order.drones.send", "order.drones.keep" and "order.drones.recall".

## Theater Command 0.36.37

- Ground supply has no upper limit again. Instead, what bases and depots add arrives at 4 points a minute, for you and for AI commanders, so armies grow over the whole match. A side starts with everything its bases give at that moment, and a lost building still takes its share at once.
- The supply window shows how fast it grows. AI commanders stop building Supply Depots while 40 points or more are still on their way.
- `GroundSupplyPerMinute` under Performance changes the pace, 0 for at once. It replaces `GroundSupplyMax`; a value of that still in the settings file does nothing.

## Theater Command 0.36.36

- Hover texts and other boxes that grow with their text no longer cut off its first and last line. A line that only just fitted when measured could break when drawn, and the box was then a line too short.

## Theater Command 0.36.35

- The headings Health and Ammo in Forces stay on one line. They were a hair wider than their columns, so each broke in two and was cut off. Now they also stand over their columns when the list is short. The remarks in the order menu can't break that way any more either.

## Theater Command 0.36.34

- Ground supply now counts up to 200 for each side, however many depots a side builds, so that long matches stay smoother. In the last long matches it reached 450 to 580. That is still about 130 to 150 vehicles a side.
- The rule is the same for you and for AI commanders. No unit is removed: you can send more as soon as you lose some, and the supply window says when you are at the most.
- Air and sea supply are as before. Change the limit with `GroundSupplyMax` under Performance in the settings, 0 for none.

## Theater Command 0.36.33

- When you order several aircraft from one airfield, the rest of the flight no longer waits for good behind the first one if Ground Traffic keeps computer sides from launching that type there, such as an A-10E on a short runway. They still wait while the line to the runway is full.

## Theater Command 0.36.32

- The command view costs less in very large battles. The marks over units read the camera once a frame instead of once for every unit, and one that hasn't moved isn't drawn again. The groups on the map and over the world, and the route lines, are worked out less often while the frame rate is low.
- Nothing about the units themselves changes, and marks still follow their units in every frame.
- Buildings keep clear of the ground beyond both ends of a runway, 200 metres of it, so that an aircraft that lifts off late doesn't roll into one.
- The cost line in the log now also names the windows, the marks over units and the marks on the map.

## Theater Command 0.36.31

- Rockets stand on a launch pad: a concrete pad with a lattice tower, three arms, a red light and fuel tanks, made of the game's own pieces. Both sides get one, on every map. Until now the rocket stood on bare ground.
- Shots, aircraft and vehicles hit the pad and the tower, but neither can be destroyed. What stops the launches is still the rocket itself or the building beside it.
- A launch site needs more room beside it than before: about 44 metres square of fairly level ground, away from roads and runways. It looks for that up to 160 metres away.
- Leaving a match while vehicles were grouped on the map no longer writes an error to the log.

## Theater Command 0.36.30

- Rockets on their way stand in a small panel under the top bar, one line for each side's: how far it is, and a countdown to its launch, orbit or impact. A click goes to the rocket if your side knows where it is. In the command view this replaces the line Star Front writes there itself, in the game's message font.
- The words over a place in the news, such as "Enemy rocket is on the pad", are white and stand still, and words over marks have a soft shadow instead of a hard black edge.
- The messages of the God difficulty are in the windows' font.

## Theater Command 0.36.29

- You can call your aces. Once your side's bar under Aces is full it lights up, and a click on it shows the button Call aces. The squadron comes as soon as the enemy has an aircraft in the air. AI commanders call theirs too, when you have three aircraft up or are flying yourself.
- A squadron uses the bar up, so it has to fill again. Aces still come by themselves now and then if nobody calls.
- The bar fills much faster in missions made for commanding: a kill by a commanded unit counts eight times as much for a side's first squadron. The second squadron takes twice as many kills as the first, the third three times.
- In those missions the aces fit the state of the match. They fly ordinary fighters until a side has researched Modern Fighters or Bombers, then advanced jets. Superplanes come now and then once a side has Air Dominance or Heavy Bombers, and always after Superplanes. Other missions are unchanged.

## Theater Command 0.36.28

- The shapes of vehicles on the maps have no dark square behind them any more. Shapes and numbers are plain, with nothing dark behind or around them.
- Marks on the maps keep their size on the screen at every zoom. They swelled and shrank for a moment while you zoomed, and large buildings grew as you zoomed in. The number on a group of ships is as small as the numbers of vehicles.
- Sounds of other mods that load before Theater Command stay audible. Raising the number of sounds restarts the game's audio, which emptied recordings those mods had already read. It now happens before any other mod starts, in a small plugin of its own: `TheaterCommandSound.dll`, which belongs in the same folder as `TheaterCommand.dll`. The setting is still `RealAudioVoices`.

## Theater Command 0.36.27

- What a button does, shown when you point at it, lies over every window. It could end up behind the map's bar or another panel, and inside a small window it had to squeeze in.
- The map has no title bar any more. Radar, Routes, Large and X stand in its top right corner, and the six dots beside them move it.
- The map fills its place to the edge, so it lines up with the panels under it, and route lines end at its edge.
- A right click on the map's own buttons no longer gives an order.

## Theater Command 0.36.26

- The command view's map has the panels' dark as its background, solid, and the names and grid numbers on it are in the windows' font instead of the game's typewriter font. It stays green.

## Theater Command 0.36.25

- Unit bans and the army draft list their units as rows, like Buy, with a search field and the kinds as words above it. A wider screen gets another column. What you voted for or drafted stays lit in the list. The coloured bars are gone.
- Group presets opens beside the map instead of over it. A click on a saved preset opens it, and each has one button, Spawn. Delete stands below the board, for the preset that is open.
- Diplomacy is wider, so a long faction name stays on one line, and the archive reads as a list.
- The price editor's kinds are plain words, and a changed price has its unit's name in gold.
- Text that ran out of its box in the tutorial, the draft and the price editor fits.

## Theater Command 0.36.24

- The game's own full map groups vehicles as the command view's map does, in every mission: one solid shape per type, each with its number, and the game's single marks again as you zoom in. Ships and parked aircraft of one side that would cover each other share the game's mark with a number. Targets and your own aircraft always keep their own mark, and a click on a group picks one unit at a time. The minimap is unchanged.

## Theater Command 0.36.22

- The alerts window stays in the command view. It used to open over the instruments while you flew. A pilot now gets the important news as a short line where the game reports everything else about the aircraft: a base or ship under attack, a base being captured, a rocket or superweapon, and the enemy working on one. Losses and captured bases are left out there, because the game tells them already.
- In the cockpit, marks for a ping, an objective or a base being captured outside your view stay near the middle instead of at the screen's edge, where the instruments are.
- The tutorial's card stands in the bottom left corner while you fly.

## Theater Command 0.36.21

- The command view uses an ultrawide screen better. The map and the alerts are 400 wide instead of 340, the upgrades page of Research shows its whole tree instead of cutting it off at the right, and the tech tree and Forces are wide enough that names and tasks are no longer cut. A selection of several types shows five of them in a row.
- Panels stand 24 from the left and right edge there, as in NOWT's menus. Other screen shapes keep their layout.
- Windows follow the screen when its size changes, as when the game starts at 1920 x 1080 and switches to 3440 x 1440: the map stayed where the smaller screen had ended.
- The name of a unit type in a mixed selection gets smaller before it is cut.

## Theater Command 0.36.20

- The command view's map shows what a group is made of: one solid shape per type of vehicle, side by side, each with its number. There are eight shapes: tank, light vehicle, AA gun, SAM, radar, artillery, command and supply. A click anywhere on the group picks all of it, and groups still come apart as you zoom in. Aircraft, ships and buildings keep the game's own marks, and so does the game's own map.

## Theater Command 0.36.19

- Buy lists one row per vehicle, aircraft and ship, with its symbol, full name and price, as the hangar does, instead of three pictures beside each other. It opens with every group listed under its name, superplanes last; a click on a group shows only that one, and "All" goes back.

## Theater Command 0.36.18

- When the key for the command view is pressed and nothing opens, the log says why: a text field has the keyboard, or no side is chosen yet. No such line means the press never reached the game.
- Units share a mark with a number on the command view's map only. The game's own full map shows every unit by itself again, as in the plain game.

## Theater Command 0.36.17

- A calmer look for every panel of the command view: flat dark panels without frames, side bars, dividers or nested boxes, words in normal case, and more room between lines. Names and numbers are white, the rest is dim, and at most one button per panel is gold: the one that goes ahead. A main button that can't be pressed yet no longer stands out.
- Buy shows vehicles, aircraft and ships as pictures with name and price, three to a row, with their groups as words above the list. Search and "Can buy" stay in view.
- Research names are larger and the tech tree's lines are quiet; finished programmes have a green symbol, queued ones a number.
- Tabs, filters and settings pages are plain words, white while open. All panels use one typeface.
- Below 1280 x 900 every panel shrinks with the screen (it was 1280 x 800), so that nothing is cut off on a small stream.

## Theater Command 0.36.16

- The first search for a landing spot no longer stops the game for about 0.14 seconds. The map's trees are now sorted beside the game from the start of the mission.
- When a hangar or ship turns down an aircraft at the launch itself, AI commanders stop sending that type from there for ten minutes instead of trying again at once. A frigate had refused the same two helicopters ten times in a few minutes. The log now says what each hangar answered.

## Theater Command 0.36.15

- The command view fits small and narrow screens, such as 1024 x 768 over a stream. The tabs, the assist, MAP and SETTINGS ran off the right edge there. Where the strip along the top is too narrow for everything on it, the tabs get a row of their own, and below 1280 x 800 every panel shrinks with the screen. The strip along the bottom shows only the key hints that fit whole.
- The UI scale setting stops where the panels would no longer fit: at 135% on a 1080p screen. Nothing changes at 100% on screens of 1600 x 900 and up.

## Theater Command 0.36.14

- An FQ-102 Hydra whose launch sled doesn't get it into the air counts as a failed takeoff in every case, so AI commanders stop sending the type from that airfield after three in a row. One that had already turned to land was missed. The log now says what its sled did and how far the drone got.

## Theater Command 0.36.13

- Units in the command view wear the game's own marks again, as missiles always did, instead of the flat symbols of the map, which looked wrong from any angle but straight above. Marks that would cover each other still share one with a number, and the map keeps its symbols.
- A unit's mark fades out as the camera comes close enough to see the unit itself. The unit can still be clicked and boxed.

## Theater Command 0.36.12

- Missions with the "Faction arsenals" option on, which keeps Boscali to western units and Primeva to eastern ones, keep to it in the command view too. The depot, hangar, dock, factory and cargo lists leave out the other side's units, orders for them are refused, and AI commanders buy, build and research for their own only. Needs Equalizer 2.7.26. Nothing changes on other missions.

## Theater Command 0.36.11

- For map makers: on a map tagged Theater Command, a vehicle or ship whose unique name starts with "Convoy " belongs to the mission like "Column " and "Site " ones, and the player on its side can't order, fire or scrap it either. It can still be selected, followed and protected.
- Munitions trucks and repair vehicles with these names keep to the mission's waypoints. The game could stop a munitions truck at the start or send it off to rearm someone, and a repair vehicle could leave for the nearest damage or building site.

## Theater Command 0.36.10

- For map makers: the mission tag "GC Home <airbase>", with the airbase's unique name, makes that base the home of the side that holds it at the start. One tag per side. Without it the first base in the side's list is home, as before.
- For map makers: on a map tagged Theater Command, AI commanders and the assist leave vehicles and ships alone whose unique name starts with "Column " or "Site ", so that they keep to the mission's waypoints or stand guard where they are. The game's own habit of driving a vehicle without orders at the nearest enemy is off for them too.

## Theater Command 0.36.9

- AI commanders and the assist research programmes on every mission. They need a base to plan from, and only the mod's own duels gave them one, so on ordinary missions, on Champions and on maps with "GC Objectives Win" they never got past the units that are free from the start. They now use a base they hold, on land if there is one, and move to another when it is lost.
- With a base to plan from they can also build enrichment plants and launch sites there, late and under the same conditions as on a duel.

## Theater Command 0.36.8

- Enemy marks in the command view no longer blink. A mark used to vanish eight seconds after your side lost sight of the unit and pop up again with the next sighting, so units at the edge of detection flashed. It now stays, dimmed, where the unit was last seen: for a minute, or for good if it is a building. A dimmed mark can be attacked but not selected.
- The log counts how often enemies were lost and found again.

## Theater Command 0.36.7

- FQ-102 Hydras leave shelters and hangars again. Their rocket sled waits for the doors to open, and the drone's pilot often gave up in those seconds because it stood still.
- On maps with an ordinary starting balance, AI commanders and the assist bring two Gas Export Terminals to the top level before they save for their first research lab. They used to put their first $600m into the lab, and earned next to nothing for the first half hour.
- Repair times over a damaged base no longer cover each other. Buildings close together share one line that counts them, as new building sites do.

## Theater Command 0.36.6

- AI commanders use the helicopters they buy to fly builders to a base or a dock. The helicopter got its job up to a minute after launch, but lands again after about 50 seconds without one, so most were paid for and put away unused. Now it gets the job within seconds.
- The log says so when such a helicopter finds nothing to carry.

## Theater Command 0.36.4

- AI commanders buy at most four patrol boats and landing craft. They used to fill all ten places of their fleet with them before their research opened corvettes and frigates, which then found no room.

## Theater Command 0.36.3

- No more runs of slow frames when an army sets out or is called back. Each vehicle's order searches the way along the roads, and the game's own search sorts every junction of the map again at each step. The mod now does that search with a queue, with the same result in a fraction of the time, for every vehicle and ship in the match. Orders also share a time limit per frame.
- A rich AI commander, and a rich side's assist, puts stronger vehicles into its army. It used to fill its ground supply with the cheapest trucks while its money piled up.
- AI commanders stop sending FQ-102 Hydras from a base where they never get out of the shelter.
- The log says how often a part of the mod took more than 8 ms in one frame, and names the size of the sound buffer.

## Theater Command 0.36.2

- Extra research labs help less, so that a rich side can't rush through the tech tree: x1.25 with two, x1.38 with three and never more than x1.5. It was x1.5, x1.75 and up to x2. One lab works as fast as before.
- The same now goes for the upgrades. Every lab used to make as many research points as the first one, so three labs got three times as much done.
- AI commanders and the assist spread their research. In the first match both sides did nothing but aircraft and fought on with their oldest tanks.
- The assist picks its next programme at once instead of up to a minute later. If you take one off the queue, it leaves the next choice to you for a minute.

## Theater Command 0.36.1

- The units' symbols over the world have their proper size again. They were about 30 times too big, so that one symbol covered the screen: the game's "Unit icon size" is a width in pixels, and it was used as a factor.
- "Unit icon size" now makes the symbols from half to twice as big, with 30 as the normal size.
- The sign for a launcher without a radar is visible on the symbols again. It was drawn two pixels wide.

## Theater Command 0.36.0

- Tech tree. Every unit on land, at sea and in the air now needs research as well as money: 28 programmes in five tiers, from main battle tanks (3 minutes with one lab) to superplanes, supercarriers and strike satellites (13 minutes). A programme also opens the factories for its units. The first tier is free.
- A side works on one programme at a time. More labs make it faster, up to twice the speed of one, and without a lab it goes at half speed. A programme the enemy already has takes 30% less time.
- The other side is warned when a programme of the last tier begins, not only when it is done.
- AI commanders and the assist follow the same tree. They choose by what the enemy fields, what their bases can launch and what they can pay for.
- The aircraft you fly yourself needs no research. Units a map starts with and aces are not affected either.
- Vehicle depot and naval dock levels no longer decide what you can buy. They still raise your supply. AI commanders therefore no longer upgrade vehicle depots.
- Research opens on the tree. The upgrades are on a second page, and those that used to open units come with their programme. Recon satellites and clearance for nuclear weapons are programmes too.
- Price profiles no longer hold a depot tier for each vehicle. Older profiles still load.
- New setting `Gameplay / ResearchSpeed` for how fast the tree goes, for both sides.

## Theater Command 0.35.8

- A helicopter with a slung load looks at its spot again when it gets there. If a building site or a vehicle has taken it by then, it sets the load down on the next free ground instead of hanging over it and letting go.
- Slung loads keep 9 m clear of buildings and vehicles instead of 6 m, so a swinging truck no longer comes down on a roof.
- A helicopter that lands with cargo settles over its spot first and then sinks at 2 m/s. It used to start down while still moving, at the speed where rotors lose their lift.
- The log now says when a helicopter finished its cargo run and how fast it touched down.

## Theater Command 0.35.7

- AI commanders and the assist stop adding gold mines and other income once they hold five minutes of income and at least $5b. That money goes into supply, factories, the dock and stronger units. A lost income building is still replaced.
- While it is that rich, a side raises a supply as soon as less than 30% of it is free, instead of 15%.
- AI commanders only choose aircraft that their free air supply has room for. They used to pick one, have the launch refused and lose the turn.
- A supply building raised a level counts at once, so the next decision in the same review sees it.
- The log no longer ends a refused launch with two full stops.

## Theater Command 0.35.6

- The aces of both sides are in one place only: the list behind ACES in the top strip. Forces no longer lists the squadrons a second time.
- With several squadrons up on one side, each is one line with its name and how many are left. A click opens its pilots.
- SELECT beside a squadron selects all of its aircraft in sight, ours or theirs, as the line in Forces did.

## Theater Command 0.35.4

- An AI commander replaces a builder that drives about without getting nearer to its building site for two minutes. Only one that stood still was replaced before, so some sites waited more than ten minutes and were given up.
- Modpack Test RTS and its swapped version no longer hold AI armies at 100 vehicles. The unit cap is at its highest step, so supply sets the size of an army.

## Theater Command 0.35.3

- A helicopter carrying a vehicle on its hook to a building site in the hills no longer puts it on top of the blueprint and lets it fall. Without level ground nearby it takes the flattest free spot.
- An AI commander's new gunship that is already on its way back to its pad when it gets its first task breaks the landing off and flies out.

## Theater Command 0.35.1

- Aces carry a small white spade at the corner of their mark instead of a gold ring, which looked like the ring round a jammed aircraft. It is the same on the map, over the world and in Forces.
- An ace has one name everywhere, that of its squadron, such as Ochre II. The unit bar, alerts and radio captions could show a call sign from Overwatch instead.

## Theater Command 0.35.0

- Aces, with NO Aces High installed. A small mark in the top strip shows how many aces are up, ours in green and theirs in red. While none are, its thin line shows how near the next squadron is.
- A click on it lists every pilot of both sides: up or down, and what they fly. A click on a pilot selects the aircraft and follows it. Enemy aces your side doesn't see stand there as not in sight.

## Theater Command 0.34.6

- One mark per group on the map: units of one side that would touch share the symbol of their most common kind, with the total number. Before, each kind had its own mark. Selected units, flying aircraft and aces stay apart.
- The command view shows the same map symbols over the world instead of the game's frames, grouped the same way. A click on a mark with a number selects all its units. The cockpit keeps the game's marks.
- Groups split up and join while you zoom, not a moment later.
- The game's own full map groups its marks the same way. A click on a group there still picks one unit.
- Groups are laid out for the size the marks really have, so larger marks from another plugin no longer cover each other.
- The number on a grouped mark has a dark edge instead of a box.
- Building sites close together on the screen share one line, such as "7 SITES: 1 BUILDING, 6 BUILDERS COMING". A single site now says whether its builder is on the way or it has none.

## Theater Command 0.34.5

- The sign that names the followed unit is dark with a gold edge again. It was filled with gold, so FOLLOWING and LET GO could not be read.

## Theater Command 0.34.4

- A ground vehicle that ends up more than 60 m in the air without a parachute, a hook or a transport is put back on the ground, near the place where it last stood. The log names it.

## Theater Command 0.34.2

- The map draws a gold line from the vehicle depot or naval dock picked in Buy to its rally point.
- Buy > Air no longer offers aircraft that no autopilot can handle, such as the Ka-50 and the PW-Mk.I.

## Theater Command 0.34.1

- The map no longer piles up marks. Units of one side that stand close together share a small block with one mark per kind and the number of units. Zooming in takes it apart. A click on a mark with a number selects all its units. Flying aircraft keep their own marks.
- Buildings have smaller marks on the command view's map.

## Theater Command 0.34.0

- Supply. Ground, air and sea each have one, every unit takes some, and Buy and Build show how many more of a unit you can support. Bases, vehicle depots, naval docks, hangars, shelters and helipads raise it, without an upper end. It replaces the limit for radar-guided SAM launchers, and AI commanders play by the same rule.
- Three bars in the top strip show what is in use: green, yellow from 85%, red when full. A click on one lists what gives and what uses that supply, with buttons to level up a building or place a new one.
- When a unit doesn't fit, Buy says what raises the limit and has the button for it.
- The Supply Depot is new under Build > New ($150m): 20 ground supply, and as much again for each of two upgrades ($250m, $350m). The containers beside its door show its level.
- AI commanders and your assist raise a supply before it runs out: they level up what they have first, then build. They strike the enemy's Supply Depots and docks right after its income.
- A lost building or base takes its supply along. Your units stay, but what is over the limit costs double upkeep.
- At most 20 aircraft per side for the frame rate, players included (`Performance / AircraftPerSide`, 0 for no limit). It replaces `AiAircraftPerSide`.

## Theater Command 0.33.4

- An aircraft that lost a part in a hard landing goes back to stock instead of taking off again.
- When another depot is nearer to the rally point you set, Buy > Ground offers it with a NEAREST button beside FROM. The rally point comes along.
- Aircraft of an ace squadron have a gold ring on the map, an enemy's only while your side knows where it is.

## Theater Command 0.33.3

- An aircraft that is still far above its landing speed just before the runway goes around and tries again, at most three times. Su-25s came in up to 40 percent too fast, the likely cause of their damage on landing.
- The log says how fast and how hard each aircraft touches down.

## Theater Command 0.33.1

- Cargo planes can land. **LAND** sends a plane to your runway nearest to the point you click, if it is long enough. Vehicles drive on to the point by themselves, containers stay at the airfield, and the plane goes back into stock there.
- While you pick, the runway is outlined and the way the vehicles drive is shown. A click asks: land at that airfield, or airdrop here. Known enemy air defence at the airfield is named.
- If the airfield is lost on the way, the plane goes to the next one that fits. With none left it brings the cargo home.
- Planes may load cargo without a parachute; it can then only be landed.
- **DROP IN FLIGHT** is refused when part of the cargo has no parachute.

## Theater Command 0.33.0

- Orbital rockets, with the Star Front mod installed. Research the Orbital Programme (STRATEGIC, after the Superweapon Programme), build a Launch Site under Build > New and launch from Build > Yours.
- A radar satellite shows the enemy's aircraft and ships it passes over, for 20 minutes and one at a time. A strike satellite hits one enemy base once. A side can launch every 30 minutes.
- Both sides are told of a rocket on its pad, its liftoff and the base a strike is aimed at. The rocket stands on the pad for 7 minutes and can be destroyed there. The price is not paid back.
- AI commanders research it, buy launches and attack the enemy's rocket on its pad.
- Star Front's own free launches are off for these pads only. Without the mod, or after an update that changes it, the launch site and its research are left out and the log says so once.
- Research that opens units names them, such as the superplanes and ships of the Superweapon Programme. The tooltip lists every one.

## Theater Command 0.32.3

- The command view and BUY > Air open without a pause. What took a third of a second at the first opening is now done in small pieces in the menu and while a mission loads, and the list of aircraft is worked out once instead of twice, without going through every cargo load again. The log says "Command view prepared" with the time it took.

## Theater Command 0.32.2

- While you pick where a helicopter lands, a ring on the ground shows whether it can: green for a good spot, red with the reason for a bad one. Rest the mouse on a bad place and the nearest good spot within 300 m shows too.
- A click on a bad place asks: land at the good spot, or airdrop here. A place in range and in sight of known enemy air defence asks as well, and names the unit.
- Cargo destinations can be clicked on the map too, as the hint always said.
- A helicopter that finds no place to land any more brings its cargo home and says so.

## Theater Command 0.32.1

- A helicopter or tiltrotor told to land takes the nearest good spot to its LZ, up to 300 m away, instead of the game's random points. The ground has to be level under the whole aircraft and free of trees, runways, blueprints, water, buildings, units and wrecks.
- It looks at the spot again on the way in and takes another one if something stands there by then.
- Troop landings at an airbase use the same check, so they no longer set down among trees.
- The log says how far from its LZ it lands, and why it gave a spot up.

## Theater Command 0.32.0

- News in ALERTS is shown in full for 20 seconds. Then the important lines stay as one line each, and the rest becomes a number in the title bar until the mouse is on the panel.
- The lists in BUY and BUILD unfold one group at a time, and the side windows stop growing earlier, so more of the battlefield stays free.
- RESEARCH is narrower. Its queue is a row of cards under the tree and takes no room while it is empty.
- FORCES is a little narrower, SETTINGS is only as tall as the open page, and the map and the alerts are narrower on screens that are not ultrawide.

## Theater Command 0.31.1

- Forces lists the ace squadrons that are up on either side: name, aircraft and how many are left. A click selects them, a double click follows. Enemy aces can be clicked only while your side sees them.
- Under ENEMY in Forces, the unit symbols are in the enemy's colour.

## Theater Command 0.31.0

- Tanks, troop carriers and light vehicles cost about twice as much as before, ships and submarines about 30% less and superguns half.
- Everything armed costs 0.5% of its price a minute to hold, instead of 1% for air defence and artillery only.

## Theater Command 0.30.1

- Cargo planes no longer fly their run like a fighter. The game's own airdrop AI has them now: 200 m up, slow enough for the ramp to open, no steep turns, no dodging at treetop height. In a match two laden MC-260s arrived at 200 m/s, dropped nothing and hit the ground beside their zone.
- They line up on the drop point and hold their heading until the last load is out. A plane that comes in too fast or crooked flies on and comes round again; one that can't drop within three minutes brings its cargo home instead of circling.
- Loads are let go a little before the point, because they still travel forward under the parachute.
- The log has a "Cargo flight:" line every five seconds near the drop point with height, speed and bank.
- StarFront's launch pad and rocket are not in Build for now.

## Theater Command 0.30.0

- The windows take far less of the screen. Buy, Build and Forces are one narrow column, Research is smaller, and each is only as tall as what is in it. The top and bottom strips are slimmer, and the bottom one is only as wide as its key hints. Sizes dragged before are reset once.
- The map starts at 320 pixels instead of 540 and shows no title. Drag its corner for a larger one, or press LARGE.
- Alerts show at most five lines. How many units are idle or low on ammunition stands in the panel's title bar.
- The rally point is set in Buy only. The buttons for it in the unit bar are gone; a right click with only the depot or dock selected still does the same.
- Marks and lines of the world are no longer drawn across the map, the unit bar or NOWT's weapon and cargo panels, and a refusal shows between the open windows.
- The green banner for a base commander's new rank is gone; the alert stays.
- On the map, radar rings and the land are dimmer so that the units stand out, and the game's tiny speed and height texts are hidden.
- A list drops the price of something locked rather than shrinking its name until it can't be read.
- Build > Commanders is called BASE COMMANDERS and says where the assist for the whole side is.

## Theater Command 0.29.1

- A drag with the right mouse button turns the view everywhere, not only while following a unit. A short right click is still the order and holding it still the list. The middle button keeps working.
- Turning has the speed, smoothing and inversion of the game's own view settings. The setting LookSensitivity is gone.

## Theater Command 0.29.0

- Ground units cost what they are worth beside aircraft and tanks. Radar-guided SAMs cost about a quarter of before, artillery and missile launchers less than half, and radars, guns and lasers against aircraft about two thirds. A battery with its radars costs about as much as one good fighter.
- A side can field 12 radar-guided SAM launchers for each base it holds, and 40 at most. The rule is the same for players and AI commanders.

## Theater Command 0.28.0

- Following a unit works like the game's own orbit camera. The unit stays in the middle, the view turns with its heading, a drag with the right mouse button circles it and the wheel zooms, with the sensitivity, smoothing, inversion and bindings from the game's settings. The wheel reaches farther out than the game's, to 1.5 km.
- The movement keys no longer lose the unit. While following they move the camera around it: left and right circle, up and down raise and lower, forward and back go closer and farther off.
- A sign under the top strip names the unit and the key that lets go. Hold Space to follow, tap it to let go. A click on the map, an alert or a saved view ends it too, and a second click on another unit on a map or in a list moves over to that one.
- Selecting other units and giving orders leaves the camera where it is. A short right click is still the order and holding it still the list.
- When the unit is destroyed, goes back into its hangar or, for an enemy, gets out of sight, the sign says so and the camera stays where it was.
- The settings FollowSmoothing and FollowLeadSeconds are gone.

## Theater Command 0.26.1

- Buy > Air starts with one of the hangar's ready-made loadouts, the same that NOWT's weapon picker lists, under the same name and written the same way. The task chooses which: Fight air takes Air to air, Strike takes Strike, and so on, until you pick one yourself. The mod's own role presets are left only for an aircraft without a ready-made list.
- AI commanders take their anti-ship and radar-hunting loadouts from that list too, and build one only where it has nothing for the job.

## Theater Command 0.26.0

- New: ASSIST in the top bar. Your own side's AI commander works beside you: it buys, restocks depots, builds, researches, and leads ground, air and sea units. Each of these can be switched off with the + beside it. It starts off.
- The assist leaves alone what you do: units you order, stop, launch or buy are yours until their order has been done for two minutes or you press GIVE TO ASSIST. It doesn't scrap or move your buildings, adds research only while your queue is empty, never uses nuclear weapons, and spends only its share of the income (you keep 25%, or what you set).
- Base commanders no longer stand idle beside a full treasury. Their pay is a share of your net income, or of 2% of the treasury a minute where that is more, and GIVE lets one spend more at once. Their line says what they bought, what they save for, or why they buy nothing.
- With an AI commander on both sides, the side you take over keeps the income the map gives it. It dropped to nothing before.
- An empty depot no longer stops a purchase. A vehicle or aircraft buys the fuel and ammo the depots around it lack, for exactly the missing amount, and Buy shows it in the price.
- Aircraft and vehicles the pack hides from the hangar are not for sale and stay out of the AI's roster.

## Theater Command 0.25.0

- With a NOWT that has it, the units you select stand in the same bar as a unit you spectate, with their orders in it. Without it, this mod's own panel stays.
- Buildings and research have a symbol of their own each, one drawn set in Build, Research, Forces and on the marks. Units use the same symbol in every list.
- Weapons are picked in NOWT's hangar list, opened with CHANGE beside the Buy window: its ready-made and saved loadouts, the weapon in 3D, and the reason when one is not to be had. Loadouts saved here before are taken over. Without that NOWT the old two tabs stay.
- Other mods can ask which part of the command view is free. NOWT shows the radio with the last few calls there, and the ace squadrons that hunt your side.

## Theater Command 0.24.0

- The separate transport window is gone. Pick a transport in Buy > Air and its task is CARGO; RESCUE is a task beside it. Aircraft, airfields, price and launch button are where they are for every other flight.
- With a NOWT that has it, LOAD opens NOWT's cargo panel beside the window, the one from its hangar: the bay drawn from above, units in groups with their symbol, weight and price, and the reason when one can't come along. Without it, each bay has a plain list.
- Where the screen is too narrow for both, the map makes room while the cargo panel is open.

## Theater Command 0.23.0

What the first commanded match on 0.19.0 showed.

- Text shows in the mod's own fonts and in the colours it was meant to have. The game's window text ignored the font files and came out at half its brightness.
- Marks stay on their units while the camera moves. They were placed before the camera and ran a frame behind.
- The alerts panel is new. Important news stands on top and stays, each fight is one line that is kept up to date, and small losses are a count. Shells and missiles are not reported. An alert with a place also pulses on the map and in the world, and a click on any line takes the camera to the unit or the place and centres the map on it.
- Events that Radio Director speaks about get an alert of their own.
- With Overwatch installed, every unit of your side carries a call sign, vehicles too, and its radio goes on while you command without an aircraft.
- Buy says which depot or dock an order comes out of, lets you change it or go there, and marks it in the world. Depots and docks are named after their base.
- Whatever needs research names the steps that are missing and queues them all with one click. Superplanes and aircraft of their class need the Superweapon Programme for players too.
- The large map has a window of its own that nothing covers. A click selects, a double click goes to the unit and follows it, on both maps.
- ROUTES also shows where units go that the game moves by itself, one line for units that travel together.
- An enemy you select is shown in red, with what your side can know about it.
- The bottom bar no longer repeats the windows of the top bar, and MAP has its place in the top bar.
- Prices hold when another mod sets its own again after the match has started. Units such as the Patriot and the Buk had stayed at a thirtieth of their price.
- Loadouts count every pylon of a set.
- A rich AI commander picks its aircraft from everything on offer, not first from what its plants made, and buys against ships only as far as ships are what it faces. In a long match it had launched the same three types over and over.

## Theater Command 0.22.1

- A helicopter whose sling load is caught on something no longer drops it from the air. It climbs until the rope hangs straight and sets the load down beside the old spot, twice if needed. In a match an Ibis let a builder vehicle go 12 m up.
- The log says how the load hung and what was under it.

## Theater Command 0.22.0

- Transports fly full. A cargo bay takes as many vehicles and containers as the game lets a pilot load, mixed as you like: click a load to add one more, EMPTY to start again. Each row shows weight and price, and the header shows how full the bay is. Before, every bay carried a single vehicle, so a C-75 flew with one truck.
- Aeroplanes with several loads start dropping before the zone, so the loads come down on both sides of it instead of all behind it.
- The list only has what a transport can deliver, supplies first and then vehicles by kind. Missile pallets, boats and banned units are gone from it.
- Supply flights for SAM sites fill their bays as far as the site has room.
- An enemy builder flight no longer empties the bays you were loading.
- The log has one line per cargo bay with its size instead of some 2,000 price lines.

## Theater Command 0.19.0

- One price rule for every unit: its price in the game times a factor for its kind. The mod used to set about 38 prices by name and left units from other mods at the game's, so a modded launcher could cost a fortieth of its equal. UNITS.md has the factors.
- Standing guns and launchers cost more too. The biggest guns, such as Stonehenge, need the Superweapon Programme first, and AI commanders don't use them for base defence.
- Submarines that are aircraft to the game can no longer be ordered as aircraft or made in a factory.
- The Buy window says when a launcher needs a fire control truck and a radar beside it.
- The MobileArtilleryCost setting is gone. Your own price profile still goes over everything.

## Theater Command 0.18.0

- Ace squadrons from NO Aces High now come in matches that are commanded rather than flown, against either side. A side's own army earns them with its kills, at a quarter of what a human pilot's kills count; all of NO Aces High's settings hold. While a human flies for a side, NO Aces High decides about that side alone, as before.
- Nobody commands an ace: AI commanders no longer send them on their own missions, the player can't order them, and they don't use up a side's aircraft limit.
- With Overwatch installed, your own aircraft and ships carry Overwatch's call signs in lists, alerts and the kill feed, so the radio and the command view mean the same aircraft. Enemy units keep this mod's names.
- You are told when enemy aces come for your aircraft and when a squadron joins your side.

## Theater Command 0.17.0

- An AI commander whose ground army is full keeps improving it: once per review it sends home the weakest vehicle waiting at a depot and buys one worth at least twice as much against the enemy it has seen.
- The Superweapon Programme also unlocks the ships that carry superweapons: the nuclear Destrier battleship and the K-99B Abyssal Lance. An AI commander has one of them at sea at a time. Equalizer 2.7.12 names them; without it nothing changes.

## Theater Command 0.16.0

- New research: Superweapon Programme (STRATEGIC, after Enrichment Programme). It unlocks superplanes for launch from your airfields, for you and for AI commanders. The other side is warned when it is finished.
- An AI commander has at most two superplanes up at once and waits five minutes between two launches. Which aircraft count as superplanes comes from Equalizer 2.7.11; without it nothing changes.
- An AI commander with money to spare builds up to four research labs instead of two.

## Theater Command 0.15.1

- AI commanders no longer fill their artillery with one launcher when the enemy is far away: at most a third of the guns are of one type, and the money goes elsewhere.
- A launcher that only fires at ships, such as the MSV BrahMos, is bought only once enemy ships have been seen, at most one for each of them, and no longer counts as a gun for the army.

## Theater Command 0.15.0

- SETTINGS has five pages: GAME, CAMERA, SCREEN, KEYS and HELP. Every key is listed once, with what it does, and can be changed there.
- About half as many keys. Shift always means "add to it" and Ctrl always means "groups and same type"; the keys that only opened a window or repeated a button are gone.
- HELP replaces the command guide panel. The ? on the top bar opens it.
- Orders and refusals make the game's own quiet select and deselect sounds. SETTINGS can turn them off.
- The SAM site analyzer window is gone. The commanders still use its sums.

## Theater Command 0.14.0

- Base markers say less: the colour tells whose base it is, and a short name shows near the mouse, close to the camera and on the full map. A base that is changing hands shows a bar and what is happening.
- Several units sent to one place share one marker.
- The map has three buttons: RADAR, ROUTES and FULL MAP. FOLLOW and VIEW FROM IT moved to a unit's MORE panel.
- Attacks and losses close together are one alert with a count. SHOW goes to the place, a click on the line puts it away, and X clears them all.
- Alerts and refusals are written as sentences.
- A helicopter that can't lift off counts as a failed launch, so AI commanders rest that type at that field like they do with aeroplanes.

## Theater Command 0.13.0

- The BUILD window has one list of everything you can put up, in groups, with a search. Each line says what the building earns or makes, or why you can't have it yet.
- A click on a building starts placing it. The reason a spot doesn't work stands beside the cursor in plain words, and a good spot says how soon a builder can be there.
- YOURS has everything that wants a click: blueprints, damaged buildings and upgrades. A click on a name goes there.
- Hired base commanders and the ledger are pages of the same window, COMMANDERS and MONEY.
- A selected damaged building has its own REPAIR button.

## Theater Command 0.12.0

- The right mouse button gives the order that fits what is under it: move, attack, guard, capture or build. Hold it for a list of the other orders for that spot, such as moving without firing, patrolling to there and back, shelling the area or calling an air strike.
- The selection box always has the same six buttons in the same place: STOP, HOLD FIRE, PATROL, formation, REPAIR and MORE. MORE shows only what the selected units can do.
- A mixed selection shows a card per type with its map symbol, number, condition and ammunition. Click a card to keep only that type.
- What a unit is doing is written in words.
- FIRE BY HAND takes the place of GROUP CONTROL: a target, and FIRE per missile, rocket and bomb type.
- Gone: the pinned list, which was switched off, and the button that set an action for the next travel point. That action is in the order list now.
- For other mods: `GroundControlRts.CommandFeed.Raised` says what happens in the command view, such as an order given, a base captured or a unit ready.

## Theater Command 0.11.1 (and 0.8.2)

- At most 16 aircraft per side for the AI, parked and taxiing ones included (`Performance / AiAircraftPerSide`, 0 for no limit). A match that grew to 62 aircraft ran at 6 frames a second. At the limit a commander puts the money into vehicles and ships, and a rich one leans to better aircraft. Two of the places are kept for transports.
- AI commanders never launch two aircraft in one frame.
- A type that failed three times to leave an airfield rests there for ten minutes. One side sent the same B-1B out of the hangar and back all match.
- Pilots without a target work out where to wait once a second instead of twice every physics step.
- The log names a step that took longer than 40 ms, and every two minutes what each part of the mod costs per frame.

## Theater Command 0.11.0

- One FORCES window takes the place of MISSIONS, FORCES and SUPPLY, so the bar at the top has four windows left: BUILD, RESEARCH, BUY and FORCES.
- UNITS has one line per kind of unit with its condition, its ammunition and what it is doing. IDLE, DAMAGED and LOW AMMO show only those, and one button selects them all.
- A click selects, a double click goes there. The mark before a name shows each unit on its own.
- With aircraft selected, their task is right below the list. Several idle aircraft can be sent to one area together.
- BASES shows the fuel and ammunition of every base and fills them. GROUPS makes and picks control groups with the mouse. LOG goes to where something happened.

## Theater Command 0.10.0

- One BUY window with the pages GROUND, AIR and SEA takes the place of three. It remembers the page you used last.
- Each page is a list in groups that fold, with a search field and CAN BUY NOW. What you can't buy says why in its row: how much is missing, or which dock or research it needs.
- The right half shows the picked unit: what it is good against, its weapons, how many you have, its build time and cost. Click picks, a double click or Enter buys, Shift and a click buys five.
- An aircraft is launched in one place: aircraft, task, loadout, airfield, and up to eight at once. They leave one by one when the airfield has room, and each is paid for when it leaves.

## Theater Command 0.9.0

- The windows look like NOWT's: its two fonts, colours, buttons, tabs and cut corners.
- Windows open on the left, one at a time. The map and the alerts stay on the right, and the selection box sits between them at the bottom.
- A bar at the bottom names the keys that work right now and leads back to the base.
- A unit is shown by its map symbol. The rendered 3D picture is gone: it painted some aircraft wrongly and cost frame time.
- Good news, such as a captured base, is green. Only warnings and losses are red.

## Theater Command 0.8.1

- A commander with $10b or more raises an army and attacks from its home base. Before, it bought no tanks until it held a base within 70 km of the enemy by road, and on a big map a side with $50b waited thirteen minutes for that.
- A factory can make every ground vehicle the depots sell, modded ones included. Before, only the vehicles in the game's own convoys.

## Theater Command 0.8.0

- Helicopters carrying a vehicle on the hook set it down on level, clear ground beside a planned building. Before, they aimed for the middle of the site, where the load came to rest on the invisible box that keeps vehicles off it. It never counted as down, and the helicopter sank onto it and hung there for good.
- A helicopter never comes down onto its own load, lets go if the load still isn't down 15 seconds after it got as low as it can, and brakes gently on the way in so the load does not swing up beside the rotor.
- A transport that can't unload within 3 minutes at its landing zone flies home. A helicopter that finds no place to land there first tries to unload from the hover.
- `CommanderUnitReport.TryDescribe` says what a delivery flight does, such as "Deliver M12 Jackknife".
- AI commanders buy a radar-guided launcher only once they have, or can buy, the fire control truck that aims it, and choose between the launchers their side may have. One side bought twelve that could not fire.
- Tooltips close when the mouse leaves the button.
- Names on the map stay inside the map, and marks in the landscape behind the map no longer show through it.

## Theater Command 0.7.1

- Where the Ground Traffic plugin is installed, it alone directs the aircraft on airfields: who has the runway, who waits, and whether a commander may launch one more. Before, an aircraft that stood in a queue for 90 seconds was moved to the runway or sent back, and its type counted as unable to take off there. Ships' decks, hangar exits and the turn at the start of the runway work as before.

## Theater Command 0.7.0

- AI commanders choose ships by their weapons and armour against the enemy they have seen, by what their fleet already has, and with variety between ships that are about equally good. Before, they saved for the dearest one. A carrier still waits for two escorts, and ships that hunt submarines are wanted most while an enemy submarine is known.
- With Equalizer 2.7.10 or later, each side keeps to its own ships, battleships are rare, and the flying fleet and nuclear-armed ships stay out.
- A commander no longer gives up on a building while a helicopter is still bringing its builder. Every naval dock was dropped that way, so no AI side ever had a ship.
- The log says why each ship was chosen.

## Theater Command 0.6.0

- AI commanders choose ground vehicles from everything their side may have, modded ones included, by weapons and armour against the enemy units they have seen, and by what they already own. Before they have seen any, they expect what the enemy's convoys usually bring. Types bought lately make way for others, and a NORMAL commander judges less sharply. The same goes for artillery, vehicles that take bases and mounts that shoot down shells, where the cheapest or best rated one always won.
- Where Equalizer 2.7.7 or later is installed, its vehicle rules decide what a side may buy: each side keeps to its own vehicles, rare ones stay rare, and loose parts of a SAM battery are no longer bought one by one. Its depots then send out exactly what was ordered.
- Submarine hunters are bought only while an enemy submarine is known, armed for the hunt and left to search (Equalizer 2.7.9).
- The log says why each vehicle was chosen.
- Other plugins can ask what a unit was ordered to do (`CommanderUnitReport.TryDescribe`). NOWT's spectator panel shows it.
- An AI side's new vehicles drive to a place of their own away from the depot and wait there until the commander calls them up. Before, they stopped at the exit, and the next one was pushed on top of them. A depot also holds the next vehicle until the last one has left its doorstep.
- AI commanders no longer fail to launch a Vortex when none is in stock ("Insufficient shared airframes"), which also cut short whatever else they had to do that moment.
- No more thousands of "NetworkManagerNuclearOption was not preloaded by menu" errors while the game starts.

## Theater Command 0.5.0

- AI commanders weigh every aircraft, whichever mod it comes from, by what it is for, its weapons, radar and price, by the enemy aircraft they have seen, and by what they already fly. Before, ten of the game's own were rated by hand and all others counted as last resort, so the VT-7 Vagrant won most purchases.
- Where they are installed, AI commanders follow Equalizer (rarity, sides, rank, oversized weapons), Modpack Balance's ready-made loadouts and Airfield Limits. Aircraft no AI can fly are not tried again and again.
- Commanders know only the enemy units their side has spotted.
- The log says why each aircraft was chosen.
- One aircraft launch a second for each commander, never two in one frame, and two vehicles from a side's reserve at a time, against stutters. Unit definitions are searched for once a match.
- `Modpack Test RTS` is fairer: both sides start on a full airbase, 49 km apart instead of 20, with a strip halfway and three more airfields to take. Before, Boscali had a neutral airport 9 km from its strip and Primeva had none within 18 km. `Modpack Test RTS Swapped` is the same match with the sides exchanged.
- AI commanders field every vehicle they buy. The game keeps the last two of each type in store, and a commander buys one or two of each, so most of its army never left the depot.
- Commanders leave submarines from the Submarine Pack to their own captains. They are aircraft to the game, and one was sent to capture an airbase.

## Theater Command 0.4.0

- Spectators no longer get alerts about supplies and units that aren't theirs, or a CMD tab. The command key opens the choice of a side instead.
- Spectating a match between AI commanders shows how both sides stand: funds, income, units, losses and research.

## Theater Command 0.3.1

- The bundled missions are called "Theater Command ..." instead of "Ground Control ...", as the license asks. Unedited copies under the old names are removed when the new ones are installed.

## Theater Command 0.3.0

- New mission `Modpack Test RTS`: an AI commander on each side, at the highest difficulty and with more money than it can spend, on bases 20 km apart. It also plays while you spectate.
- With an AI commander on every side, opening the command view takes your own side over from its AI until you close the view.
- Those matches are recorded in `BepInEx/theater-command-matches`: what each side fields, loses and researches, with prices, and its funds every minute.

## Theater Command 0.2.0

- Leaving the command view without an aircraft opens the full map again if it was open before, so the airbase choice comes back.
- No more stall of about 130 ms every 5 seconds: units and their parts come from the game's unit list instead of searches through every loaded object, and the techs reach the units in the field one kind a frame.

## Theater Command 0.1.0

First version under this name, from legally-distinct-control 1.0.0.9. Not played yet.

- Ask each hangar for its aircraft once a minute at most, and no more than two hangars in one frame. Before, the AI commander and the air windows asked every hangar about every aircraft each time.
- Turn on the advanced features only in the bundled missions and in missions with the `Theater Command` tag, no longer by words in a mission's name.
- Change unit prices only while those features are on, and put them back when the match ends.
- Default keys: F5 for the command view, numpad 1, 2 and 4 for game speed.
- The Islands and Inland briefings name the new command key.
- New name, plugin identifier and settings file. The mission tag `GC RTS` is now `Theater Command`.

## legally-distinct-control 1.0.0.9 preview

- Place each new ship's physics body and model together at the validated launch point for players, multiplayer guests and AI. Limit hull pivot heights to 0-15 m above global sea level.

## legally-distinct-control 1.0.0.8 preview

- Added Islands with two opposing home bases, seven capturable neutral airfields and a victory objective for each faction.
- Recognize 0.35 enrichment plants before their product is assigned and register new bunkers with the nearest airbase. Show empty stockpiles and missing storage in the commander panel. Corrected the tactical research label.

## legally-distinct-control 1.0.0.7 preview

- Fixed-wing RADAR patrols now apply ordered altitude during transit, loiter and jamming. Climb power increases as needed, and pitch adjusts to forward airspeed. Terrain recovery, landing and missile evasion retain priority.

## legally-distinct-control 1.0.0.6 preview

- Updated game integration for Nuclear Option 0.35.
- Added payload presets, cargo release checks, terrain look-ahead and in-flight altitude control.
- Added a separate Inland scenario and local dock launches.
- Removed dependencies on the unpublished Leviathan event.

# Upstream history

## Unreleased

### Added

- Fog of war now shades the ground in the RTS view Radar still shows enemy contacts but does not lift the shade.
-  fog of war on, scenery on ground your side has never seen is not drawn, enemy buildings show only once your units have had them in sight, and the camera stays above the shade.
- An Eyeball Mk.II in flight clears the fog of war shade around it as far as it can see.

### Fixed

- Slow aircraft such as the Compass now climb to the altitude you set instead of levelling off at a few hundred metres.

## 1.0.0.5

### Added

- Convoy builder: press CONVOYS in the vehicle depot window. 

- Group Control: press GROUP on the selection bar to open a window 

- Base commanders: hire one for any base you hold from its own BASE COMMANDERS window (BUILD > MANAGE > OPEN). 
- Carrier commanders: your carriers (CV and LHA) are listed in BASE COMMANDERS too. 
- Base commanders can be killed: while their base is under attack (enemy ground in its capture ring, or a building there hit in the last 30 s) 
- Research: build a Research lab from the DEFENCE tab of the BUILD window, then open the RESEARCH tech tree 
  - DOCTRINES (star icon): deep in every branch you choose one of two
  - The AI commander picks a build with two doctrines and their synergy, and fires its abilities.
- Research window: double-click a tech to research or queue it. Shift-click a tech (or its RESEARCH/QUEUE button) to queue every level of it.

### Changed

- AREA FIRE now takes ships' main guns too, so a destroyer can shell a patch of ground. Close-in defence guns are left out so they keep defending the ship.
- Aircraft you give an order to now fly it even through a nuclear exclusion zone, instead of turning away.
- AI commanders are always funded by the mission. The MATCHED funding option is gone.
- AI and hired commanders no longer jam their own base with idle vehicles: past six free fighting vehicles round one base (not in a drive, the guard or a battery), the rest are sent at the nearest enemy base.
- Nuclear weapons are cleared only by STRATEGIC research on the duel, Team Duel and Champions maps, no longer by score. The enrichment plant needs the Tactical Clearance tech.
- Research is a GC RTS Settings toggle, on by default. Off, there are no labs or techs, the enrichment plant needs nothing, and nuclear weapons are cleared by the game's own escalation score as before.
- Destroyed buildings now disappear for good 2 minutes after they fall, wreck included (before, the wreck stayed behind after the building was cleared). This covers every building, map ones too, and none of them can be repaired once destroyed. The exception is a map-placed vehicle depot (the starting depot): it stays and can still be repaired.
- Buildings take time to build, by size: a 20 m building takes one builder 45 s, smaller ones down to half that, bigger ones up to five times. Each extra builder on site adds the same again. The setting is now Economy > ConstructionSeconds20m.

- The convoy builder is now GROUP PRESETS, a button beside REINFORCE in the vehicle depot window. It keeps only where each vehicle stands; the MARCH and ENGAGE layouts and the convoy driving are gone.
- A selected group bought from a preset shows PRESET on the formation button: it ends on its saved spots. Cycle to RING, LINE, COLUMN or WEDGE and back to PRESET as you like.

### Fixed

- GROUP CONTROL: shift-click while PICK TARGET is armed adds more targets and keeps picking, each marked with its own GROUP TARGET bracket; a volley is shared out over them and ATTACK queues them all. A right-click attack on an enemy while the GROUP window is open sets the group's target the same way (shift-right-click adds). A shift-click used to fall through to selection, which added the enemy to the selection and dropped the target, so FIRE went at whatever each ship was nearest. The first FIRE press now also says why a unit refused (reloading, not set up) instead of failing silently.
- Deleting an incoming nuke now clears its exclusion zone, so AI aircraft stop circling the area and can land at or capture the base again.
- building rotation to be incremental
- hangar buidling placements

## 1.0.0.4

### Added

- Works with Ground Control Factions, a separate mod for up to ten factions in one match: the AI commander plays every extra faction, each faction it hands a base gets a vehicle depot and a munitions bunker, and the match goes on until one faction is left standing.
- Air Command loadout presets can be dragged into your own order by the grip on the left of each row, and the order is kept for each aircraft.
- New setting: Air Command can show only your own saved loadout presets.
- New key: Home moves the camera to the next airbase you own, press again to go round them all.
- New Builders settings (Settings > Gameplay): the repair mode and stay-or-return after a build that every new builder starts with, the ones a mission starts with included, and whether those starting builders follow roads. Builders from a depot follow its ROADS switch. The host's settings count.
- The AIR window has a Follow roads option for helicopters on combat missions. Off by default, and the host's setting counts.

### Changed

- The M12 Jackknife drives 1.5 times faster.
- Ships above the patrol boat cost half as much again: Shard Class Corvette 937.5 (was 625), Argus Class Frigate 1500 (was 1000), Cursor Class LFD 1575 (was 1050), Dynamo Class Destroyer 2400 (was 1600), Annex and Hyperion Class Carriers 5625 (was 3750).

- The Leviathan's health bar text is larger, outlined and in the game's HUD font, so its numbers are easy to tell apart.

### Fixed

- Helicopters following a road no longer crawl along it at low speed.
- A launcher given an attack order no longer draws an area fire ring on the map.
- Capturing a base with damaged buildings no longer leaves the hand-over half done.

## 1.0.0.3

### Added

- Leviathan support, only on GC servers

### Fixed

- The depot faction vehicle limit now applies to factory products.
- A damaged aircraft's COND now counts its wings, engines and every other part, not just the cockpit, so a badly hit aircraft no longer reads 100%.
- Remove area fire fro balistic and nucelar balistic launchers
- Air defence now tries to shoot down area-fire shells, rockets and ballistic missiles that have no locked target, aimed at the spot where they will land.
- Ballistic launchers given a target now launch locked on to it instead of at the spot it stood, and on an area they lock on to a known enemy inside it when there is one.
- A ballistic launcher's erector no longer freezes half raised when it is told to stow and raise again close together, so it finishes setting up and can fire.
- AI commander: a dry StratoLance (or any home-guard defender) now waits on its post while a munitions truck drives out to rearm it, instead of driving itself to a bunker. The AI buys a munitions truck for every SAM site that has none, builds a munitions bunker near each manned site, and its empty trucks (base and convoy) drive to the nearest bunker to refill. StratoLances never leave their site to restock. AI fuel and ammo shelves are now restocked whenever they drop under 30%; the AI no longer buys ammo or fuel straight into a truck or dump where it stands.

## 1.0.0.2

### Added

- New map setting: Fog of war. Enemy units and buildings are not drawn in the world until your side has seen them by eye or radar. Buildings stay visible once seen; vehicles, ships and aircraft only while they are being seen. Off by default; set it in Customize Mission's GC RTS Settings or the mission editor.
- PATROL works for aircraft: give two or more travel points and the aircraft flies the loop until given another order, picking it up again after a rearm.
- IR SAMs have a TARGETS button: MISSILES ONLY makes them ignore aircraft and ground units and only shoot at incoming missiles.
- Unit prices can be saved with a map. Set them from the mission editor or the mission settings, and everyone playing that map uses them.
- New map setting: Base income per minute, paid to every side on top of normal income.
- A small bar under the income in the top bar shows when the next payout comes.
- Depot and naval cards show how long each unit takes to build.
- More windows can be resized, and most windows have - and + buttons in the title bar to zoom them.
- The TRANSPORT window has a Follow roads on long legs option for helicopters. Off, they fly the straight line to the LZ.

### Changed

- Moving trailers works like real towing now: HITCH TO HAULER sends a Tractor or Flatbed to hook up the trailer, you drive the hauler with normal orders, and DROP TRAILER sets it down again.
- AI commanders are also available in multiplayer duels.
- New ships and supply stores start full of fuel and ammo.
- Aircraft landing alone slow down earlier on approach and need less runway, so they go round far less often.
- The SATURATION ATTACK option for anti-radiation missiles is removed.
- GOD DIFFICULTY opens by building six aircraft plants, picking the best lines first, and holds its attack convoys and fleet until they stand (10 minutes at most). It builds gold mines straight away, several at once, and keeps a bigger builder crew.
- The GOD economy only goes to the side players cannot join, so an AI commander on the player's team no longer gets it.
- AI commanders send airframes already in the hangar before buying new ones.
- Ground plants cost two of the unit they build, and each upgrade costs the same as the plant. Aircraft plants are priced as before.
- The MISSIONS window shows idle aircraft under the flying ones in one list, each with its own TASK button, and has zoom buttons.
- Zooming a window keeps its size on screen and only zooms its contents.
- AUTO FUEL and AUTO AMMO are run by the host and shared with the whole team, so every player sees the same checks.
- AI pilots on the bundled maps fly with twice the skill. Champions GOD starts with 15000, lighter weather and higher clouds.

### Fixed
- Faction limited depot setting now includes only faction specific and shared vehicles (M12 Jackknife and vehicles deployable using trasnport).
- Fixed BDF StratoLance launcher elevation on deploy.
- Helicopter and VTOL pads count as taken when a unit is standing on them.
- Destroyed supply stores no longer break warhead stockpiles.
- AI radar SAM launchers no longer drive off at the player like a convoy after a base changes hands.
- RESUPPLY and RESERVE with no field to go to show a banner saying why, even with AIR COMMAND closed. Runway overruns no longer count as a field to land and refuel at.
- A travel point a guest gives a loaded transport is added on the way to the LZ, the same as for the host.
- Unit condition only counts parts that can disable the unit, so a shot-off control surface or pylon no longer shows it as destroyed.
- Aircraft flown by a player can no longer be scrapped.
- The status text in the selection bar stays on one line instead of being cut in half.
- Helicopters taking off from a carrier climb clear of its island before flying off, instead of often crashing into it.
- Transport helicopters leaving a carrier no longer give up and crash during the climb, and fly over the carrier's island instead of into it.
- Munitions bunkers rebuilt from a wreck now keep the warheads an enrichment plant sends them. They used to show 0 for the rest of the match.
- You can launch transport runs from several airfields or carriers at once. A second order used to wait until the first helicopter had left its hangar, even from another carrier.
- The TRANSPORT window only lists airfields that can launch the selected aircraft right now.
- A transport run that has to wait for a free hangar now says so on screen, and one that cannot launch when its turn comes says why, instead of doing nothing.
- In multiplayer, players who are not hosting see the capture bar on neutral bases again, including the second half of taking an enemy base.
- Jets given an order while flying home on their own no longer keep circling to land.
- The autopilot that holds your aircraft while you command follows the terrain, so rising ground no longer flies it into a hill.

## 1.0.0.1

### Changed

- Night vision is now close to daylight: a Fill light setting lights unlit ground and fog evenly while the goggles are on, and a new Tint button picks green, white phosphor or full colour (the default). Press RESET NIGHT VISION to get the new defaults.
- A transport that has delivered its cargo goes straight into a RESERVE mission: it returns to the nearest friendly base, the crew ejects and the aircraft goes back into reserve.

### Fixed

- Long lines in Settings > Shortcuts are no longer cut off.
- Every load a transport carries now follows UNIT PRICES. A new CARGO list holds the loads that had no row of their own, such as fuel, supply and radar containers.
- container being moved by the camera during its unload.
- Aircraft landing one after another touch down behind one still rolling out instead of going round, as long as it is past where they stop.
- Aircraft landing at K92 Highway Strip no longer turn onto final far too high, dive and go round again and again.

## 1.0.0.0

### Added

- RESERVE button beside RESUPPLY: the aircraft lands at the nearest friendly base, the crew ejects and the aircraft goes back into reserve.
- Saved aircraft loadout presets can have a custom name: type one after SAVE AS PRESET, or press RENAME on the preset later.
- AIR COMMAND, BUILD, the vehicle depot and the naval window can be resized by width and height separately: drag the left, right or bottom edge. Right-click an edge to reset it.
- In those windows the corner grip changes width and height freely. Hold Ctrl while dragging it to zoom the whole window as before. Right-click it to reset size and zoom.
- Unit and building cards rearrange to fit a resized window, with more columns and bigger pictures.
- Sections in those windows can be resized by dragging the small bars between them.
- Game speed keys: F5 for 1x, F6 for 2x, F7 for 4x. Host only.
- A key to open and close the tactical map, J by default.
- Map zoom speed slider in Settings > Camera.
- With a vehicle depot selected, right-click sets its rally point, in the world or on the map.
- Enter presses the buy button in the depot and naval windows, and in AIR COMMAND for aircraft that need no area.

### Changed

- The tactical map's resize grip is in its bottom-left corner.
- The unit selection bar stays in place when AIR COMMAND is open, and AIR COMMAND draws on top of it where they overlap.
- AIR COMMAND's saved zoom and height are reset once, so the window opens at the same text size as the others.
- AI commanders build gas terminals instead of fuel exchanges, and only gold mines from 850 income per minute.
- Call signs are handed out in random order.
- A vehicle depot builds one unit at a time for the whole team.
- A depot's QUEUE row also shows what teammates have queued there.
- SET LZ is available for any AI aircraft with cargo aboard.
- Control towers cost 750 (was 60).
- Public builds no longer write Ground Control log lines.
- All TRANSPORT cargo costs money on every launch, and the TRANSPORT window shows the cargo cost.
- Naval supply helicopters pay for their cargo too.
- The altitude slider gives low altitudes much more of its travel, so heights like 500 m are easy to pick.
- TERRAIN CLEARANCE in the TRANSPORT window is a slider.

### Fixed

- Modded cargo aircraft such as the MC-260 Chimera fly to your LZ and drop there instead of picking their own target.
- A newly launched fixed-wing transport no longer warns that it is at 0% fuel.
- Typing M while renaming a preset or chatting no longer closes AIR COMMAND or opens the map.
- The tactical map's header buttons no longer overlap on a small map.
- Modded ground vehicles such as the Chimera mod's FRCV and CRV-L show their full body in unit pictures.
- Typing a preset's name no longer sets off keyboard shortcuts, such as B opening the BUILD window.
- SAVE AS PRESET always opens the name box, even when the pylons match an existing preset, and scrolls to it.
- The GC RTS filter in the mission picker lists the mod's own missions.
- Builders no longer park in a vehicle depot's exit lane.
- A ground vehicle stuck inside a depot's walls is moved outside after 20 seconds.
- AIR COMMAND moves to the next free airbase when the selected one goes busy.
- On modded maps, built hangars and other buildings stand on the land instead of sinking to sea level.
- In multiplayer, queued attack targets show on the route line for players who are not hosting.
- In multiplayer, every player sees the same call sign for each aircraft and ship.
- A red banner warns when your copy of the mod and the host's are different builds.
- UNLOCK ALL FEATURES can only be used by the host, and unlocks them for every player.
- Every player sees the real ammunition in their depots, however late they joined.
- The host leaving RTS mode no longer turns ROADS back on for vehicles set to drive off road.
- Supply and capture alerts reach the player who owns the unit, including on dedicated servers.
- A depot queue is refunded when the depot is captured.
- A slow connection no longer books the same unit twice at a shared depot.
- Helicopters and tiltwings on a capture order land on a random clear spot on the base.
- Team Duel PvE picks the sides again when a host re-hosts without choosing the mission again.

## 0.9.9.9

### Added

- ALTITUDE slider in the selection bar for selected aircraft, on autopilot too.
- AI helicopters fly the altitude you set, up to 3000 m.
- TEAM QUEUES box in the depot window shows what teammates have queued.

### Changed

- The STANDARD altitude is now called AUTO.
- HOLD FIRE aircraft fly at what you order, turrets included, and only shoot when you press FIRE.
- Ships launch at least 500 m from the shore (was 100 m), up to 3 km from the dock, or cannot be bought.
- Ground vehicles plan routes around buildings put up during the match.
- In Team Duel and Team Duel PvE the AI commander leaves map-placed SPAAGs where they stand.
- In Team Duel PvE the AI commander earns 10 M more per minute for each player on the other team.
- In Champions the radar station nearest your base is yours and all others are the enemy's.
- In Champions the AI commander with the most bases gets free gold mines: one, or two on CHALLENGING.
- AI commanders put air defence first, saving 40 % of income for it, and stop at 20 vehicles per base.
- AI commanders buy radar trucks for their SAM sites and CRAMs, Anvils and AeroSentries on a small budget.
- AI commanders buy top dock levels, destroyers and carriers once they can afford them.
- AI commanders always spend 35 % of income on their forces.
- AI commanders build their first gold mine before factories, depot upgrades and docks.
- AI commanders finish one income building before starting the next.
- AI commanders buy no attack force until they hold a base within 70 km by road of an enemy base.
- AI convoys attack the nearest base by road, one at a time, with an AeroSentry on a good income.
- AI commanders send a mobile air defence vehicle to scout the nearest enemy base every few minutes.

### Fixed

- Short freeze when a base changed hands.
- AI commanders launch aircraft and ships from reserve even with no money to spend.
- Built structures show their real name on the map for every player in multiplayer.
- AI air defence and SAM site vehicles stay at the base they rolled out at.
- AI convoys gather before an attack when the usual spot is under water.
- AI base guards avoid steep slopes and set up where they stop if they cannot reach their post.
- Ground vehicles drive around steep hills, water and buildings off-road, and find another way when stalled.
- Hosts refuse oversized network messages from guests.
- Queued units are paid for on click in multiplayer, so they cannot be refused later.
- Pings no longer show PLAYER as the sender with no Steam name.
- Aircraft climb properly to a set altitude on long legs.
- Changes on a second visit to Customize Mission reach the match.
- AI aeroplanes pull up in time on attack runs.
- AI helicopters recover from sudden drops, and transports climb over rising ground when landing.
- AI helicopters follow roads on long trips.
- Helicopters on AUTOPILOT hunt what they can hit, then the nearest enemy base. Unarmed ones go home.
- Transports on a cargo run obey capture orders.
- A capture order on a runway too short for the aircraft is refused with an error.

## 0.9.9.8

### Added

- HOLD FIRE for aircraft: they only shoot what you order.
- Radar warning rings on the tactical map around your AI aircraft, showing enemy radars, lock-ons, seekers and jamming. The RADAR button toggles them.
- ROUTES button on the tactical map: shows the routes and targets of every unit you own.
- Travel points and attack targets show their distance from the unit, in the 3D view and on the map.

### Changed

- The pinned UNIT LIST window and its PINS button are gone.
- FOLLOW and POV light up when on instead of changing their text.
- Aircraft ordered without launching from AIR start at STANDARD altitude.
- Aircraft ordered to attack a missile fly straight at it.
- FIRE says why it refuses a target: too far, too high or the wrong weapon.

### Fixed

- FIRE no longer refuses a ground target in reach because the carrier is mainly a fighter.
- FIRE on ground units and ships swings the launcher onto the ordered target first.
- Aircraft ordered to attack no longer treat an Eyeball drone as a weapon and fly home.
- AI aircraft landing in trail both land, and resupply landings no longer circle for minutes.
- Aircraft cruising or flying to a target altitude stay level instead of diving and climbing.

## 0.9.9.7

### Added

- New mission Ground Control Team Duel PvE: all players against the AI commander on a random side.
- New Ultra unit cap: 450 units per side.
- Holding a FIRE button keeps that weapon firing until it is empty.
- Cancel a blueprint for a full refund: Delete while pointing at it, or CANCEL in BUILD > MANAGE.
- Placing a hangar shows an arrow out of its doors.
- Click a unit in a depot or naval dock queue to cancel it and get its money back.

### Changed

- TARGET ALTITUDE and MISSION RADIUS are sliders.
- AI commanders keep 20 air defence vehicles at each base (was 9), spread all the way round it.
- Missions that are not Ground Control maps start with the GC RTS Settings off, so they play like the base game.
- Ground Control Team Duel has a new layout: an extra radar per side, and neutral airbases start without depots or AA.
- Orders given to an aircraft low on fuel are flown first, then it refuels.
- Units and ships are paid for when queued. CLEAR, or losing the depot or dock, refunds them.

### Fixed

- The mod loads again after the latest game update, and the mission picker's GC RTS filter is back.
- AI commanders: buy better air defence, keep it parked on their bases, spread factories over a few bases, keep buying late in a match, and no longer jam island depots.
- AI commanders on both sides no longer forget their plans every half minute.
- AI StratoLances stay on their SAM site with a munitions truck beside them.
- Depots move stopped vehicles aside before the next one rolls out.
- Ships launch clear of the shore and no longer spin beside the dock or sit at NO WATER.
- Ships and radar batteries on HOLD FIRE stop firing.
- Units given attack targets fire on them instead of nearby buildings, and FIRE no longer wastes a round on the nearest enemy.
- Donated money stays in the commander's treasury.
- ROADS off now works for players who joined someone else's game.
- Forward bases: aircraft taxi along the roads, hangars can get their own runway and launch together, and landings judge the runway's height.
- Built helipads sit straight on the ground with no slab, ramp or taxiway.
- Aircraft landing on a carrier on their own rearm on deck and take off again.
- Busy carriers and airbases stay in the AIR COMMAND departure list marked BUSY, and launches no longer wait for the previous aircraft to spawn.
- Aircraft bought on STANDBY stay put.
- SUPPLY stays open alongside BUILD, and UNIT SYSTEMS alongside a depot's list.
- Resupply and tower rings follow runways, pads and buildings.
- Refused nuclear launches and ship purchases say why.

## 0.9.9.6

### Added

- Economy sheet at the end of MANAGE in the BUILD window: income by building, upkeep, net income and how long your funds last.
- Builders have an AFTER BUILD button. STAY keeps a builder where its build finished.
- Hold the repeat key (Left Shift by default) while placing an air mission area to launch it again with each click.
- A selected munitions bunker or ammo dump shows its resupply ring.
- GC RTS Settings has a Ship Cap and an Artillery Cap (1 to 50 per side, or off), for players and the AI.
- Naval docks have SET RALLY and CLEAR RALLY. New ships sail to the rally point and each takes its own berth.
- A naval queue with no clear water beside the dock shows NO WATER and a warning.
- Night vision has a Contrast slider, a White phosphor switch and a RESET NIGHT VISION button.
- Enemy AI:
  - Sends radar hunters with anti-radiation missiles at your radars.
  - Answers Piledriver launches by buying Boltstrikes for each base.
  - Varies its strike loads: Piledrivers, PAB-250LRs and GBM-500LR glide drones.
  - Late in a rich match, builds an enrichment plant and may fly nuclear bombs or nuclear Piledrivers.
  - Sets up a ballistic strike site round an ammo dump, kept stocked by a munitions truck.

### Changed

- Ships cost more: Patrol Boat 50 (was 26), Corvette 625 (was 190), Frigate 1000 (was 750), LFD 1050 (was 800), Destroyer 1600 (was 1350), Carriers 3750 (was 3500).
- Artillery area fire is at least 1000 m across (was 100 m).
- Aircraft stuck on the ground taxi out and take off themselves instead of jumping onto the runway; one that cannot goes back into stock.
- Night vision is brighter by default (2.5 stops, was 1.5) and goes up to 6 stops. Press RESET NIGHT VISION to get the new default.
- Income on the command bar and in BUILD is shown after defence upkeep, and can go negative.
- Aircraft loadout tabs are PRESETS and PYLONS. Internal cannons moved to PYLONS.
- Each naval dock has its own build queue.
- Depots and naval docks build three times faster (3 seconds to 1 minute).
- Radar is switched with one RADAR button in MORE, for every selected unit and building.
- A selected vehicle depot's RADAR in MORE sets whether new vehicles roll out with radar on or off.
- The UNIT SYSTEMS window no longer opens for radar-only units, and the radar coverage map is gone.
- Buildings no longer show NEXT WP.
- A transport run carrying an HLT radar pays for it (100).
- A captured enemy pilot reveals enemy units within 25 km (was 15 km).
- Each of your pilots rescued by helicopter pays 20 M (was 10 M).
- Enemy AI:
  - Bombers climb outside your base before the bomb run; glide bombers climb to 6000 m and release from long range.
  - Glide bombers and Piledriver carriers spread their load over several targets in one pass, then go home to rearm.
  - Artillery and ballistic missile launchers deploy from the depot nearest your bases, and no artillery is bought that could not reach you.
  - Radar picket Medusas carry anti-radiation missiles.
  - Aircraft with Eyeball Mk.II pods launch them near the target, with a full weapon load beside them.
  - SAM sites get three StratoLances before the next site starts, and at most five ballistic missile launchers are fielded.
  - Assaults split over the main approach and both flanks instead of one road.
  - Builders for captured bases are flown in by helicopter, several at a time.

### Fixed

- Unit, ship and artillery cap warnings show once instead of repeating.
- Ships stay where you sent them.
- A new ship no longer spawns on top of another and gets thrown into the sky.
- Pilots can spawn at a forward base with a built control tower.
- A naval dock only builds the ships its own level unlocks.
- Ground units no longer drive a circle before stopping.
- A blueprint queued after travel points drives the route first, then builds.
- Getting out at a forward base with a built helipad or hangar counts as a successful sortie.
- Forward bases: hangars snap to roads with a taxiway and a sloped ramp, the first hangar makes a runway, and aircraft leave one at a time.
- Aircraft on a travel point keep their height instead of diving.
- Buttons with labels split over two lines now fit on one.
- Jumping into an aircraft keeps your game speed.
- Selecting an enemy unit no longer shows where it is heading.
- Enemy transport helicopters no longer show in your unit list.
- Enemy AI:
  - Bombers climb to height on raised targets, bomb your last base instead of landing on it, and no longer dive into the ground when dodging missiles.
  - Radar hunters no longer go up with only Eyeball Mk.II pods.
  - Bombers out of Piledrivers or Tusko-Bs go home to rearm.
  - Artillery and ballistic missile launchers stay put instead of driving off with convoys, and launchers fire on your nearest base in range.
  - Builders stay at their own base and no longer drive across mountains from a helicopter drop.

## 0.9.9.5

### Added

- Depots and naval docks take time to build each unit, shown as a countdown in the queue.
- The NAVAL window has a build queue. Ships are paid for when they launch.
- Hangars and landing pads snap beside nearby roads, on a level concrete floor, with an apron and taxiway out of their doors.
- The VEHICLE DEPOT window shows your enriched uranium and how many warheads a nuclear launcher takes.
- Control towers can be built anywhere and act as forward bases: you can build within 1 km of one.

### Changed

- Hardened Aircraft Shelters cost 500 M (was 250 M), Medium Aircraft Hangars 750 M (was 350 M).
- Turrets re-scan less often during big missile salvos, for a better frame rate.
- Factory upgrades cost the factory's own price per level.
- Ammo dumps can be built anywhere.
- Long buildings can stand closer to a road along their short side.
- AIR COMMAND missions are now AREA, RADAR, AUTOPILOT and TRANSPORT, with STANDBY when none is picked.
  - AREA replaces HYBRID, CAS, AIR SUP and STRIKE; its FOCUS row picks ANY, AIR, GROUND or STRIKE.
  - RADAR replaces AWACS and ARAD.
  - Cruise and ballistic missiles on AREA may hit targets in range outside the circle.
- Pilot rescue helicopters are launched from the TRANSPORT window.
- Enemy AI:
  - Strikes with smaller air waves, buys attack aircraft earlier and builds an aircraft factory first.
  - Close support aircraft carry guided missiles and fire from standoff range.
  - Strike waves vary in size and timing, and most come round a flank.
  - Saves a quarter of its income for factories.

## 0.9.9.4

### Added

- Depots have AUTO FUEL and AUTO AMMO checks that keep them topped up to the order size.
- Vehicle depots have an AUTO button that sends new reserve vehicles out as soon as factories deliver them.
- Munitions and fuel trucks on a patrol load up at bunkers and unload at ammo dumps, so a patrol works as a supply line.
- Enemy convoys bring one or two mobile air defence vehicles along when the AI can afford them.

### Changed

- The BUILD window is split into four tabs: INCOME, PRODUCTION, DEFENCE and MANAGE.
- Factory output waits in the depot reserve until you send it out, instead of driving off by itself.
- Enriched uranium is shared between all your bases.
- Ships bought at a naval dock launch right beside that dock. No rally point to pick.
- Ground vehicles and ships with several targets fire at all of them, not just the first.
- Munitions trucks carry 5 t of ammunition (was 4 t).
- Team Duel pays players 6 income (was 3).
- Enemy AI:
  - Picks aircraft by role: fighters for air superiority, the Brawler for close support, the Darkreach and Alkyon only as bombers.
  - Saves up for good aircraft instead of filling the sky with cheap trainers, and keeps at most 6 Crickets.
  - Buys the best air defence it has, not mostly LCV25 AA.
  - Builds a different kind of factory each time, cheapest first.
  - Sends ships out in groups of three.
  - Upgrades its income buildings before building a naval dock, and waits for decent income before going naval.
  - Keeps buying an army while it saves for gold mines and new buildings.
  - Stops building extra munitions bunkers, since every base already has one.
  - Keeps less of its army at home and less of it as air defence, so more of it attacks.
  - Buys fuel and ammo in small amounts, only when needed.
  - On CHALLENGING: attacks sooner, buys more per depot, and can buy expensive aircraft.

### Fixed

- An aircraft flying home on its own takes move and attack orders.
- RADAR mission jammers cycle through every enemy radar in reach.
- Supply trucks patrolling together no longer wait for each other on the route.
- A unit that auto-retreated goes back to its route afterwards.
- Every ground vehicle and ship can rearm at a bunker or ammo dump, including by a move order beside it.
- Ships only launch near the dock that paid for them; with no water there the purchase is refused.
- Naval: ships no longer spawn on the shore and run aground. Second carriers can be spawned on like the first.
- Ballistic missile launchers: ammo cost fixed, they can be reloaded by a truck in the field, and show RELOADING while loading.
- The MLRS no longer fires before it has finished setting up.
- Munitions trucks stay where you put them.
- Airlifted builders drive to their blueprint instead of standing at the landing zone.
- Sling-lift helicopters wait for orders after dropping their load instead of flying home.
- Rescue helicopters no longer drop the pilot while winching him up.
- AI airlift helicopters no longer fly into towers.
- The AI can no longer go broke at the start of the Duel.
- The AI replaces a stuck builder instead of waiting forever.
- The AI can capture your last undefended base with planes, not just helicopters.
- The UFO can no longer be bought or built.
- Unit cap: the AI keeps room for aircraft and ships, uses fewer builders, and does not overfill with one unit type.

## 0.9.9.3

### Added

- LOW LEVEL altitude for air missions, to fly under radar.
- Factories can build any aircraft, helicopter or ship, modded ones included.
- The mission editor's GC tab and Unit Prices cover every factory type.

### Changed

- BUILD's factory list is split into ground, air and naval tabs.
- The TRANSPORT window is now a single page.
- Cheaper factories (250, was 500). Aircraft factories have one upgrade; ground factories two.
- Aircraft bought as a commander cost 3x the pilot price (Cricket 2.5x).
- The NAVAL window looks like the depot window.
- The Duel starts on 550 M (was 1000 M), Team Duel on 500 M (was 345 M).
- Enemy AI builds more factories, flies its stock first, keeps up to 10 ships, and its builders drive cross-country.

### Fixed

- The enemy no longer builds its naval dock on a lake.
- The enemy buys real units to capture bases, not LCV25 AAs.
- Ships ordered to attack aircraft or buildings now engage from range.
- Unit Prices for aircraft no longer change pilot-mode prices.
- AI planes no longer meet head on while taxiing.
- Airlifted builders now drive to their blueprint.

## 0.9.9.2

### Added

- Unit Prices: set the price of every unit and building before a match, saved as shareable profiles. Multiplayer uses the host's prices.
- Make your own Ground Control maps in the mission editor, with a GC tab for mod buildings and a section for map rules.
- GC RTS tag in the mission picker.

### Changed

- GC RTS Settings opens on the chosen mission's values.
- AI Commanders is now Off, Enemy Side or Both Sides.
- Match rules such as unit cap and build radius moved to the GC RTS Settings page.
- Big price rebalance across ground units, aircraft and hangars.
- The enemy builds more builders, places its naval dock earlier and picks the Cricket less often.

### Fixed

- The enemy no longer builds on open water or re-places waiting buildings.
- Crashed AI aircraft no longer hold bases.
- Ground units no longer spawn on naval dock piers.
- Autopilot aircraft rearm with their own loadout.
- Unit pictures are no longer black at night.
- Island maps: the AI flies builders between islands, airlifted builders stop falling into the sea, and the AI actually builds a navy.
- Stuck enemy planes are lined up on the runway instead of abandoned.
- Planes no longer wait forever at airfields with crossing runways.
- Aircraft can attack incoming missiles properly.

## 0.9.9.1

### Added

- Ground Control Tutorial mission.
- Pings: press P to ping for your team, hold P to pick a type, Shift for a permanent marker. Pilots can ping from the map too.
- Optional unit cap (60, 150 or 300 per side).
- Optional unit bans, voted or set by the host.
- Pings, attack targets and captures show in the cockpit with distances.
- AI Commanders option for any mission, for either or both sides.

### Changed

- Departing aircraft only wait for landers that are close.
- Camera jumps from the map keep the current height.
- The command guide only opens from the ? button.
- Naval docks cost 75 M (was 300 M).
- Carrier Duel plays with the full mod. The enemy uses anti-ship strikes against your fleet.

### Fixed

- Carrier launches: aircraft take off one at a time and no longer freeze on deck or get left behind by the ship.
- The enemy no longer buys units with nowhere to field them.
- Each ship has its own supply row.
- The enrichment countdown no longer sticks at 00:00.
- Supply helicopters no longer crash into hills, turbines or buildings, or get stuck on slopes.
- Big airfield cleanup: aircraft taxi, land, take off and park safely without crashing, getting stuck or blocking each other.
- Fixed a stutter when no enemies were in sight.
- The selected-unit picture no longer blinks.
- Aircraft use the right weapons on ground targets, and glide bombers release properly.

## 0.9.9.0

### Added

- Ground Control Draft mission: spend a points budget on your whole army before the battle. The first side out of units loses.
- ARMY DRAFT screen with filters, AUTO-FILL and a force breakdown.
- Ballistic missile launchers can use area fire.
- GOD DIFFICULTY (Champions at 10 B+): the enemy taunts you in chat, with screen effects, a wrath air strike when you take its bases, and nukes later in the match.
- New missions: Team Duel and Champions GOD.
- A pilot-only build of the mod.
- Enemy difficulty: NORMAL or CHALLENGING. CHALLENGING counters your army, uses more artillery and gunships, and attacks in large massed pushes.
- Every enemy commander targets your income buildings first.
- New command bar along the top with funds, income and every window.
- Unit pictures and turning 3D models in the shop windows and selection bar.
- SPAWN RESERVE sends out the whole reserve at a depot.

### Changed

- Full UI redesign in the game's own style, drawn at full size and sharpness, and scaling with resolution.
- AIR COMMAND opens with F (was T).
- The enemy spreads out its SAM launchers and rolls out units from every base.
- Champions: the enemy earns a stipend and rebuilds gold mines first.
- Enrichment plants make a warhead every 2 minutes (was 5).
- Ships no longer take capture orders.

### Fixed

- Sound no longer cuts out in big battles.
- Aircraft no longer spawn through the hangar floor.
- The game's map no longer turns white.
- Supply helicopters land with their gear down.
- Factory units wait at the depot instead of driving off.
- Enemy attacks no longer turn round mid-push and split into smaller groups.
- One broken feature no longer stops everything else.
- Hotkeys no longer fire while typing in chat.
- Removed freezes and rubber banding when the AI reviews its army or bases change hands.
- Less network traffic in big battles.
- Enemy SAM sites get their radar and fire control, so they actually fire.
- Repaired hangars can spawn aircraft again.
- Dedicated servers: builders spawn and Champions works.
- Multiplayer guests: large orders no longer get dropped, naval supply works, and aircraft land and rearm properly.

## 0.9.8.0

### Added

- New income buildings: Fuel Exchange and Gas Export Terminal.
- The enemy buys counter-artillery air defence and flies builders to captured bases.
- Call signs for aircraft and ships, and kill credit in the battle log.
- Capturing a base captures the buildings around it.
- RESCUE mission for hook helicopters to pick up downed pilots.
- Vehicle depot level 3.
- AREA FIRE for artillery.
- Defence upkeep: armed buildings, air defence and artillery cost money to hold, and reload from your stores.
- Trucks can unload into and load from ammo dumps.

### Changed

- Launches pay for the munitions carried.
- Kills pay 25% of the unit's price.
- Each team gets its own nuclear clearance.
- Large rebalance of vehicle prices, depot tiers, gold mines and supply.
- Only original map buildings can be repaired; built ones are lost when destroyed.
- Enemy bombers climb to about 10 km, and aircraft can go up to 12 km.
- Artillery and air defence fire from where they are if the target is in range.

### Fixed

- Ammo dumps no longer vanish when emptied.
- Support vehicles stay where they are put.
- The enemy starts with its own budget, builds income near its base, and keeps its capture squads.
- Artillery follows orders and no longer blocks the depot.
- Rally points and AUTO ATTACK work for multiplayer guests.
- Depots no longer spawn vehicles underground.
- Aircraft no longer get stuck short of the runway.
- MLRS area fire works without radar.
- Builders no longer get stuck in finished buildings.

## 0.9.7.0

### Added

- Pick how much fuel and ammo one BUY delivers (1-100%), plus BUY MAX.
- CLEAR button for a depot's spawn queue.
- AUTO ATTACK for vehicle depots.
- FIRE button for each weapon on a selected unit.
- Queue several attack targets on one order.
- Duel: losing your starting airstrip loses the match.
- Resizable windows.
- Nuclear weapons on the Duel and Champions, unlocked by DEFCON score and enriched uranium from an enrichment plant.
- Warnings when a radar-guided launcher is missing its fire control or radar.
- Enemy convoys bring supply trucks.
- REPAIRING countdown over buildings.
- The enemy builds full SAM sites.
- Better night vision, with settings.

### Removed

- The SAM site analyzer window, the EXIT COMMANDER MODE button and the camera orbit toggle.

### Fixed

- Blueprint and placement ghosts look right.
- Munitions trucks fill up from bunkers instead of being bought into.
- The enemy's base guard holds position, spreads out off the roads and rearms itself.
- The enemy builds a more mixed army and more air defence.
- Bigger starting money makes the enemy noticeably stronger.
- Repairs take four minutes instead of tens of minutes.
- Landed aircraft count more toward captures.
- Blocked spawn queues no longer stall the depot.
- Text no longer gets cut off in windows.
- Aircraft moved on the ground no longer explode.
- Guests' units no longer attack on their own after they leave.
- Airdrops land where you clicked.
- Captures pause with the game.

## 0.9.6.0

### Changed

- The enemy flies interceptors and keeps fighters up to match yours.
- The VT-7 Vagrant can be bought on the Duel and Champions.
- Aircraft fly their travel points before attacking a queued target.
- Attack orders use the longest-range weapon that can reach.
- The AIR COMMAND window grows to fit its contents.

### Fixed

- Aircraft placed on a runway sit on it properly, so Vagrants no longer take off sideways.
- Rescued aircraft wait their turn on the runway.
- Large data sent to guests is split up so it always arrives.
- Leaving a match no longer leaves the mod half running.
- The camera no longer gets stuck after a followed unit dies.

## 0.9.5.0

### Added

- Rotate buildings with `R`.
- One log file per game launch, plus a health line every minute.
- Guests can use almost every commander feature.
- The enemy buys repair vehicles.
- Plain UI option for low vision, and colour settings.
- `F8` switches between the cockpit and commander view, with autopilot holding your aircraft.
- Night vision in RTS mode (`N`).
- `C` deselects everything.
- Vehicle depot level 2.
- Right-click a friendly store to rearm there.

### Changed

- The enemy builds with its own repair vehicles instead of placing buildings instantly.
- Aircraft take off one at a time, and stuck ones are lined up on the runway.
- Captures are decided by unit numbers in the ring, and an untouched bar drifts back.
- Every aircraft takes off from its hangar.
- Nothing can be built at a base being captured.
- The ship window moved from `N` to `V`.

### Fixed

- Guests' builders stay at their base.
- Starting builders no longer spawn inside buildings.
- Aircraft taxi to a stand to refuel and line up properly before taking off.
- Artillery no longer targets aircraft.
- Units follow travel points reliably.
- The enemy goes after neutral bases and stops banning aircraft too quickly.
- Enemy aircraft launch with full tanks and bomb from height.
- All Duel airbases can be captured.
- The enemy no longer builds in the sea or on carrier decks.

## 0.9.4.0

### Added

- BUY fuel and ammo per base.
- Friendly AI off option.
- Stock missions start with full supplies.
- Air Command warns when a loadout or supply cannot do the job, and picks a loadout to match the mission.
- PYLONS tab for manual loadouts.
- Rally points for vehicle depots.
- Free starting builders on the Duel and Champions.
- Window hotkeys and tooltips everywhere.
- Repair vehicles build what you place.
- SLING LIFT for hook helicopters.
- Ground Control Champions mission.
- Air escort orders.
- Multiplayer commanding for guests.
- Vehicle depots can be built.
- The enemy flies a radar picket and defends its bases with anti-air.
- Capture warnings and aircraft status in the selection bar.

### Changed

- Clearer loadout editor and preset names.
- Reorganised CMD panel and selection bar.
- One click queues a vehicle at a depot.
- Champions: every other base belongs to the enemy.
- The enemy fights more in the air, builds gold mines earlier and attacks on several fronts.
- Selecting a unit no longer moves the camera.
- Aircraft avoid known enemy air defence.
- Naval docks cost 300 M (was 400 M).

### Fixed

- Depot units no longer park in buildings or drive off.
- Overloaded sling lifts let go instead of crashing.
- The enemy builds a proper air force and navy, and actually attacks.
- Enemy aircraft carry sensible loadouts.
- Buildings can no longer overlap or sit on slopes.
- Capture progress shows as one bar.
- Free starting builders are actually given.
- Various UI, camera and hotkey fixes.

## 0.9.3.0

### Added

- The enemy flies bombing runs against your base.
- CARGO BAY row in the ADVANCED loadout tab.
- DELETE button in the selection bar for every unit. Click twice, no refund.

### Changed

- Airdrop height is a -/+ stepper from 0 to 1000 m.
- Gold mines cost 100 and pay 25 a minute (were 200 and 20).

### Fixed

- Aircraft that land to rearm get rearmed.
- RESUPPLY on an aircraft already on the field no longer makes it take off and crash.
- Wrecked aircraft are cleared off the runway.
- Aircraft keep flying to their travel points instead of chasing targets on the way.
- Helicopters and tiltwings stay inside their mission area.
- Aircraft attack the target you clicked.
- Commanded transports no longer fly off on deliveries of their own.
- The enemy captures bases.
- The enemy buys aircraft for its best airfield, not only trainers.
- The enemy can save up for top-tier aircraft.
- Map icons are clickable anywhere on the icon.
- Fixed-wing airdrops land on the zone instead of 500 m short.

## 0.9.2.0

### Added

- SET LZ: move a loaded cargo aircraft's landing zone, and pick LAND AT LZ or FLY-BY DROP.
- Any cargo aircraft can fly a supply run, including modded ones. Fixed-wing transports airdrop.
- Cargo and troop pods are selectable in the ADVANCED loadout tab.
- Target altitude on every mission type, adjustable in flight from AIR MISSIONS.

### Changed

- SUPPLY HELI is now SUPPLY RUN.

### Fixed

- A landing pad you built spawns helicopters from that pad.
- Ground units obey move orders with an enemy in range.
- Travel lines show in the 3D view while the tactical map is open.
- Supply aircraft accept move orders and take off properly.
- Loaded transports fly to their landing zone instead of fighting.
- Supply runs are no longer cancelled before the cargo loads.
- Fixed a crash in the SUPPLY RUN aircraft list with some modded aircraft.

## 0.9.1.0

### Changed

- Refusals show as a big red banner at the top of the screen.
- AIR MISSIONS starts closed.

### Fixed

- Helicopters land at the field you sent them to, not back home.
- Aircraft under a landing order stop chasing targets.
- Helicopters no longer drop onto the pad and explode.
- A helicopter landing back on its own pad no longer blocks that pad.

## 0.9.0.0

### Added

- Select a hangar or landing pad and spawn aircraft from it.
- STANDBY mission: the aircraft waits on the ground for orders.
- AUTOPILOT mission: the game's own AI flies it.
- Loadout presets, and SAVE AS PRESET in the ADVANCED tab.
- Helicopters can be commanded like aeroplanes.

### Changed

- AIR COMMAND asks for aircraft, mission, loadout, then field, and keeps your choices when one changes.
- HYBRID is the default mission: attack anything in the area with whatever is loaded.
- The weapon list only shows what the selected aircraft can carry.
- Aircraft rows show type, rotary or fixed wing, and price.
- The launch button shows cost, balance and balance after.

### Fixed

- Helicopters fly like helicopters, not planes.

## 0.8.1.0

### Changed

- The enemy buys helicopters again: a gunship to escort its convoy, then transports that drop troops on you.
- The enemy prefers its cheap utility helicopter over the tiltwing.

### Fixed

- Helicopters ordered home no longer fly a runway approach.

## 0.8.0.0

### Added

- AIR MISSIONS is its own window, with a button in the CMD panel.

### Changed

- Enemy air strikes follow its ground push.
- The enemy stops buying transports.
- The ENEMY plan box under FACTION FUNDS is gone.

### Fixed

- Enemy aircraft attack you instead of circling their own base.
- Aircraft with the wrong weapons no longer ask for resupply.

## 0.7.9.0

### Changed

- Spawning a unit costs fuel and ammo from depots within 5 km. Set `Supply/SpawnSupplyKgPerValue` to 0 to turn it off.
- You start with 100 kg of fuel and 100 kg of ammo.
- The enemy builds munitions bunkers.
- Gold mines cost 200 (was 250).
- Enemy gold mines pay 1.5x.
- FACTION RESERVE window removed.

### Fixed

- Faction funds stay visible with AIR COMMAND open.
- Right-clicking a capture marker captures instead of attacking a building.
- CAS and strike missions stay inside their radius.
- Parked enemy aircraft fly again.
- The enemy sends more of its aircraft at you.
- Both commanders can rebuild destroyed buildings.
- Turning off camera auto-follow releases the camera.

## 0.7.8.0

### Added

- BUILD window: gold mines, factories, and a STRUCTURES tab with every building in the game.
- Paid repair crews.
- Build preview, green when the site is clear, red with a reason when not.
- Built buildings are selectable, with UPGRADE and DESTROY.
- Buildings must be near an airbase you hold. Radius adjustable in Settings > Gameplay.
- Naval docks, needed for ships, with three levels.
- Base capture: right-click a base you do not own.
- Capturable bases get a marker once found, with a progress bar.
- Aircraft capture a base by landing on it.
- A toast when any base changes hands.
- You lose when you hold no airbase.
- Depots hold fuel and ammo stock you buy. Rearming is no longer free.
- BASE SUPPLY window with fuel and ammo per base.
- Low supply warnings.
- `Supply` config section.
- Bought aircraft take off from a hangar.
- Aircraft out of ammo land, rearm and relaunch.
- RESUPPLY button, or right-click aircraft onto your own base.
- Commanded aircraft return for fuel at 25 %.
- The enemy commander plays the duel: head start, tactical plans, home guard, AA and SAM, radar, mixed air wing, navy and repairs.
- 1x, 2x and 4x game speed, host only.
- Factory countdown.
- Selection bar shows weapons, ammo and fuel.
- Settings > Camera tab.
- Ground Control Duel mission ships with the mod.

### Changed

- Renamed to Ground Control (RTS). Delete the old `NuclearOptionCommander` plugin folder.
- Rebuilt RTS camera.
- Selecting a unit follows it without yanking the camera.
- Map dragging tracks the cursor. `UI/MapDragSensitivity` is replaced by `UI/MapDragSpeed`.
- Placements use the mod's tactical map, not the fullscreen map.
- Enemy commander modes are OFF, MATCHED and MISSION FUNDS.
- The enemy strikes your starting base and keeps some aircraft home.
- Build radius 2.5 km (was 7 km).
- CAPTURE button removed. Any order onto a capture marker captures.
- New flat dark UI.
- Hold the repeat key to place again. Right-click or Escape cancels a placement.
- Placed buildings are no longer rotated.

### Fixed

- Gold mine income no longer goes to pilots.
- Income shows in game money units.
- Mod logic pauses with the game.
- Multi-point routes no longer stop at the first point.
- Aircraft no longer land mid-order, and a new order cancels a landing.
- New ground vehicles wait for orders instead of driving off.
- Attack orders work on distant contacts and aircraft.
- Capture squads no longer ram the terminal building and can be moved elsewhere.
- Aircraft ordered to take a base land there.
- The enemy keeps buying a mix of aircraft all match, flies airstrikes, and no longer buys VTOLs.
- The enemy builds factories, leaves defenders at home, and goes for free bases first.
- Neither side can build on roads, runways or taxiways.
- Naval docks can be placed, and warships arrive at your dock.
- Map and route line fixes.
- Combat alerts moved to a draggable ALERTS window.
- Air Command refuses a mission you cannot pay for up front.
- Ground Control Duel no longer hands out free AI aircraft.

## 0.4.0.0

### Added

- Attack-move.
- PATROL loops.
- Guard and escort orders.
- Stances: Free Fire, Hold Fire, Hold Pos.
- RETREAT to repair or rearm, optionally automatic.
- Formations: ring, line, column, wedge.
- Waypoint actions: hold, radar off, radar on.
- Combat alerts and a battle log.
- Condition, ammo and order on the selection bar.
- Depots can add new units to a control group.
- Enemy commander AI, off by default.

### Changed

- Dark UI theme.

### Known limits

- Multiplayer clients only get loss and arrival alerts.
- Automatic retreat only works for units with an RTS order.
- The enemy commander only runs with advanced features enabled.

## 0.3.0.0

### Added

- Stop hotkey (`X`).
- Select by type: double-click for on screen, `Ctrl` + click for the whole faction.
- Shift-click removes a unit from the selection.
- Selection type chips.
- Idle unit cycling (`.`).
- Camera bookmarks on `Ctrl` + `F1` to `F4`.
- Order markers flash at ordered points.
- SHORTCUTS settings tab.

### Changed

- Attackers pick a new target when theirs dies.

## 0.2.0.0

### Added

- Order of Battle window.
- Control groups 1 to 9.
- Multi-point routes.
- Box selection.
- Attack orders.
- Aircraft orders through Air Command.
- Task airborne aircraft from AIR MISSIONS > IDLE.
- Resizable tactical map.
- Camera follow on selection.

### Changed

- RTS mode owns tactical map input.
- Right-click orders replace the base game's map order.
- Selection happens on mouse release.
- Units stuck for 60 s skip their travel point.

## 0.1.2.0 and earlier

Free camera, unit selection, move orders, depot spawning, supply helicopters, Air Command, naval purchases, SAM site builder and the tactical minimap.
