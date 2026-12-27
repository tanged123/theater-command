using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// What stands between a side and something its research still locks: every step by name, in the order they have to be
/// done, and one button that queues them all. The same in every panel that sells or builds.
/// </summary>
internal static class CommanderResearchNeed
{
    /// <summary>True while research keeps the side from having <paramref name="definition"/>.</summary>
    internal static bool IsLocked(FactionHQ? hq, UnitDefinition? definition)
    {
        return definition != null && LockOf(definition) is CommanderTech tech && IsLocked(hq, tech);
    }

    internal static bool IsLocked(FactionHQ? hq, CommanderTech tech)
    {
        return CommanderEconomyService.ResearchEnabled && !CommanderEconomyService.HasTech(hq, tech);
    }

    /// <summary>The techs still missing for <paramref name="tech"/>, the first to research first; empty once it is done.</summary>
    internal static List<CommanderTech> Missing(FactionHQ? hq, CommanderTech tech)
    {
        List<CommanderTech> steps = new();
        Collect(hq, tech, steps);
        return steps;
    }

    /// <summary>A few words for a list: "3 research steps", or "in research" once all of them are queued.</summary>
    internal static string Reason(FactionHQ? hq, UnitDefinition definition)
    {
        return LockOf(definition) is CommanderTech tech ? Reason(hq, tech) : "needs research";
    }

    internal static string Reason(FactionHQ? hq, CommanderTech tech)
    {
        int steps = Missing(hq, tech).Count;
        return IsQueued(hq, tech) ? "in research"
            : steps == 1 ? "1 research step"
            : $"{steps.ToString(CultureInfo.InvariantCulture)} research steps";
    }

    /// <summary>Reads like: Needs Civil Defence, Enrichment Programme, Superweapon Programme (420 points).</summary>
    internal static string Describe(FactionHQ? hq, UnitDefinition definition)
    {
        return LockOf(definition) is CommanderTech tech ? Describe(hq, tech) : string.Empty;
    }

    internal static string Describe(FactionHQ? hq, CommanderTech tech)
    {
        List<CommanderTech> steps = Missing(hq, tech);
        float points = steps.Sum(step => CommanderEconomyService.GetTechCost(hq, step));
        return $"Needs {string.Join(", ", steps.Select(CommanderEconomyService.GetTechName))} ({points.ToString("0", CultureInfo.InvariantCulture)} points).";
    }

    /// <summary>The button that stands where BUY does while research locks a unit.</summary>
    internal static void DrawButton(Rect rect, FactionHQ? hq, UnitDefinition definition)
    {
        if (LockOf(definition) is CommanderTech tech)
        {
            DrawButton(rect, hq, tech);
        }
    }

    internal static void DrawButton(Rect rect, FactionHQ? hq, CommanderTech tech)
    {
        bool queued = IsQueued(hq, tech);
        string tip = queued ? "Every step is in the queue. Click to see how far it is." : "Queues every missing step, in order.";
        if (CommanderUiTheme.Press(rect, new GUIContent(queued ? "SHOW RESEARCH ›" : "RESEARCH ›", tip), CommanderUiTheme.PrimaryButton))
        {
            if (!queued)
            {
                CommanderEconomyService.Instance?.StartResearch(tech);
            }

            CommanderOverlayUi.Instance?.ShowResearch(tech);
        }
    }

    /// <summary>The tech that opens <paramref name="definition"/>. The enrichment plant has a rule of its own.</summary>
    internal static CommanderTech? LockOf(UnitDefinition definition)
    {
        return definition is BuildingDefinition building && CommanderEconomyService.IsEnrichmentPlant(building)
            ? CommanderTech.TacticalClearance
            : CommanderEconomyService.GetRequiredTech(definition);
    }

    private static bool IsQueued(FactionHQ? hq, CommanderTech tech)
    {
        return CommanderEconomyService.TryGetResearchProject(hq, tech, out _, out _, out _);
    }

    private static void Collect(FactionHQ? hq, CommanderTech tech, List<CommanderTech> steps)
    {
        if (CommanderEconomyService.HasTech(hq, tech) || steps.Contains(tech))
        {
            return;
        }

        foreach (int before in new[] { CommanderEconomyService.GetTechParent(tech), CommanderEconomyService.GetTechAlso(tech) })
        {
            if (before >= 0)
            {
                Collect(hq, (CommanderTech)before, steps);
            }
        }

        steps.Add(tech);
    }
}
