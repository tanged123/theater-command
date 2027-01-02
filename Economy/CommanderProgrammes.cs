using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// Every programme of the tech tree. A programme opens a group of units, and the factories that make them.
/// </summary>
/// <remarks>Append only: the number goes over the network and into <see cref="CommanderProgrammes"/>' table.</remarks>
internal enum CommanderProgramme
{
    MotorPool,
    BattleTanks,
    HeavyArmour,
    FieldArtillery,
    LongRangeFires,
    Superguns,
    RadarSams,
    LayeredDefence,

    LightWing,
    FrontlineFighters,
    ModernFighters,
    AirDominance,
    StrikeWing,
    Bombers,
    HeavyBombers,
    AirSupport,
    AirliftAndJamming,
    Superplanes,

    CoastalForce,
    Escorts,
    SurfaceFleet,
    Carriers,
    BattleLine,
    Submarines,
    MissileSubmarines,
    Superfleet,

    TacticalNuclear,
    StrategicNuclear,
    ReconSatellites,
    LaunchSite,
    StrikeSatellites,

    // Only with NO Infantry installed.
    InfantrySupport,
    MissileTeams,
}

/// <summary>
/// The tech tree itself: which programmes there are, what each one needs, how long it takes, and which programme a
/// unit belongs to. Nothing here knows about a match; what a side has done is in <see cref="CommanderEconomyService"/>.
/// </summary>
/// <remarks>
/// A unit's place comes from its own record in the running game (rank and jobs, or kind and price), never from a list
/// of names. A unit from another mod therefore has a place at once, and one whose price a balance mod changes moves
/// by itself. Prices are the game's own, in millions, before <see cref="CommanderPriceScale"/>.
/// </remarks>
internal static class CommanderProgrammes
{
    internal const int Count = (int)CommanderProgramme.MissileTeams + 1;

    internal const int TopTier = 5;

    /// <summary>How much of the time is left to do for a programme that an enemy has finished already.</summary>
    internal const float CatchUpFactor = 0.7f;

    /// <summary>No number of labs is ever this much faster than one.</summary>
    internal const float TopSpeed = 1.5f;

    internal static readonly string[] AreaNames = { "Ground", "Air", "Sea", "Strategic" };

    /// <summary>What an aircraft that is worth its place among the superplanes costs at least.</summary>
    private const float SuperplanePrice = 300f;
    private const int SuperplaneRank = 7;

    private const float SuperfleetPrice = 4500f;
    private const float SupercarrierPrice = 6000f;
    private const float FleetCarrierPrice = 2500f;
    private const float BattleLinePrice = 2000f;
    private const float LargeSupportPrice = 1800f;
    private const float MissileSubmarinePrice = 2000f;

    private const float SupergunPrice = 60f;
    private const float HeavyGunPrice = 30f;
    private const float LongRangeLauncherPrice = 15f;
    private const float HeavyArmourPrice = 14f;
    private const float BattleTankPrice = 10f;
    private const float LongRangeSamPrice = 14f;

    /// <summary>From here on an air defence gun is one that shoots down shells and missiles.</summary>
    private const float InterceptorGunPrice = 10f;

    /// <summary>Lab minutes of a programme, by tier. The first tier is there from the start.</summary>
    private static readonly float[] TierMinutes = { 0f, 0f, 3f, 5f, 8f, 13f };

