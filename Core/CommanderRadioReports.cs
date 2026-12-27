using System;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// Hears what Radio Director is about to say about the battle, so that every spoken report has a line in the alerts
/// and a mark on the map. Reports that start in this mod (bases, buildings, research) already have theirs.
/// </summary>
internal static class CommanderRadioReports
{
    private static bool looked;

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Without the radio's reports the alerts still work.")]
    internal static void Listen()
    {
        if (looked)
        {
            return;
        }

        looked = true;
        try
        {
            EventInfo? reported = AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(assembly => assembly.GetName().Name == "RadioDirector")
                ?.GetType("RadioDirector.Radio")
                ?.GetEvent("Reported", BindingFlags.Public | BindingFlags.Static);
            if (reported == null)
            {
                return;
            }

            reported.AddEventHandler(null, new Action<string, string, Unit, Vector3>(Hear));
            CommanderPlugin.Log.LogInfo("Radio reports show in the alerts.");
        }
        catch (Exception exception)
        {
            CommanderPlugin.Log.LogWarning($"Radio reports can't be shown in the alerts: {exception.Message}");
        }
    }

    private static void Hear(string what, string about, Unit unit, Vector3 place)
    {
        GlobalPosition? spot = place == Vector3.zero ? null : place.ToGlobalPosition();
        CommanderAlertService.Instance?.NotifyReport(what, about ?? string.Empty, unit, spot);
    }
}
