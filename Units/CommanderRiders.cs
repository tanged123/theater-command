using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// Squads that ride inside a vehicle or an aircraft. The mod NO Infantry keeps such a squad as a unit of the side, but
/// hides its mark and refuses to have it selected until it gets out. So whoever clicks on one means its carrier. Without
/// that mod nobody rides.
/// </summary>
internal static class CommanderRiders
{
    private static readonly Dictionary<UnitDefinition, bool> Squads = new();
    private static readonly object[] Arguments = new object[1];

    private static bool looked;
    private static MethodInfo? isHidden;
    private static Type? squadType;
    private static FieldInfo? carrierId;

    /// <summary>True while a unit is a squad inside something else.</summary>
    /// <param name="unit">The unit to ask about.</param>
    /// <param name="carrier">What it is in, or null when that isn't known.</param>
    internal static bool IsRiding(Unit? unit, out Unit? carrier)
    {
        carrier = null;
        if (unit is not GroundVehicle || !IsSquad(unit.definition))
        {
            return false;
        }

        Look();
        return isHidden != null && Ask(unit, out carrier);
    }

    /// <summary>The unit a click on <paramref name="unit"/> means: for a squad on the road, what it rides in.</summary>
    internal static Unit? ResolveSelection(Unit? unit)
    {
        return IsRiding(unit, out Unit? carrier) && carrier != null ? carrier : unit;
    }

    private static bool IsSquad(UnitDefinition? definition)
    {
        if (definition == null)
        {
            return false;
        }

        if (!Squads.TryGetValue(definition, out bool squad))
        {
            squad = definition.jsonKey?.StartsWith("LEO_INF_", StringComparison.Ordinal) == true;
            Squads[definition] = squad;
        }

        return squad;
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Another mod's insides may change; its squads are then treated like any unit.")]
    private static bool Ask(Unit unit, out Unit? carrier)
    {
        carrier = null;
        try
        {
            Arguments[0] = unit;
            if (isHidden!.Invoke(null, Arguments) is not true)
            {
                return false;
            }

            Component? squad = unit.GetComponent(squadType);
            if (squad != null && carrierId!.GetValue(squad) is uint id and not 0)
            {
                PersistentID key = new() { Id = id };
                carrier = key.TryGetUnit(out Unit found) && found != null && !found.disabled ? found : null;
            }

            return true;
        }
        catch (Exception exception)
        {
            isHidden = null;
            CommanderPlugin.Log.LogWarning($"Could not tell which squads ride in a vehicle: {exception.GetBaseException().Message}");
            return false;
        }
    }

    private static void Look()
    {
        if (looked)
        {
            return;
        }

        looked = true;
        squadType = CommanderPackRules.FindType("NOInfantry", "NOInfantry.Squads.Squad");
        carrierId = squadType == null ? null : AccessTools.Field(squadType, "CarrierId");
        Type? visibility = CommanderPackRules.FindType("NOInfantry", "NOInfantry.Squads.EmbarkedMapVisibility");
        MethodInfo? hidden = visibility == null ? null : AccessTools.Method(visibility, "Hidden", new[] { typeof(Unit) });
        if (carrierId?.FieldType == typeof(uint) && hidden is { IsStatic: true })
        {
            isHidden = hidden;
            CommanderPlugin.Log.LogInfo("A click on a squad inside a vehicle selects the vehicle.");
        }
        else
        {
            CommanderPlugin.Log.LogWarning("NO Infantry changed: a squad inside a vehicle can't be selected.");
        }
    }
}
