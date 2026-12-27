using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

/// <summary>Which places a side knows to be covered by enemy air defence.</summary>
internal static class CommanderAirDefenceMap
{
    /// <summary>Weapons rated lower against aircraft than this only shoot at them for want of a better target.</summary>
    private const float MinAntiAir = 0.05f;

    /// <summary>A helicopter on its way in is about this high.</summary>
    private const float ApproachHeightMeters = 40f;

    private const float LauncherHeightMeters = 8f;

    /// <summary>
    /// The first known enemy ground unit or ship that can shoot at an aircraft landing at
    /// <paramref name="spot"/>, or null. It has to be in range and to see the approach: behind a
    /// ridge the longest-ranged battery is no reason to stay away. Judged from where the side last
    /// saw each unit, so it never tells more than the map does.
    /// </summary>
    internal static Unit? FindCovering(FactionHQ hq, GlobalPosition spot)
    {
        Vector3 approach = spot.ToLocalPosition() + (Vector3.up * ApproachHeightMeters);
        foreach (KeyValuePair<PersistentID, TrackingInfo> entry in hq.trackingDatabase)
        {
            if (!entry.Key.TryGetUnit(out Unit unit)
                || unit is Aircraft or Missile
                || unit.NetworkHQ == null
                || !CommanderGameAccess.IsKnownToFaction(unit, hq, includeLostContacts: true)
                || CommanderGameAccess.IsFriendlyUnit(unit, hq))
            {
                continue;
            }

            Vector3 launcher = entry.Value.lastKnownPosition.ToLocalPosition() + (Vector3.up * LauncherHeightMeters);
            if (CanShootAircraftAt(unit, Vector3.Distance(launcher, approach))
                && !Physics.Linecast(launcher, approach, PhysicsLayers.StaticsMask, QueryTriggerInteraction.Ignore))
            {
                return unit;
            }
        }

        return null;
    }

    private static bool CanShootAircraftAt(Unit unit, float distance)
    {
        foreach (WeaponStation station in unit.weaponStations)
        {
            WeaponInfo? info = station?.WeaponInfo;
            if (info != null
                && info.effectiveness.antiAir > MinAntiAir
                && distance <= info.targetRequirements.maxRange
                && info.targetRequirements.minAltitude <= ApproachHeightMeters)
            {
                return true;
            }
        }

        return false;
    }
}
