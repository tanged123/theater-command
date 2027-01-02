using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using BepInEx.Configuration;
using HarmonyLib;
using NuclearOption.SavedMission;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// What other installed plugins say an AI may fly and drive, how it is armed and where it may take off, so that an AI
/// commander keeps to the same rules as the game's own AI.
/// </summary>
/// <remarks>
/// <para>
/// The rules stay with the plugins that own them and are read by reflection: Equalizer for how common an
/// aircraft or vehicle is, its jobs, side and oversized weapons; Modpack Balance, through Equalizer, for the ready-made
/// loadouts; Airfield Limits for which hangar takes which aircraft; Ground Traffic for the queues at airfields; Drone
/// Orders for which drones belong to a carrier.
/// </para>
/// <para>
/// None of them is required. Without Equalizer every aircraft counts as common and its jobs come from its own
/// role figures, and without Airfield Limits a hangar takes whatever it lists.
/// </para>
/// </remarks>
internal static class CommanderPackRules
{
    /// <summary>Millions in the game. An aircraft the AI may not have counts as a superplane from here on; a drone or a
    /// player's helicopter it cannot fly costs far less.</summary>
    private const float TopTierValue = 300f;

    /// <summary>How often a fighter's loadout is asked for before giving up on a pure air-to-air one.</summary>
    private const int LoadoutDraws = 6;

    private static readonly Dictionary<AircraftDefinition, AirUse> Uses = new();
    private static readonly Dictionary<AircraftDefinition, AirJobs> Jobs = new();
    private static readonly Dictionary<WeaponMount, bool> Oversized = new();
    private static readonly Dictionary<UnitDefinition, bool> Boats = new();
    private static readonly Dictionary<VehicleDefinition, bool> ShipKillers = new();

    private static bool looked;
    private static MethodInfo? useOf;
    private static MethodInfo? jobsOf;
    private static MethodInfo? chooseLoadout;
    private static Type? jobType;
    private static Func<AircraftDefinition, bool>? isVanilla;
    private static Func<WeaponMount, bool>? isMega;
    private static Func<AircraftDefinition, FactionHQ, bool>? isSideAllowed;
    private static Func<UnitDefinition, FactionHQ, bool>? isInArsenal;
    private static Func<bool>? arsenalsOn;
    private static Func<string, bool>? isSuperplane;
    private static Func<FactionHQ, bool>? knowsEnemySubmarines;
    private static Func<Hangar, AircraftDefinition, bool>? hangarAllows;
    private static Func<Airbase, bool>? directsTraffic;
    private static Func<Airbase, AircraftDefinition?, bool>? hasRoom;
    private static Func<Aircraft, bool>? wasPutAway;
    private static Func<Aircraft, bool>? isSledAttached;
    private static Func<Aircraft, bool>? isCarried;
    private static Func<Aircraft, bool>? isSpent;
    private static Func<VehicleDefinition, FactionHQ, float>? vehicleShare;
    private static Func<string, string, bool>? isVehicleUsedBy;
    private static Func<VehicleDefinition, bool>? isVanillaVehicle;
    private static Func<ShipDefinition, FactionHQ, float>? shipShare;
    private static Func<ShipDefinition, bool>? isShipHunter;
    private static Func<ShipDefinition, bool>? isShipSubmarine;
    private static Func<ShipDefinition, bool>? isSuperShip;
    private static Func<AircraftDefinition, StandardLoadout[]>? readyLoadouts;
    private static Func<string, string[]?>? recordedFamily;
    private static Func<AircraftDefinition, string[]?>? aircraftFamily;
    private static FieldInfo? depotsSwap;
    private static bool exactDepots;
    private static ConfigEntry<bool>? blockMega;
    private static ConfigEntry<float>? rareWeight;
    private static ConfigEntry<int>? rareSquadron;
    private static ConfigEntry<float>? rareShare;
    private static ConfigEntry<int>? startRank;
    private static ConfigEntry<float>? minutesPerRank;

    /// <summary>How freely an ordinary AI may fly an aircraft. Same order as Equalizer's own.</summary>
    internal enum AirUse
    {
        Common,
        Rare,
        AceOnly,
    }

