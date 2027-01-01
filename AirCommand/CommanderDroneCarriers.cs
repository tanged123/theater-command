using System;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// The command view's side of the pack's Drone Orders plugin. A carrier's drones work for the carrier's own task, which
/// that plugin asks for here, so a commander never has to think of them. Three orders in the unit bar are there for one
/// who wants to: send the drones somewhere, keep them close, call them back aboard.
/// </summary>
internal static class CommanderDroneCarriers
{
    internal const string SendOrder = "Send";
    internal const string KeepOrder = "Keep";
    internal const string RecallOrder = "Recall";

    private static Func<Aircraft, bool>? hasDrones;
    private static Func<Aircraft, Aircraft>? leaderOf;
    private static Func<Aircraft, string>? current;
    private static Action<Aircraft, GlobalPosition, Unit?>? send;
    private static Action<Aircraft>? keep;
    private static Action<Aircraft>? recall;
    private static Action<Aircraft>? release;
    private static Aircraft? sending;

    /// <summary>True while SEND DRONES waits for the click that says where.</summary>
    internal static bool AwaitingPlace
    {
        get
        {
            if (sending is not null && !CanTell(sending))
            {
                sending = null;
            }

            return sending is not null;
        }
    }

    /// <summary>Finds the plugin's orders and tells it whose task is what. Without the plugin nothing here does anything.</summary>
    internal static void Connect(Type? orders)
    {
        FieldInfo? running = orders?.GetField("Running");
        FieldInfo? taskOf = orders?.GetField("TaskOf");
        Type[] one = { typeof(Aircraft) };
        send = CommanderPackRules.Bind<Action<Aircraft, GlobalPosition, Unit?>>(orders, "Send", new[] { typeof(Aircraft), typeof(GlobalPosition), typeof(Unit) });
        keep = CommanderPackRules.Bind<Action<Aircraft>>(orders, "Keep", one);
        recall = CommanderPackRules.Bind<Action<Aircraft>>(orders, "Recall", one);
        release = CommanderPackRules.Bind<Action<Aircraft>>(orders, "Release", one);
        current = CommanderPackRules.Bind<Func<Aircraft, string>>(orders, "Current", one);
        leaderOf = CommanderPackRules.Bind<Func<Aircraft, Aircraft>>(orders, "LeaderOf", one);
        hasDrones = CommanderPackRules.Bind<Func<Aircraft, bool>>(orders, "HasDrones", one);
        if (running?.FieldType == typeof(Func<bool>) && taskOf?.FieldType == typeof(Func<Aircraft, (int, GlobalPosition, Unit)?>))
        {
            running.SetValue(null, new Func<bool>(() => CommanderFeatureGate.AdvancedFeaturesEnabled));
            taskOf.SetValue(null, new Func<Aircraft, (int, GlobalPosition, Unit)?>(TaskOf));
            CommanderPlugin.Log.LogInfo("Drones follow the task of their carrier.");
        }
        else if (orders != null)
        {
            CommanderPlugin.Log.LogWarning("Drone Orders changed: drones don't follow the task of their carrier.");
        }
    }

    /// <summary>The unit a click on <paramref name="unit"/> means: a drone takes no orders of its own, its carrier does.</summary>
    internal static Unit? ResolveSelection(Unit? unit)
    {
        if (unit is not Aircraft drone || leaderOf == null)
        {
            return unit;
        }

        Aircraft leader = leaderOf(drone);
        return leader != null && !leader.disabled ? leader : unit;
    }

    /// <summary>Whether the player can tell this aircraft what to do with its drones. The plugin only listens on the host.</summary>
    internal static bool CanTell(Aircraft? carrier)
    {
        return hasDrones != null
            && send != null
            && carrier != null
            && !carrier.disabled
            && carrier.Player == null
            && !CommanderNetwork.IsGuest
            && CommanderFeatureGate.AdvancedFeaturesEnabled
            && CommanderGameAccess.IsFriendlyUnit(carrier, CommanderGameAccess.GetLocalHq())
            && hasDrones(carrier);
    }

    internal static bool IsArmedFor(Aircraft carrier)
    {
        return AwaitingPlace && sending == carrier;
    }

    /// <summary>The order the drones are under, or an empty text while they work for the carrier's task.</summary>
    internal static string Current(Aircraft carrier)
    {
        return current?.Invoke(carrier) ?? string.Empty;
    }

    internal static void Cancel()
    {
        sending = null;
    }

    internal static void ToggleSend(Aircraft carrier)
    {
        bool stop = IsArmedFor(carrier);
        Cancel();
        if (!stop && !Released(carrier, SendOrder))
        {
            sending = carrier;
        }
    }

    internal static void ToggleKeep(Aircraft carrier)
    {
        Cancel();
        if (!Released(carrier, KeepOrder))
        {
            keep?.Invoke(carrier);
            CommandFeed.Raise(CommandFeed.OrderDronesKeep, carrier);
        }
    }

    internal static void ToggleRecall(Aircraft carrier)
    {
        Cancel();
        if (!Released(carrier, RecallOrder))
        {
            recall?.Invoke(carrier);
            CommandFeed.Raise(CommandFeed.OrderDronesRecall, carrier);
        }
    }

    /// <summary>The click after SEND DRONES: an enemy under or near it is the target, and any other spot a place to search.</summary>
    internal static void Pick(Vector2 mousePosition, bool overMap)
    {
        if (!AwaitingPlace || sending is not { } carrier)
        {
            return;
        }

        Unit? target = CommanderGroupControl.HostileAt(mousePosition, overMap, out GlobalPosition? point);
        GlobalPosition? place = target != null ? target.GlobalPosition() : point;
        if (place is not { } spot)
        {
            CommanderNotice.Fail("Click the ground or an enemy.");
            return;
        }

        Cancel();
        send?.Invoke(carrier, spot, target);
        CommanderOrderPing.Show(spot, attack: true);
        CommandFeed.Raise(CommandFeed.OrderDronesSend, carrier);
    }

    /// <summary>A second click on the order that is on ends it.</summary>
    private static bool Released(Aircraft carrier, string order)
    {
        if (Current(carrier) != order)
        {
            return false;
        }

        release?.Invoke(carrier);
        return true;
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Called from inside another plugin; without an answer its drones decide for themselves.")]
    private static (int Task, GlobalPosition Place, Unit Target)? TaskOf(Aircraft aircraft)
    {
        try
        {
            return aircraft == null || aircraft.disabled || aircraft.Player != null
                ? null
                : CommanderAirCommandService.Instance?.DroneTaskOf(aircraft) ?? (0, aircraft.GlobalPosition(), null!);
        }
        catch (Exception)
        {
            return null;
        }
    }
}
