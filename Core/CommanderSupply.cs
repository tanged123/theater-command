using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// How much a side can support at once. Ground, air, sea and infantry each have a supply; every unit takes some of it,
/// stronger ones more, and bases and buildings raise it. What new buildings add to the ground supply
/// arrives a few points a minute, so an army grows over the match instead of in a few minutes.
/// </summary>
/// <remarks>
/// The same for players and AI commanders, wherever the RTS rules are on. Losing a base or a building takes its supply
/// away and no unit: a side over its limit buys nothing more of that kind, and what is over costs double upkeep.
/// Supply trucks, builders, aces, a carrier's drones and the standing weapons a map starts with take nothing.
/// </remarks>
internal static class CommanderSupply
{
    /// <summary>What one level of these buildings adds, for the texts of their buttons too.</summary>
    internal const int SupplyDepotGives = 20;
    internal const int VehicleDepotGives = 10;
    internal const int NavalDockGives = 5;

    /// <summary>Squads that one level of a vehicle depot adds, beside its ground supply.</summary>
    internal const int VehicleDepotSquads = 2;

    /// <summary>How many kinds there are, <see cref="Kind.None"/> included, for lists by kind.</summary>
    internal const int KindCount = (int)Kind.Infantry + 1;

    /// <summary>Squads that each level of the upgrade Barracks adds to the headquarters.</summary>
    private const int BarracksSquads = 2;
    private const int HangarGives = 4;
    private const int ShelterGives = 2;
    private const int HelipadGives = 1;

    /// <summary>The names of the buildings that raise the air supply when a side puts them up.</summary>
    private const string Hangar = "Medium Aircraft Hangar";
    private const string Shelter = "Hardened Aircraft Shelter";
    private const string Helipad = "Helipad";

    /// <summary>Points for a light vehicle, a drone or helicopter, and a boat.</summary>
    private const int Light = 1;
    private const int Medium = 2;
    private const int Heavy = 3;
    private const int StrongAircraft = 4;
    private const int CapitalShip = 6;

    /// <summary>A ship worth this much in the game counts as a capital ship, whatever its author filed it under.</summary>
    private const float CapitalShipValue = 2500f;

    /// <summary>Ground supply still arriving from which on AI commanders stop building for more: two buildings' worth.</summary>
    private const int BuiltAhead = 40;

    /// <summary>The first seconds of a match, while the map's own units are still arriving.</summary>
    private const float OpeningSeconds = 10f;

    private static readonly Dictionary<UnitDefinition, int> Points = new();

    /// <summary>Buildings that stood on the map when the match was first counted.</summary>
    private static readonly HashSet<PersistentID> Original = new();
    private static readonly Dictionary<FactionHQ, State> States = new();
    private static readonly Dictionary<UnitDefinition, bool> DepotBuildings = new();

    // Sides and kinds that were refused since they last had room, so that a queue that tries again says so once.
    private static readonly HashSet<(FactionHQ, Kind)> Told = new();

    private static bool originalRead;

    internal enum Kind
    {
        None,
        Ground,
        Air,
        Sea,

        /// <summary>Squads of soldiers. Only with NO Infantry, see <see cref="CommanderInfantry.Exists"/>.</summary>
        Infantry,
    }

    /// <summary>The level of each Supply Depot a side has standing; set by whoever keeps the list.</summary>
    internal static System.Func<FactionHQ, IReadOnlyList<int>>? DepotLevels { get; set; }

    /// <summary>The guest's side's ground supply as the host counts it; -1 until it is told.</summary>
    internal static int HostGroundNow { get; set; } = -1;

    private static float Now => NetworkSceneSingleton<MissionManager>.i is { } manager ? manager.MissionTime : Time.time;

    private static bool IsOpening
    {
        get
        {
            MissionManager? manager = NetworkSceneSingleton<MissionManager>.i;
            return manager == null || manager.MissionTime < OpeningSeconds;
        }
    }