    /// <summary>What an aircraft is for. Same values as Equalizer's own.</summary>
    [Flags]
    internal enum AirJobs
    {
        None = 0,
        Prop = 1,
        Light = 2,
        Fighter = 4,
        Attack = 8,
        Bomber = 16,
        AttackHelo = 32,
        UtilityHelo = 64,
        Transport = 128,
        Support = 256,
        Drone = 512,
        SubmarineHunter = 1024,
    }

    /// <summary>How often a rare aircraft is picked compared with a common one.</summary>
    internal static float RareWeight => rareWeight?.Value ?? 0.25f;

    /// <summary>How many of one rare type may fly at once.</summary>
    internal static int RareSquadron => rareSquadron?.Value ?? 4;

    /// <summary>True when Equalizer says which vehicles a side may have, so that the whole roster can be offered.</summary>
    internal static bool HasVehicleRules
    {
        get
        {
            Look();
            return vehicleShare != null;
        }
    }

    /// <summary>True on a mission whose "Faction arsenals" option keeps each side to its own units.</summary>
    internal static bool KeepsArsenals
    {
        get
        {
            Look();
            return arsenalsOn?.Invoke() == true;
        }
    }

    /// <summary>
    /// Whether a side may buy and build this unit. False only for one of the other side on a mission that
    /// <see cref="KeepsArsenals"/>, for players and AI commanders alike.
    /// </summary>
    internal static bool InArsenal(UnitDefinition definition, FactionHQ? hq)
    {
        Look();
        return isInArsenal == null || hq == null || isInArsenal(definition, hq);
    }

    /// <summary>Forgets what was read, so that changed settings count from the next match.</summary>
    internal static void Reset()
    {
        Uses.Clear();
        Jobs.Clear();
        Oversized.Clear();
    }

    internal static AirUse UseOf(AircraftDefinition definition)
    {
        Look();
        if (!Uses.TryGetValue(definition, out AirUse use))
        {
            use = useOf == null ? AirUse.Common : (AirUse)Convert.ToInt32(useOf.Invoke(null, new object[] { definition }));
            Uses[definition] = use;
        }

        return use;
    }

    internal static AirJobs JobsOf(AircraftDefinition definition)
    {
        Look();
        if (!Jobs.TryGetValue(definition, out AirJobs jobs))
        {
            jobs = jobsOf == null
                ? GuessJobs(definition)
                : (AirJobs)Convert.ToInt32(jobsOf.Invoke(null, new object[] { definition }));
            Jobs[definition] = jobs;
        }

        return jobs;
    }

    /// <summary>
    /// A submarine of the Submarine Pack, which is an aircraft to the game. It has a captain of its own, and a
    /// commander that takes it for an aircraft sends it to strike a base and then to land there.
    /// </summary>
    internal static bool IsBoat(Aircraft aircraft)
    {
        return aircraft.definition != null && IsBoat(aircraft.definition);
    }

    internal static Type? FindType(string assemblyName, string typeName)
    {
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (assembly.GetName().Name == assemblyName)
            {
                return assembly.GetType(typeName);
            }
        }

