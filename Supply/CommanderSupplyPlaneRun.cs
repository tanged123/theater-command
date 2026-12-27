using System.Globalization;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// The fixed-wing cargo run up to its zone or its landing. The game's <c>AIPilotTransportState</c> flies it: terrain following,
/// moderate bank, countermeasures, no targets. This only tells it where to go, how high and how fast.
/// </summary>
/// <remarks>
/// It used to be a travel order flown by the combat state. That one arrives at cruise speed, turns
/// with up to 180 degrees of bank and dodges radar missiles at 10 m: two laden MC-260s hit the ground
/// beside their zone at 200 m/s. Nor could they have dropped, since a cargo ramp is held by a hinge
/// spring and the game only opens it by itself below 120 m/s.
/// </remarks>
internal sealed partial class CommanderSupplyHeliService
{
    private const float PlaneRoutePointRadiusMeters = 1500f;

    /// <summary>Below this the takeoff state still has the aeroplane.</summary>
    private const float PlaneRunMinimumHeightMeters = 30f;

    private const float AirdropTraceSeconds = 5f;

    private const float AirdropTraceRadiusMeters = 8000f;

    /// <summary>Prefix on the airdrop modes of <c>AIPilotTransportState</c>. True when the run is ours.</summary>
    internal static bool FlyAssignedAirdrop(
        Aircraft? aircraft, bool checkMode, ref GlobalPosition destination, ref float targetHeight)
    {
        if (!TryGetPlaneRun(aircraft, out CargoMission mission))
        {
            return false;
        }

        // The game calls this every physics step and decides once a second.
        if (checkMode)
        {
            SteerAirdrop(aircraft!, mission, ref destination, ref targetHeight);
        }

        return true;
    }

    /// <summary>Prefix on <c>AutopilotPlane.AutoAim</c>: no turn a laden transport can't hold.</summary>
    internal static void LimitAirdropBank(AutopilotPlane autopilot, ref float bankAllowed)
    {
        Aircraft? aircraft = autopilot.aircraft;
        if (TryGetPlaneRun(aircraft, out CargoMission mission)
            && aircraft!.pilots is { Length: > 0 }
            && aircraft.pilots[0]?.currentState is AIPilotTransportState)
        {
            bankAllowed = Mathf.Min(bankAllowed, AirdropBank(aircraft, mission.AirdropLeg == CommanderAirdropProfile.Leg.RunIn));
        }
    }

    private static bool TryGetPlaneRun(Aircraft? aircraft, out CargoMission mission)
    {
        mission = null!;
        return Instance != null
            && Instance.assignedMissions.Count > 0
            && aircraft != null
            && aircraft.Player == null
            && Instance.assignedMissions.TryGetValue(aircraft, out mission)
            && mission.FixedWing
            && !mission.Cancelled;
    }

    private static float AirdropBank(Aircraft aircraft, bool runIn)
    {
        AircraftParameters parameters = aircraft.GetAircraftParameters();
        return CommanderAirdropProfile.BankLimit(aircraft.speed, parameters.landingSpeed, parameters.aircraftGLimit, runIn);
    }

    private static void SteerAirdrop(
        Aircraft aircraft, CargoMission mission, ref GlobalPosition destination, ref float targetHeight)
    {
        AircraftParameters parameters = aircraft.GetAircraftParameters();
        Vector3 here = aircraft.transform.position;
        float dropSpeed = CommanderAirdropProfile.DropSpeed(parameters.takeoffSpeed);
        float dropHeight = Mathf.Max(
            CommanderAirdropProfile.DropHeightMeters, Mathf.Max(parameters.minimumRadarAlt, mission.TerrainClearanceMeters));
        float cruiseHeight = Mathf.Max(
            dropHeight, CommanderAirCommandService.Instance?.GetMissionAltitude(aircraft) ?? 0f);

        while (mission.ApproachRouteIndex < mission.ApproachRoute.Count
            && CommanderGameAccess.HorizontalDistance(here, mission.ApproachRoute[mission.ApproachRouteIndex].ToLocalPosition())
                < PlaneRoutePointRadiusMeters)
        {
            mission.ApproachRouteIndex++;
            CommanderAirCommandService.Instance?.PassRoutePoint(aircraft);
        }

        bool enRoute = mission.ApproachRouteIndex < mission.ApproachRoute.Count;
        if (mission.LandsOnRunway)
        {
            destination = enRoute ? mission.ApproachRoute[mission.ApproachRouteIndex]
                : mission.LandingField?.center.GlobalPosition() ?? mission.Target;
            targetHeight = CommanderAirdropProfile.HeightTarget(
                cruiseHeight, aircraft.radarAlt, aircraft.speed, parameters.aircraftGLimit);
            HoldSpeed(aircraft, parameters.maxSpeed);
            return;
        }

        float distance = CommanderGameAccess.HorizontalDistance(here, mission.Target.ToLocalPosition());
        if (!enRoute)
        {
            AdvanceAirdropLeg(aircraft, mission, distance, dropSpeed);
        }

        bool slow = !enRoute
            && (mission.AirdropLeg != CommanderAirdropProfile.Leg.Approach
                || distance < CommanderAirdropProfile.SlowdownDistance(aircraft.speed, dropSpeed, aircraft.radarAlt - dropHeight));
        destination = enRoute ? mission.ApproachRoute[mission.ApproachRouteIndex]
            : mission.AirdropLeg == CommanderAirdropProfile.Leg.Approach ? mission.Target
            : aircraft.GlobalPosition() + (mission.AirdropHeading * 5000f);
        targetHeight = CommanderAirdropProfile.HeightTarget(
            slow ? dropHeight : cruiseHeight, aircraft.radarAlt, aircraft.speed, parameters.aircraftGLimit);

        HoldSpeed(aircraft, slow ? dropSpeed : parameters.maxSpeed);
    }