    /// <summary>Forgets the last match.</summary>
    internal static void Reset()
    {
        CommanderInfantry.Reset();
        Points.Clear();
        Original.Clear();
        States.Clear();
        Told.Clear();
        HostGroundNow = -1;
        originalRead = false;
    }

    /// <summary>Checks how the ground supply grows once at the start.</summary>
    internal static void SelfCheck()
    {
        if (Grow(90f, 150, 60f, 4) != 94f || Grow(149f, 150, 60f, 4) != 150f || Grow(120f, 100, 0f, 4) != 100f || Grow(90f, 450, 0f, 0) != 450f)
        {
            CommanderPlugin.Log.LogError("Self-check: the ground supply grows wrongly.");
        }
    }

    internal static Kind KindOf(UnitDefinition? definition)
    {
        return definition switch
        {
            VehicleDefinition when CommanderInfantry.IsSquad(definition) => Kind.Infantry,
            VehicleDefinition => Kind.Ground,
            BuildingDefinition { buildingType: BuildingType.DEF } => Kind.Ground,
            ShipDefinition => Kind.Sea,
            AircraftDefinition => CommanderPackRules.IsBoat(definition) ? Kind.Sea : Kind.Air,
            _ => Kind.None,
        };
    }

    /// <summary>What one unit takes of its supply.</summary>
    internal static int PointsOf(UnitDefinition definition)
    {
        if (!Points.TryGetValue(definition, out int points))
        {
            points = definition switch
            {
                VehicleDefinition when CommanderInfantry.IsSquad(definition) => CommanderInfantry.IsCarriersOwn(definition) ? 0 : Light,
                VehicleDefinition vehicle => Vehicle(vehicle),
                ShipDefinition ship => Ship(ship),
                AircraftDefinition aircraft => Aircraft(aircraft),
                BuildingDefinition { buildingType: BuildingType.DEF } gun => CommanderPriceScale.IsLauncher(gun) || CommanderPriceScale.IsSuperweapon(gun) ? Heavy : Medium,
                _ => 0,
            };
            Points[definition] = points;
        }

        return points;
    }

    /// <summary>The supply a side has of a kind, 0 where nothing is limited.</summary>
    internal static int Limit(FactionHQ? hq, Kind kind)
    {
        return hq == null || kind == Kind.None || !CommanderFeatureGate.AdvancedFeaturesEnabled ? 0 : Of(hq).Limits[(int)kind];
    }

    /// <summary>What bases and buildings give a side together, whether it has arrived yet or not.</summary>
    internal static int Given(FactionHQ? hq, Kind kind)
    {
        return hq == null || Limit(hq, kind) <= 0 ? 0 : Of(hq).Given[(int)kind];
    }

    /// <summary>True while part of what a side's buildings give is still arriving.</summary>
    internal static bool IsGrowing(FactionHQ? hq, Kind kind)
    {
        return Given(hq, kind) > Limit(hq, kind);
    }

    /// <summary>True when so much is still arriving that another building wouldn't help for a good while.</summary>
    internal static bool IsBuiltAhead(FactionHQ? hq, Kind kind)
    {
        return Given(hq, kind) - Limit(hq, kind) >= BuiltAhead;
    }

    /// <summary>"+20 ground supply, arriving at 4 a minute".</summary>
    internal static string GroundGain(int gives)
    {
        int perMinute = CommanderSettings.GroundSupplyPerMinute;
        return perMinute > 0 ? $"+{gives} ground supply, arriving at {perMinute} a minute" : $"+{gives} ground supply";
    }

    /// <summary>What a level of a vehicle depot gives: "+10 ground supply, arriving at 4 a minute, and room for 2 squads".</summary>
    internal static string VehicleDepotGain()
    {
        string ground = GroundGain(VehicleDepotGives);
        return CommanderInfantry.Exists ? $"{ground}, and room for {VehicleDepotSquads} squads" : ground;
    }

