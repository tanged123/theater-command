using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace GroundControlRts;

/// <summary>Which units and buildings a tech opens, by name, for the research window.</summary>
internal static class CommanderResearchUnlocks
{
    /// <summary>How many names stand in the line itself. The tooltip has them all.</summary>
    private const int ShownNames = 4;

    private static readonly Dictionary<CommanderTech, List<string>> Unlocks = new();
    private static Encyclopedia? readFrom;

    /// <summary>Reads like: Unlocks ADA-01B Adler, XFA-27 Scarface and 12 more. Empty for a tech that opens nothing.</summary>
    internal static string Describe(CommanderTech tech)
    {
        List<string>? names = Of(tech);
        if (names == null)
        {
            return string.Empty;
        }

        // "And 1 more" takes as much room as the name itself.
        int shown = names.Count <= ShownNames + 1 ? names.Count : ShownNames;
        string list = string.Join(", ", names.Take(shown));
        return shown == names.Count
            ? $"Unlocks {list}."
            : $"Unlocks {list} and {(names.Count - shown).ToString(CultureInfo.InvariantCulture)} more.";
    }

    /// <summary>Every name, for the tooltip.</summary>
    internal static string All(CommanderTech tech)
    {
        return Of(tech) is List<string> names ? string.Join(", ", names) : string.Empty;
    }

    private static List<string>? Of(CommanderTech tech)
    {
        Encyclopedia? encyclopedia = Encyclopedia.i;
        if (encyclopedia != null && !ReferenceEquals(encyclopedia, readFrom))
        {
            readFrom = encyclopedia;
            Read(encyclopedia);
        }

        return Unlocks.TryGetValue(tech, out List<string> names) ? names : null;
    }

    private static void Read(Encyclopedia encyclopedia)
    {
        Unlocks.Clear();
        IEnumerable<UnitDefinition> all = encyclopedia.aircraft.Cast<UnitDefinition>()
            .Concat(encyclopedia.ships)
            .Concat(encyclopedia.vehicles)
            .Concat(encyclopedia.buildings)
            .Where(static definition => definition != null && definition.unitPrefab != null && definition.IsAllowed(includeEventContent: false));
        foreach (UnitDefinition definition in all)
        {
            if (CommanderResearchNeed.LockOf(definition) is not CommanderTech tech)
            {
                continue;
            }

            if (!Unlocks.TryGetValue(tech, out List<string> names))
            {
                names = new List<string>();
                Unlocks[tech] = names;
            }

            if (!names.Contains(definition.unitName))
            {
                names.Add(definition.unitName);
            }
        }
    }
}
