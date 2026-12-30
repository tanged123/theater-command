using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// The mod's own symbols: one per kind of building and one per research item, in the style of the pack's
/// map symbols. They ship inside the DLL (UI/Symbols) as white shapes on nothing; the caller tints them.
/// </summary>
internal static class CommanderSymbols
{
    private const string Folder = "TheaterCommand.Symbols.";
    private const string PlainBuilding = "building";

    /// <summary>The first word a building's key contains decides its symbol, so the order matters.</summary>
    private static readonly (string Word, string Symbol)[] BuildingWords =
    {
        ("ammo", "ammo_bunker"),
        ("munition", "ammo_bunker"),
        ("enrichment", "power_plant"),
        ("power", "power_plant"),
        ("reactor", "power_plant"),
        ("factory", "factory"),
        ("storagetank", "fuel_depot"),
        ("fuel", "fuel_depot"),
        ("gas", "gas_terminal"),
        ("radar", "radar_station"),
        ("controltower", "tower"),
        ("guardtower", "tower"),
        ("tower", "tower"),
        ("hangar", "hangar"),
        ("shelter", "hangar"),
        ("revetment", "hangar"),
        ("helipad", "airbase"),
        ("airbase", "airbase"),
        ("runway", "airbase"),
        ("depot", "depot"),
        ("warehouse", "depot"),
        ("pillbox", "bunker"),
        ("bunker", "bunker"),
        ("dock", "dock"),
        ("port", "dock"),
        ("command", "command_post"),
        ("lab", "lab"),
        ("mine", "mine"),
    };

    private static readonly Dictionary<string, Texture2D> Loaded = new();
    private static readonly Dictionary<BuildingDefinition, Texture2D?> ByBuilding = new();

    /// <summary>The shapes for vehicles on the command view's map, side by side in the order of <see cref="CommanderBlockRow"/>.</summary>
    internal static Texture2D? Blocks => Programme("Blocks");

    /// <summary>Reads every symbol once, at the start of the game, so that no window stalls when it opens.</summary>
    internal static void LoadAll()
    {
        Assembly assembly = Assembly.GetExecutingAssembly();
        foreach (string name in assembly.GetManifestResourceNames())
        {
            if (name.StartsWith(Folder, StringComparison.Ordinal) && Read(assembly, name) is Texture2D symbol)
            {
                Loaded[name.Substring(Folder.Length)] = symbol;
            }
        }

        CommanderPlugin.Log.LogInfo($"{Loaded.Count} symbols are loaded.");
    }

    /// <summary>The symbol of a research item, or null when it has none.</summary>
    internal static Texture2D? Research(CommanderTech tech)
    {
        return Loaded.TryGetValue("Research." + tech, out Texture2D symbol) ? symbol : null;
    }

    /// <summary>The symbol of something the Build window offers, or null for a structure, whose definition decides.</summary>
    internal static Texture2D? Kind(CommanderBuildKind kind)
    {
        return kind switch
        {
            CommanderBuildKind.Mine => Named("mine"),
            CommanderBuildKind.Factory => Named("factory"),
            CommanderBuildKind.NavalDock => Named("dock"),
            CommanderBuildKind.FuelExchange => Named("fuel_depot"),
            CommanderBuildKind.GasTerminal => Named("gas_terminal"),
            CommanderBuildKind.ResearchLab => Named("lab"),
            CommanderBuildKind.SupplyDepot => Named("supply_depot"),
            CommanderBuildKind.LaunchSite => Named("launch_site"),
            _ => null,
        };
    }

    /// <summary>The symbol of a programme of the tech tree, which names one of either set.</summary>
    internal static Texture2D? Programme(string symbol)
    {
        return Loaded.TryGetValue(symbol, out Texture2D found) ? found : null;
    }

    internal static Texture2D? Building(BuildingDefinition definition)
    {
        if (!ByBuilding.TryGetValue(definition, out Texture2D? symbol))
        {
            symbol = Named(SymbolOf(definition.jsonKey));
            ByBuilding[definition] = symbol;
        }

        return symbol;
    }

    private static string SymbolOf(string? key)
    {
        foreach ((string word, string symbol) in BuildingWords)
        {
            if (key != null && key.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return symbol;
            }
        }

        return PlainBuilding;
    }

    private static Texture2D? Named(string name)
    {
        return Loaded.TryGetValue("Building." + name, out Texture2D symbol) ? symbol : null;
    }

    private static Texture2D? Read(Assembly assembly, string name)
    {
        using Stream? data = assembly.GetManifestResourceStream(name);
        if (data == null)
        {
            return null;
        }

        using MemoryStream copy = new();
        data.CopyTo(copy);

        // Smaller copies of itself keep the shape clean at the size of a list row.
        Texture2D symbol = new(2, 2, TextureFormat.RGBA32, mipChain: true)
        {
            name = name,
            hideFlags = HideFlags.HideAndDontSave,
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Trilinear,
        };
        if (ImageConversion.LoadImage(symbol, copy.ToArray(), markNonReadable: true))
        {
            return symbol;
        }

        CommanderPlugin.Log.LogWarning($"The symbol {name} could not be read.");
        UnityEngine.Object.Destroy(symbol);
        return null;
    }
}
