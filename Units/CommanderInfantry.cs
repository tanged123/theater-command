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
    /// <summary>The heading squads stand under in the depot's list and among what uses supply.</summary>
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

    /// <summary>True when the player has set a limit for squads and the side has that many. Holds for AI sides too.</summary>
    internal static bool IsFull(FactionHQ hq)
    {
        int limit = CommanderSettings.SquadsPerSide;
        return limit > 0 && Count(hq) >= limit;
    }

    internal static int Count(FactionHQ hq)
    {
        int count = 0;
        foreach (PersistentID id in hq.factionUnits)
        {
            count += id.TryGetUnit(out Unit unit) && !unit.disabled && IsSquad(unit) && !IsCarriersOwn(unit.definition) ? 1 : 0;
        }

        return count;
    }
}
