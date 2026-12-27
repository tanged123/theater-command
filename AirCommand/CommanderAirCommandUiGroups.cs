namespace GroundControlRts;

/// <summary>How the AIR list is divided, why an aircraft cannot be bought, and the tasks it can be given.</summary>
internal sealed partial class CommanderAirCommandUi
{
    private const string TransportGroup = "TRANSPORT";

    /// <summary>The groups of the list, in the order they show.</summary>
    private static readonly string[] Groups =
    {
        "FIGHTERS",
        "ATTACK",
        "BOMBERS",
        "HELICOPTERS",
        TransportGroup,
        "SUPPORT",
        "DRONES",
        "SUPERPLANES",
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

        if (CommanderPackRules.IsTopTier(definition))
        {
            return Groups[7];
        }

        if (CommanderPackRules.UseOf(definition) == CommanderPackRules.AirUse.AceOnly && jobs == 0)
        {
            // Left to players because no autopilot can handle it, which so far is a helicopter with physics of its own.
            return Groups[3];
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
            return CommanderResearchNeed.Reason(hq, definition);
        }

        if (CommanderShopDetail.NoRoom(hq, definition) is string full)
        {
            return full;
        }

        if (held > 0)
        {
            return null;
        }

        return CommanderDraftService.IsDraftMission ? "none drafted" : CommanderShopDetail.Shortfall(hq, price);
    }
}