        return null;
    }

    /// <inheritdoc cref="IsBoat(Aircraft)"/>
    internal static bool IsBoat(UnitDefinition definition)
    {
        if (!Boats.TryGetValue(definition, out bool boat))
        {
            boat = definition is AircraftDefinition
                && definition.unitPrefab != null
                && definition.unitPrefab.GetComponent("SubController") != null;
            Boats[definition] = boat;
        }

        return boat;
    }

    /// <summary>True for an aircraft made to find submarines, whether or not there is one to find.</summary>
    internal static bool IsSubmarineHunter(AircraftDefinition definition)
    {
        return (JobsOf(definition) & AirJobs.SubmarineHunter) != 0;
    }

    /// <summary>True for a launcher whose turret the Tank Pack keeps for ships, which is no use against an army.</summary>
    internal static bool FiresAtShipsOnly(VehicleDefinition definition)
    {
        if (!ShipKillers.TryGetValue(definition, out bool shipsOnly))
        {
            Type? marker = FindType("TankPack", "TankPack.ShipsOnly");
            shipsOnly = marker != null
                && definition.unitPrefab != null
                && definition.unitPrefab.GetComponentInChildren(marker, includeInactive: true) != null;
            ShipKillers[definition] = shipsOnly;
        }

        return shipsOnly;
    }

    /// <summary>True while this side has heard or seen an enemy submarine in the last minutes.</summary>
    internal static bool KnowsEnemySubmarines(FactionHQ hq)
    {
        Look();
        return knowsEnemySubmarines?.Invoke(hq) == true;
    }

    /// <summary>
    /// True for a superplane that an AI pilot can fly. The pack keeps these for aces, and a commander has to
    /// research them first. Never without an Equalizer that names them.
    /// </summary>
    internal static bool IsSuperplane(AircraftDefinition definition)
    {
        return UseOf(definition) == AirUse.AceOnly && isSuperplane?.Invoke(definition.jsonKey) == true;
    }

    /// <summary>
    /// Aircraft that decide a match: the superplanes, and what the pack keeps from ordinary AI for being just as strong,
    /// such as the airborne laser.
    /// </summary>
    internal static bool IsTopTier(AircraftDefinition definition)
    {
        return IsSuperplane(definition) || (UseOf(definition) == AirUse.AceOnly && !IsBoat(definition) && definition.value >= TopTierValue);
    }

    /// <summary>
    /// True for an aircraft the pack leaves to human pilots because no autopilot can handle it: kept from ordinary AI, and
    /// without a job an AI could be given.
    /// </summary>
    internal static bool NeedsHumanPilot(AircraftDefinition definition)
    {
        return UseOf(definition) == AirUse.AceOnly && JobsOf(definition) == 0 && !IsBoat(definition);
    }

    /// <summary>True when an AI commander of this side may fly the aircraft at all, as far as its research goes.</summary>
    internal static bool MayFly(AircraftDefinition definition, FactionHQ hq)
    {
        return MayEverFly(definition, hq)
            && (UseOf(definition) != AirUse.AceOnly
                || (CommanderEconomyService.GetRequiredProgramme(definition) is CommanderProgramme programme && CommanderEconomyService.HasProgramme(hq, programme)));
    }

    /// <summary>True when an AI commander of this side may fly the aircraft once it has researched it.</summary>
    internal static bool MayEverFly(AircraftDefinition definition, FactionHQ hq)
    {
        // Aircraft the pack hides from the hangar stay out of a commander's roster too.
        return !definition.NotAllowed(false)
            && (UseOf(definition) != AirUse.AceOnly || IsSuperplane(definition))
            && (IsVanilla(definition) || isSideAllowed == null || isSideAllowed(definition, hq));
    }

    /// <summary>
    /// The highest rank of modded aircraft a side flies so far. It rises with time, and never lies below the
    /// best aircraft of the game's own that the side has for the same job.
    /// </summary>
    internal static bool IsRankReached(AircraftDefinition definition, IReadOnlyList<AircraftDefinition> roster)
    {
        // Superplanes wait for research instead, and so does everything else in a match that has it.
        if (CommanderEconomyService.ResearchEnabled || IsVanilla(definition) || IsSuperplane(definition) || minutesPerRank == null || startRank == null || minutesPerRank.Value <= 0f)
        {
            return true;
        }

        int rank = definition.aircraftParameters.rankRequired;
        float minutes = Mathf.Max(0f, Time.timeSinceLevelLoad) / 60f;
        if (rank <= startRank.Value + (int)(minutes / minutesPerRank.Value))
        {
            return true;
        }

        AirJobs jobs = JobsOf(definition);
        for (int i = 0; i < roster.Count; i++)
        {
            AircraftDefinition other = roster[i];
            if (IsVanilla(other) && (JobsOf(other) & jobs) != 0 && other.aircraftParameters.rankRequired >= rank)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Most rare aircraft of any type a side has up at once: a share of its limit, but always one squadron.</summary>
    internal static int RareLimit(int aircraftLimit)
    {
        return Mathf.Max(RareSquadron, (int)(aircraftLimit * (rareShare?.Value ?? 0.25f)));
    }

    /// <summary>False for a hangar that lists the aircraft but whose airfield or deck is not fit for it.</summary>
    internal static bool Allows(Hangar hangar, AircraftDefinition definition)
    {
        Look();
        return hangarAllows == null || hangarAllows(hangar, definition);
    }

    /// <summary>
    /// True for an airfield where Ground Traffic decides who taxis, who waits and who has the runway. This mod then
    /// leaves the queue alone there. Never true for a ship.
    /// </summary>
    internal static bool IsTrafficDirected(Airbase? field)
    {
        Look();
        return directsTraffic != null && field != null && directsTraffic(field);
    }

    /// <summary>False while too many aircraft are on their way to the runways of a directed airfield.</summary>
    internal static bool HasRoom(Airbase field, AircraftDefinition? definition)
    {
        Look();
        return hasRoom == null || hasRoom(field, definition);
    }

    /// <summary>True for an aircraft that Ground Traffic sent back to stock because it was in the way. Nothing is wrong with it.</summary>
    internal static bool WasPutAway(Aircraft aircraft)
    {
        Look();
        return wasPutAway != null && wasPutAway(aircraft);
    }

    /// <summary>True for an FQ-102 Hydra still on the rocket sled that throws it out of its shelter.</summary>
    internal static bool IsOnLaunchSled(Aircraft aircraft)
    {
        Look();
        return isSledAttached != null && isSledAttached(aircraft);
    }

    /// <summary>
    /// True for a drone that a carrier aircraft launched. It flies for its carrier, which has paid for it, and goes back
    /// aboard, so it takes no supply and costs no upkeep of its own, and no commander orders it about.
    /// </summary>
    internal static bool IsCarriedDrone(Unit unit)
    {
        Look();
        return isCarried != null && unit is Aircraft aircraft && isCarried(aircraft);
    }

    /// <summary>
    /// True for a fighter that took off with missiles, bombs or rockets and has only its gun left. The Winchester plugin
    /// decides that for the whole pack, and sends home those that fly without a mission from here.
    /// </summary>
    internal static bool IsSpent(Aircraft aircraft)
    {
        Look();
        return isSpent != null && isSpent(aircraft);
    }

    /// <summary>True for a weapon kept off ordinary AI aircraft: modded nuclear ones, lasers, railguns and the like.</summary>
    internal static bool IsOversized(WeaponMount mount)
    {
        Look();
        if (isMega == null || blockMega?.Value == false)
        {
            return false;
        }

        if (!Oversized.TryGetValue(mount, out bool oversized))
        {
            oversized = isMega(mount);
            Oversized[mount] = oversized;
        }

        return oversized;
    }

    /// <summary>
    /// How often a side should field a vehicle compared with an ordinary one: less than 1 for a rare one, and 0
    /// for one that belongs to the other side or that only works as part of a battery.
    /// </summary>
    internal static float VehicleShare(VehicleDefinition definition, FactionHQ hq)
    {
        // Equalizer has no entry for squads of soldiers, which it takes for a vehicle that no side may have.
        if (CommanderInfantry.IsSquad(definition))
        {
            return CommanderInfantry.IsCarriersOwn(definition) ? 0f : 1f;
        }

        Look();
        return vehicleShare?.Invoke(definition, hq) ?? 1f;
    }

    /// <summary>
    /// How often a side should field a ship compared with an ordinary one: less than 1 for a rare one, and 0 for
    /// one that belongs to the other side or that ordinary AI does not get.
    /// </summary>
    internal static float ShipShare(ShipDefinition definition, FactionHQ hq)
    {
        Look();
        return shipShare?.Invoke(definition, hq) ?? 1f;
    }

    /// <summary>
    /// True for a ship with superweapons that a dock can launch. Like superplanes, it has to be researched first,
    /// and never exists without an Equalizer that names it.
    /// </summary>
    internal static bool IsSuperShip(ShipDefinition definition)
    {
        Look();
        return isSuperShip?.Invoke(definition) == true;
    }

    /// <summary>True for a ship built to find submarines.</summary>
    internal static bool IsSubmarineHunter(ShipDefinition definition)
    {
        Look();
        return isShipHunter?.Invoke(definition) == true;
    }

    /// <summary>True for a submarine that is a ship to the game.</summary>
    internal static bool IsSubmarine(ShipDefinition definition)
    {
        Look();
        return isShipSubmarine?.Invoke(definition) == true;
    }

    /// <summary>
    /// Whether a side may buy a vehicle that none of its convoys bring. Air defence and radars of the game's own
    /// go to both sides, because a commander's base defence is built around them.
    /// </summary>
    internal static bool IsForSide(VehicleDefinition definition, FactionHQ hq)
    {
        if (VehicleShare(definition, hq) <= 0f)
        {
            return false;
        }

        return isVanillaVehicle == null
            || isVehicleUsedBy == null
            || !isVanillaVehicle(definition)
            || !(definition.vehicleType is VehicleType.LCV or VehicleType.AFV or VehicleType.MBT or VehicleType.ART)
            || isVehicleUsedBy(definition.jsonKey, hq.faction.factionName);
    }

    /// <summary>
    /// Lets depots send out exactly what was ordered. In other missions Equalizer replaces some of the game's own
    /// vehicles with modded ones there, but a commander has already chosen from both.
    /// </summary>
    internal static void SetExactDepots(bool exact)
    {
        if (exact == exactDepots)
        {
            return;
        }

        Look();
        exactDepots = exact;
        depotsSwap?.SetValue(null, !exact);
    }

    /// <summary>
    /// A ready-made loadout that suits the job and that this side and field may use, or null when there is none.
    /// </summary>
    /// <param name="accept">What the loadout has to be, or null to take any.</param>
    internal static StandardLoadout? PickLoadout(
        AircraftDefinition definition, AirJobs job, FactionHQ hq, Airbase airbase, Predicate<Loadout>? accept = null)
    {
        Look();
        WeaponManager? weapons = definition.unitPrefab != null
            ? definition.unitPrefab.GetComponent<Aircraft>()?.weaponManager
            : null;
        if (chooseLoadout == null || jobType == null || weapons == null)
        {
            return null;
        }

        object[] arguments = { definition, weapons, Enum.ToObject(jobType, (int)job), hq, airbase };
        for (int draw = 0; draw < (accept == null ? 1 : LoadoutDraws); draw++)
        {
            if (chooseLoadout.Invoke(null, arguments) is not StandardLoadout { loadout: not null } picked)
            {
                return null;
            }

            if (accept == null || accept(picked.loadout))
            {
                return picked;
            }
        }

        return null;
    }

    /// <summary>
    /// The loadouts the hangar and NOWT's weapon picker list for this aircraft, its strength first: Modpack Balance's
    /// ready-made ones, or where it has none those that came with the aircraft. Disabled ones are for players only.
    /// </summary>
    internal static StandardLoadout[] ListLoadouts(AircraftDefinition definition)
    {
        Look();
        StandardLoadout[]? ready = readyLoadouts?.Invoke(definition);
        return ready is { Length: > 0 }
            ? ready
            : definition.aircraftParameters?.StandardLoadouts ?? Array.Empty<StandardLoadout>();
    }

    /// <summary>
    /// The family of versions a unit belongs to, what this one is called in it or nothing, and its place from 0 up.
    /// Null for a unit by itself. See <see cref="CommanderUnitFamilies"/>.
    /// </summary>
    internal static string[]? FamilyOf(UnitDefinition definition)
    {
        Look();
        return definition is AircraftDefinition aircraft && aircraftFamily != null
            ? aircraftFamily(aircraft)
            : string.IsNullOrEmpty(definition.jsonKey) ? null : recordedFamily?.Invoke(definition.jsonKey);
    }

    internal static T? Bind<T>(Type? type, string name, Type[] parameters)
        where T : Delegate
    {
        MethodInfo? method = type?.GetMethod(name, parameters);
        return method is { IsStatic: true } ? (T)Delegate.CreateDelegate(typeof(T), method) : null;
    }

    private static bool IsVanilla(AircraftDefinition definition)
    {
        Look();
        return isVanilla == null || isVanilla(definition);
    }

    private static AirJobs GuessJobs(AircraftDefinition definition)
    {
        if (!CommanderAirCommandService.HasPlanePilot(definition))
        {
            return AirJobs.AttackHelo;
        }

        RoleIdentity role = definition.roleIdentity;
        return role.antiAir > role.antiSurface
            ? AirJobs.Fighter
            : definition.value >= 100f ? AirJobs.Bomber : AirJobs.Attack | AirJobs.Light;
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Another plugin's insides may change; its rules are then left out, and the commander plays on.")]
    private static void Look()
    {
        if (looked)
        {
            return;
        }

        looked = true;
        try
        {
            FindEqualizer();
            FindAirfieldLimits();
            FindGroundTraffic();
            isSledAttached = Bind<Func<Aircraft, bool>>(
                FindType("Hydra", "Hydra.AircraftLaunchBooster"), "IsSledAttached", new[] { typeof(Aircraft) });
            isCarried = Bind<Func<Aircraft, bool>>(
                FindType("DroneOrders", "DroneOrders.Carried"), "Is", new[] { typeof(Aircraft) });
            isSpent = Bind<Func<Aircraft, bool>>(
                FindType("Winchester", "Winchester.Rule"), "IsSpent", new[] { typeof(Aircraft) });
            CommanderDroneCarriers.Connect(FindType("DroneOrders", "DroneOrders.Command"));
            readyLoadouts = Bind<Func<AircraftDefinition, StandardLoadout[]>>(
                FindType("ModpackBalance", "ModpackBalance.ReadyLoadouts"), "For", new[] { typeof(AircraftDefinition) });
            recordedFamily = Bind<Func<string, string[]?>>(
                FindType("ModpackBalance", "ModpackBalance.HangarInfo"), "FamilyOf", new[] { typeof(string) });
            aircraftFamily = Bind<Func<AircraftDefinition, string[]?>>(
                FindType("NOWT.UI", "NOWT.UI.AircraftSorting"), "FamilyFor", new[] { typeof(AircraftDefinition) });
        }
        catch (Exception exception)
        {
            CommanderPlugin.Log.LogWarning($"Could not read the rules of another plugin: {exception.Message}");
        }

        CommanderPlugin.Log.LogInfo(
            $"AI commanders follow Equalizer's aircraft rules: {(useOf != null ? "yes" : "not installed")}, "
                + $"its superplanes: {(isSuperplane != null ? "yes" : "no")}, its super ships: {(isSuperShip != null ? "yes" : "no")}, "
                + $"its vehicle rules: {(vehicleShare != null ? "yes" : "no")}, its ship rules: {(shipShare != null ? "yes" : "no")}, its faction arsenals: {(isInArsenal != null ? "yes" : "no")}, its loadouts: {(chooseLoadout != null ? "yes" : "no")}, "
                + $"ready-made loadouts: {(readyLoadouts != null ? "yes" : "not installed")}, "
                + $"families of vehicles: {(recordedFamily != null ? "yes" : "no")}, of aircraft: {(aircraftFamily != null ? "yes" : "no")}, "
                + $"Airfield Limits: {(hangarAllows != null ? "yes" : "not installed")}, "
                + $"Ground Traffic: {(directsTraffic != null ? "yes" : "not installed")}, "
                + $"the Hydra's launch sled: {(isSledAttached != null ? "yes" : "not installed")}, "
                + $"Drone Orders: {(isCarried != null ? "yes" : "not installed")}, "
                + $"Winchester: {(isSpent != null ? "yes" : "not installed")}.");
    }

    private static void FindEqualizer()
    {
        Type? deployment = FindType("EqualizerMod", "EqualizerMod.AiDeployment");
        if (deployment == null)
        {
            return;
        }

        Assembly assembly = deployment.Assembly;
        Type[] aircraft = { typeof(AircraftDefinition) };
        Type? arsenals = assembly.GetType("EqualizerMod.FactionArsenals");
        isInArsenal = Bind<Func<UnitDefinition, FactionHQ, bool>>(arsenals, "Allows", new[] { typeof(UnitDefinition), typeof(FactionHQ) });
        arsenalsOn = Bind<Func<bool>>(arsenals, "get_Active", Type.EmptyTypes);
        useOf = AccessTools.Method(deployment, "UseOf", aircraft);
        jobsOf = AccessTools.Method(deployment, "JobsOf", aircraft);
        jobType = jobsOf?.ReturnType;
        blockMega = Setting<bool>(deployment, "BlockMega");
        rareWeight = Setting<float>(deployment, "RareWeight");
        rareSquadron = Setting<int>(deployment, "RareSquadron");
        rareShare = Setting<float>(deployment, "MaxRareShare");
        startRank = Setting<int>(deployment, "StartRank");
        minutesPerRank = Setting<float>(deployment, "MinutesPerRank");
        isVanilla = Bind<Func<AircraftDefinition, bool>>(assembly.GetType("EqualizerMod.EqualizerLogic"), "IsVanillaAircraft", aircraft);
        isSuperplane = Bind<Func<string, bool>>(assembly.GetType("EqualizerMod.AiMix"), "IsSuperplane", new[] { typeof(string) });
        isMega = Bind<Func<WeaponMount, bool>>(assembly.GetType("EqualizerMod.AiWeapons"), "IsMega", new[] { typeof(WeaponMount) });

        Type[] vehicle = { typeof(VehicleDefinition) };
        Type? ground = assembly.GetType("EqualizerMod.GroundMix");
        vehicleShare = Bind<Func<VehicleDefinition, FactionHQ, float>>(ground, "ShareOf", new[] { typeof(VehicleDefinition), typeof(FactionHQ) });
        isVehicleUsedBy = Bind<Func<string, string, bool>>(ground, "IsUsedBy", new[] { typeof(string), typeof(string) });
        isVanillaVehicle = Bind<Func<VehicleDefinition, bool>>(assembly.GetType("EqualizerMod.EqualizerLogic"), "IsVanillaGround", vehicle);
        depotsSwap = ground?.GetField("DepotsSwap");

        Type[] ship = { typeof(ShipDefinition) };
        Type? fleet = assembly.GetType("EqualizerMod.FleetMix");
        shipShare = Bind<Func<ShipDefinition, FactionHQ, float>>(fleet, "ShareOf", new[] { typeof(ShipDefinition), typeof(FactionHQ) });
        isShipHunter = Bind<Func<ShipDefinition, bool>>(fleet, "IsSubmarineHunter", ship);
        isShipSubmarine = Bind<Func<ShipDefinition, bool>>(fleet, "IsSubmarine", ship);
        isSuperShip = Bind<Func<ShipDefinition, bool>>(fleet, "IsSuperFromDock", ship);

        Type? plugin = assembly.GetType("EqualizerMod.EqualizerPlugin");
        object? instance = plugin?.GetField("Instance")?.GetValue(null);
        MethodInfo? allowed = plugin?.GetMethod("IsAircraftAllowed", new[] { typeof(AircraftDefinition), typeof(FactionHQ) });
        if (instance != null && allowed != null)
        {
            isSideAllowed = (Func<AircraftDefinition, FactionHQ, bool>)Delegate.CreateDelegate(
                typeof(Func<AircraftDefinition, FactionHQ, bool>), instance, allowed);
        }

        Type? ready = assembly.GetType("EqualizerMod.ReadyLoadouts");
        knowsEnemySubmarines = Bind<Func<FactionHQ, bool>>(ready, "KnowsEnemySubmarines", new[] { typeof(FactionHQ) });
        if (ready != null && jobType != null)
        {
            chooseLoadout = ready.GetMethod(
                "Choose",
                new[] { typeof(AircraftDefinition), typeof(WeaponManager), jobType, typeof(FactionHQ), typeof(Airbase) });
        }
    }

    private static void FindAirfieldLimits()
    {
        hangarAllows = Bind<Func<Hangar, AircraftDefinition, bool>>(
            FindType("AirfieldLimits", "AirfieldLimits.Plugin"), "Allows", new[] { typeof(Hangar), typeof(AircraftDefinition) });
    }

    private static void FindGroundTraffic()
    {
        Type? plugin = FindType("GroundTraffic", "GroundTraffic.Plugin");
        directsTraffic = Bind<Func<Airbase, bool>>(plugin, "Directs", new[] { typeof(Airbase) });
        hasRoom = Bind<Func<Airbase, AircraftDefinition?, bool>>(plugin, "HasRoom", new[] { typeof(Airbase), typeof(AircraftDefinition) });
        wasPutAway = Bind<Func<Aircraft, bool>>(plugin, "WasPutAway", new[] { typeof(Aircraft) });
    }

    private static ConfigEntry<T>? Setting<T>(Type type, string name)
    {
        return type.GetField(name)?.GetValue(null) as ConfigEntry<T>;
    }
}