    /// <summary>
    /// In <see cref="CommanderProgramme"/> order: name, what it opens in a few words, area, row in the window (from the
    /// top of its area), tier, symbol, and the programmes of which it needs one.
    /// </summary>
    private static readonly Info[] Table =
    {
        new("Motor Pool", "Light vehicles, infrared SAMs, AA guns and radars.", 0, 1, 1, "Research.MechanisedInfantry"),
        new("Main Battle Tanks", "Main battle tanks and heavy tank hunters.", 0, 0, 2, "Research.ArmouredSpearhead", CommanderProgramme.MotorPool),
        new("Heavy Armour", "The heaviest tanks.", 0, 0, 3, "Research.CompositeArmour", CommanderProgramme.BattleTanks),
        new("Field Artillery", "Howitzers and rocket launchers.", 0, 1, 2, "Research.MobileArtillery", CommanderProgramme.MotorPool),
        new("Long-Range Fires", "Ballistic and cruise missile launchers and the lighter railguns.", 0, 1, 3, "Research.BallisticMissiles", CommanderProgramme.FieldArtillery),
        new("Superguns", "The biggest guns to build.", 0, 1, 4, "Research.SuperweaponProgramme", CommanderProgramme.LongRangeFires),
        new("Radar SAMs", "Radar SAM launchers, their fire control, SAM site batteries and CRAM.", 0, 2, 2, "Research.RadarGuidedSams", CommanderProgramme.MotorPool),
        new("Layered Defence", "Long-range radar SAMs and ground lasers.", 0, 2, 3, "Research.FocusingOptics", CommanderProgramme.RadarSams),

        new("Light Wing", "Light aircraft, light helicopters and the oldest jets.", 1, 1, 1, "Building.hangar"),
        new("Frontline Fighters", "Fighters of rank 2 and 3.", 1, 0, 2, "Research.AirSuperiority", CommanderProgramme.LightWing),
        new("Modern Fighters", "Fighters of rank 4.", 1, 0, 3, "Research.AgileSeekers", CommanderProgramme.FrontlineFighters),
        new("Air Dominance", "The best fighters short of a superplane.", 1, 0, 4, "Research.LowObservable", CommanderProgramme.ModernFighters),
        new("Strike Wing", "Attack aircraft and attack helicopters.", 1, 1, 2, "Research.StrikeAndInterdiction", CommanderProgramme.LightWing),
        new("Bombers", "Bombers and strike aircraft of rank 4.", 1, 1, 3, "Research.PrecisionMunitions", CommanderProgramme.StrikeWing),
        new("Heavy Bombers", "The biggest bombers and flying arsenals.", 1, 1, 4, "Research.StrikePackage", CommanderProgramme.Bombers),
        new("Air Support", "Transports, tankers and submarine hunters.", 1, 2, 2, "Research.Logistics", CommanderProgramme.LightWing),
        new("Airlift and Jamming", "Heavy transports, radar aircraft and jammers.", 1, 2, 3, "Research.JammingArrays", CommanderProgramme.AirSupport),
        new("Superplanes", "Superplanes for your airfields.", 1, 1, 5, "Research.AceProgramme", CommanderProgramme.AirDominance, CommanderProgramme.HeavyBombers),

        new("Coastal Force", "Patrol boats and landing craft.", 2, 1, 1, "Research.MosquitoFleet"),
        new("Escorts", "Corvettes and frigates.", 2, 1, 2, "Research.WolfPacks", CommanderProgramme.CoastalForce),
        new("Surface Fleet", "Destroyers, cruisers and light carriers.", 2, 1, 3, "Research.DestroyerSquadrons", CommanderProgramme.Escorts),
        new("Carriers", "Fleet carriers.", 2, 0, 4, "Research.CarrierBattleGroup", CommanderProgramme.SurfaceFleet),
        new("Battle Line", "Battleships and battlecruisers.", 2, 1, 4, "Research.GunboatDiplomacy", CommanderProgramme.SurfaceFleet),
        new("Submarines", "Attack submarines.", 2, 2, 3, "Research.SilentRunning", CommanderProgramme.Escorts),
        new("Missile Submarines", "The biggest submarines.", 2, 2, 4, "Research.ShadowFleet", CommanderProgramme.Submarines),
        new("Superfleet", "Supercarriers and ships with superweapons.", 2, 1, 5, "Research.ArsenalShips", CommanderProgramme.Carriers, CommanderProgramme.BattleLine, CommanderProgramme.MissileSubmarines),

        new("Tactical Nuclear", "Clears your side for tactical nuclear weapons. Opens the enrichment plant and nuclear launchers.", 3, 0, 3, "Research.TacticalClearance"),
        new("Strategic Nuclear", "Clears your side for strategic nuclear weapons.", 3, 0, 4, "Research.StrategicClearance", CommanderProgramme.TacticalNuclear),
        new("Recon Satellites", "Every 2 minutes a satellite pass puts every enemy building on your map.", 3, 1, 2, "Research.SatelliteReconnaissance"),
        new("Launch Site", "The launch site and its radar satellites, which find enemy aircraft and ships.", 3, 1, 3, "Building.launch_site", CommanderProgramme.ReconSatellites),
        new("Strike Satellites", "Satellites that hit a whole base, once each, from your launch site.", 3, 1, 5, "Research.OrbitalProgramme", CommanderProgramme.LaunchSite),

        new("Infantry Support", "Assault squads, paratroopers and mortar teams.", 0, 3, 2, "Research.InfantrySupport", CommanderProgramme.MotorPool),
        new("Missile Teams", "Squads with anti-tank and anti-aircraft missiles.", 0, 3, 3, "Research.MissileTeams", CommanderProgramme.InfantrySupport),
    };