    /// <summary>The game's own speed control for this state.</summary>
    private static void HoldSpeed(Aircraft aircraft, float speed)
    {
        ControlInputs inputs = aircraft.GetInputs();
        inputs.throttle = Mathf.Clamp01(0.5f - ((aircraft.speed - speed) * 0.1f));
        inputs.customAxis1 = 1f;
    }

    private static void AdvanceAirdropLeg(Aircraft aircraft, CargoMission mission, float distance, float dropSpeed)
    {
        Vector3 here = aircraft.transform.position;
        Vector3 zone = mission.Target.ToLocalPosition();
        CommanderAirdropProfile.Leg leg = mission.AirdropLeg;
        switch (leg)
        {
            case CommanderAirdropProfile.Leg.Approach when distance < CommanderAirdropProfile.RunInMeters:
                bool linedUp = CommanderAirdropProfile.CanStartRunIn(aircraft.rb.velocity, zone - here, dropSpeed);
                Vector3 heading = linedUp ? zone - here : aircraft.rb.velocity;
                heading.y = 0f;
                mission.AirdropHeading = heading.normalized;
                mission.AirdropLeg = linedUp ? CommanderAirdropProfile.Leg.RunIn : CommanderAirdropProfile.Leg.GoAround;
                break;

            case CommanderAirdropProfile.Leg.RunIn when CommanderAirdropProfile.IsPastZone(
                CommanderAirdropProfile.DistanceAhead(here, zone, mission.AirdropHeading), aircraft.speed, mission.ExpectedCargoLoads):
                mission.AirdropLeg = CommanderAirdropProfile.Leg.GoAround;
                break;

            case CommanderAirdropProfile.Leg.GoAround when distance > CommanderAirdropProfile.GoAroundDistance(
                aircraft.speed, AirdropBank(aircraft, runIn: false)):
                mission.AirdropLeg = CommanderAirdropProfile.Leg.Approach;
                break;
        }

        if (mission.AirdropLeg != leg)
        {
            mission.NextAirdropTraceAt = 0f;
        }
    }

    /// <summary>
    /// The combat state hands a loaded transport over by itself, but only when it looks for a target.
    /// </summary>
    private static void HoldTransportState(Aircraft aircraft)
    {
        Pilot? pilot = aircraft.pilots is { Length: > 0 } ? aircraft.pilots[0] : null;
        if (pilot == null
            || aircraft.Player != null
            || aircraft.radarAlt < PlaneRunMinimumHeightMeters
            || pilot.currentState is not AIPilotCombatModes)
        {
            return;
        }

        pilot.AITransportState ??= new AIPilotTransportState(aircraft);
        pilot.SwitchState(pilot.AITransportState);
    }

    /// <summary>Height, speed and bank near the zone, so a run that goes wrong can be read in the log.</summary>
    private static void TraceAirdrop(Aircraft aircraft, CargoMission mission)
    {
        float distance = CommanderGameAccess.HorizontalDistance(aircraft.transform.position, mission.Target.ToLocalPosition());
        if (distance > AirdropTraceRadiusMeters
            || aircraft.radarAlt < PlaneRunMinimumHeightMeters
            || Time.timeSinceLevelLoad < mission.NextAirdropTraceAt)
        {
            return;
        }

        mission.NextAirdropTraceAt = Time.timeSinceLevelLoad + AirdropTraceSeconds;
        float bank = Vector3.Angle(aircraft.transform.up, Vector3.ProjectOnPlane(Vector3.up, aircraft.transform.forward));
        CommanderPlugin.Log.LogInfo(string.Format(
            CultureInfo.InvariantCulture,
            "Cargo flight: {0} #{1} {2}, {3:0} m from its LZ, height {4:0} m, speed {5:0} m/s, climb {6:0} m/s, bank {7:0}, state {8}, cargo {9}.",
            CommanderGameAccess.GetUnitLabel(aircraft),
            aircraft.persistentID.Id,
            mission.AirdropLeg,
            distance,
            aircraft.radarAlt,
            aircraft.speed,
            aircraft.rb.velocity.y,
            bank,
            aircraft.pilots[0]?.currentState?.GetType().Name ?? "none",
            CountDeployableCargo(aircraft)));
    }
}
