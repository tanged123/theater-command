using System;
using System.Collections.Generic;
using System.Globalization;

namespace GroundControlRts;

/// <summary>A unit's place among the versions of one vehicle.</summary>
internal sealed class CommanderUnitFamily
{
    internal CommanderUnitFamily(string name, string version, int place)
    {
        Name = name;
        Version = version;
        Place = place;
    }

    /// <summary>What the lists call the vehicle: "AFV8".</summary>
    internal string Name { get; }

    /// <summary>What this version is called under it: "EW".</summary>
    internal string Version { get; }

    /// <summary>The lowest one leads: the family has its symbol and stands under its heading.</summary>
    internal int Place { get; }
}

/// <summary>
/// Which units are versions of one vehicle. Modpack Balance's records say so for ships and vehicles; for aircraft
/// NOWT does, which also goes by their designations and the player's own list. Without them no unit has a family.
/// </summary>
internal static class CommanderUnitFamilies
{
    private static readonly Dictionary<UnitDefinition, CommanderUnitFamily?> Known = new();

    internal static CommanderUnitFamily? Of(UnitDefinition definition, string label)
    {
        if (!Known.TryGetValue(definition, out CommanderUnitFamily? family))
        {
            family = Read(CommanderPackRules.FamilyOf(definition), definition is AircraftDefinition, label);
            Known[definition] = family;
        }

        return family;
    }

    /// <summary>Reads the three texts the other plugins answer with: the family, the version's name if it has one, its place.</summary>
    private static CommanderUnitFamily? Read(string[]? answer, bool aircraft, string label)
    {
        if (answer is not { Length: >= 3 }
            || string.IsNullOrEmpty(answer[0])
            || !int.TryParse(answer[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int place))
        {
            return null;
        }

        // An aircraft goes by its whole name: "AC-75" and "KC-75" say more than what is left of them.
        string version = aircraft ? label
            : !string.IsNullOrEmpty(answer[1]) ? answer[1]
            : label.StartsWith(answer[0] + " ", StringComparison.OrdinalIgnoreCase) ? label.Substring(answer[0].Length + 1)
            : label;
        return new CommanderUnitFamily(answer[0], version, place);
    }
}