    /// <summary>True when a side has as many squads' worth of supply as the settings allow, so that no building adds more.</summary>
    internal static bool IsAtMost(FactionHQ? hq, Kind kind)
    {
        int most = CommanderSettings.InfantryPerSide;
        return kind == Kind.Infantry && hq != null && most > 0 && Limit(hq, kind) >= most;
    }

    /// <summary>What a side's units of a kind take, the blueprints of standing weapons included.</summary>
    internal static int Used(FactionHQ hq, Kind kind)
    {
        return Of(hq).Used[(int)kind];
    }

    /// <summary>For a supply building that changed within this frame, so that the next question sees it.</summary>
    internal static void ReadAgain(FactionHQ hq)
    {
        if (States.TryGetValue(hq, out State state))
        {
            state.Frame = -1;
        }
    }

    /// <summary>What is left of a kind's supply, 0 when the side is over it.</summary>
    internal static int Free(FactionHQ? hq, Kind kind)
    {
        return hq == null ? 0 : Mathf.Max(0, Limit(hq, kind) - Used(hq, kind));
    }

    /// <summary>How many more units of this type the side can support, or -1 where nothing limits them.</summary>
    internal static int RoomFor(FactionHQ? hq, UnitDefinition? definition)
    {
        Kind kind = KindOf(definition);
        if (hq == null || definition == null || Limit(hq, kind) <= 0 || PointsOf(definition) == 0)
        {
            return -1;
        }

        int room = Free(hq, kind) / PointsOf(definition);
        return kind == Kind.Air && CommanderSettings.AircraftPerSide > 0
            ? Mathf.Min(room, Mathf.Max(0, CommanderSettings.AircraftPerSide - Of(hq).Aircraft))
            : room;
    }

    /// <summary>What gives the side its supply of a kind. The list is good until the next call for the same side.</summary>
    internal static IReadOnlyList<Entry> Sources(FactionHQ hq, Kind kind)
    {
        return Of(hq).Sources[(int)kind];
    }

    /// <summary>What takes the side's supply of a kind.</summary>
    internal static IReadOnlyList<Entry> Uses(FactionHQ hq, Kind kind)
    {
        return Of(hq).Uses[(int)kind];
    }

    /// <summary>What every base a side holds adds.</summary>
    internal static int BaseGives(Kind kind)
    {
        return kind switch
        {
            Kind.Ground => 20,
            Kind.Air or Kind.Infantry => 4,
            _ => 2,
        };
    }

    /// <summary>What a new building of this type adds and to which supply; nothing for most.</summary>
    internal static (Kind Kind, int Gives) GivesOf(BuildingDefinition definition)
    {
        return definition.unitName switch
        {
            Hangar => (Kind.Air, HangarGives),
            Shelter => (Kind.Air, ShelterGives),
            Helipad => (Kind.Air, HelipadGives),
            _ => IsVehicleDepot(definition) ? (Kind.Ground, VehicleDepotGives) : (Kind.None, 0),
        };
    }

    /// <summary>What a unit's upkeep is multiplied by: 1, and up to 2 the further its side is over its supply.</summary>
    internal static float UpkeepFactor(Unit unit)
    {
        Kind kind = KindOf(unit.definition);
        FactionHQ? hq = unit.NetworkHQ;

        // By what the buildings give, not by what has arrived of it: nobody pays for having to wait.
        int limit = Given(hq, kind);
        if (hq == null || limit <= 0 || PointsOf(unit.definition) == 0 || Original.Contains(unit.persistentID))
        {
            return 1f;
        }

        int used = Used(hq, kind);
        return used <= limit ? 1f : 1f + ((used - limit) / (float)used);
    }

    /// <summary>"Ground 34 of 120", or nothing where there is no limit.</summary>
    internal static string Describe(FactionHQ? hq, Kind kind)
    {
        int limit = Limit(hq, kind);
        return hq == null || limit <= 0 ? string.Empty : $"{kind} {Used(hq, kind)} of {limit}";
    }