    internal static Info Of(CommanderProgramme programme)
    {
        return Table[(int)programme];
    }

    internal static float MinutesOf(CommanderProgramme programme)
    {
        return MinutesOfTier(Of(programme).Tier);
    }

    internal static float MinutesOfTier(int tier)
    {
        return TierMinutes[tier];
    }

    /// <summary>
    /// What <paramref name="labs"/> labs get done compared with one: half without any, and each further lab adds half of
    /// what the one before it added. A side with money to burn therefore stays under <see cref="TopSpeed"/>.
    /// </summary>
    internal static float SpeedOf(int labs)
    {
        return labs <= 0 ? 0.5f : TopSpeed - Mathf.Pow(0.5f, labs);
    }

    /// <summary>
    /// What still has to be done for <paramref name="target"/>, itself included, in the order to do it. Where one of
    /// several programmes is enough it takes the shortest way. Empty when it is done.
    /// </summary>
    internal static List<CommanderProgramme> PathTo(CommanderProgramme target, System.Predicate<CommanderProgramme> isDone)
    {
        List<CommanderProgramme> path = new();
        if (isDone(target))
        {
            return path;
        }

        float shortest = float.MaxValue;
        foreach (CommanderProgramme need in Of(target).Needs)
        {
            List<CommanderProgramme> way = PathTo(need, isDone);
            float minutes = 0f;
            foreach (CommanderProgramme step in way)
            {
                minutes += MinutesOf(step);
            }

            if (minutes < shortest)
            {
                shortest = minutes;
                path = way;
            }
        }

        path.Add(target);
        return path;
    }

    internal static CommanderProgramme PlaceAircraft(in AircraftFacts facts)
    {
        if (facts.Submarine)
        {
            return CommanderProgramme.MissileSubmarines;
        }

        if (facts.Rank >= SuperplaneRank || (facts.AcesOnly && facts.Price >= SuperplanePrice))
        {
            return CommanderProgramme.Superplanes;
        }

        // A plane that a commander may only have as a reward is never an ordinary one, however cheap.
        if (facts.Superplane)
        {
            return CommanderProgramme.AirDominance;
        }

        if (facts.Rank <= 1)
        {
            return CommanderProgramme.LightWing;
        }

        const CommanderPackRules.AirJobs strikeJobs = CommanderPackRules.AirJobs.Attack | CommanderPackRules.AirJobs.Bomber | CommanderPackRules.AirJobs.AttackHelo;
        const CommanderPackRules.AirJobs supportJobs = CommanderPackRules.AirJobs.Support | CommanderPackRules.AirJobs.Transport
            | CommanderPackRules.AirJobs.UtilityHelo | CommanderPackRules.AirJobs.SubmarineHunter;
        bool fighter = (facts.Jobs & CommanderPackRules.AirJobs.Fighter) != 0;
        bool support = (facts.Jobs & supportJobs) != 0;
        bool strike = (facts.Jobs & strikeJobs) != 0 || (facts.Rotary && !support);
        if (facts.Rank >= 5)
        {
            return !fighter && (strike || (facts.Jobs & CommanderPackRules.AirJobs.Transport) != 0)
                ? CommanderProgramme.HeavyBombers
                : CommanderProgramme.AirDominance;
        }

        // One without any job is a jet the pack leaves to human pilots or to aces.
        bool modern = facts.Rank == 4;
        return fighter || (facts.Jobs == CommanderPackRules.AirJobs.None && !facts.Rotary) ? modern ? CommanderProgramme.ModernFighters : CommanderProgramme.FrontlineFighters
            : strike ? modern ? CommanderProgramme.Bombers : CommanderProgramme.StrikeWing
            : modern ? CommanderProgramme.AirliftAndJamming : CommanderProgramme.AirSupport;
    }

    /// <param name="type">The class it has in the game, which knows no cruiser and no battleship: both are destroyers.</param>
    /// <param name="superweapons">It carries a superweapon, so it is the best a dock launches at any price.</param>
    /// <param name="submarine">A submarine that is a ship to the game.</param>
    /// <param name="price">Its own price in the game.</param>
    internal static CommanderProgramme PlaceShip(ShipType type, bool superweapons, bool submarine, float price)
    {
        bool carrier = type is ShipType.CV or ShipType.LHA or ShipType.LFD;
        if (superweapons || price >= (carrier ? SupercarrierPrice : SuperfleetPrice))
        {
            return CommanderProgramme.Superfleet;
        }

        if (submarine)
        {
            return price >= MissileSubmarinePrice ? CommanderProgramme.MissileSubmarines : CommanderProgramme.Submarines;
        }

        return type switch
        {
            ShipType.PB => CommanderProgramme.CoastalForce,
            ShipType.LC => price >= LargeSupportPrice ? CommanderProgramme.BattleLine : CommanderProgramme.CoastalForce,
            ShipType.FFL or ShipType.FFG => CommanderProgramme.Escorts,
            ShipType.DDG => price >= BattleLinePrice ? CommanderProgramme.BattleLine : CommanderProgramme.SurfaceFleet,
            _ => price >= FleetCarrierPrice ? CommanderProgramme.Carriers : CommanderProgramme.SurfaceFleet,
        };
    }

