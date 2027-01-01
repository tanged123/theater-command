using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// Puts a ground vehicle that left the ground on its own back on it. Seen with a modded tank whose
/// ground ray struck its own hull: its springs pushed it up without end. A vehicle on a hook, under a
/// parachute, in a hold or dropped by a transport is left alone.
/// </summary>
internal static class CommanderStrayVehicles
{
    private const float SweepSeconds = 2f;

    /// <summary>Over how many frames one sweep is spread.</summary>
    private const int SweepFrames = 24;

    /// <summary>Higher than any jump off a slope or a bridge.</summary>
    private const float StrayMeters = 60f;

    /// <summary>Up to this height it counts as standing or driving.</summary>
    private const float GroundedMeters = 8f;
    private const float ClimbingSpeed = 5f;
    private const float RayMeters = 50000f;

    /// <summary>Rings searched around the place it left the ground at, for one without buildings or vehicles.</summary>
    private const int Rings = 5;
    private const float RingStepMeters = 20f;
    private const float ClearMeters = 8f;

    /// <summary>Where each vehicle last stood on the ground by itself.</summary>
    private static readonly Dictionary<GroundVehicle, GlobalPosition> LastGround = new();

    /// <summary>Put back before, so one that keeps flying off is logged once.</summary>
    private static readonly HashSet<GroundVehicle> Returned = new();
    private static readonly List<GroundVehicle> Strays = new();

    /// <summary>The vehicles of this sweep. Each look costs a ray, so they are shared out over the frames.</summary>
    private static readonly List<GroundVehicle> Sweep = new();
    private static int nextInSweep;
    private static float nextSweep;

    internal static void Reset()
    {
        LastGround.Clear();
        Returned.Clear();
        Strays.Clear();
        Sweep.Clear();
        nextInSweep = 0;
        nextSweep = 0f;
    }

    /// <summary>Host only: elsewhere the host's positions count.</summary>
    internal static void Tick()
    {
        if (nextInSweep >= Sweep.Count)
        {
            if (!CommanderScheduler.IsDue(ref nextSweep, SweepSeconds))
            {
                return;
            }

            ListVehicles();
        }

        int until = Mathf.Min(Sweep.Count, nextInSweep + Mathf.CeilToInt((float)Sweep.Count / SweepFrames));
        for (; nextInSweep < until; nextInSweep++)
        {
            GroundVehicle vehicle = Sweep[nextInSweep];
            if (vehicle != null && IsStray(vehicle))
            {
                Strays.Add(vehicle);
            }
        }

        // After the walk: moving one must not touch the list it came from.
        for (int i = 0; i < Strays.Count; i++)
        {
            Return(Strays[i]);
        }

        Strays.Clear();
    }

    private static void ListVehicles()
    {
        Sweep.Clear();
        nextInSweep = 0;
        foreach (FactionHQ hq in FactionRegistry.GetAllHQs())
        {
            if (!hq.IsServer)
            {
                continue;
            }

            foreach (PersistentID id in hq.factionUnits)
            {
                if (id.TryGetUnit(out Unit unit) && unit is GroundVehicle vehicle && !vehicle.disabled)
                {
                    Sweep.Add(vehicle);
                }
            }
        }
    }

    private static bool IsStray(GroundVehicle vehicle)
    {
        // Switched off while it rides on a trailer or rolls down a ramp.
        if (vehicle.disabled || !vehicle.enabled || vehicle.rb == null || vehicle.IsSlung()
            || vehicle.GetComponentInChildren<CargoDeploymentSystem>() != null)
        {
            LastGround.Remove(vehicle);
            return false;
        }

        float height = HeightOver(vehicle);
        if (height < GroundedMeters)
        {
            LastGround[vehicle] = vehicle.GlobalPosition();
            return false;
        }

        // One that falls and never stood on the ground was dropped by a transport.
        return height > StrayMeters && !vehicle.rb.isKinematic
            && (vehicle.rb.velocity.y > ClimbingSpeed || LastGround.ContainsKey(vehicle));
    }

    /// <summary>Over the terrain, a building, a ship's deck or the sea, whichever comes first.</summary>
    private static float HeightOver(GroundVehicle vehicle)
    {
        float overSea = vehicle.GlobalPosition().y;
        return Physics.Raycast(vehicle.transform.position, Vector3.down, out RaycastHit hit, RayMeters, PhysicsLayers.RadarAltSources, QueryTriggerInteraction.Ignore)
            ? Mathf.Min(hit.distance, overSea)
            : overSea;
    }

    private static void Return(GroundVehicle vehicle)
    {
        GlobalPosition from = LastGround.TryGetValue(vehicle, out GlobalPosition ground) ? ground : vehicle.GlobalPosition();
        if (!TryFindSpot(from, vehicle, out GlobalPosition spot))
        {
            return;
        }

        float height = HeightOver(vehicle);

        // Left on a vehicle that was slung once, it takes the sudden stop for a crash.
        if (vehicle.TryGetComponent(out ImpactDetector detector))
        {
            detector.enabled = false;
            Object.Destroy(detector);
        }

        CommanderGameAccess.TeleportGroundVehicle(vehicle, spot);
        LastGround[vehicle] = spot;
        if (Returned.Add(vehicle))
        {
            CommanderPlugin.Log.LogWarning(
                $"{CommanderGameAccess.GetUnitLabel(vehicle)} ({vehicle.definition.unitName}) was {height:0} m up without a transport: put it back on the ground.");
        }
    }

    private static bool TryFindSpot(GlobalPosition centre, GroundVehicle vehicle, out GlobalPosition spot)
    {
        for (int ring = 0; ring <= Rings; ring++)
        {
            int points = ring == 0 ? 1 : 8;
            for (int i = 0; i < points; i++)
            {
                spot = CommanderGameAccess.SnapToTerrain(centre + (Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward * (ring * RingStepMeters)));
                if (!CommanderGameAccess.IsBelowSeaLevel(spot)
                    && !CommanderBuildPreview.IsBuiltOver(spot, ClearMeters)
                    && !CommanderDepotLane.IsVehicleNear(spot, vehicle))
                {
                    return true;
                }
            }
        }

        spot = default;
        return false;
    }
}