    /// <summary>True when a side has no room left for an ordinary unit of a kind.</summary>
    internal static bool IsKindFull(FactionHQ? hq, Kind kind)
    {
        int limit = Limit(hq, kind);
        return hq != null && limit > 0 && Used(hq, kind) + Medium > limit;
    }

    /// <summary>True when the side has no room for this unit. Tells the local player once until there is room again.</summary>
    internal static bool IsFull(FactionHQ? hq, UnitDefinition? definition, bool tellPlayer = true)
    {
        Kind kind = KindOf(definition);
        int limit = Limit(hq, kind);
        if (hq == null || definition == null || limit <= 0)
        {
            return false;
        }

        if (RoomFor(hq, definition) != 0)
        {
            Told.Remove((hq, kind));
            return false;
        }

        if (ReferenceEquals(hq, CommanderGameAccess.GetLocalHq()))
        {
            if (tellPlayer && Told.Add((hq, kind)))
            {
                CommanderNotice.Fail(Refusal(hq, definition));
            }
        }
        else if (Told.Add((hq, kind)))
        {
            CommanderPlugin.Log.LogInfo($"{hq.faction?.factionName}: {Describe(hq, kind)} supply in use, no room for a {definition.unitName}.");
        }

        return true;
    }

    /// <summary>Why the unit can't be bought, with the numbers and what helps.</summary>
    internal static string Refusal(FactionHQ hq, UnitDefinition definition)
    {
        Kind kind = KindOf(definition);
        if (Free(hq, kind) >= PointsOf(definition))
        {
            return $"You have {Of(hq).Aircraft} aircraft, the most for one side in Settings (Performance).";
        }

        if (IsAtMost(hq, kind))
        {
            return $"You have {Used(hq, kind)} squads, and {Limit(hq, kind)} are the most for one side in Settings (Performance).";
        }

        if (IsGrowing(hq, kind))
        {
            return $"Not enough ground supply yet: {Used(hq, kind)} of {Limit(hq, kind)} in use, and this takes {PointsOf(definition)}. It grows by {CommanderSettings.GroundSupplyPerMinute} a minute, up to {Given(hq, kind)}.";
        }

        string more = kind switch
        {
            Kind.Ground => "Supply Depots, vehicle depots",
            Kind.Air => "Hangars, shelters",
            Kind.Infantry => "Vehicle depots",
            _ => "Naval docks",
        };
        string name = kind switch
        {
            Kind.Ground => "ground",
            Kind.Air => "air",
            Kind.Infantry => "infantry",
            _ => "sea",
        };
        return $"Not enough {name} supply: {Used(hq, kind)} of {Limit(hq, kind)} in use, and this takes {PointsOf(definition)}. {more} and bases add more.";
    }

    internal static bool IsVehicleDepot(UnitDefinition definition)
    {
        if (!DepotBuildings.TryGetValue(definition, out bool depot))
        {
            depot = definition.unitPrefab != null && definition.unitPrefab.GetComponentInChildren<VehicleDepot>(true) != null;
            DepotBuildings[definition] = depot;
        }

        return depot;
    }

    private static int Vehicle(VehicleDefinition definition)
    {
        if (CommanderEconomyService.IsSupplyTruck(definition)
            || CommanderEnemyCommanderService.IsBuilderVehicle(definition)
            || definition.vehicleType == VehicleType.TRUCK)
        {
            return 0;
        }

        return CommanderPriceScale.IsNuclear(definition) ? Heavy
            : CommanderEnemyCommanderService.IsFireControlVehicle(definition) ? Light
            : definition.vehicleType switch
            {
                VehicleType.R_SAM => Heavy,
                VehicleType.MBT or VehicleType.ART or VehicleType.AAA or VehicleType.IR_SAM => Medium,
                _ => Light,
            };
    }

