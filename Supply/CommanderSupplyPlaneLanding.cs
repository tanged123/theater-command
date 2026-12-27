using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// An aeroplane that lands with its cargo. It goes to the runway of its own side nearest to the
/// picked point, flown there by the transport state and down by the game's landing state. It unloads
/// on a stand: vehicles drive on to the point, containers stay at the airfield.
/// </summary>
internal sealed partial class CommanderSupplyHeliService
{
    private const float ParkedUnloadIntervalSeconds = 2.5f;

    /// <summary>Without one more load out for this long, the ramp is blocked for good.</summary>
    private const float ParkedUnloadStuckSeconds = 60f;

    private const float LandingOrderRetrySeconds = 5f;

    private const float DriveSpacingMeters = 12f;

    /// <summary>The golden angle, which spreads any number of points evenly round the first.</summary>
    private const float DriveSpreadRadians = 2.4f;

    /// <summary>The field a run may not land at because it has not left it yet.</summary>
    private static Airbase? GetFieldLeaving(Aircraft aircraft, CargoMission mission)
    {
        return aircraft.radarAlt < PlaneRunMinimumHeightMeters ? mission.OriginAirbase : null;
    }

    private static void PickLandingField(Aircraft aircraft, CargoMission mission)
    {
        Airbase? field = CommanderAirCommandService.FindUnloadField(
            mission.Hq, aircraft.definition, mission.Target, GetFieldLeaving(aircraft, mission));
        mission.NoLandingSpot = field == null;
        if (field != null && !ReferenceEquals(field, mission.LandingField))
        {
            CommanderPlugin.Log.LogInfo(
                $"{CommanderGameAccess.GetUnitLabel(aircraft)} unloads at {GetAirbaseLabel(field)}, "
                    + $"{CommanderGameAccess.HorizontalDistance(field.center.position, mission.Target.ToLocalPosition()):0} m from its LZ.");
        }

        mission.LandingField = field;
    }

    /// <summary>One look at a run that lands on a runway. True once everything is out.</summary>
    private static bool TickPlaneLanding(Aircraft aircraft, CargoMission mission, List<Aircraft> stuck)
    {
        CommanderAirCommandService? airCommand = CommanderAirCommandService.Instance;
        if (airCommand == null)
        {
            return false;
        }

        if (mission.ExpectedCargoLoads == 0)
        {
            mission.ExpectedCargoLoads = CountDeployableCargo(aircraft);
        }

        if (airCommand.IsParkedToUnload(aircraft))
        {
            return UnloadParked(aircraft, mission, stuck);
        }

        mission.LandingUnloadAt = 0f;
        if (aircraft.radarAlt < PlaneRunMinimumHeightMeters)
        {
            // Rolling out or not off the ground yet: the landing and departure code has it.
            return false;
        }

        if (!CommanderAirCommandService.CanUnloadAt(mission.Hq, aircraft.definition, mission.LandingField))
        {
            CommanderPlugin.Log.LogInfo($"{CommanderGameAccess.GetUnitLabel(aircraft)} can no longer land at the airfield it was going to.");
            SteerFixedWingToLz(aircraft, mission);
            if (mission.NoLandingSpot)
            {
                stuck.Add(aircraft);
            }
            else if (ReferenceEquals(mission.Hq, CommanderGameAccess.GetLocalHq()))
            {
                CommanderNotice.Fail($"{CommanderGameAccess.GetUnitLabel(aircraft)} lands at {GetAirbaseLabel(mission.LandingField!)} instead.");
            }

            return false;
        }

        // A trip to the pumps or an order in between ends the landing order; the run goes on after it.
        if (!airCommand.TryGetLandingOrder(aircraft, out _, out _) && Time.timeSinceLevelLoad >= mission.NextLandingOrderAt)
        {
            mission.NextLandingOrderAt = Time.timeSinceLevelLoad + LandingOrderRetrySeconds;
            SteerFixedWingToLz(aircraft, mission);
        }

        HoldTransportState(aircraft);
        airCommand.RetryUnloadApproach(aircraft);
        return false;
    }

    private static bool UnloadParked(Aircraft aircraft, CargoMission mission, List<Aircraft> stuck)
    {
        float now = Time.timeSinceLevelLoad;
        if (mission.LandingUnloadAt <= 0f)
        {
            mission.LandingUnloadAt = now;
        }

        // The next load waits until the last one is out of the bay and clear of the ramp.
        bool waiting = mission.CargoClearancePending || mission.ReleasedCargoCount > mission.ActivatedCargoCount;
        bool more = TrySelectNextCargoWeapon(aircraft, out WeaponStation station, out Weapon cargoWeapon);
        if (!more && !waiting)
        {
            return true;
        }

        if (now - Mathf.Max(mission.LandingUnloadAt, mission.LastCargoReleasedAt) > ParkedUnloadStuckSeconds)
        {
            stuck.Add(aircraft);
            return false;
        }

        if (!more)
        {
            return false;
        }

        OpenCargoDoors(aircraft, mission);
        if (!waiting && now >= mission.NextCargoReleaseAt && TryReleaseLoad(aircraft, station, cargoWeapon, mission))
        {
            mission.NextCargoReleaseAt = now + ParkedUnloadIntervalSeconds;
            CommanderPlugin.Log.LogInfo(
                $"{CommanderGameAccess.GetUnitLabel(aircraft)} unloaded load {mission.ReleasedCargoCount} at {GetAirbaseLabel(mission.LandingField!)}.");
        }

        return false;
    }

    /// <summary>Sends a vehicle on from the airfield, each to its own place round the point.</summary>
    private static void DriveToLz(GroundVehicle vehicle, CargoMission mission)
    {
        int index = mission.VehiclesSentOn++;
        float angle = index * DriveSpreadRadians;
        float radius = DriveSpacingMeters * Mathf.Sqrt(index);
        GlobalPosition place = CommanderGameAccess.SnapToTerrain(new GlobalPosition(
            mission.Target.x + (Mathf.Cos(angle) * radius), mission.Target.y, mission.Target.z + (Mathf.Sin(angle) * radius)));
        CommanderRepairService.Instance?.SetHome(vehicle, place);
        vehicle.SetHoldPosition(false);
        CommanderGameAccess.TrySetDestination(vehicle, place);
    }

    /// <summary>Everything still aboard has a parachute.</summary>
    private static bool CanDropCargoAboard(Aircraft aircraft)
    {
        foreach (WeaponStation station in aircraft.weaponStations)
        {
            if (station == null || !station.Cargo)
            {
                continue;
            }

            foreach (Weapon weapon in station.Weapons)
            {
                if (weapon is UnitCargo bay && bay.GetAmmoLoaded() > 0 && !bay.GetCargoDefinitions().TrueForAll(HasParachute))
                {
                    return false;
                }
            }
        }

        return true;
    }
}
