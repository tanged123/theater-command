using System;
using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// Answers "every ship", "every radar" or "every depot" from the game's own unit list.
/// </summary>
/// <remarks>
/// <c>Object.FindObjectsOfType</c> walks every loaded object, 11 to 17 ms a call with a large mod set,
/// however few it finds. Here a unit's parts are read once when it is first asked about, and again in
/// turn, a few units a frame, for what is fitted later (a radar pod, a gun taken on at a rearm).
/// </remarks>
internal sealed class CommanderSceneIndex : ICommanderTickPersistent, ICommanderResetSession
{
    private const int RereadPerFrame = 2;

    private static readonly Dictionary<Unit, MonoBehaviour[]> Parts = new();
    private static readonly List<MonoBehaviour> ReadScratch = new();
    private static readonly List<Unit> GoneScratch = new();
    private static int nextReread;

    public void TickPersistent()
    {
        // Nobody has asked in this match, so there is nothing to keep fresh.
        if (Parts.Count == 0)
        {
            return;
        }

        List<Unit> units = UnitRegistry.allUnits;
        for (int i = 0; i < RereadPerFrame && units.Count > 0; i++)
        {
            if (nextReread >= units.Count)
            {
                nextReread = 0;
                Prune();
            }

            Unit unit = units[nextReread++];
            if (unit != null)
            {
                Parts[unit] = Read(unit);
            }
        }
    }

    public void ResetSession()
    {
        Parts.Clear();
        nextReread = 0;
    }

    /// <summary>Every living unit of this kind.</summary>
    internal static T[] Units<T>()
        where T : Unit
    {
        List<T> found = new();
        foreach (Unit unit in UnitRegistry.allUnits)
        {
            if (unit is T match && match != null && match.gameObject.activeInHierarchy)
            {
                found.Add(match);
            }
        }

        return found.ToArray();
    }

    /// <summary>Every active part of this kind on a living unit. Only the kinds <see cref="IsKept"/> names.</summary>
    internal static T[] OnUnits<T>()
        where T : MonoBehaviour
    {
        List<T> found = new();
        foreach (Unit unit in UnitRegistry.allUnits)
        {
            if (unit == null)
            {
                continue;
            }

            if (!Parts.TryGetValue(unit, out MonoBehaviour[] parts))
            {
                parts = Read(unit);
                Parts[unit] = parts;
            }

            foreach (MonoBehaviour part in parts)
            {
                if (part is T match && match != null && match.gameObject.activeInHierarchy)
                {
                    found.Add(match);
                }
            }
        }

        return found.ToArray();
    }

    private static bool IsKept(MonoBehaviour part)
    {
        return part is TargetDetector or PowerSupply or Weapon or ShipPropulsion or Rearmer or Factory or VehicleDepot or FireControl or Turret;
    }

    private static MonoBehaviour[] Read(Unit unit)
    {
        unit.GetComponentsInChildren(true, ReadScratch);
        ReadScratch.RemoveAll(part => !IsKept(part));
        MonoBehaviour[] kept = ReadScratch.Count == 0 ? Array.Empty<MonoBehaviour>() : ReadScratch.ToArray();
        ReadScratch.Clear();
        return kept;
    }

    private static void Prune()
    {
        GoneScratch.Clear();
        foreach (Unit unit in Parts.Keys)
        {
            if (unit == null)
            {
                GoneScratch.Add(unit!);
            }
        }

        foreach (Unit unit in GoneScratch)
        {
            Parts.Remove(unit);
        }
    }
}
