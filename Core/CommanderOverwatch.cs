using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Reflection;
using BepInEx.Configuration;
using HarmonyLib;

namespace GroundControlRts;

/// <summary>
/// The call signs Overwatch gives to the player's own side, so that the name in a list or an alert is the one
/// its radio speaks, and its radio itself, which it would otherwise switch off for a commander.
/// </summary>
/// <remarks>
/// <para>
/// Overwatch rests while the player has no aircraft: it names nobody and says nothing. It has a way of running
/// without one, for the host of a shared radio, and <see cref="KeepOnAir"/> takes that way while the command view is
/// open.
/// </para>
/// <para>
/// A unit keeps the first name it is shown under for its whole life. Overwatch lets all vehicles of a formation
/// answer to one name; here the first of them has it, and the next ones are "Hunter 3-2" and "Hunter 3-3".
/// </para>
/// <para>
/// Everything is read by reflection and nothing is required. Nobody on the enemy's side is named: a contact is a
/// track number to Overwatch, which says less than the type shown here.
/// </para>
/// </remarks>
internal static class CommanderOverwatch
{
    /// <summary>Names by persistent ID, kept after a unit dies because the kill feed comes after that.</summary>
    private static readonly Dictionary<uint, string> Known = new();

    /// <summary>Who has a name now. A dead holder gives it up.</summary>
    private static readonly Dictionary<string, Unit> Holders = new(StringComparer.OrdinalIgnoreCase);

    private static bool looked;
    private static bool offAir;
    private static object? registry;
    private static ConfigEntry<bool>? enabled;
    private static Func<uint, string?>? nameOf;
    private static MethodInfo? describe;
    private static MethodInfo? ensureGround;
    private static MethodInfo? tickWithoutAircraft;
    private static FieldInfo? snapshotOf;
    private static MethodInfo? hostOf;

    internal static void Reset()
    {
        Known.Clear();
        Holders.Clear();
    }

    /// <summary>
    /// The name of a unit of the player's side. Null when Overwatch doesn't name it, and empty for an aircraft or a
    /// ship that will get its name in a moment, so that it isn't shown under another one until then.
    /// </summary>
    internal static string? GetCallSign(Unit unit)
    {
        Look();
        FactionHQ? local = CommanderGameAccess.GetLocalHq();
        if (nameOf == null || unit is Missile or Building || local == null || !ReferenceEquals(unit.NetworkHQ, local))
        {
            return null;
        }

        uint id = unit.persistentID.Id;
        if (Known.TryGetValue(id, out string known))
        {
            return known;
        }

        if (id == 0 || unit.disabled || !enabled!.Value)
        {
            return null;
        }

        string? name = Ask(unit, id, local);
        if (string.IsNullOrEmpty(name))
        {
            return unit is Aircraft or Ship && nameOf != null ? string.Empty : null;
        }

        name = Distinct(name!, IsHeld);
        Known[id] = name;
        Holders[name] = unit;
        return name;
    }

    /// <summary>Whether a living unit is shown under this name, so that Overwatch gives it to no other.</summary>
    internal static bool IsHeld(string name)
    {
        return Holders.TryGetValue(name, out Unit holder) && holder != null && !holder.disabled;
    }

    /// <summary>The name itself, or the first free one of its formation: "Hunter 3", "Hunter 3-2", "Hunter 3-3".</summary>
    internal static string Distinct(string name, Func<string, bool> isHeld)
    {
        string result = name;
        for (int i = 2; isHeld(result); i++)
        {
            result = $"{name}-{i}";
        }

        return result;
    }

    internal static void SelfCheck()
    {
        HashSet<string> held = new() { "Hunter 3", "Hunter 3-2" };
        if (Distinct("Hunter 4", held.Contains) != "Hunter 4" || Distinct("Hunter 3", held.Contains) != "Hunter 3-3")
        {
            CommanderPlugin.Log.LogError("Self-check: call signs of a formation are not told apart.");
        }
    }

