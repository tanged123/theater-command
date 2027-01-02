using System;

namespace GroundControlRts;

/// <summary>
/// What a group of ground units looks like on the large maps: one shape per type of vehicle, side by side, each
/// with its number. Only the arithmetic, in pixels of the map; <see cref="CommanderMapBlocks"/> draws it.
/// </summary>
internal static class CommanderBlockRow
{
    /// <summary>How many shapes there are, in the order in which they stand: tank, light vehicle, AA gun, SAM, radar, artillery, command, supply, infantry.</summary>
    internal const int Shapes = 9;

    /// <summary>The unit has no shape and keeps the game's own mark.</summary>
    internal const int NoShape = -1;

    /// <summary>The width of a shape's picture. The shape itself fills about half of it.</summary>
    internal const float PicturePixels = 22f;

    /// <summary>The room a shape takes in its row, without its number.</summary>
    internal const float ShapePixels = 16f;

    /// <summary>The height of the area of one row.</summary>
    internal const float GroundPixels = 26f;

    private const int LightVehicle = 1;
    private const int Infantry = 8;
    private const int PerRow = 4;
    private const float RowPixels = 24f;
    private const float SidePixels = 3f;
    private const string SymbolPrefix = "mapSymbol_";
    private const string InfantryPrefix = SymbolPrefix + "infantry";

    /// <summary>The shape for the name of a unit's map symbol.</summary>
    /// <param name="symbol">The name of the picture, "mapSymbol_tank" for example.</param>
    /// <param name="vehicle">Whether the unit is a vehicle, which has a shape in any case.</param>
    internal static int ShapeOf(string? symbol, bool vehicle)
    {
        if (symbol == null || !symbol.StartsWith(SymbolPrefix, StringComparison.Ordinal))
        {
            return vehicle ? LightVehicle : NoShape;
        }

        // One shape for every kind of squad: "mapSymbol_infantry_at" and the like.
        if (symbol.StartsWith(InfantryPrefix, StringComparison.Ordinal))
        {
            return Infantry;
        }

        return symbol.Substring(SymbolPrefix.Length) switch
        {
            "tank" or "heavy_tank" or "tank_destroyer" => 0,
            "aa_gun" or "aa_gun_fixed" or "laser" => 2,
            "sam_ir" or "sam_radar" or "sam_fixed" => 3,
            "radar" or "radar_fixed" or "jammer" => 4,
            "artillery" or "rocket_artillery" or "ballistic_missile" or "cruise_missile" or "mortar" or "gun" or "railgun" or "super_gun" => 5,
            "command" => 6,
            "supply" or "ammo" or "fuel" or "engineer" or "searchlight" or "ammo_crate" or "fuel_crate" or "naval_crate" => 7,
            _ => LightVehicle,
        };
    }

    /// <summary>The size of the area of a group.</summary>
    /// <param name="counts">The number of units of each shape.</param>
    /// <param name="width">Its width in pixels.</param>
    /// <param name="height">Its height in pixels.</param>
    internal static void Measure(int[] counts, out float width, out float height)
    {
        int shown = 0;
        for (int i = 0; i < counts.Length; i++)
        {
            shown += counts[i] > 0 ? 1 : 0;
        }

        width = 2f * SidePixels;
        for (int column = 0; column < Math.Min(shown, PerRow); column++)
        {
            width += ColumnWidth(counts, column);
        }

        height = GroundPixels + (RowPixels * (Math.Max(0, shown - 1) / PerRow));
    }

    /// <summary>Where the left edge of one shape's place and its middle line are, from the middle of the group.</summary>
    /// <param name="counts">The number of units of each shape.</param>
    /// <param name="index">The shape's place among those shown, from 0.</param>
    /// <param name="left">The left edge, to the right of the middle when positive.</param>
    /// <param name="middle">The middle line, above the middle when positive.</param>
    internal static void Place(int[] counts, int index, out float left, out float middle)
    {
        Measure(counts, out float width, out float height);
        left = SidePixels - (width * 0.5f);
        for (int column = 0; column < index % PerRow; column++)
        {
            left += ColumnWidth(counts, column);
        }

        middle = ((height - GroundPixels) * 0.5f) - (index / PerRow * RowPixels);
    }

    /// <summary>Checks the table and the sizes once at the start of the game.</summary>
    internal static void SelfCheck()
    {
        int[] mixed = { 5, 0, 2, 0, 0, 0, 0, 1, 0 };
        Measure(mixed, out float width, out float height);
        Place(mixed, 1, out float left, out _);
        int[] all = { 1, 1, 1, 1, 1, 1, 1, 1, 1 };
        Measure(all, out _, out float tall);
        Place(all, 8, out _, out float lowest);
        if (width != 72f || tall != GroundPixels + (2f * RowPixels) || lowest != -RowPixels
            || ShapeOf("mapSymbol_infantry_at", vehicle: true) != Infantry
            || height != GroundPixels || left != -8f
            || ShapeOf("mapSymbol_heavy_tank", vehicle: true) != 0
            || ShapeOf("anything", vehicle: true) != LightVehicle
            || ShapeOf("anything", vehicle: false) != NoShape)
        {
            CommanderPlugin.Log.LogError("Self-check: the shapes of a group on the map are not laid out as they should be.");
        }
    }

    /// <summary>All rows share their columns, so a column is as wide as the wider number in it.</summary>
    private static float ColumnWidth(int[] counts, int column)
    {
        float widest = 0f;
        int index = 0;
        for (int i = 0; i < counts.Length; i++)
        {
            if (counts[i] == 0)
            {
                continue;
            }

            if (index % PerRow == column)
            {
                widest = Math.Max(widest, NumberWidth(counts[i]));
            }

            index++;
        }

        return ShapePixels + widest;
    }

    private static float NumberWidth(int count)
    {
        return count < 2 ? 0f : count < 10 ? 9f : count < 100 ? 15f : 21f;
    }
}
