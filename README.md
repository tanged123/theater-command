# Theater Command

An RTS command mode for **Nuclear Option 0.35**, made to run inside a large set of aircraft and vehicle mods.

It is based on Ground Control (RTS) by simonsimme and contributors: https://github.com/simonsimme/Ground-Controll-RTS. It starts from [legally-distinct-control](https://github.com/falcon256/legally-distinct-control) 1.0.0.9 by falcon256, the unofficial port to 0.35. It is not an official version of either, and it is non-commercial under the same [license](LICENSE).

> [!WARNING]
> **Experimental.** This version builds against game version 0.35.4 and has only been tried briefly in the game.

## What differs from the port

- Aircraft lists are read from each hangar once and kept, instead of asking every hangar about every aircraft. See `AirCommand/CommanderHangarStock.cs` for why.
- Bases, research, prices and AI commanders are only on in the bundled missions and in missions with the `Theater Command` tag. The port also turned them on in any mission with a name such as "Escalation". The host can still turn them on elsewhere with the AI COMMANDERS setting or the unlock button.
- Unit prices go back to normal when a match ends.
- New default keys, listed below.
- Its own plugin identifier and settings file. It does not load beside Ground Control or legally-distinct-control.

## Keys

| Action | Key |
| --- | --- |
| Command view on and off | F5 |
| Build, Research, Buy, Forces | B, R, G, O |
| Orders | Right mouse button, held for the other orders |
| Add: to the selection, to a route, another of the same | Shift |
| Whole group: store it with 1-9, take all of a type, box units on the map | Ctrl |
| Game speed 1x, 2x, 4x (host only) | Numpad 1, 2, 4 |

Settings > Keys lists every key and changes it.

## Install

1. Install BepInEx 5 for Nuclear Option and close the game.
2. Move Ground Control or legally-distinct-control out of `BepInEx/plugins`.
3. Build the mod (below) and copy everything from `bin/stage` into its own folder in `BepInEx/plugins`. Keep both DLLs and the mission JSON files together.
4. Start the game, select **Theater Command Islands** or **Theater Command Inland** and press **F5** to command.

## Command a transport

- Open **Buy > Air** and pick a transport. Its task is **CARGO**. **LOAD** opens the cargo panel of NOWT beside the window: the bay from above, what is loaded, and everything that fits, with weight and price. Without NOWT the window shows a plain list instead.
- Choose **AIRDROP** or **LAND** and an airfield, then **PICK THE DROP POINT** and click the map or the ground. Hold Shift on the click to send another run. For a landing, a green ring marks a good spot and a red one says what is wrong; a click on a red place offers the nearest good spot or an airdrop.
- A plane told to land goes to your runway nearest to the point, if it is long enough. Vehicles drive on from there, containers stay at the airfield. It never lands on a ship or on the airfield it starts from.
- A plane drops from 200 m at about 420 km/h, in a straight line over the point. It needs some 5 km of room to line up, and comes round again if the first pass doesn't fit.
- **RESCUE** sends a helicopter with a sling hook for downed pilots, yours or the enemy's.
- Drag **ALTITUDE** in the selection bar. The value beside the order shows the lead aircraft’s measured height above ground. **AUTO** restores the mission default. Rotary aircraft accept cruise orders up to 3,000 m. Terrain avoidance and landing approaches can change actual height.

## Warhead production

The commander panel shows the stockpile even when empty. If it shows no storage, build a bunker near your airbase. Each active enrichment plant produces one warhead every 120 seconds at default settings. Research and escalation requirements still apply.

## Research

**Research** opens on the tech tree. It decides which units you may buy and which factories you may build; [UNITS.md](UNITS.md) has all of it. Click a programme to see what it opens, then queue it with whatever it needs. The second page, **Upgrades**, makes what you have better.

An aircraft you fly yourself needs no research.

## Orbital rockets

With the Star Front mod installed, the programme **Launch Site** opens the launch site under **Build > New**, and **Strike Satellites** its second kind of launch. Launches are bought under **Build > Yours**.

| Launch | Price | What it does |
| --- | --- | --- |
| Radar satellite | $600m | Shows enemy aircraft and ships below it for 20 minutes. One at a time. |
| Strike satellite | $2.5b | Hits one enemy base, once. |

A rocket stands on its pad for 7 minutes, climbs for 5 and deploys for 5. Both sides see it on the pad, and a rocket destroyed there is lost. A side can launch once every 30 minutes and have one launch site ($2.5b).

## Islands and Inland

On Islands, Boscali starts at Cliffline in the northeast and Primeva at Broken Atoll in the southwest. Each side starts with a vehicle depot. Seven neutral airfields offer staging points for transports. Capture the enemy home base to win.

The bundled Inland scenario starts Boscali at Airbase10 and Primeva at Airbase11. Capture the opposing base to win. Docks can launch into local water without a nearby sea lane. The game still handles ship navigation, so routes across disconnected waterways may fail.

Use matching builds for multiplayer.

## Build from source

Install a recent .NET SDK, Nuclear Option and BepInEx. Run this command in PowerShell, adjusting the game path as needed.

```powershell
dotnet build GroundControlRts.csproj -c Release -p:NoLogs=true "-p:GameDir=C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option"
```

Copy the contents of `bin/stage` into a separate plugin folder. Omit `-p:NoLogs=true` for diagnostic logging. Game assemblies and third-party plugins are not bundled.