    private static int Aircraft(AircraftDefinition definition)
    {
        if (CommanderPackRules.IsBoat(definition))
        {
            return Heavy;
        }

        if (CommanderPackRules.IsTopTier(definition)
            || (CommanderPackRules.JobsOf(definition) & CommanderPackRules.AirJobs.Bomber) != 0)
        {
            return StrongAircraft;
        }

        bool drone = (CommanderPackRules.JobsOf(definition) & CommanderPackRules.AirJobs.Drone) != 0;
        bool rotors = definition.unitPrefab != null && definition.unitPrefab.GetComponentInChildren<RotorShaft>(true) != null;
        return drone || rotors ? Light : Medium;
    }

    private static int Ship(ShipDefinition definition)
    {
        if (CommanderPackRules.IsSubmarine(definition))
        {
            return Heavy;
        }

        return definition.value >= CapitalShipValue
            ? CapitalShip
            : definition.shipType switch
            {
                ShipType.CV or ShipType.LHA or ShipType.LFD => CapitalShip,
                ShipType.DDG => Heavy,
                ShipType.PB or ShipType.LC => Light,
                _ => Medium,
            };
    }

    private static State Of(FactionHQ hq)
    {
        if (!States.TryGetValue(hq, out State state))
        {
            States[hq] = state = new State();
        }

        // Several purchases can fall into one frame, but a unit bought shows only in the next one anyway.
        if (state.Frame != Time.frameCount)
        {
            state.Frame = Time.frameCount;
            Read(hq, state);
        }

        return state;
    }

    private static void Read(FactionHQ hq, State state)
    {
        NoteOriginal();
        state.Clear();
        int depots = 0;
        int depotLevels = 0;
        int docks = 0;
        int dockLevels = 0;
        int helipads = 0;
        int shelters = 0;
        int hangars = 0;
        CommanderEconomyService? economy = CommanderEconomyService.Instance;
        foreach (PersistentID id in hq.factionUnits ?? (IEnumerable<PersistentID>)System.Array.Empty<PersistentID>())
        {
            if (!id.TryGetUnit(out Unit unit) || unit.disabled || unit.definition == null)
            {
                continue;
            }

            bool original = Original.Contains(id);
            if (unit is Building)
            {
                int dockLevel = economy?.GetNavalDockLevel(unit) ?? 0;
                if (dockLevel > 0)
                {
                    docks++;
                    dockLevels += dockLevel;
                }
                else if (IsVehicleDepot(unit.definition))
                {
                    depots++;
                    depotLevels += CommanderEconomyService.GetDepotLevel(unit);
                }
                else if (!original)
                {
                    helipads += unit.definition.unitName == Helipad ? 1 : 0;
                    shelters += unit.definition.unitName == Shelter ? 1 : 0;
                    hangars += unit.definition.unitName == Hangar ? 1 : 0;
                }
            }

            if (original || (unit is Aircraft aircraft && CommanderAces.IsAce(aircraft)))
            {
                continue;
            }

            state.Aircraft += unit is Aircraft && !CommanderPackRules.IsBoat(unit.definition) ? 1 : 0;
            if (!CommanderPackRules.IsCarriedDrone(unit))
            {
                state.Use(unit.definition);
            }
        }

        if (CommanderEconomyService.Blueprints is { } blueprints)
        {
            foreach (CommanderEconomyService.ConstructionSite site in blueprints)
            {
                if (ReferenceEquals(site.Hq, hq))
                {
                    state.Use(site.Definition);
                }
            }
        }

        int bases = CommanderVictoryService.CountBases(hq);
        IReadOnlyList<int>? supplyDepots = DepotLevels?.Invoke(hq);
        int supplyDepotLevels = 0;
        for (int i = 0; i < (supplyDepots?.Count ?? 0); i++)
        {
            supplyDepotLevels += supplyDepots![i];
        }

        state.Add(Kind.Ground, "Bases", bases, BaseGives(Kind.Ground) * bases);
        state.Add(Kind.Ground, "Supply Depots", supplyDepots?.Count ?? 0, SupplyDepotGives * supplyDepotLevels);
        state.Add(Kind.Ground, "Vehicle depots", depots, VehicleDepotGives * depotLevels);
        state.Add(Kind.Air, "Bases", bases, BaseGives(Kind.Air) * bases);
        state.Add(Kind.Air, "Aircraft hangars", hangars, HangarGives * hangars);
        state.Add(Kind.Air, "Aircraft shelters", shelters, ShelterGives * shelters);
        state.Add(Kind.Air, "Helipads", helipads, HelipadGives * helipads);
        state.Add(Kind.Sea, "Bases", bases, BaseGives(Kind.Sea) * bases);
        state.Add(Kind.Sea, "Naval docks", docks, NavalDockGives * dockLevels);
        state.Add(Kind.Infantry, "Bases", bases, BaseGives(Kind.Infantry) * bases);
        state.Add(Kind.Infantry, "Vehicle depots", depots, VehicleDepotSquads * depotLevels);
        int barracks = CommanderEconomyService.GetTechLevel(hq, CommanderTech.Barracks);
        state.Add(Kind.Infantry, "Barracks", barracks, BarracksSquads * barracks);
        AddStart(state, Kind.Ground, 40);
        AddStart(state, Kind.Air, 12);
        AddStart(state, Kind.Sea, 4);
        AddStart(state, Kind.Infantry, 6);

        // A mission may start a side with more squads than the settings allow, and keeps them.
        const int Infantry = (int)Kind.Infantry;
        if (CommanderSettings.InfantryPerSide > 0)
        {
            state.Limits[Infantry] = Mathf.Min(state.Limits[Infantry], Mathf.Max(CommanderSettings.InfantryPerSide, state.Start[Infantry]));
        }

        // After the start, which is worked out from what the buildings really give.
        const int Ground = (int)Kind.Ground;
        float now = Now;
        int given = state.Limits[Ground];
        state.Limits.CopyTo(state.Given, 0);
        state.Arrived = state.Arrived < 0f || IsOpening ? given
            : Grow(state.Arrived, given, Mathf.Max(0f, now - state.ArrivedAt), CommanderSettings.GroundSupplyPerMinute);
        state.ArrivedAt = now;
        state.Limits[Ground] = CommanderNetwork.IsGuest && HostGroundNow >= 0 ? Mathf.Min(given, HostGroundNow) : (int)state.Arrived;
    }

