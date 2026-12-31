using System.Collections.Generic;
using NuclearOption.SavedMission;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// Several aircraft from one press of LAUNCH. The first leaves at once; the others wait here until the
/// airfield has room and a hangar is free, and each is paid for when it leaves.
/// </summary>
internal sealed partial class CommanderAirCommandService
{
    /// <summary>The largest flight one press can order.</summary>
    internal const int MostInFlight = 8;

    private const float FlightRetrySeconds = 3f;

    private readonly List<WaitingFlight> waitingFlights = new();
    private float nextFlightAt;

    /// <summary>How many aircraft the next launch sends.</summary>
    internal int LaunchCount { get; set; } = 1;

    /// <summary>How many ordered aircraft have not left their hangar yet.</summary>
    internal int WaitingInFlights
    {
        get
        {
            int count = 0;
            for (int i = 0; i < waitingFlights.Count; i++)
            {
                count += waitingFlights[i].Left;
            }

            return count;
        }
    }

    /// <summary>Calls off every ordered aircraft that has not left yet. None of them was paid for.</summary>
    internal void CancelWaitingFlights()
    {
        waitingFlights.Clear();
        SetStatus("The aircraft still waiting to leave were called off.");
    }

    /// <summary>
    /// Whether the rest of the player's flight has to wait for others to leave. Ground Traffic also says no for a
    /// type that it keeps computer sides from launching at a field, such as an A-10E on a short runway. That never
    /// changes, so the flight would wait for good, and the player's first one has left from there already.
    /// </summary>
    private static bool IsQueueFull(Airbase airbase, AircraftDefinition definition)
    {
        return IsDeckBusy(airbase, definition)
            && !(CommanderPackRules.IsTrafficDirected(airbase) && CommanderPackRules.HasRoom(airbase, null));
    }

    private void QueueRestOfFlight(WaitingFlight flight)
    {
        if (flight.Left > 0)
        {
            waitingFlights.Add(flight);
            nextFlightAt = Time.time + FlightRetrySeconds;
        }
    }

    /// <summary>Sends the next aircraft of the first flight whose airfield can take it.</summary>
    private void TickWaitingFlights()
    {
        if (waitingFlights.Count == 0 || !CommanderScheduler.IsDue(ref nextFlightAt, FlightRetrySeconds))
        {
            return;
        }

        for (int i = 0; i < waitingFlights.Count; i++)
        {
            WaitingFlight flight = waitingFlights[i];
            AircraftDefinition definition = flight.Option.Definition;
            if (flight.Airbase == null || !IsCompatibleAirbase(flight.Airbase, flight.Hq, definition))
            {
                waitingFlights.RemoveAt(i);
                RefuseLaunch($"{GetAircraftLabel(definition)}: the airfield was lost, so {flight.Left} more will not come.");
                return;
            }

            if (IsQueueFull(flight.Airbase, definition) || !flight.Airbase.CanSpawnAircraft(definition))
            {
                continue;
            }

            flight.Left--;
            if (!LaunchMission(
                flight.Hq,
                flight.Option,
                flight.Loadout.Clone(),
                flight.Airbase,
                flight.Hangar,
                flight.Target,
                flight.Radius,
                flight.Altitude,
                flight.TargetOrdnance,
                flight.SaturationAttack)
                || flight.Left <= 0)
            {
                // LaunchMission has said why: usually the money, and the next one would fail the same way.
                waitingFlights.Remove(flight);
            }

            return;
        }
    }

    /// <summary>The aircraft of one order that have not left yet, with the order as it was given.</summary>
    private sealed class WaitingFlight
    {
        internal WaitingFlight(FactionHQ hq, AirMissionOption option, Loadout loadout, Airbase airbase, GlobalPosition target, int left)
        {
            Hq = hq;
            Option = option;
            Loadout = loadout;
            Airbase = airbase;
            Target = target;
            Left = left;
        }

        internal FactionHQ Hq { get; }

        internal AirMissionOption Option { get; }

        internal Loadout Loadout { get; }

        internal Airbase Airbase { get; }

        internal GlobalPosition Target { get; }

        internal int Left { get; set; }

        internal Hangar? Hangar { get; set; }

        internal float Radius { get; set; }

        internal float Altitude { get; set; }

        internal bool TargetOrdnance { get; set; }

        internal bool SaturationAttack { get; set; }
    }
}
