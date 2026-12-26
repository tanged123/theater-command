using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// What a unit was told to do, in a few plain words, for other plugins that show a unit to the player.
/// NOWT's spectator panel looks <see cref="TryDescribe"/> up by name, so its name and parameters stay as they are.
/// </summary>
internal static class CommanderUnitReport
{
    /// <summary>A vehicle this close to where it was sent has arrived.</summary>
    private const float ArrivedMeters = 150f;

    /// <summary>
    /// Describes a unit. False outside a match with commanders, and for the units of the other side unless the
    /// player only watches.
    /// </summary>
    /// <param name="unit">The unit to describe.</param>
    /// <param name="order">Its order, such as "Attack Type-12 MBT". Empty when it has none.</param>
    /// <param name="work">What it builds or repairs, such as "Fuel Exchange 60%". Empty when it does neither.</param>
    /// <param name="price">What a side pays for one, in millions, or 0 when it is not for sale.</param>
    internal static bool TryDescribe(Unit unit, out string order, out string work, out float price)
    {
        order = string.Empty;
        work = string.Empty;
        price = 0f;
        if (unit == null || unit.definition == null || !CommanderFeatureGate.AdvancedFeaturesEnabled || !MayKnow(unit))
        {
            return false;
        }

        price = Mathf.Max(0f, CommanderEconomyService.PriceOf(unit.definition));
        if (unit is Aircraft aircraft)
        {
            order = DescribeAircraft(aircraft);
        }
        else if (CommanderEconomyService.Instance?.TryGetBuildJob(unit, out string label, out float progress) == true)
        {
            order = "Build";
            work = $"{label} {progress * 100f:0}%";
        }
        else if (CommanderRepairService.Instance?.TryGetAssignedTarget(unit, out Unit damaged) == true)
        {
            order = "Repair";
            work = CommanderGameAccess.GetUnitLabel(damaged);
        }
        else if (unit is GroundVehicle or Ship)
        {
            order = DescribeSurfaceUnit(unit);
        }

        return true;
    }

    private static bool MayKnow(Unit unit)
    {
        return CommanderModeController.IsSpectating()
            || (GameManager.GetLocalHQ(out FactionHQ localHq) && localHq != null && ReferenceEquals(unit.NetworkHQ, localHq));
    }

    private static string DescribeAircraft(Aircraft aircraft)
    {
        CommanderAirCommandService? service = CommanderAirCommandService.Instance;
        if (service == null)
        {
            return string.Empty;
        }

        string delivery = DescribeDelivery(aircraft);
        if (delivery.Length > 0)
        {
            return delivery;
        }

        if (service.IsReturning(aircraft))
        {
            return "Return to base";
        }

        return service.GetMissionMode(aircraft) switch
        {
            CommanderAirCommandService.AirCommandMode.AwacsJammer => "Radar picket",
            CommanderAirCommandService.AirCommandMode.Cas => "Attack ground units",
            CommanderAirCommandService.AirCommandMode.AirGuard => "Fight for the air",
            CommanderAirCommandService.AirCommandMode.Arad => "Hunt radars",
            CommanderAirCommandService.AirCommandMode.StrategicStrike => "Strike buildings",
            CommanderAirCommandService.AirCommandMode.Hybrid => "Attack anything in its area",
            CommanderAirCommandService.AirCommandMode.Standby => "Wait on the ground",
            _ => string.Empty,
        };
    }

    private static string DescribeDelivery(Aircraft aircraft)
    {
        string lift = CommanderSlingLiftService.Instance?.DescribeOrder(aircraft) ?? string.Empty;
        if (lift.Length > 0)
        {
            return lift;
        }

        string run = CommanderSupplyHeliService.Instance?.DescribeOrder(aircraft) ?? string.Empty;
        if (run.Length > 0)
        {
            return run;
        }

        // A transport the game's own pilots fly.
        return aircraft.pilots != null
            && aircraft.pilots.Length > 0
            && aircraft.pilots[0] != null
            && aircraft.pilots[0].currentState is AIHeloTransportState
                ? "Deliver cargo"
                : string.Empty;
    }

    private static string DescribeSurfaceUnit(Unit unit)
    {
        CommanderMoveService? moves = CommanderMoveService.Instance;
        if (moves != null && moves.TryGetDefendTarget(unit, out Unit defended))
        {
            return $"Guard {CommanderGameAccess.GetUnitLabel(defended)}";
        }

        if (moves != null && moves.TryGetOrder(unit, out IReadOnlyList<GlobalPosition> waypoints, out int index, out Unit? target))
        {
            if (target != null && !target.disabled)
            {
                return $"Attack {CommanderGameAccess.GetUnitLabel(target)}";
            }

            return index < waypoints.Count ? DescribeMove(unit, waypoints[index]) : "Hold position";
        }

        if (CommanderCaptureService.Instance?.TryGetDriveTarget(unit, out Airbase airbase) == true)
        {
            return $"Take {CommanderCaptureService.GetAirbaseLabel(airbase)}";
        }

        return unit is GroundVehicle vehicle ? DescribeMove(unit, vehicle.GetDestination()) : string.Empty;
    }

    private static string DescribeMove(Unit unit, GlobalPosition destination)
    {
        float distance = FastMath.Distance(unit.GlobalPosition(), destination);
        return distance < ArrivedMeters ? string.Empty : $"Move, {distance / 1000f:0.0} km";
    }
}
