using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace GroundControlRts;

/// <summary>
/// What an AI commander does with squads of soldiers (<see cref="CommanderInfantry"/>). They walk, so they never join a
/// push. They guard the bases that have a depot, take a base that lies within walking distance, and are flown to empty
/// ones. Which kind it buys follows from the enemies its side has seen, as with vehicles.
/// </summary>
/// <remarks>
/// Not for the assist and hired commanders: the squads of a side with a player are the player's to place.
/// </remarks>
internal sealed partial class CommanderEnemyCommanderService
{
    /// <summary>Squads that a base with a depot asks for, within the side's infantry supply.</summary>
    private const int SquadsPerGuardedBase = 3;

    /// <summary>How far a squad is sent on foot, about ten minutes.</summary>
    private const float SquadWalkMeters = 2000f;

    /// <summary>What any squad is worth for holding a base, also when its rifles do nothing against the armour seen.</summary>
    private const float SquadGuardWeight = 0.05f;

    private const float SquadPostMinMeters = 120f;
    private const float SquadPostStepMeters = 45f;
    private const int SquadPostRings = 5;
    private const float SquadAtPostMeters = 40f;

    /// <summary>Neighbouring posts lie this far apart round the base, so that no two of them share a direction.</summary>
    private const float SquadPostTurnRadians = 2.4f;

    /// <summary>A squad short of its post is sent again after this long.</summary>
    private const float SquadOrderSeconds = 90f;

    /// <summary>Between two flights with squads of one side, and between two to the same base.</summary>
    private const float SquadFlightSeconds = 240f;
    private const float SquadFlightRepeatSeconds = 900f;
    private const float SquadFlightReachMeters = 40000f;
    private const float SquadFlightDangerMeters = 4000f;
    private const int SquadsPerBay = 2;

    private readonly List<VehicleDefinition> squadsForSale = new();
    private readonly Dictionary<Airbase, int> squadsAtBase = new();
    private readonly List<Unit> squadsGone = new();

    private static bool CommandsInfantry(FactionHQ hq)
    {
        return CommanderUnitCap.IsAiSide(hq) && !CommanderBaseScope.WholeSide && !CommanderBaseScope.Covers(hq);
    }

    private static bool IsSquadToPost(Unit unit)
    {
        return CommanderInfantry.IsSquad(unit) && !CommanderInfantry.IsCarriersOwn(unit.definition);
    }

    private static void OrderSquad(FactionHQ hq, CommanderState state, Unit squad)
    {
        GlobalPosition at = squad.GlobalPosition();
        bool known = state.SquadOrders.TryGetValue(squad, out SquadOrder order);
        if (!known || !IsStillNeeded(hq, order))
        {
            Airbase? airbase = FindBaseOnFoot(hq, at);
            if (airbase == null)
            {
                state.SquadOrders.Remove(squad);
                return;
            }

            GlobalPosition center = CommanderCaptureService.GetHoldPoint(airbase);
            bool capture = !ReferenceEquals(airbase.CurrentHQ, hq);
            order = new SquadOrder(airbase, capture, capture ? center : SquadPost(center, state.SquadPosts++), 0f);
        }

        if (Time.time >= order.SentAt + SquadOrderSeconds && !FastMath.InRange(at, order.Spot, SquadAtPostMeters))
        {
            // From no player, or the squad refuses it: see CommanderInfantry.
            CommanderGameAccess.SendDestination(squad, order.Spot, playerCommand: false);
            order = new SquadOrder(order.Airbase, order.Capture, order.Spot, Time.time);
        }

        state.SquadOrders[squad] = order;
    }

    /// <summary>A capture that is over, or a base that was lost, needs a new decision.</summary>
    private static bool IsStillNeeded(FactionHQ hq, in SquadOrder order)
    {
        return order.Airbase != null
            && !order.Airbase.disabled
            && (order.Capture ? CanBeTaken(hq, order.Airbase) : ReferenceEquals(order.Airbase.CurrentHQ, hq));
    }

    private static bool CanBeTaken(FactionHQ hq, Airbase airbase)
    {
        return IsNeutralTarget(airbase)
            || (CommanderCaptureService.IsTakeable(airbase, hq) && !CommanderSettings.DisableCapture && CommanderGameAccess.IsLandBase(airbase));
    }

