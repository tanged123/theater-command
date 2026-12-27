using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// How much a side may field at once, in points: one pool each for ground, air and sea, growing with the bases it
/// holds. Stronger units take more points, so a rich side has to choose instead of covering the map.
/// </summary>
/// <remarks>
/// The same for players and AI commanders, wherever the RTS rules are on. A side that loses a base, or that a mission
/// starts above its limit, keeps what it has and buys nothing more of that pool until there is room again.
/// Supply trucks, builders, aces and what stood on the map at the start take no points.
/// </remarks>
internal static class CommanderUnitPoints
{
    /// <summary>Points for a light vehicle, a drone or helicopter, and a boat.</summary>
    private const int Light = 1;
    private const int Medium = 2;
    private const int Heavy = 3;
    private const int StrongAircraft = 4;
    private const int CapitalShip = 6;

    /// <summary>A ship worth this much in the game counts as a capital ship, whatever its author filed it under.</summary>
    private const float CapitalShipValue = 2500f;

    private static readonly Dictionary<UnitDefinition, int> Points = new();

    /// <summary>Weapons that stood on the map when the match was first counted.</summary>
    private static readonly HashSet<PersistentID> Original = new();
    private static readonly Dictionary<FactionHQ, Count> Counts = new();

    // Sides and pools that were refused since they last had room, so that a queue that tries again says so once.
    private static readonly HashSet<(FactionHQ, Pool)> Told = new();

    private static bool originalRead;

    internal enum Pool
    {
        None,
        Ground,
        Air,
        Sea,
    }

    /// <summary>Forgets the last match.</summary>
    internal static void Reset()
    {
        Points.Clear();
        Original.Clear();
        Counts.Clear();
        Told.Clear();
        originalRead = false;
    }

    internal static Pool PoolOf(UnitDefinition? definition)
    {
        return definition switch
        {
            VehicleDefinition => Pool.Ground,
            BuildingDefinition { buildingType: BuildingType.DEF } => Pool.Ground,
            ShipDefinition => Pool.Sea,
            AircraftDefinition => CommanderPackRules.IsBoat(definition) ? Pool.Sea : Pool.Air,
            _ => Pool.None,
        };
    }

    /// <summary>What one unit takes from its pool.</summary>
    internal static int PointsOf(UnitDefinition definition)
    {
        if (!Points.TryGetValue(definition, out int points))
        {
            points = definition switch
            {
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

    /// <summary>The points a side may field in a pool, 0 where nothing is limited.</summary>
    internal static int Limit(FactionHQ? hq, Pool pool)
    {
        if (hq == null || !CommanderFeatureGate.AdvancedFeaturesEnabled)
        {
            return 0;
        }

        int bases = CommanderVictoryService.CountBases(hq);
        return pool switch
        {
            Pool.Ground => Mathf.Min(60 + (20 * bases), 200),
            Pool.Air => Mathf.Min(16 + (8 * bases), 48),
            Pool.Sea => Mathf.Min(12 + (6 * bases), 36),
            _ => 0,
        };
    }

    internal static int Used(FactionHQ hq, Pool pool)
    {
        if (!Counts.TryGetValue(hq, out Count count) || count.Frame != Time.frameCount)
        {
            count = Read(hq);
            Counts[hq] = count;
        }

        return pool switch
        {
            Pool.Ground => count.Ground,
            Pool.Air => count.Air,
            Pool.Sea => count.Sea,
            _ => 0,
        };
    }

    /// <summary>"Ground 34 of 120", or nothing where there is no limit.</summary>
    internal static string Describe(FactionHQ? hq, Pool pool)
    {
        int limit = Limit(hq, pool);
        return hq == null || limit <= 0 ? string.Empty : $"{pool} {Used(hq, pool)} of {limit}";
    }

    /// <summary>True when a side has no room left for an ordinary unit of a pool.</summary>
    internal static bool IsPoolFull(FactionHQ? hq, Pool pool)
    {
        int limit = Limit(hq, pool);
        return hq != null && limit > 0 && Used(hq, pool) + Medium > limit;
    }

    /// <summary>True when the side has no room for this unit. Tells the local player once until there is room again.</summary>
    internal static bool IsFull(FactionHQ? hq, UnitDefinition? definition, bool tellPlayer = true)
    {
        Pool pool = PoolOf(definition);
        int limit = Limit(hq, pool);
        if (hq == null || definition == null || limit <= 0)
        {
            return false;
        }

        int points = PointsOf(definition);
        if (points == 0 || Used(hq, pool) + points <= limit)
        {
            Told.Remove((hq, pool));
            return false;
        }

        if (ReferenceEquals(hq, CommanderGameAccess.GetLocalHq()))
        {
            if (tellPlayer && Told.Add((hq, pool)))
            {
                CommanderNotice.Fail(Refusal(hq, definition));
            }
        }
        else if (Told.Add((hq, pool)))
        {
            CommanderPlugin.Log.LogInfo($"{hq.faction?.factionName}: {Describe(hq, pool)} points, no room for a {definition.unitName}.");
        }

        return true;
    }

    /// <summary>Why the unit can't be bought, with the numbers and what helps.</summary>
    internal static string Refusal(FactionHQ hq, UnitDefinition definition)
    {
        return $"{Describe(hq, PoolOf(definition))} points in use, and this takes {PointsOf(definition)}. Each base adds room.";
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

    private static Count Read(FactionHQ hq)
    {
        if (!originalRead)
        {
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

        Count count = new() { Frame = Time.frameCount };
        if (CommanderEconomyService.Blueprints is { } blueprints)
        {
            foreach (CommanderEconomyService.ConstructionSite site in blueprints)
            {
                if (ReferenceEquals(site.Hq, hq) && PoolOf(site.Definition) == Pool.Ground)
                {
                    count.Ground += PointsOf(site.Definition);
                }
            }
        }

        if (hq.factionUnits == null)
        {
            return count;
        }

        foreach (PersistentID id in hq.factionUnits)
        {
            if (!id.TryGetUnit(out Unit unit) || unit.disabled || unit.definition == null
                || Original.Contains(id) || (unit is Aircraft aircraft && CommanderAces.IsAce(aircraft)))
            {
                continue;
            }

            int points = PointsOf(unit.definition);
            switch (PoolOf(unit.definition))
            {
                case Pool.Ground:
                    count.Ground += points;
                    break;
                case Pool.Air:
                    count.Air += points;
                    break;
                case Pool.Sea:
                    count.Sea += points;
                    break;
                case Pool.None:
                default:
                    break;
            }
        }

        return count;
    }

    private struct Count
    {
        internal int Frame;
        internal int Ground;
        internal int Air;
        internal int Sea;
    }
}
