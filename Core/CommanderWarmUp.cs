using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace GroundControlRts;

/// <summary>
/// Does the mod's slow first-time work in small pieces before the command view opens: its code is turned into
/// machine code, its letters are drawn, and the loads of every cargo bay are worked out.
/// </summary>
/// <remarks>
/// Without it the first opening does all of that in one frame, which stopped the game for about a third of a second.
/// Nothing depends on it: whatever is not ready yet is made when it is needed, as before.
/// </remarks>
internal sealed class CommanderWarmUp
{
    /// <summary>Milliseconds of a frame in the menu and in a match, and while a mission loads, where nobody sees a stall.</summary>
    private const double QuietSlice = 2d;
    private const double LoadingSlice = 12d;

    private const BindingFlags OwnMethods =
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;

    private readonly Stopwatch clock = new();
    private IEnumerator<bool>? code = Code().GetEnumerator();
    private IEnumerator<bool>? bays;
    private double spent;
    private double longest;
    private int steps;
    private bool baysDone;

    /// <summary>The next match may bring other rules, so its cargo bays are worked out again.</summary>
    internal void NewMatch()
    {
        bays = null;
        baysDone = false;
    }

    /// <summary>One frame's share of the work.</summary>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Preparing early is a convenience; the same work runs again, with its own handling, when it is needed.")]
    internal void Tick(bool inMatch, bool loading)
    {
        if (code == null && (baysDone || !inMatch || Encyclopedia.i == null))
        {
            return;
        }

        clock.Restart();
        try
        {
            double slice = loading ? LoadingSlice : QuietSlice;
            while (clock.Elapsed.TotalMilliseconds < slice && Step(inMatch))
            {
                steps++;
            }
        }
        catch (Exception exception)
        {
            CommanderPlugin.Log.LogWarning($"Preparing the command view stopped early: {exception.Message}");
            code = null;
            baysDone = true;
        }

        double took = clock.Elapsed.TotalMilliseconds;
        spent += took;
        longest = Math.Max(longest, took);
    }

    private static IEnumerable<bool> Code()
    {
        foreach (Type type in Assembly.GetExecutingAssembly().GetTypes())
        {
            // Compiling a method also sets up its class, and one with a static constructor may count on its moment.
            if (type.ContainsGenericParameters
                || (type.TypeInitializer != null && (type.Attributes & TypeAttributes.BeforeFieldInit) == 0))
            {
                continue;
            }

            foreach (MethodInfo method in type.GetMethods(OwnMethods))
            {
                if (Compile(method))
                {
                    yield return true;
                }
            }
        }

        foreach (bool letters in CommanderUiTheme.PrepareLetters())
        {
            yield return letters;
        }
    }

    /// <summary>Asking where a method's machine code is makes the game compile it.</summary>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A method that needs something that isn't installed can't be compiled, and is not used either.")]
    private static bool Compile(MethodInfo method)
    {
        if (method.IsAbstract || method.ContainsGenericParameters)
        {
            return false;
        }

        try
        {
            method.MethodHandle.GetFunctionPointer();
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private bool Step(bool inMatch)
    {
        if (code != null)
        {
            if (code.MoveNext())
            {
                return true;
            }

            code = null;
            Report("its code and letters");
        }

        if (baysDone || !inMatch || Encyclopedia.i == null)
        {
            return false;
        }

        bays ??= CommanderSupplyHeliService.PrepareCargoMounts().GetEnumerator();
        if (bays.MoveNext())
        {
            return true;
        }

        baysDone = true;
        Report("the cargo bays");
        return false;
    }

    private void Report(string what)
    {
        CommanderPlugin.Log.LogInfo($"Command view prepared, {what}: {steps} steps, {spent:0} ms in all, at most {longest:0} ms in one frame.");
        steps = 0;
        spent = 0d;
        longest = 0d;
    }
}
