using System;
using System.Collections.Generic;

namespace GroundControlRts;

/// <summary>
/// Squads of soldiers from the mod NO Infantry. To the game a squad is one ground vehicle of a kind of its own, so most of
/// the command view works for it as it is. Here is what has to be known about it. Without that mod nothing here applies.
/// </summary>
/// <remarks>
/// The mod moves its squads itself. It takes an order from the player who owns the squad's side, or one from no player at
/// all, so whatever an AI side wants of a squad goes out as the second kind.
/// </remarks>
internal static class CommanderInfantry
{
    /// <summary>The heading squads stand under in the depot's list.</summary>
    internal const string Category = "Infantry";

    private const string KeyStart = "LEO_INF_";

    /// <summary>The two kinds that the mod puts into every troop carrier for free, which nobody can buy.</summary>
    private const string CrewKeyStart = KeyStart + "MECH_";

    /// <summary>A squad costs the game next to nothing. Five times that puts it a little under a light vehicle.</summary>
    private const float PriceFactor = 5f;

    /// <summary>Teams that do a vehicle's job cost nearly what that vehicle does.</summary>
    private static readonly Dictionary<string, float> Prices = new(StringComparer.Ordinal)
    {
        ["MG_TEAM"] = 1f,
        ["GROUND_MORTAR"] = 3.5f,
        ["AT_SQUAD"] = 4f,
        ["MANPADS"] = 4f,
    };

    private static bool? exists;

    /// <summary>Whether this game has squads to buy. Without NO Infantry there is no infantry supply and no research for it.</summary>
    internal static bool Exists
    {
        get
        {
            if (exists == null && Encyclopedia.i?.vehicles is { Count: > 0 } vehicles)
            {
                exists = vehicles.Exists(static vehicle => IsSquad(vehicle) && !IsCarriersOwn(vehicle));
            }

            return exists == true;
        }
    }

    /// <summary>What each kind has to be researched for. The plain squad, the machine gun and the scouts need nothing.</summary>
    internal static CommanderProgramme Programme(UnitDefinition definition)
    {
        return definition.jsonKey.Substring(KeyStart.Length) switch
        {
            "ASSAULT_SQUAD" or "PARATROOPER" or "GROUND_MORTAR" => CommanderProgramme.InfantrySupport,
            "AT_SQUAD" or "MANPADS" => CommanderProgramme.MissileTeams,
            _ => CommanderProgramme.MotorPool,
        };
    }

    /// <summary>Forgets whether there are squads, for a game whose mods changed its lists since.</summary>
    internal static void Reset()
    {
        exists = null;
    }

    internal static bool IsSquad(UnitDefinition? definition)
    {
        return definition is VehicleDefinition && definition.jsonKey?.StartsWith(KeyStart, StringComparison.Ordinal) == true;
    }

    internal static bool IsSquad(Unit? unit)
    {
        return unit != null && IsSquad(unit.definition);
    }

    /// <summary>
    /// A squad that came with its carrier. The mod lets it out and picks it up again by itself, and an order from outside
    /// breaks that off. So it isn't the commander's to post, and it takes no supply beside the carrier's.
    /// </summary>
    internal static bool IsCarriersOwn(UnitDefinition? definition)
    {
        return IsSquad(definition) && definition!.jsonKey.StartsWith(CrewKeyStart, StringComparison.Ordinal);
    }

    internal static float Price(VehicleDefinition definition, float gamePrice)
    {
        return Prices.TryGetValue(definition.jsonKey.Substring(KeyStart.Length), out float price) ? price : gamePrice * PriceFactor;
    }
}