    /// <summary>How much has arrived of what the buildings give. A lost building takes its share at once.</summary>
    private static float Grow(float arrived, int given, float seconds, int perMinute)
    {
        return perMinute <= 0 ? given : Mathf.Min(given, arrived + (seconds * perMinute / 60f));
    }

    /// <summary>What every side has without any building. A side that a map starts with more units than that supports gets
    /// the difference on top for the whole match, so that nobody begins over the limit.</summary>
    private static void AddStart(State state, Kind kind, int start)
    {
        int index = (int)kind;
        if (state.Start[index] == 0 || IsOpening)
        {
            state.Start[index] = Mathf.Max(start, state.Start[index], state.Used[index] - state.Limits[index]);
        }

        state.Add(kind, "Headquarters", 1, state.Start[index]);
    }

    /// <summary>Remembers the buildings the map starts with. A guest who joins later takes what stands then, which only
    /// changes the numbers on the guest's own screen: the host decides what can be bought.</summary>
    private static void NoteOriginal()
    {
        if (originalRead && !IsOpening)
        {
            return;
        }

        originalRead = true;
        foreach (FactionHQ side in FactionRegistry.GetAllHQs())
        {
            foreach (PersistentID id in side?.factionUnits ?? (IEnumerable<PersistentID>)System.Array.Empty<PersistentID>())
            {
                if (id.TryGetUnit(out Unit unit) && unit is Building)
                {
                    Original.Add(id);
                }
            }
        }
    }

