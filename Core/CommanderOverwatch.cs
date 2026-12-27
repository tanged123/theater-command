using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace GroundControlRts;

/// <summary>
/// The call signs Overwatch gives to the player's own side, so that the name in a list or an alert is the one
/// its radio speaks and its labels show.
/// </summary>
/// <remarks>
/// Overwatch keeps its names to itself and never renames a unit, so nothing has to be stopped, only asked for.
/// It is read by reflection and not required. It names nobody on the enemy's side: a contact is a track number
/// to it, which says less than the type and call sign shown here.
/// </remarks>
internal static class CommanderOverwatch
{
    /// <summary>Names by persistent ID. Overwatch forgets a unit when it dies, and the kill feed comes after that.</summary>
    private static readonly Dictionary<uint, string> Known = new();

    private static bool looked;
    private static Func<Unit, string?>? callSignOf;
    private static object? registry;
    private static FieldInfo? isActive;

    internal static void Reset()
    {
        Known.Clear();
    }

    /// <summary>
    /// The name Overwatch has for a unit of the player's side. Null when Overwatch doesn't name it, and empty for an
    /// aircraft that will get its name in a moment, so that it isn't shown under another one until then.
    /// </summary>
    internal static string? GetCallSign(Unit unit)
    {
        Look();
        if (callSignOf == null || !ReferenceEquals(unit.NetworkHQ, CommanderGameAccess.GetLocalHq()))
        {
            return null;
        }

        uint id = unit.persistentID.Id;
        string? name = callSignOf(unit);
        if (!string.IsNullOrEmpty(name))
        {
            Known[id] = name!;
            return name;
        }

        if (Known.TryGetValue(id, out string known))
        {
            return known;
        }

        return unit is Aircraft { disabled: false } && isActive!.GetValue(registry) is true ? string.Empty : null;
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Another mod's insides may change; this mod's own call signs are then used.")]
    private static void Look()
    {
        if (looked)
        {
            return;
        }

        looked = true;
        Assembly? mod = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(assembly => assembly.GetName().Name == "Overwatch");
        if (mod == null)
        {
            return;
        }

        try
        {
            Type tactical = mod.GetType("Overwatch.Game.FriendlyTacticalRegistry", throwOnError: true);
            registry = AccessTools.DeclaredField(tactical, "Current").GetValue(null);
            isActive = AccessTools.DeclaredField(tactical, "Active");
            MethodInfo callSign = AccessTools.DeclaredMethod(mod.GetType("Overwatch.Game.SelectedFriendly", throwOnError: true), "Callsign");
            if (isActive != null && registry != null)
            {
                callSignOf = (Func<Unit, string?>)Delegate.CreateDelegate(typeof(Func<Unit, string?>), callSign);
                CommanderPlugin.Log.LogInfo("Your side's call signs come from Overwatch.");
            }
        }
        catch (Exception exception)
        {
            CommanderPlugin.Log.LogWarning($"Overwatch's call signs can't be read, so this mod uses its own: {exception.Message}");
        }
    }
}
