using System;
using System.Collections.Generic;

namespace GroundControlRts;

/// <summary>
/// Where the trees stand, on a grid of 8 m cells. The game only draws its trees: they have no
/// collider, so no ray or overlap test finds one. Kept free of Unity types so it can be run and
/// checked outside the game; <see cref="CommanderLandingGround"/> fills it from the map.
/// </summary>
internal sealed class CommanderTreeMap
{
    private const float CellMeters = 8f;

    private readonly HashSet<long> cells = new();

    internal int CellCount => cells.Count;

    internal void Add(float x, float z)
    {
        cells.Add(Key(Cell(x), Cell(z)));
    }

    /// <summary>True when a cell with a tree in it reaches into the circle.</summary>
    internal bool HasTreeWithin(float x, float z, float radius)
    {
        int lastX = Cell(x + radius);
        int lastZ = Cell(z + radius);
        for (int cx = Cell(x - radius); cx <= lastX; cx++)
        {
            for (int cz = Cell(z - radius); cz <= lastZ; cz++)
            {
                if (cells.Contains(Key(cx, cz)) && SquareDistanceToCell(x, z, cx, cz) <= radius * radius)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static float SquareDistanceToCell(float x, float z, int cx, int cz)
    {
        float dx = Math.Max(0f, Math.Max((cx * CellMeters) - x, x - ((cx + 1) * CellMeters)));
        float dz = Math.Max(0f, Math.Max((cz * CellMeters) - z, z - ((cz + 1) * CellMeters)));
        return (dx * dx) + (dz * dz);
    }

    private static int Cell(float meters)
    {
        return (int)Math.Floor(meters / CellMeters);
    }

    private static long Key(int cx, int cz)
    {
        return ((long)cx << 32) | (uint)cz;
    }
}
