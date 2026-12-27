namespace GroundControlRts;

/// <summary>How the AIR list is divided, why an aircraft cannot be bought, and the tasks it can be given.</summary>
internal sealed partial class CommanderAirCommandUi
{
    /// <summary>The groups of the list, in the order they show.</summary>
    private static readonly string[] Groups =
    {
        "FIGHTERS",
        "ATTACK",
        "BOMBERS",
        "HELICOPTERS",
        "TRANSPORT",
        "SUPPORT",
        "DRONES",
        "SUPERPLANES",
    };

    private static readonly (CommanderAirCommandService.AirCommandMode Mode, string Label, string Tooltip)[] Tasks =
    {
        (CommanderAirCommandService.AirCommandMode.Hybrid, "PATROL", "Flies to the area you pick and attacks whatever it can hit there."),
        (CommanderAirCommandService.AirCommandMode.AirGuard, "FIGHT AIR", "Holds the area against aircraft, also those just outside it that are in range."),
        (CommanderAirCommandService.AirCommandMode.Cas, "HELP ARMY", "Attacks vehicles, ships and buildings in the area with conventional weapons."),
        (CommanderAirCommandService.AirCommandMode.StrategicStrike, "STRIKE", "Attacks only buildings and ships in the area, with cruise and ballistic missiles too."),
        (CommanderAirCommandService.AirCommandMode.AwacsJammer, "RADAR", "Circles in the area with radar and jammers on, and fires at enemy radars if it can."),
        (CommanderAirCommandService.AirCommandMode.Autopilot, "FREE HAND", "No area: the pilot picks targets alone, as any other computer pilot does."),
        (CommanderAirCommandService.AirCommandMode.Standby, "STAY READY", "Rolls out and waits on the ground for your order."),
    };

    /// <summary>
    /// The heading an aircraft stands under. Helicopters, transports and drones go by what they are; the
    /// rest by the heaviest job they have, and superplanes, which the pack keeps for aces, stand apart.
    /// </summary>
    private static string GroupOf(AircraftDefinition definition)
    {
        CommanderPackRules.AirJobs jobs = CommanderPackRules.JobsOf(definition);
        if ((jobs & CommanderPackRules.AirJobs.Drone) != 0)
        {
            return Groups[6];
        }

        if (CommanderAirCommandService.IsRotaryAirframe(definition)
            || (jobs & (CommanderPackRules.AirJobs.AttackHelo | CommanderPackRules.AirJobs.UtilityHelo)) != 0)
        {
            return Groups[3];
        }

        if (CommanderPackRules.UseOf(definition) == CommanderPackRules.AirUse.AceOnly)
        {
            return Groups[7];
        }

        if ((jobs & CommanderPackRules.AirJobs.Transport) != 0)
        {
            return Groups[4];
        }

        if ((jobs & CommanderPackRules.AirJobs.Bomber) != 0)
        {
            return Groups[2];
        }

        if ((jobs & CommanderPackRules.AirJobs.Fighter) != 0)
        {
            return Groups[0];
        }

        return (jobs & CommanderPackRules.AirJobs.Support) != 0 ? Groups[5] : Groups[1];
    }

    /// <summary>Why the side cannot send <paramref name="definition"/> now, in a few words, or null when it can.</summary>
    private static string? GetReason(AircraftDefinition definition, FactionHQ? hq, int held, float price)
    {
        if (CommanderEconomyService.IsResearchLocked(hq, definition))
        {
            return "needs research";
        }

        if (held > 0)
        {
            return null;
        }

        return CommanderDraftService.IsDraftMission ? "none drafted" : CommanderShopDetail.Shortfall(hq, price);
    }
}
