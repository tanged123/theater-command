using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// One hired base commander's turn of the real AI commander. While <see cref="Run"/> is on the
/// stack the AI sees its faction as that one base: the units it bought, the buildings round the
/// base, that base's airfield and depots, its own reserve, and its allowance as the treasury.
/// "The local team" is the opponent meanwhile, so every rule the AI has for playing against the
/// player plays against that opponent instead.
/// </summary>
/// <remarks>
/// The AI reads its faction through <c>factionUnits</c>, <c>GetAirbases</c>, the depot list and
/// the reserve. The first and third go through <see cref="UnitsOf"/> and <see cref="DepotsOf"/>,
/// the rest are patched below, so the AI code itself is unchanged outside a hired turn.
/// </remarks>
internal static class CommanderBaseScope
{
    /// <summary>Buildings this close to the base centre are the hired commander's to count.</summary>
    internal const float BaseRadiusMeters = 3000f;

    private static readonly List<PersistentID> Units = new();
    private static readonly List<Airbase> Bases = new(1);
    private static readonly List<(VehicleDepot Depot, float Distance)> Depots = new();

    internal static CommanderEconomyService.HiredCommander? Hired { get; private set; }

    internal static FactionHQ? Hq { get; private set; }

    internal static Airbase? Base { get; private set; }

    internal static bool Active => Hired != null;

    /// <summary>The turn is the assist's: the player's whole side, not one base.</summary>
    internal static bool WholeSide { get; private set; }

    /// <summary>The one airbase a hired turn's faction holds.</summary>
    internal static IEnumerable<Airbase> HiredBases => Bases;

    /// <summary>The hired commander's focus is on defence: no attack force, only its guard, air
    /// defence and the squads that take neutral bases.</summary>
    internal static bool HoldsArmy => Hired != null && Hired.Focus <= CommanderEconomyService.HiredDefenceFocus;

    /// <summary>Whether this turn may work in <paramref name="area"/>. Only the assist has areas it leaves to the player.</summary>
    internal static bool May(CommanderAssist.Area area)
    {
        return !WholeSide || CommanderAssist.May(area);
    }

    internal static bool Covers(FactionHQ? hq)
    {
        return Hired != null && hq != null && ReferenceEquals(hq, Hq);
    }

    /// <summary>
    /// The units the commander whose turn it is may use. To look at an opponent, read its <c>factionUnits</c>:
    /// this list leaves out what the mission keeps for itself (<see cref="CommanderMissionUnits"/>).
    /// </summary>
    internal static IReadOnlyList<PersistentID> UnitsOf(FactionHQ hq)
    {
        return Covers(hq) ? Units : CommanderMissionUnits.FreeUnitsOf(hq);
    }

    internal static List<(VehicleDepot Depot, float Distance)> DepotsOf(FactionHQ hq)
    {
        return Covers(hq) ? Depots : CommanderCaptureSpoils.DepotsRef(hq);
    }

    internal static IEnumerable<KeyValuePair<VehicleDefinition, FactionHQ.RuntimeSupply>> VehicleReserveOf(FactionHQ hq)
    {
        return Covers(hq) ? HiredVehicleReserve(Hired!) : hq.VehicleSupply;
    }

    /// <summary>True when the hired commander fields as many vehicles, ships and aircraft as its unit cap (0 is no cap).</summary>
    internal static bool IsAtHiredCap()
    {
        if (Hired == null || Hired.UnitCap <= 0)
        {
            return false;
        }

        int count = 0;
        foreach (PersistentID id in Hired.Units)
        {
            if (id.TryGetUnit(out Unit unit) && !unit.disabled && (unit is GroundVehicle || unit is Ship || unit is Aircraft))
            {
                count++;
            }
        }

        return count >= Hired.UnitCap;
    }

    /// <summary>A base some hired commander runs, whose drives the enemies' pruning must leave alone.</summary>
    internal static bool IsHiredBase(Airbase? airbase)
    {
        return airbase != null && CommanderEconomyService.Instance?.GetHiredCommander(airbase) != null;
    }

    /// <summary>
    /// The hired commander's turn. Its allowance stands in for the treasury and whatever it spends
    /// comes off both afterwards; anything it was refunded goes back the same way.
    /// </summary>
    internal static void Run(FactionHQ hq, Airbase airbase, CommanderEconomyService.HiredCommander hired, FactionHQ opponent, System.Action action)
    {
        if (Active)
        {
            return;
        }

        Hq = hq;
        Base = airbase;
        Collect(hq, airbase, hired);
        Take(hq, hired, opponent, action);
    }

