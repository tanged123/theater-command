using System;
using System.Collections.Generic;

namespace GroundControlRts;

/// <summary>
/// What a commander pays for a unit: its price in the game, as other mods left it, times one factor for its kind.
/// </summary>
/// <remarks>
/// <para>
/// A side earns hundreds of millions a minute here, so weapons that hold ground without a crew worth mentioning
/// have to cost more than in an ordinary mission, but not more than what they shoot at: a radar SAM battery with
/// its radars costs about one good fighter. What keeps launchers from covering the map is
/// <see cref="CommanderUnitCap.RadarSamCap"/>, not the price. One factor per kind leaves the order within the kind alone:
/// what a balance mod says about two launchers stays true, and a unit from another mod costs what its nearest
/// relative does without being listed anywhere.
/// </para>
/// <para>
/// The factors are the middle of the prices this mod once kept by name for the game's own units.
/// </para>
/// </remarks>
internal static class CommanderPriceScale
{
    internal const float Ship = 1.25f;

    /// <summary>For aircraft ordered from the command view. A pilot pays the plain price: they bring the time and the risk.</summary>
    private const float Aircraft = 3f;

    private const float NuclearLauncher = 12f;

    /// <summary>A launcher on a foundation cannot follow the front, so it costs half of what a mobile one does.</summary>
    private const float StandingLauncher = 4f;
    private const float StandingGun = 4f;
    private const float Superweapon = 6f;

    /// <summary>A gun worth this much in the game is a superweapon: ordinary ones stay below half of it.</summary>
    private const float SuperweaponValue = 100f;

    /// <summary>Prices for vehicles that every army needs a few of and that are no weapon. No factor suits them:
    /// they are worth next to nothing in the game.</summary>
    private const float SupplyTruck = 20f;
    private const float Builder = 20f;
    private const float FireControl = 15f;

    /// <summary>Depot level 3 from this price on, for radar SAMs and artillery.</summary>
    private const float TopTierPrice = 105f;

    private static readonly Dictionary<VehicleType, float> Factors = new()
    {
        [VehicleType.TRUCK] = 1f,
        [VehicleType.UGV] = 2.5f,
        [VehicleType.LCV] = 2.5f,
        [VehicleType.AFV] = 2.5f,
        [VehicleType.MBT] = 3f,
        [VehicleType.IR_SAM] = 3f,
        [VehicleType.RDR] = 3f,
        [VehicleType.AAA] = 4f,
        [VehicleType.ART] = 5f,
        [VehicleType.R_SAM] = 8f,
    };

    /// <summary>The price of a ground vehicle, from its price in the game.</summary>
    internal static float Vehicle(VehicleDefinition definition, float gamePrice)
    {
        if (CommanderEconomyService.IsSupplyTruck(definition))
        {
            return SupplyTruck;
        }

        if (CommanderEnemyCommanderService.IsBuilderVehicle(definition))
        {
            return Builder;
        }

        if (CommanderEnemyCommanderService.IsFireControlVehicle(definition))
        {
            return FireControl;
        }

        return gamePrice * (IsNuclear(definition) ? NuclearLauncher : Factors.TryGetValue(definition.vehicleType, out float factor) ? factor : 1f);
    }

    /// <summary>The depot level a vehicle needs, or 0 to go by its type and its price in the game.</summary>
    internal static int Tier(VehicleDefinition definition, float price)
    {
        if (CommanderEnemyCommanderService.IsFireControlVehicle(definition) || IsNuclear(definition)
            || (price >= TopTierPrice && definition.vehicleType is VehicleType.R_SAM or VehicleType.ART))
        {
            return CommanderEconomyService.DepotMaxLevel;
        }

        bool radar = definition.vehicleType == VehicleType.RDR && !CommanderGameAccess.IsTrailerVehicleDefinition(definition);
        return radar || CommanderEconomyService.IsSupplyTruck(definition) ? 2 : 0;
    }

    /// <summary>What a commander pays for an aircraft, as a multiple of the pilot's price. A submarine that is an
    /// aircraft to the game counts as the ship it is.</summary>
    internal static float AircraftFactor(UnitDefinition definition)
    {
        return CommanderPackRules.IsBoat(definition) ? Ship : Aircraft;
    }

    /// <summary>The price of a building. Only weapons are scaled: the rest is priced for a match like this already.</summary>
    internal static float Structure(BuildingDefinition definition)
    {
        if (definition.buildingType != BuildingType.DEF)
        {
            return definition.value;
        }

        if (IsSuperweapon(definition))
        {
            return definition.value * Superweapon;
        }

        return definition.value * (IsLauncher(definition) ? StandingLauncher : StandingGun);
    }

    /// <summary>A gun that decides a match, which has to be researched first.</summary>
    internal static bool IsSuperweapon(BuildingDefinition definition)
    {
        return definition.buildingType == BuildingType.DEF && definition.value >= SuperweaponValue;
    }

    /// <summary>A standing weapon that fires missiles.</summary>
    internal static bool IsLauncher(BuildingDefinition definition)
    {
        return definition.unitPrefab != null && definition.unitPrefab.GetComponentInChildren<MissileLauncher>(true) != null;
    }

    internal static bool IsNuclear(VehicleDefinition definition)
    {
        return definition.vehicleType == VehicleType.ART
            && definition.unitName?.IndexOf("Nuclear", StringComparison.OrdinalIgnoreCase) >= 0;
    }
}
