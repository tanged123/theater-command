using System;
using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// Vehicles and ships that a map keeps for its own plan: a column that follows the mission's waypoints, or the
/// guards of a place the mission is about. No AI commander, and no assist, gives them orders or counts on them, and
/// they wait where their last waypoint ends (<see cref="CommanderRepairService"/> sees to that). A
/// map maker marks one by its name in the editor, "Column North 1" or "Site guard 2", on a map tagged Theater
/// Command. To the other side they are enemies like any other, and a player may still command their own, except a
/// convoy, "Convoy Truck 1": that one a player can select, follow and protect, but not order, fire or scrap.
/// </summary>
internal static class CommanderMissionUnits
{
    internal const string ColumnPrefix = "Column ";
    internal const string SitePrefix = "Site ";
    internal const string ConvoyPrefix = "Convoy ";

    private static readonly Dictionary<FactionHQ, Free> Sides = new();

    internal static void Reset()
    {
        Sides.Clear();
    }

    internal static bool Keeps(Unit? unit)
    {
        return CommanderFeatureGate.IsTaggedMission && unit is GroundVehicle or Ship && IsKeptName(unit!.UniqueName);
    }

    /// <summary>
    /// True for a unit that not even the player on its side may order: one the mission keeps for itself, or a drone,
    /// which obeys the aircraft that launched it.
    /// </summary>
    internal static bool IsLocked(Unit? unit)
    {
        return (Keeps(unit) && IsLockedName(unit!.UniqueName)) || (unit != null && CommanderPackRules.IsCarriedDrone(unit));
    }

    /// <summary>
    /// The units of a side that its commander may use. Read once a frame, so a caller may spawn or scrap units
    /// while it walks the list.
    /// </summary>
    internal static IReadOnlyList<PersistentID> FreeUnitsOf(FactionHQ hq)
    {
        if (!CommanderFeatureGate.IsTaggedMission || hq.factionUnits == null)
        {
            return hq.factionUnits!;
        }

        if (!Sides.TryGetValue(hq, out Free free))
        {
            free = new Free();
            Sides[hq] = free;
        }

        if (free.Frame == Time.frameCount)
        {
            return free.Units;
        }

        free.Frame = Time.frameCount;
        free.Units.Clear();
        foreach (PersistentID id in hq.factionUnits)
        {
            if (!id.TryGetUnit(out Unit unit) || !Keeps(unit))
            {
                free.Units.Add(id);
            }
        }

        int kept = hq.factionUnits.Count - free.Units.Count;
        if (kept > free.Kept)
        {
            CommanderPlugin.Log.LogInfo($"{hq.faction.factionName}: {kept} vehicle(s) or ship(s) belong to the mission, its AI commander leaves them alone.");
        }

        free.Kept = kept;
        return free.Units;
    }

    internal static void SelfCheck()
    {
        if (!IsKeptName("Column West 2") || !IsKeptName("Site guard") || IsKeptName("Columnist") || IsKeptName("MBT Site 1") || IsKeptName(null)
            || !IsKeptName("Convoy Truck 1") || !IsLockedName("Convoy Truck 1") || IsLockedName("Column West 2") || IsLockedName(null))
        {
            CommanderPlugin.Log.LogError("Self-check: the names of a mission's own units are read wrongly.");
        }
    }

    private static bool IsKeptName(string? name)
    {
        return name != null
            && (name.StartsWith(ColumnPrefix, StringComparison.Ordinal) || name.StartsWith(SitePrefix, StringComparison.Ordinal)
                || IsLockedName(name));
    }

    private static bool IsLockedName(string? name)
    {
        return name != null && name.StartsWith(ConvoyPrefix, StringComparison.Ordinal);
    }

    private sealed class Free
    {
        internal List<PersistentID> Units { get; } = new();

        internal int Frame { get; set; } = -1;

        internal int Kept { get; set; }
    }
}