    /// <summary>The nearest base in walking distance, one to take before one to guard.</summary>
    private static Airbase? FindBaseOnFoot(FactionHQ hq, GlobalPosition from)
    {
        Airbase? best = null;
        float bestScore = float.MaxValue;
        foreach (Airbase airbase in FactionRegistry.airbaseLookup.Values)
        {
            if (airbase == null || airbase.disabled || airbase.center == null || !CommanderGameAccess.IsLandBase(airbase))
            {
                continue;
            }

            bool own = ReferenceEquals(airbase.CurrentHQ, hq);
            float distance = FastMath.Distance(from, airbase.center.GlobalPosition());
            if (distance > SquadWalkMeters || (!own && !CanBeTaken(hq, airbase)))
            {
                continue;
            }

            float score = distance + (own ? SquadWalkMeters : 0f);
            if (score < bestScore)
            {
                bestScore = score;
                best = airbase;
            }
        }

        return best;
    }

    private static GlobalPosition SquadPost(GlobalPosition center, int index)
    {
        float angle = index * SquadPostTurnRadians;
        float radius = SquadPostMinMeters + ((index % SquadPostRings) * SquadPostStepMeters);
        return CommanderGameAccess.SnapToTerrain(new GlobalPosition(
            center.x + (Mathf.Cos(angle) * radius), center.y, center.z + (Mathf.Sin(angle) * radius)));
    }

    private static bool IsGuardedBySquads(FactionHQ hq, Airbase airbase)
    {
        return airbase != null
            && !airbase.disabled
            && airbase.center != null
            && CommanderGameAccess.IsLandBase(airbase)
            && HasDepotNear(hq, airbase.center.GlobalPosition(), SquadWalkMeters);
    }

    private static Airbase? FindEmptyBase(FactionHQ hq, CommanderState state)
    {
        GlobalPosition home = CommanderCaptureService.GetTerritoryCenter(hq);
        Airbase? best = null;
        float bestDistance = SquadFlightReachMeters;
        foreach (Airbase airbase in FactionRegistry.airbaseLookup.Values)
        {
            if (!IsNeutralTarget(airbase) || (state.SquadFlights.TryGetValue(airbase, out float until) && Time.time < until))
            {
                continue;
            }

            GlobalPosition center = airbase.center.GlobalPosition();
            float distance = FastMath.Distance(home, center);
            if (distance < bestDistance && !IsEnemyKnownNear(hq, center))
            {
                bestDistance = distance;
                best = airbase;
            }
        }

        return best;
    }

