using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// An aeroplane that lands to unload: which field takes it, and the landing until it is parked. What
/// happens with the cargo is <see cref="CommanderSupplyHeliService"/>'s part.
/// </summary>
internal sealed partial class CommanderAirCommandService
{
    /// <summary>A broken-off approach (a missile, a go-around) is flown again after this long.</summary>
    private const float ApproachRetrySeconds = 12f;

    /// <summary>
    /// The field nearest to <paramref name="point"/> where this aircraft can land loaded and leave
    /// again. <paramref name="leaving"/> is the field it stands on, which is no destination.
    /// </summary>
    internal static Airbase? FindUnloadField(FactionHQ hq, AircraftDefinition definition, GlobalPosition point, Airbase? leaving)
    {
        Airbase? best = null;
        float bestDistance = float.MaxValue;
        foreach (Airbase airbase in hq.GetAirbases())
        {
            if (ReferenceEquals(airbase, leaving) || !CanUnloadAt(hq, definition, airbase))
            {
                continue;
            }

            float distance = CommanderGameAccess.HorizontalDistance(airbase.center.position, point.ToLocalPosition());
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = airbase;
            }
        }

        return best;
    }

    /// <summary>A field of this side with a runway that fits. Not a ship: nothing drives off a deck.</summary>
    internal static bool CanUnloadAt(FactionHQ hq, AircraftDefinition definition, Airbase? airbase)
    {
        return airbase != null
            && !airbase.disabled
            && airbase.center != null
            && !airbase.AttachedAirbase
            && ReferenceEquals(airbase.CurrentHQ, hq)
            && HasTakeoffRunway(airbase, definition, countOverruns: false)
            && FindUnloadRunway(definition, airbase) != null;
    }

    /// <summary>The longest runway there that takes this aircraft at its full weight, or null.</summary>
    internal static Airbase.Runway? FindUnloadRunway(AircraftDefinition definition, Airbase airbase)
    {
        AircraftParameters parameters = definition.aircraftParameters;
        RunwayQuery query = new()
        {
            RunwayType = RunwayQueryType.Landing,
            MinSize = parameters.verticalLanding ? definition.length : parameters.takeoffDistance,
            LandingSpeed = parameters.verticalLanding ? 0f : parameters.landingSpeed,
            TailHook = false,
        };
        Airbase.Runway? best = null;
        Airbase.Runway[]? runways = airbase.runways;
        for (int i = 0; runways != null && i < runways.Length; i++)
        {
            Airbase.Runway runway = runways[i];
            if (runway != null
                && runway.Start != null
                && runway.End != null
                && runway.Landing
                && runway.IsSuitable(query)
                && (best == null || runway.Length > best.Length))
            {
                best = runway;
            }
        }

        return best;
    }

    /// <summary>Standing still, off the runway, at the field it was sent to unload at.</summary>
    internal bool IsParkedToUnload(Aircraft aircraft)
    {
        return missions.TryGetValue(aircraft, out AirMission mission) && mission.Intent == LandingIntent.Unload && mission.Parked;
    }

    /// <summary>
    /// The game's landing state hands over to the combat state when a missile comes or the approach
    /// fails, and never comes back by itself. This opens the handover again.
    /// </summary>
    internal void RetryUnloadApproach(Aircraft aircraft)
    {
        if (!missions.TryGetValue(aircraft, out AirMission mission)
            || mission.Intent != LandingIntent.Unload
            || !mission.LandingIssued
            || mission.Parked
            || aircraft.pilots is not { Length: > 0 }
            || aircraft.pilots[0]?.currentState is AIPilotLandingState or AIPilotTaxiState)
        {
            if (mission != null)
            {
                mission.ApproachLostAt = 0f;
            }

            return;
        }

        if (mission.ApproachLostAt <= 0f)
        {
            mission.ApproachLostAt = Time.time;
        }
        else if (Time.time - mission.ApproachLostAt > ApproachRetrySeconds)
        {
            mission.ApproachLostAt = 0f;
            mission.LandingIssued = false;
            CommanderPlugin.Log.LogInfo($"{CommanderGameAccess.GetUnitLabel(aircraft)} broke off its landing and tries again.");
        }
    }

    /// <summary>These landings leave the runway for a stand before anything else happens.</summary>
    private static bool ParksOnStand(LandingIntent intent)
    {
        return intent is LandingIntent.Resupply or LandingIntent.Unload;
    }
}
