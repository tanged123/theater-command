using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// Whether an FQ-102 Hydra has a clear way out of a shelter.
/// </summary>
/// <remarks>
/// The drone doesn't taxi. A rocket sled burns for 6 s behind it and holds its nose 15 degrees up. It needs the
/// first few dozen metres to lift off, so anything standing in front of the doors stops it for good. At some shelters it never got away,
/// at others it usually did. Helipads and revetments launch it from a raised ramp and ships over their stern,
/// so only shelters and hangars are looked at.
/// </remarks>
internal static class CommanderSledLane
{
    /// <summary>The Hydra's key in the game's list of units.</summary>
    private const string DroneKey = "P_MiniDrone1";

    /// <summary>How far ahead of the hangar's middle the look goes: the drone is airborne after that.</summary>
    private const float LaneMeters = 80f;

    /// <summary>Half the width of the drone's body and sled.</summary>
    private const float LaneRadius = 0.8f;

    /// <summary>Height of the lane's middle over the floor, so that the floor and a ramp's lip don't count.</summary>
    private const float LaneHeight = 1.6f;

    /// <summary>How far past its own nose a drone that stands still is looked at, for the log.</summary>
    private const float NoseLookMeters = 15f;

    /// <summary>A surface that faces up more than this is ground the sled slides over, not an obstacle.</summary>
    private const float GroundFacingUp = 0.7f;

    /// <summary>How long an answer stands. Short, because a parked vehicle drives off again.</summary>
    private const float KeepSeconds = 10f;

    private static readonly Dictionary<Hangar, (bool Blocked, float Until)> Answers = new();
    private static readonly HashSet<Hangar> Logged = new();
    private static readonly RaycastHit[] Hits = new RaycastHit[32];

    /// <summary>Forgets every hangar when a match ends.</summary>
    internal static void Reset()
    {
        Answers.Clear();
        Logged.Clear();
    }

    /// <summary>True for an aircraft that leaves its shelter on a rocket sled.</summary>
    internal static bool UsesSled(AircraftDefinition definition)
    {
        return definition.jsonKey == DroneKey;
    }

    /// <summary>True when something in front of this hangar would stop the aircraft's sled.</summary>
    internal static bool IsBlocked(Hangar hangar, AircraftDefinition definition)
    {
        if (!UsesSled(definition) || !IsShelter(hangar))
        {
            return false;
        }

        if (Answers.TryGetValue(hangar, out (bool Blocked, float Until) known) && Time.time < known.Until)
        {
            return known.Blocked;
        }

        Transform spawn = hangar.GetSpawnTransform();
        Vector3 start = spawn.position + (spawn.up * LaneHeight);
        bool blocked = TryFindObstacle(start, spawn.forward, LaneMeters, hangar.attachedUnit.transform, out RaycastHit hit);
        Answers[hangar] = (blocked, Time.time + KeepSeconds);
        if (blocked && Logged.Add(hangar))
        {
            string field = hangar.parentAirbase != null ? hangar.parentAirbase.name : "no airbase";
            CommanderPlugin.Log.LogInfo(
                $"The way out of {field}/{hangar.attachedUnit.name} is blocked for {definition.unitName}: "
                    + $"{Name(hit.collider)}, {hit.distance:0} m ahead. It launches from elsewhere.");
        }

        return blocked;
    }

    /// <summary>What stands in front of a drone that never got away, for the log. Empty for other aircraft.</summary>
    internal static string DescribeObstacle(Aircraft aircraft)
    {
        if (!UsesSled(aircraft.definition))
        {
            return string.Empty;
        }

        Transform body = aircraft.transform;
        return TryFindObstacle(body.position, body.forward, NoseLookMeters, body, out RaycastHit hit)
            ? $"; in front of it: {Name(hit.collider)}, {hit.distance:0.0} m"
            : "; nothing in front of it";
    }

    private static bool IsShelter(Hangar hangar)
    {
        Unit unit = hangar.attachedUnit;
        return unit != null && unit.definition != null && unit.definition.jsonKey is "shelter1" or "hangar_med";
    }

    /// <summary>The nearest solid thing in the lane that isn't part of <paramref name="own"/>.</summary>
    private static bool TryFindObstacle(Vector3 start, Vector3 ahead, float length, Transform own, out RaycastHit nearest)
    {
        nearest = default;
        int count = Physics.SphereCastNonAlloc(
            start, LaneRadius, ahead, Hits, length, PhysicsLayers.OnlySolid, QueryTriggerInteraction.Ignore);
        bool found = false;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = Hits[i];
            if (hit.normal.y > GroundFacingUp
                || hit.collider.transform.IsChildOf(own)
                || (found && hit.distance >= nearest.distance))
            {
                continue;
            }

            nearest = hit;
            found = true;
        }

        return found;
    }

    private static string Name(Collider collider)
    {
        Transform part = collider.transform;
        return part.root == part ? part.name : $"{part.root.name}/{part.name}";
    }
}
