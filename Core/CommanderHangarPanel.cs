using System;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// A panel of NOWT's hangar that opens beside one of this mod's windows: what all of them have in common.
/// </summary>
/// <remarks>
/// The two mods share no code, because their licences differ. The panel's class is found by name, and only .NET,
/// Unity and game types go across. Without NOWT, or after a failure, <see cref="Works"/> is false and the window
/// shows its own plain list.
/// </remarks>
internal sealed class CommanderHangarPanel
{
    private readonly string typeName;
    private readonly string title;
    private readonly string use;
    private readonly string instead;
    private Type? type;
    private bool looked;
    private Action<Rect>? move;
    private Action? close;
    private Func<bool>? isOpen;
    private Func<Rect>? covered;

    /// <param name="typeName">Full name of NOWT's class.</param>
    /// <param name="title">What the log calls the panel.</param>
    /// <param name="use">What the log says when the panel is there.</param>
    /// <param name="instead">What the log says is shown without it.</param>
    internal CommanderHangarPanel(string typeName, string title, string use, string instead)
    {
        this.typeName = typeName;
        this.title = title;
        this.use = use;
        this.instead = instead;
    }

    /// <summary>Whether this NOWT has the panel and it has not failed.</summary>
    internal bool Works
    {
        get
        {
            Look();
            return type != null;
        }
    }

    internal bool IsOpen => Ask(isOpen);

    /// <summary>The part of the screen under the panel, in GUI units; empty while it is closed.</summary>
    internal Rect Area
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

    internal static Rect ToPixels(Rect room)
    {
        float scale = CommanderUiScale.Scale;
        return new Rect(room.x * scale, room.y * scale, room.width * scale, room.height * scale);
    }

    internal void Move(Rect room)
    {
        if (move != null)
        {
            Tell(() => move(ToPixels(room)));
        }
    }

    internal void Close()
    {
        if (close != null)
        {
            Tell(close);
        }
    }

    /// <summary>A method of the panel that only this one has, or null when it is missing or takes something else.</summary>
    /// <returns>The method as <typeparamref name="T"/>, or null.</returns>
    internal T? Find<T>(string name)
        where T : Delegate
    {
        if (!Works)
        {
            return null;
        }

        T? method = Bind<T>(name);
        if (method == null)
        {
            Drop($"NOWT's panel has changed ({name}); {instead}");
        }

        return method;
    }

    /// <summary>Calls into the panel. A failure there switches the panel off and answers with the default.</summary>
    /// <returns>The panel's answer.</returns>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Code of another mod: whatever it throws, this mod's window must go on without it.")]
    internal T? Ask<T>(Func<T>? question)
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

    private void Look()
    {
        if (looked)
        {
            return;
        }

        looked = true;
        type = CommanderPackRules.FindType("NOWT.UI", typeName);
        if (type == null)
        {
            CommanderPlugin.Log.LogInfo($"{title}: this NOWT has none; {instead}");
            return;
        }

        move = Bind<Action<Rect>>("Move");
        close = Bind<Action>("Close");
        isOpen = Bind<Func<bool>>("IsOpen");
        covered = Bind<Func<Rect>>("Covered");
        if (move == null || close == null || isOpen == null || covered == null)
        {
            Drop($"NOWT's panel has changed; {instead}");
            return;
        }

        CommanderPlugin.Log.LogInfo($"{title}: {use}");
    }

    private T? Bind<T>(string name)
        where T : Delegate
    {
        MethodInfo? method = AccessTools.DeclaredMethod(type, name);
        return method == null ? null : (T?)Delegate.CreateDelegate(typeof(T), method, throwOnBindFailure: false);
    }

    private void Drop(string why)
    {
        type = null;
        move = null;
        close = null;
        isOpen = null;
        covered = null;
        CommanderPlugin.Log.LogWarning($"{title}: {why}");
    }

    private void Tell(Action action)
    {
        _ = Ask(() =>
        {
            action();
            return true;
        });
    }
}