    /// <summary>The heading a unit counts under in <see cref="Uses"/>.</summary>
    private static string GroupOf(UnitDefinition definition)
    {
        return definition switch
        {
            BuildingDefinition => "Standing weapons",
            VehicleDefinition when CommanderInfantry.IsSquad(definition) => "Squads",
            VehicleDefinition { vehicleType: VehicleType.MBT } => "Tanks",
            VehicleDefinition { vehicleType: VehicleType.ART } => "Artillery",
            VehicleDefinition { vehicleType: VehicleType.R_SAM } => "Radar SAMs",
            VehicleDefinition { vehicleType: VehicleType.AAA or VehicleType.IR_SAM } => "Short-range air defence",
            VehicleDefinition => "Carriers and light vehicles",
            AircraftDefinition when CommanderPackRules.IsBoat(definition) => "Submarines",
            AircraftDefinition => PointsOf(definition) switch
            {
                Light => "Helicopters and drones",
                Medium => "Jets and propeller aircraft",
                _ => "Bombers and superplanes",
            },
            ShipDefinition ship when CommanderPackRules.IsSubmarine(ship) => "Submarines",
            _ => PointsOf(definition) switch
            {
                Light => "Boats",
                Medium => "Corvettes and frigates",
                Heavy => "Destroyers",
                _ => "Capital ships",
            },
        };
    }

    /// <summary>One line of the supply panel: "Tanks", how many, and what they take or give together.</summary>
    internal readonly struct Entry
    {
        internal Entry(string label, int count, int supply)
        {
            Label = label;
            Count = count;
            Supply = supply;
        }

        internal string Label { get; }

        internal int Count { get; }

        internal int Supply { get; }
    }

    /// <summary>One side's supply as it was read this frame, by <see cref="Kind"/>.</summary>
    private sealed class State
    {
        internal State()
        {
            for (int i = 0; i < KindCount; i++)
            {
                Sources[i] = new List<Entry>();
                Uses[i] = new List<Entry>();
            }
        }

        internal int Frame { get; set; } = -1;

        internal int Aircraft { get; set; }

        /// <summary>What the side had without buildings when it was first read; kept for the match.</summary>
        internal int[] Start { get; } = new int[KindCount];

        /// <summary>What the side can use: <see cref="Given"/>, for the ground as much of it as has arrived.</summary>
        internal int[] Limits { get; } = new int[KindCount];

        /// <summary>What bases and buildings give together.</summary>
        internal int[] Given { get; } = new int[KindCount];

        /// <summary>The ground supply that has arrived, -1 before the first count.</summary>
        internal float Arrived { get; set; } = -1f;

        /// <summary>The match's time of that count.</summary>
        internal float ArrivedAt { get; set; }

        internal int[] Used { get; } = new int[KindCount];

        internal List<Entry>[] Sources { get; } = new List<Entry>[KindCount];

        internal List<Entry>[] Uses { get; } = new List<Entry>[KindCount];

        internal void Clear()
        {
            Aircraft = 0;
            for (int i = 0; i < KindCount; i++)
            {
                Limits[i] = 0;
                Used[i] = 0;
                Sources[i].Clear();
                Uses[i].Clear();
            }
        }

        internal void Add(Kind kind, string label, int count, int supply)
        {
            Limits[(int)kind] += supply;
            if (supply > 0)
            {
                Sources[(int)kind].Add(new Entry(label, count, supply));
            }
        }

        internal void Use(UnitDefinition definition)
        {
            Kind kind = KindOf(definition);
            int points = kind == Kind.None ? 0 : PointsOf(definition);
            if (points == 0)
            {
                return;
            }

            Used[(int)kind] += points;
            string label = GroupOf(definition);
            List<Entry> uses = Uses[(int)kind];
            for (int i = 0; i < uses.Count; i++)
            {
                if (uses[i].Label == label)
                {
                    uses[i] = new Entry(label, uses[i].Count + 1, uses[i].Supply + points);
                    return;
                }
            }

            uses.Add(new Entry(label, 1, points));
        }
    }
}
