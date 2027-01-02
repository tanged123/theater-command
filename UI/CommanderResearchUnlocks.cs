using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace GroundControlRts;

/// <summary>Which units and buildings a programme opens, by name, dearest first, for the research window. The versions of one vehicle are one name.</summary>
internal static class CommanderResearchUnlocks
{
    /// <summary>How many names stand in the line itself. The tooltip has them all.</summary>
    private const int ShownNames = 4;

    private static readonly Dictionary<CommanderProgramme, List<string>> Unlocks = new();
    private static Encyclopedia? readFrom;

    /// <summary>Reads like: ADA-01B Adler, XFA-27 Scarface and 12 more. Empty for a programme that opens nothing.</summary>
    internal static string Describe(CommanderProgramme programme)
    {
        List<string>? names = Of(programme);
        if (names == null)
        {
            return string.Empty;
        }

        // "And 1 more" takes as much room as the name itself.
        int shown = names.Count <= ShownNames + 1 ? names.Count : ShownNames;
        string list = string.Join(", ", names.Take(shown));
        return shown == names.Count
            ? $"{list}."
            : $"{list} and {(names.Count - shown).ToString(CultureInfo.InvariantCulture)} more.";
    }

    /// <summary>Every name, for the tooltip.</summary>
    internal static string All(CommanderProgramme programme)
    {
        return Of(programme) is List<string> names ? string.Join(", ", names) : string.Empty;
    }

    private static List<string>? Of(CommanderProgramme programme)
    {
        Encyclopedia? encyclopedia = Encyclopedia.i;
        if (encyclopedia != null && !ReferenceEquals(encyclopedia, readFrom))
        {
            readFrom = encyclopedia;
            Read(encyclopedia);
        }

        return Unlocks.TryGetValue(programme, out List<string> names) ? names : null;
    }

    private static void Read(Encyclopedia encyclopedia)
    {
        Unlocks.Clear();
        Dictionary<(CommanderProgramme Programme, string Name), HashSet<string>> versions = new();
        IEnumerable<UnitDefinition> all = encyclopedia.aircraft.Cast<UnitDefinition>()
            .Concat(encyclopedia.ships)
            .Concat(encyclopedia.vehicles)
            .Concat(encyclopedia.buildings)
            .Where(static definition => definition != null && definition.unitPrefab != null && definition.IsAllowed(includeEventContent: false))
            .OrderByDescending(CommanderEconomyService.PriceOf);
        foreach (UnitDefinition definition in all)
        {
            if (CommanderEconomyService.GetRequiredProgramme(definition) is not CommanderProgramme programme)
            {
                continue;
            }

            if (!Unlocks.TryGetValue(programme, out List<string> names))
            {
                names = new List<string>();
                Unlocks[programme] = names;
            }

            string name = CommanderUnitFamilies.Of(definition, definition.unitName)?.Name ?? definition.unitName;
            if (!versions.TryGetValue((programme, name), out HashSet<string> units))
            {
                units = new HashSet<string>();
                versions[(programme, name)] = units;
                names.Add(name);
            }

            units.Add(definition.unitName);
        }

        // One version alone goes by its own name.
        foreach (((CommanderProgramme programme, string name), HashSet<string> units) in versions)
        {
            List<string> names = Unlocks[programme];
            names[names.IndexOf(name)] = units.Count == 1 ? units.First() : $"{name} ({units.Count.ToString(CultureInfo.InvariantCulture)} versions)";
        }
    }
}