    private static bool IsEnemyKnownNear(FactionHQ hq, GlobalPosition place)
    {
        foreach (KeyValuePair<PersistentID, TrackingInfo> entry in hq.trackingDatabase)
        {
            if (entry.Key.TryGetUnit(out Unit unit)
                && !unit.disabled
                && unit is GroundVehicle or Ship
                && unit.NetworkHQ != null
                && !ReferenceEquals(unit.NetworkHQ, hq)
                && FastMath.InRange(entry.Value.lastKnownPosition, place, SquadFlightDangerMeters))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>One squad for a base that is short of them, or a flight with squads to an empty base. Returns what a squad
    /// from the depot cost; a flight pays for itself when it is launched.</summary>
    private float TryBuyInfantry(FactionHQ hq, CommanderState state, float spendable)
    {
        if (!CommandsInfantry(hq) || !CollectSquadsForSale(hq) || spendable <= 0f)
        {
            return 0f;
        }

        if (TryFlySquads(hq, state, spendable))
        {
            return 0f;
        }

        CountSquads(hq);
        int wanted = 0;
        foreach (Airbase airbase in hq.GetAirbases())
        {
            if (IsGuardedBySquads(hq, airbase))
            {
                squadsAtBase.TryGetValue(airbase, out int present);
                wanted += Mathf.Max(0, SquadsPerGuardedBase - present);
            }
        }

        for (int i = 0; i < squadsForSale.Count; i++)
        {
            wanted -= hq.GetUnitSupply(squadsForSale[i]);
        }

        VehicleDefinition? choice = wanted > 0 ? ChooseSquad(hq, spendable) : null;
        if (choice == null || !CommanderGameAccess.TrySpend(hq, choice.value))
        {
            return 0f;
        }

        hq.ModifyUnitSupply(choice, 1);
        NoteVehiclePurchase(hq, choice);
        TotalPurchases++;
        CommanderPlugin.Log.LogInfo(
            $"Enemy commander ({hq.faction.name}) bought {CommanderGameAccess.GetVehicleLabel(choice)} for {choice.value:0.0} to guard a base.");
        return choice.value;
    }

    /// <summary>Gives every squad its place: a base that can be taken on foot, else a post at the nearest own base.</summary>
    private void ReviewInfantry(FactionHQ hq, CommanderState state)
    {
        if (!CommandsInfantry(hq) || CommanderBaseScope.UnitsOf(hq) == null)
        {
            return;
        }

        squadsGone.Clear();
        foreach (Unit squad in state.SquadOrders.Keys)
        {
            if (squad == null || squad.disabled)
            {
                squadsGone.Add(squad!);
            }
        }

        for (int i = 0; i < squadsGone.Count; i++)
        {
            state.SquadOrders.Remove(squadsGone[i]);
        }

        foreach (PersistentID id in CommanderBaseScope.UnitsOf(hq))
        {
            if (id.TryGetUnit(out Unit unit) && !unit.disabled && IsSquadToPost(unit) && !CommanderMissionUnits.Keeps(unit))
            {
                OrderSquad(hq, state, unit);
            }
        }
    }

    private void CountSquads(FactionHQ hq)
    {
        squadsAtBase.Clear();
        foreach (PersistentID id in CommanderBaseScope.UnitsOf(hq))
        {
            if (id.TryGetUnit(out Unit unit) && !unit.disabled && IsSquadToPost(unit)
                && FindBaseOnFoot(hq, unit.GlobalPosition()) is Airbase airbase)
            {
                squadsAtBase.TryGetValue(airbase, out int present);
                squadsAtBase[airbase] = present + 1;
            }
        }
    }

    /// <summary>The squads the depot would sell this side now. False when there are none, as without NO Infantry.</summary>
    private bool CollectSquadsForSale(FactionHQ hq)
    {
        squadsForSale.Clear();
        CommanderGameAccess.TryGetLocalVehicleDefinitions(candidates);
        for (int i = 0; i < candidates.Count; i++)
        {
            VehicleDefinition definition = candidates[i];
            if (CommanderInfantry.IsSquad(definition)
                && !CommanderEconomyService.IsResearchLocked(hq, definition)
                && !CommanderUnitBanService.IsBanned(definition)
                && CommanderPackRules.IsForSide(definition, hq)
                && CommanderSupply.RoomFor(hq, definition) != 0)
            {
                squadsForSale.Add(definition);
            }
        }

        return squadsForSale.Count > 0;
    }

    /// <summary>One squad by what it does against the opposition, with the same variety as among vehicles.</summary>
    private VehicleDefinition? ChooseSquad(FactionHQ hq, float budget)
    {
        VehicleDefinition? choice = null;
        float total = 0f;
        for (int i = 0; i < squadsForSale.Count; i++)
        {
            VehicleDefinition squad = squadsForSale[i];
            if (squad.value > budget)
            {
                continue;
            }

            ScoreAgainstOpposition(squad, out float offence, out float exposure);
            float weight = (SquadGuardWeight + CounterWeight(offence, exposure, squad.value, 0)) * VehicleNovelty(hq, squad);
            total += weight;
            if (weight > 0f && Random.value * total <= weight)
            {
                choice = squad;
            }
        }

        return choice;
    }

    /// <summary>Flies squads to an empty base that no known enemy stands near.</summary>
    private bool TryFlySquads(FactionHQ hq, CommanderState state, float budget)
    {
        if (Time.time < state.NextSquadFlightAt
            || CommanderUnitCap.CountAircraft(hq) >= GetAirborneLimit()
            || CommanderSupplyHeliService.Instance is not CommanderSupplyHeliService supply
            || FindEmptyBase(hq, state) is not Airbase target)
        {
            return false;
        }

        state.NextSquadFlightAt = Time.time + SquadFlightSeconds;
        string? run = supply.LaunchAiSquadRun(hq, target, CommanderCaptureService.GetHoldPoint(target), budget, SquadsPerBay);
        bool launched = run?.StartsWith("launched", System.StringComparison.Ordinal) == true;
        if (launched)
        {
            state.SquadFlights[target] = Time.time + SquadFlightRepeatSeconds;
        }

        if (run != null)
        {
            CommanderPlugin.Log.LogInfo(
                $"Enemy commander ({hq.faction.name}) {(launched ? "flies" : "could not fly")} squads to the neutral "
                    + $"{CommanderCaptureService.GetAirbaseLabel(target)}: {run}");
        }

        return launched;
    }

    /// <summary>Where a squad was sent, why, and when it was last told.</summary>
    private readonly struct SquadOrder
    {
        internal SquadOrder(Airbase airbase, bool capture, GlobalPosition spot, float sentAt)
        {
            Airbase = airbase;
            Capture = capture;
            Spot = spot;
            SentAt = sentAt;
        }

        internal Airbase Airbase { get; }

        internal bool Capture { get; }

        internal GlobalPosition Spot { get; }

        internal float SentAt { get; }
    }
}
