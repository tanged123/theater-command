using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// Gives every vehicle an AI side's depot sends out a place of its own to wait. The game only drives it
/// 60 m straight ahead, and it stood there until the commander's next review found it a job: builders all
/// waited on the same spot beside the exit, and the next vehicle was pushed on top of them.
/// </summary>
internal static class CommanderDepotAssembly
{
    private const float TickSeconds = 1f;

    /// <summary>The depot pushes a new vehicle 25 m along its door; an order before that turns it into the wall.</summary>
    private const float ClearedMeters = 27f;

    private const float SlotSpacingMeters = 20f;

    /// <summary>The assembly point and three rings of eight round it.</summary>
    private const int Slots = 25;

    private const float SlotClearanceMeters = 9f;

    /// <summary>A vehicle that has not come out by now is the stuck sweep's to move.</summary>
    private const float GiveUpSeconds = 60f;

    /// <summary>A vehicle nobody has called up by now drives at the enemy by itself, as the game has it.</summary>
    private const float WaitSeconds = 120f;

    private const float SameSpotMeters = 5f;

    private static readonly List<Leaving> Queue = new();
    private static readonly Dictionary<Unit, Waiting> Assembled = new();
    private static readonly List<Unit> Finished = new();
    private static readonly Dictionary<VehicleDepot, int> NextSlot = new();
    private static float nextTick;

    internal static void Reset()
    {
        Queue.Clear();
        Assembled.Clear();
        NextSlot.Clear();
        nextTick = 0f;
    }

    /// <summary>Host, at spawn: this vehicle gets its place once it is out of the door.</summary>
    internal static void Add(VehicleDepot depot, GroundVehicle vehicle)
    {
        Queue.Add(new Leaving(depot, vehicle, Time.time));
    }

    /// <summary>Parks a vehicle on <paramref name="spot"/> until the commander calls it up or the wait is over.</summary>
    internal static void Park(GroundVehicle vehicle, GlobalPosition spot)
    {
        CommanderEnemyCommanderService.PinTo(vehicle, spot);

        // A repair vehicle's standby post would otherwise send it straight back after its next job.
        CommanderRepairService.Instance?.SetHome(vehicle, spot);
        if (CommanderUnitCap.IsAiSide(vehicle.NetworkHQ))
        {
            Assembled[vehicle] = new Waiting(spot, Time.time + WaitSeconds);
        }
    }

    /// <summary>Host only.</summary>
    internal static void Tick()
    {
        if (!CommanderScheduler.IsDue(ref nextTick, TickSeconds))
        {
            return;
        }

        for (int i = Queue.Count - 1; i >= 0; i--)
        {
            Leaving leaving = Queue[i];
            if (leaving.Vehicle == null || leaving.Vehicle.disabled || leaving.Depot == null
                || Time.time - leaving.Since > GiveUpSeconds
                || CommanderEnemyCommanderService.HasCommandedDestination(leaving.Vehicle))
            {
                Queue.RemoveAt(i);
                continue;
            }

            if (CommanderGameAccess.HorizontalDistance(
                    leaving.Vehicle.transform.position,
                    CommanderGameAccess.GetDepotSpawnPosition(leaving.Depot)) < ClearedMeters)
            {
                continue;
            }

            Queue.RemoveAt(i);
            if (TryFindSlot(leaving.Depot, leaving.Vehicle, out GlobalPosition slot))
            {
                Park(leaving.Vehicle, slot);
            }
        }

        ReleaseLongWaiting();
    }

    private static void ReleaseLongWaiting()
    {
        Finished.Clear();
        foreach (KeyValuePair<Unit, Waiting> entry in Assembled)
        {
            Unit vehicle = entry.Key;
            bool moved = vehicle == null || vehicle.disabled
                || (CommanderGameAccess.TryGetCurrentCommandPosition(vehicle, out GlobalPosition going)
                    && !CommanderGameAccess.ApproximatelyEqual(going, entry.Value.Spot, SameSpotMeters));
            if (moved || Time.time >= entry.Value.Until)
            {
                Finished.Add(vehicle!);
                if (!moved)
                {
                    CommanderEnemyCommanderService.ReleaseCommandedDestination(vehicle);
                }
            }
        }

        for (int i = 0; i < Finished.Count; i++)
        {
            Assembled.Remove(Finished[i]);
        }
    }

    /// <summary>The next free place round the depot's assembly point, clear of buildings, vehicles and exit lanes.</summary>
    private static bool TryFindSlot(VehicleDepot depot, GroundVehicle vehicle, out GlobalPosition slot)
    {
        slot = default;
        if (!CommanderSpawnService.TryGetStagingPoint(depot, out GlobalPosition centre))
        {
            return false;
        }

        NextSlot.TryGetValue(depot, out int first);
        for (int i = 0; i < Slots; i++)
        {
            int index = (first + i) % Slots;
            slot = CommanderGameAccess.SnapToTerrain(CommanderDestinationFormation.ApplyOffset(centre, index, SlotSpacingMeters));
            if (IsFree(slot, vehicle))
            {
                NextSlot[depot] = (index + 1) % Slots;
                return true;
            }
        }

        return false;
    }

    private static bool IsFree(GlobalPosition slot, GroundVehicle vehicle)
    {
        foreach (KeyValuePair<Unit, Waiting> entry in Assembled)
        {
            if (entry.Key != vehicle && CommanderGameAccess.ApproximatelyEqual(entry.Value.Spot, slot, SlotSpacingMeters * 0.5f))
            {
                return false;
            }
        }

        return !CommanderGameAccess.IsBelowSeaLevel(slot)
            && !CommanderBuildPreview.IsBuiltOver(slot, SlotClearanceMeters)
            && !CommanderDepotLane.IsVehicleNear(slot, vehicle)
            && CommanderGameAccess.ApproximatelyEqual(CommanderEconomyService.MoveOutOfDepotLanes(slot), slot, 1f);
    }

    private readonly struct Leaving
    {
        internal Leaving(VehicleDepot depot, GroundVehicle vehicle, float since)
        {
            Depot = depot;
            Vehicle = vehicle;
            Since = since;
        }

        internal VehicleDepot Depot { get; }

        internal GroundVehicle Vehicle { get; }

        internal float Since { get; }
    }

    private readonly struct Waiting
    {
        internal Waiting(GlobalPosition spot, float until)
        {
            Spot = spot;
            Until = until;
        }

        internal GlobalPosition Spot { get; }

        internal float Until { get; }
    }
}
