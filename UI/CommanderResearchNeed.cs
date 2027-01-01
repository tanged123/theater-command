using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// What stands between a side and something its research still locks: every programme by name, in the order they have
/// to be done, how long that takes, and one button that queues them all. The same in every panel that sells or builds.
/// </summary>
internal static class CommanderResearchNeed
{
    /// <summary>A few words for a list: "2 programmes", or "in research" once it is queued.</summary>
    internal static string Reason(FactionHQ? hq, UnitDefinition definition)
    {
        return CommanderEconomyService.GetRequiredProgramme(definition) is CommanderProgramme programme ? Reason(hq, programme) : "needs research";
    }

    internal static string Reason(FactionHQ? hq, CommanderProgramme programme)
    {
        int steps = CommanderEconomyService.GetProgrammePath(hq, programme).Count;
        return steps == 0 ? "in research"
            : steps == 1 ? "needs research"
            : $"{steps.ToString(CultureInfo.InvariantCulture)} programmes";
    }

    /// <summary>Reads like: Needs Field Artillery, Long-Range Fires (8:00).</summary>
    internal static string Describe(FactionHQ? hq, UnitDefinition definition)
    {
        return CommanderEconomyService.GetRequiredProgramme(definition) is CommanderProgramme programme ? Describe(hq, programme) : string.Empty;
    }

    internal static string Describe(FactionHQ? hq, CommanderProgramme programme)
    {
        List<CommanderProgramme> steps = CommanderEconomyService.GetProgrammePath(hq, programme);
        string time = CommanderBuildTimes.Format(CommanderEconomyService.GetSecondsUntil(hq, programme));
        return steps.Count == 0
            ? $"{CommanderProgrammes.Of(programme).Name} is in research, ready in {time}."
            : $"Needs {string.Join(", ", steps.Select(step => CommanderProgrammes.Of(step).Name))} ({time}).";
    }

    /// <summary>The button that stands where BUY does while research locks a unit.</summary>
    internal static void DrawButton(Rect rect, FactionHQ? hq, UnitDefinition definition)
    {
        if (CommanderEconomyService.GetRequiredProgramme(definition) is CommanderProgramme programme)
        {
            DrawButton(rect, hq, programme);
        }
    }

    internal static void DrawButton(Rect rect, FactionHQ? hq, CommanderProgramme programme)
    {
        bool queued = CommanderEconomyService.GetProgrammePath(hq, programme).Count == 0;
        string tip = queued ? "It is in the queue. Click to see how far it is." : "Queues every missing programme, in order.";
        if (CommanderUiTheme.Press(rect, new GUIContent(queued ? "Show research ›" : "Research ›", tip), CommanderUiTheme.PrimaryButton))
        {
            if (!queued)
            {
                CommanderEconomyService.Instance?.StartProgramme(programme);
            }

            CommanderOverlayUi.Instance?.ShowResearch(programme);
        }
    }
}