    /// <summary>The assist's turn: every base and depot no hired commander has, and every unit that is not the player's.</summary>
    internal static void RunSide(FactionHQ hq, Airbase seat, CommanderEconomyService.HiredCommander commander, FactionHQ opponent, System.Action action)
    {
        if (Active)
        {
            return;
        }

        // A turn that failed while it was being set up may have left these filled.
        Units.Clear();
        Bases.Clear();
        Depots.Clear();
        Hq = hq;
        foreach (Airbase airbase in hq.GetAirbases())
        {
            if (!IsHiredBase(airbase))
            {
                Bases.Add(airbase);
            }
        }

        List<(VehicleDepot Depot, float Distance)>? all = CommanderCaptureSpoils.DepotsRef(hq);
        for (int i = 0; all != null && i < all.Count; i++)
        {
            if (all[i].Depot != null && !IsAtHiredBase(all[i].Depot.transform.GlobalPosition()))
            {
                Depots.Add(all[i]);
            }
        }

        CommanderAssist.Collect(hq, Units);
        Base = seat;
        WholeSide = true;
        Take(hq, commander, opponent, action);
    }

    /// <summary>The faction this base fights: whoever holds the airbase nearest it.</summary>
    internal static FactionHQ? FindOpponent(FactionHQ hq, GlobalPosition centre)
    {
        FactionHQ? best = null;
        float bestDistance = float.MaxValue;
        foreach (FactionHQ other in FactionRegistry.GetAllHQs())
        {
            if (other == null || other.faction == null || ReferenceEquals(other, hq))
            {
                continue;
            }

            best ??= other;
            foreach (Airbase airbase in other.GetAirbases())
            {
                if (airbase != null && airbase.center != null)
                {
                    float distance = FastMath.Distance(airbase.center.GlobalPosition(), centre);
                    if (distance < bestDistance)
                    {
                        bestDistance = distance;
                        best = other;
                    }
                }
            }
        }

        return best;
    }

    /// <summary>A unit coming into the world during a hired turn is that commander's.</summary>
    internal static void NoteSpawned(Unit unit)
    {
        if (Hired == null)
        {
            // Out of the player's own depots and hangars.
            CommanderAssist.Claim(unit);
        }
        else if (!WholeSide && unit != null && ReferenceEquals(unit.NetworkHQ, Hq))
        {
            Hired.Units.Add(unit.persistentID);
        }
    }

    private static IEnumerable<KeyValuePair<VehicleDefinition, FactionHQ.RuntimeSupply>> HiredVehicleReserve(CommanderEconomyService.HiredCommander hired)
    {
        foreach (KeyValuePair<UnitDefinition, int> entry in hired.Reserve)
        {
            if (entry.Key is VehicleDefinition vehicle && entry.Value > 0)
            {
                yield return new KeyValuePair<VehicleDefinition, FactionHQ.RuntimeSupply>(vehicle, new FactionHQ.RuntimeSupply(entry.Value));
            }
        }
    }

    /// <summary>The turn itself: the allowance stands in for the treasury and is settled afterwards.</summary>
    private static void Take(FactionHQ hq, CommanderEconomyService.HiredCommander hired, FactionHQ opponent, System.Action action)
    {
        Hired = hired;
        float treasury = hq.factionFunds;
        float allowance = Mathf.Clamp(hired.Budget, 0f, Mathf.Max(0f, treasury));
        hq.SetFunds(allowance);
        try
        {
            CommanderNetwork.RunAs(opponent, action);
        }
        finally
        {
            float spent = allowance - hq.factionFunds;
            hired.Budget -= spent;
            hq.SetFunds(treasury - spent);
            Hired = null;
            WholeSide = false;
            Hq = null;
            Base = null;
            Units.Clear();
            Bases.Clear();
            Depots.Clear();
        }
    }

    private static bool IsAtHiredBase(GlobalPosition at)
    {
        foreach (Airbase airbase in Hq!.GetAirbases())
        {
            if (IsHiredBase(airbase) && airbase.center != null && FastMath.InRange(at, airbase.center.GlobalPosition(), BaseRadiusMeters))
            {
                return true;
            }
        }

        return false;
    }

    private static void Collect(FactionHQ hq, Airbase airbase, CommanderEconomyService.HiredCommander hired)
    {
        GlobalPosition centre = airbase.center.GlobalPosition();
        bool land = CommanderGameAccess.IsLandBase(airbase);
        Bases.Add(airbase);
        hired.Units.RemoveWhere(id => !id.TryGetUnit(out Unit unit) || unit == null || unit.disabled || unit.NetworkHQ != hq);
        if (hq.factionUnits != null)
        {
            foreach (PersistentID id in hq.factionUnits)
            {
                if (hired.Units.Contains(id)
                    || (id.TryGetUnit(out Unit unit)
                        && land
                        && unit is Building
                        && !unit.disabled
                        && FastMath.InRange(unit.GlobalPosition(), centre, BaseRadiusMeters)))
                {
                    Units.Add(id);
                }
            }
        }

        // A carrier deck has no buildings or depots: one passing a coast must not upgrade or roll out of yours there.
        List<(VehicleDepot Depot, float Distance)>? all = land ? CommanderCaptureSpoils.DepotsRef(hq) : null;
        for (int i = 0; all != null && i < all.Count; i++)
        {
            VehicleDepot depot = all[i].Depot;
            if (depot != null && FastMath.InRange(depot.transform.GlobalPosition(), centre, BaseRadiusMeters))
            {
                Depots.Add(all[i]);
            }
        }
    }
}
