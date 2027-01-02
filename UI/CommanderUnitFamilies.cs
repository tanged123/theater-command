using System;
using System.Collections.Generic;
using System.Globalization;

namespace GroundControlRts;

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