    internal static CommanderProgramme PlaceVehicle(in VehicleFacts facts)
    {
        float price = facts.Price;
        if (facts.Nuclear)
        {
            return CommanderProgramme.TacticalNuclear;
        }

        // Before the kinds, because a gun emplacement is filed under whatever its author found closest.
        if (price >= HeavyGunPrice && facts.Type is not (VehicleType.R_SAM or VehicleType.RDR or VehicleType.MBT))
        {
            return price >= SupergunPrice ? CommanderProgramme.Superguns : CommanderProgramme.LongRangeFires;
        }

        if (facts.Laser)
        {
            return CommanderProgramme.LayeredDefence;
        }

        if (facts.FireControl || facts.Jammer)
        {
            return CommanderProgramme.RadarSams;
        }

        return facts.Type switch
        {
            VehicleType.R_SAM => price >= LongRangeSamPrice ? CommanderProgramme.LayeredDefence : CommanderProgramme.RadarSams,
            VehicleType.ART => price >= LongRangeLauncherPrice ? CommanderProgramme.LongRangeFires : CommanderProgramme.FieldArtillery,
            VehicleType.AAA => price >= InterceptorGunPrice ? CommanderProgramme.RadarSams : CommanderProgramme.MotorPool,
            VehicleType.MBT or VehicleType.AFV or VehicleType.LCV => price >= HeavyArmourPrice ? CommanderProgramme.HeavyArmour
                : price >= BattleTankPrice ? CommanderProgramme.BattleTanks
                : CommanderProgramme.MotorPool,
            _ => CommanderProgramme.MotorPool,
        };
    }

    /// <summary>What a side has to know about an aircraft to place it.</summary>
    internal readonly struct AircraftFacts
    {
        internal AircraftFacts(int rank, float price, CommanderPackRules.AirJobs jobs, bool rotary, bool acesOnly, bool superplane, bool submarine)
        {
            Rank = rank;
            Price = price;
            Jobs = jobs;
            Rotary = rotary;
            AcesOnly = acesOnly;
            Superplane = superplane;
            Submarine = submarine;
        }

        internal int Rank { get; }

        internal float Price { get; }

        internal CommanderPackRules.AirJobs Jobs { get; }

        internal bool Rotary { get; }

        /// <summary>The pack keeps it from ordinary AI pilots.</summary>
        internal bool AcesOnly { get; }

        /// <summary>One that the pack lets a commander earn.</summary>
        internal bool Superplane { get; }

        /// <summary>A submarine that is an aircraft to the game.</summary>
        internal bool Submarine { get; }
    }

    /// <summary>What a side has to know about a vehicle to place it.</summary>
    internal readonly struct VehicleFacts
    {
        internal VehicleFacts(VehicleType type, float price, bool nuclear, bool laser, bool fireControl, bool jammer)
        {
            Type = type;
            Price = price;
            Nuclear = nuclear;
            Laser = laser;
            FireControl = fireControl;
            Jammer = jammer;
        }

        internal VehicleType Type { get; }

        internal float Price { get; }

        internal bool Nuclear { get; }

        internal bool Laser { get; }

        internal bool FireControl { get; }

        internal bool Jammer { get; }
    }

    /// <summary>One programme as the tree shows it.</summary>
    internal readonly struct Info
    {
        internal Info(string name, string opens, int area, int row, int tier, string symbol, params CommanderProgramme[] needs)
        {
            Name = name;
            Opens = opens;
            Area = area;
            Row = row;
            Tier = tier;
            Symbol = symbol;
            Needs = needs;
        }

        internal string Name { get; }

        internal string Opens { get; }

        /// <summary>An index into <see cref="AreaNames"/>.</summary>
        internal int Area { get; }

        internal int Row { get; }

        internal int Tier { get; }

        internal string Symbol { get; }

        /// <summary>One of these has to be done first. Empty for one that can start at once.</summary>
        internal CommanderProgramme[] Needs { get; }
    }
}
