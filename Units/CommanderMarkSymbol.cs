using System;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using HarmonyLib;
using NuclearOption.UIStyleSystem;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// The symbol and colours of a unit's mark over the world: the same as on the maps, so that a unit looks alike in both.
/// </summary>
/// <remarks>
/// The pack's Vanilla Markers has a version of each map symbol with a dark edge, which stands out on bright ground. It is
/// asked for by name; without that plugin the plain map symbol is used.
/// </remarks>
internal static class CommanderMarkSymbol
{
    private static bool looked;
    private static Func<Sprite, Sprite>? withDarkEdge;

    /// <summary>The unit's symbol, or null for one that keeps the game's frame: missiles, depots and buildings without a map symbol.</summary>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Another mod's code; whatever it throws is logged once and the plain symbols are used from then on.")]
    internal static Sprite? Of(Unit unit)
    {
        Sprite? symbol = unit is Missile || unit.definition == null ? null : unit.definition.mapIcon;
        if (symbol == null)
        {
            return null;
        }

        if (!looked)
        {
            looked = true;
            Find();
        }

        if (withDarkEdge == null)
        {
            return symbol;
        }

        try
        {
            return withDarkEdge(symbol);
        }
        catch (Exception error)
        {
            CommanderPlugin.Log.LogWarning($"Unit marks: the symbols with a dark edge failed, so the plain ones are used. {error}");
            withDarkEdge = null;
            return symbol;
        }
    }

    /// <summary>The colour the unit has on the map.</summary>
    internal static Color ColorOf(Unit unit, bool friendly, bool selected)
    {
        Faction? faction = friendly ? null : CommanderGameAccess.GetMultiFactionEnemy(unit);
        if (faction != null)
        {
            return selected ? faction.selectedColor : faction.color;
        }

        ColorTheme theme = ThemeManager.Active.ColorTheme;
        return friendly
            ? selected ? theme.MapIconFriendlySelected : theme.MapIconFriendly
            : selected ? theme.MapIconHostileSelected : theme.MapIconHostile;
    }

    private static void Find()
    {
        MethodInfo? method = AccessTools.TypeByName("VanillaMarkers.MapIcons")
            ?.GetMethod("WithDarkEdge", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(Sprite) }, null);
        if (method != null && method.ReturnType == typeof(Sprite))
        {
            withDarkEdge = (Func<Sprite, Sprite>)method.CreateDelegate(typeof(Func<Sprite, Sprite>));
        }

        CommanderPlugin.Log.LogInfo(withDarkEdge != null
            ? "Unit marks: map symbols with a dark edge are used in the command view."
            : "Unit marks: this Vanilla Markers has no symbols with a dark edge; the plain map symbols are used.");
    }
}