    /// <summary>Hooks Overwatch's radio, once, when the command view is first opened.</summary>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Another mod's insides may change; its radio then rests as it did.")]
    internal static void KeepOnAir(Harmony harmony)
    {
        Look();
        if (nameOf == null || tickWithoutAircraft != null || offAir)
        {
            return;
        }

        try
        {
            Assembly mod = registry!.GetType().Assembly;
            Type director = mod.GetType("Overwatch.Comms.CommsDirector", throwOnError: true);
            MethodInfo tick = Need(AccessTools.DeclaredMethod(director, "TickSharedHostWithoutAircraft"));
            snapshotOf = Need(AccessTools.DeclaredField(director, "_sharedSnapshot"));
            MethodInfo rest = Need(AccessTools.DeclaredMethod(director, "SuspendForMissingPlayer"));
            MethodInfo holds = Need(AccessTools.DeclaredMethod(mod.GetType("Overwatch.Comms.GroundSupportCoordinator", throwOnError: true), "HoldsGroundName"));
            harmony.Patch(rest, prefix: new HarmonyMethod(typeof(CommanderOverwatch), nameof(RestPrefix)));
            harmony.Patch(holds, postfix: new HarmonyMethod(typeof(CommanderOverwatch), nameof(HoldsPostfix)));
            hostOf = Need(AccessTools.PropertyGetter(mod.GetType("Overwatch.Comms.MultiplayerRadio", throwOnError: true), "Host"));
            harmony.Patch(
                Need(AccessTools.DeclaredMethod(director, "ObserveUncrewedGroundEvents")),
                transpiler: new HarmonyMethod(typeof(CommanderOverwatch), nameof(EventsTranspiler)));
            tickWithoutAircraft = tick;
            CommanderPlugin.Log.LogInfo("Overwatch's radio stays on in the command view.");
        }
        catch (Exception exception)
        {
            offAir = true;
            CommanderPlugin.Log.LogWarning($"Overwatch's radio rests in the command view: {exception.Message}");
        }
    }

    private static T Need<T>(T? found)
        where T : class
    {
        return found ?? throw new MissingMemberException($"Overwatch has no such {typeof(T).Name} any more.");
    }

    /// <summary>
    /// Without an aircraft Overwatch passes on what its pilots see and do only on the host of a shared radio, and asks
    /// that here alone: whoever commands gets it too. The question itself stays as it is, because it also decides
    /// what goes over the network.
    /// </summary>
    private static IEnumerable<CodeInstruction> EventsTranspiler(IEnumerable<CodeInstruction> instructions)
    {
        foreach (CodeInstruction instruction in instructions)
        {
            yield return instruction;
            if (instruction.Calls(hostOf))
            {
                yield return new CodeInstruction(System.Reflection.Emit.OpCodes.Call, AccessTools.Method(typeof(CommanderOverwatch), nameof(OrCommanding)));
            }
        }
    }

    private static bool OrCommanding(bool host)
    {
        return host || CommanderPlugin.Instance?.IsCommanderModeActive == true;
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A failure in another mod must not come back every frame.")]
    private static bool RestPrefix(object __instance)
    {
        if (offAir || CommanderPlugin.Instance == null || !CommanderPlugin.Instance.IsCommanderModeActive)
        {
            return true;
        }

        try
        {
            tickWithoutAircraft!.Invoke(__instance, new[] { snapshotOf!.GetValue(__instance) });
            return false;
        }
        catch (Exception exception)
        {
            offAir = true;
            CommanderPlugin.Log.LogWarning($"Overwatch's radio failed in the command view and rests there from now on: {exception.InnerException ?? exception}");
            return true;
        }
    }

    private static void HoldsPostfix(string name, ref bool __result)
    {
        __result = __result || (name != null && IsHeld(name));
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Another mod's insides may fail; this mod's own call signs are then used.")]
    private static string? Ask(Unit unit, uint id, FactionHQ local)
    {
        try
        {
            string? name = nameOf!(id);
            if (string.IsNullOrEmpty(name) && unit is GroundVehicle)
            {
                // Overwatch names a vehicle only once it moves in company or calls for help.
                name = (string?)ensureGround!.Invoke(registry, new[] { describe!.Invoke(null, new object[] { unit, local }) });
            }

            return name;
        }
        catch (Exception exception)
        {
            nameOf = null;
            CommanderPlugin.Log.LogWarning($"Overwatch's call signs failed, so this mod uses its own: {exception.InnerException ?? exception}");
            return null;
        }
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
            registry = Need(AccessTools.DeclaredField(tactical, "Current").GetValue(null));
            ensureGround = Need(AccessTools.DeclaredMethod(tactical, "EnsureGroundCallsign"));
            describe = Need(AccessTools.DeclaredMethod(mod.GetType("Overwatch.Game.GameAdapter", throwOnError: true), "DescribeLifecycle"));
            object config = Need(AccessTools.DeclaredField(mod.GetType("Overwatch.Plugin", throwOnError: true), "Cfg")?.GetValue(null)
                ?? AccessTools.DeclaredProperty(mod.GetType("Overwatch.Plugin", throwOnError: true), "Cfg")?.GetValue(null));
            enabled = Need(AccessTools.Property(config.GetType(), "Enabled")?.GetValue(config) as ConfigEntry<bool>
                ?? AccessTools.Field(config.GetType(), "Enabled")?.GetValue(config) as ConfigEntry<bool>);
            nameOf = (Func<uint, string?>)Delegate.CreateDelegate(typeof(Func<uint, string?>), registry, Need(AccessTools.DeclaredMethod(tactical, "UnitCallsign")));
            CommanderPlugin.Log.LogInfo("Your side's call signs come from Overwatch.");
        }
        catch (Exception exception)
        {
            nameOf = null;
            CommanderPlugin.Log.LogWarning($"Overwatch's call signs can't be read, so this mod uses its own: {exception.Message}");
        }
    }
}
