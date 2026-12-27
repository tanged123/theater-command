using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// Names for the places units come out of: "Maris Airport depot", and "Maris Airport depot 2" for the next one there.
/// A place keeps its name for the whole match, whoever holds the base later.
/// </summary>
internal static class CommanderSiteNames
{
    private static readonly Dictionary<uint, string> Names = new();

    internal static void Reset()
    {
        Names.Clear();
    }

    /// <summary>The name of a depot or a dock, or null for any other unit.</summary>
    internal static string? Of(Unit unit)
    {
        if (unit is not Building || unit.persistentID.Id == 0)
        {
            return null;
        }

        if (Names.TryGetValue(unit.persistentID.Id, out string known))
        {
            return known;
        }

        string? kind = CommanderEconomyService.Instance?.IsBuiltNavalDock(unit) == true ? "dock"
            : unit.GetComponentInChildren<VehicleDepot>() != null ? "depot"
            : null;
        Airbase? home = kind != null ? CommanderAlertService.NearestBase(unit.GlobalPosition(), float.MaxValue) : null;
        if (kind == null || home == null)
        {
            return null;
        }

        string name = Number($"{CommanderCaptureService.GetAirbaseLabel(home)} {kind}", Names.Values);
        Names[unit.persistentID.Id] = name;
        return name;
    }

    internal static void SelfCheck()
    {
        if (Number("A depot", new[] { "B depot" }) != "A depot" || Number("A depot", new[] { "A depot", "A depot 2" }) != "A depot 3")
        {
            CommanderPlugin.Log.LogError("Self-check: two depots of one base share a name.");
        }
    }

    private static string Number(string name, IEnumerable<string> taken)
    {
        HashSet<string> used = new(taken);
        string free = name;
        for (int i = 2; used.Contains(free); i++)
        {
            free = $"{name} {i.ToString(CultureInfo.InvariantCulture)}";
        }

        return free;
    }
}
