namespace GroundControlRts;

/// <summary>The tasks an aircraft can be given, under the same names where it is bought and where it is commanded.</summary>
internal static class CommanderAirTasks
{
    internal static readonly Task[] All =
    {
        new(CommanderAirCommandService.AirCommandMode.Hybrid, "PATROL", "Flies to the area you pick and attacks whatever it can hit there."),
        new(CommanderAirCommandService.AirCommandMode.AirGuard, "FIGHT AIR", "Holds the area against aircraft, also those just outside it that are in range."),
        new(CommanderAirCommandService.AirCommandMode.Cas, "HELP ARMY", "Attacks vehicles, ships and buildings in the area with conventional weapons."),
        new(CommanderAirCommandService.AirCommandMode.StrategicStrike, "STRIKE", "Attacks only buildings and ships in the area, with cruise and ballistic missiles too."),
        new(CommanderAirCommandService.AirCommandMode.AwacsJammer, "RADAR", "Circles in the area with radar and jammers on, and fires at enemy radars if it can."),
        new(CommanderAirCommandService.AirCommandMode.Autopilot, "FREE HAND", "No area: the pilot picks targets alone, as any other computer pilot does."),
        new(CommanderAirCommandService.AirCommandMode.Standby, "STAY READY", "Waits on the ground for your order. In the air, it lands at your nearest airfield first."),
    };

    /// <summary>One task: what the service calls it, and what the buttons say.</summary>
    internal readonly struct Task
    {
        internal Task(CommanderAirCommandService.AirCommandMode mode, string label, string tooltip)
        {
            Mode = mode;
            Label = label;
            Tooltip = tooltip;
        }

        internal CommanderAirCommandService.AirCommandMode Mode { get; }

        internal string Label { get; }

        internal string Tooltip { get; }
    }
}
