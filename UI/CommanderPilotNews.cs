namespace GroundControlRts;

/// <summary>
/// Important news of the war for a player who is flying. It goes where the game tells a pilot everything else,
/// among the messages about the aircraft, so it never lies over an instrument. The alerts window stays in the
/// command view.
/// </summary>
internal static class CommanderPilotNews
{
    private const float ShownSeconds = 8f;

    /// <summary>Tells the pilot <paramref name="text"/>. Does nothing for an empty one, or while the player commands.</summary>
    internal static void Tell(string text)
    {
        if (text.Length == 0
            || !CommanderSettings.AlertWindow
            || CommanderPlugin.Instance?.IsCommanderModeActive != false
            || !CommanderModeController.IsPlayerInOperationalAircraft())
        {
            return;
        }

        AircraftActionsReport? report = SceneSingleton<AircraftActionsReport>.i;
        if (report != null)
        {
            report.ReportText(text, ShownSeconds);
        }
    }
}
