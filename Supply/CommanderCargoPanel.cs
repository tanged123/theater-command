using System;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using HarmonyLib;
using NuclearOption.SavedMission;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// NOWT's cargo panel, the one from its hangar, opened beside the BUY panel to load a transport.
/// </summary>
/// <remarks>
/// The two mods share no code, because their licences differ. The class <c>NOWT.UI.CargoPicker</c> is found by
/// name, and only .NET, Unity and game types go across. Without NOWT, or after a failure, <see cref="Open"/> says
/// no and the BUY panel shows its own plain list.
/// </remarks>
internal static class CommanderCargoPanel
{
    private static bool looked;
    private static OpenCall? open;
    private static Action<Rect>? move;
    private static Action? close;
    private static Func<bool>? isOpen;
    private static Func<Rect>? covered;

    private delegate bool OpenCall(
        AircraftDefinition aircraft,
        FactionHQ side,
        Airbase? from,
        Loadout start,
        Rect room,
        Func<int, UnitDefinition, string?> refuse,
        Func<UnitDefinition, float> price,
        Action<Loadout> changed,
        Action closed);

    internal static bool IsOpen => Ask(isOpen);

    /// <summary>The part of the screen under the panel, in GUI units; empty while it is closed.</summary>
    internal static Rect Area
    {
        get
        {
            if (!IsOpen)
            {
                return default;
            }

            Rect pixels = Ask(covered);
            float scale = CommanderUiScale.Scale;
            return new Rect(pixels.x / scale, pixels.y / scale, pixels.width / scale, pixels.height / scale);
        }
    }

    /// <summary>Shows the panel in <paramref name="room"/> (GUI units). False when NOWT can't.</summary>
    internal static bool Open(
        AircraftDefinition aircraft,
        FactionHQ side,
        Airbase? from,
        Loadout start,
        Rect room,
        Func<int, UnitDefinition, string?> refuse,
        Func<UnitDefinition, float> price,
        Action<Loadout> changed,
        Action closed)
    {
        Look();
        return open != null && Ask(() => open(aircraft, side, from, start, ToPixels(room), refuse, price, changed, closed));
    }

    internal static void Move(Rect room)
    {
        if (move != null)
        {
            Tell(() => move(ToPixels(room)));
        }
    }

    internal static void Close()
    {
        if (close != null)
        {
            Tell(close);
        }
    }

    private static Rect ToPixels(Rect room)
    {
        float scale = CommanderUiScale.Scale;
        return new Rect(room.x * scale, room.y * scale, room.width * scale, room.height * scale);
    }

    private static void Look()
    {
        if (looked)
        {
            return;
        }

        looked = true;
        Type? picker = CommanderPackRules.FindType("NOWT.UI", "NOWT.UI.CargoPicker");
        if (picker == null)
        {
            CommanderPlugin.Log.LogInfo("Cargo panel: this NOWT has none; the BUY panel shows its own list of loads.");
            return;
        }

        move = Bind<Action<Rect>>(picker, "Move");
        close = Bind<Action>(picker, "Close");
        isOpen = Bind<Func<bool>>(picker, "IsOpen");
        covered = Bind<Func<Rect>>(picker, "Covered");
        open = Bind<OpenCall>(picker, "Open");
        if (move == null || close == null || isOpen == null || covered == null || open == null)
        {
            Drop("NOWT's cargo panel has changed; the BUY panel shows its own list of loads.");
            return;
        }

        CommanderPlugin.Log.LogInfo("Cargo panel: transports are loaded in NOWT's cargo panel.");
    }

    private static T? Bind<T>(Type type, string name)
        where T : Delegate
    {
        MethodInfo? method = AccessTools.DeclaredMethod(type, name);
        return method == null ? null : (T?)Delegate.CreateDelegate(typeof(T), method, throwOnBindFailure: false);
    }

    private static void Drop(string why)
    {
        open = null;
        move = null;
        close = null;
        isOpen = null;
        covered = null;
        CommanderPlugin.Log.LogWarning($"Cargo panel: {why}");
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Code of another mod: whatever it throws, the BUY panel must go on without it.")]
    private static T? Ask<T>(Func<T>? question)
    {
        if (question == null)
        {
            return default;
        }

        try
        {
            return question();
        }
        catch (Exception exception)
        {
            Drop($"NOWT's panel failed and stays closed: {exception}");
            return default;
        }
    }

    private static void Tell(Action action)
    {
        _ = Ask(() =>
        {
            action();
            return true;
        });
    }
}
