using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

/// <summary>"Call an air strike" in the order list: which aircraft would go, and sending it.</summary>
internal sealed partial class CommanderAirCommandService
{
    /// <summary>
    /// The nearest aircraft in the air that has no target of its own and carries something that can hit
    /// <paramref name="target"/>, or null. The selected ones are left out: they have the attack order for that.
    /// </summary>
    internal Aircraft? FindStrikeAircraft(Unit target, IReadOnlyList<Unit> selected, out float distance)
    {
        distance = float.MaxValue;
        Aircraft? best = null;
        FactionHQ? hq = CommanderGameAccess.GetLocalHq();
        if (hq == null)
        {
            return null;
        }

        foreach (PersistentID id in hq.factionUnits)
        {
            if (!UnitRegistry.TryGetUnit(id, out Unit unit)
                || unit is not Aircraft aircraft
                || !IsFreeForStrike(aircraft)
                || Contains(selected, aircraft)
                || !HasRoundsFor(aircraft, target))
            {
                continue;
            }

            float away = CommanderGameAccess.HorizontalDistance(aircraft.transform.position, target.transform.position);
            if (away < distance)
            {
                distance = away;
                best = aircraft;
            }
        }

        return best;
    }

    internal void OrderStrike(Aircraft aircraft, Unit target)
    {
        if (aircraft == null || aircraft.disabled || target == null || target.disabled)
        {
            return;
        }

        SetAircraftOrder(aircraft, target.GlobalPosition(), target, append: false);
        CommanderOrderPing.Show(target.GlobalPosition(), attack: true);
        CommandFeed.Raise(CommandFeed.OrderAttack, aircraft);
    }

    private static bool Contains(IReadOnlyList<Unit> units, Unit unit)
    {
        for (int i = 0; i < units.Count; i++)
        {
            if (ReferenceEquals(units[i], unit))
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasRoundsFor(Aircraft aircraft, Unit target)
    {
        bool armed = false;
        for (int i = 0; i < aircraft.weaponStations.Count && !armed; i++)
        {
            WeaponStation station = aircraft.weaponStations[i];
            armed = station != null && station.Ammo > 0;
        }

        return armed && CommanderMoveService.CanEngage(aircraft, target);
    }

    private bool IsFreeForStrike(Aircraft aircraft)
    {
        return IsTaskableAircraft(aircraft)
            && aircraft.radarAlt > GroundEjectionAltitudeMeters
            && (!missions.TryGetValue(aircraft, out AirMission mission)
                || (!mission.Returning && mission.EscortTarget == null && (mission.ForcedTarget == null || mission.ForcedTarget.disabled)));
    }
}
