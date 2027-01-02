using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// Writes the first seconds of a computer-flown FQ-102 Hydra's flight to the log.
/// </summary>
/// <remarks>
/// On one field two drones left their hangar over flat, empty ground and stood still 400 m further on. Nothing in
/// the log said whether they had flown, how high, or when the sled let go. One line for each launch answers that.
/// </remarks>
internal static class CommanderSledTrace
{
    /// <summary>The sled fires up to 17.5 s after the spawn and burns for 6 s. The rest shows what the pilot does with it.</summary>
    private const float TraceSeconds = 45f;

    private const float SampleSeconds = 1.5f;

    /// <summary>Enough for several fields, and not a line for every drone of a long match.</summary>
    private const int LinesPerMatch = 12;

    private static readonly List<Trace> Running = new();
    private static int started;

    /// <summary>Forgets every drone when a match ends.</summary>
    internal static void Reset()
    {
        Running.Clear();
        started = 0;
    }

    /// <summary>Starts to follow a drone that has just joined its side. Other aircraft are left alone.</summary>
    internal static void Begin(Unit unit)
    {
        if (started >= LinesPerMatch
            || unit is not Aircraft aircraft
            || aircraft.Player != null
            || !CommanderSledLane.UsesSled(aircraft.definition))
        {
            return;
        }

        started++;
        Running.Add(new Trace(aircraft));
    }

    /// <summary>Notes where each drone is, and writes its line when it is gone or its time is up.</summary>
    internal static void Tick()
    {
        for (int i = Running.Count - 1; i >= 0; i--)
        {
            if (!Running[i].Continue())
            {
                Running.RemoveAt(i);
            }
        }
    }

    private sealed class Trace
    {
        private readonly Aircraft aircraft;
        private readonly string label;
        private readonly GlobalPosition start;
        private readonly float startedAt;
        private readonly StringBuilder samples = new();
        private float nextAt;

        /// <summary>
        /// Initializes a new instance of the <see cref="Trace"/> class.
        /// </summary>
        internal Trace(Aircraft aircraft)
        {
            this.aircraft = aircraft;
            label = CommanderGameAccess.GetUnitLabel(aircraft);
            start = aircraft.GlobalPosition();
            startedAt = Time.time;
        }

        /// <summary>Takes a sample when one is due. False once the line is written.</summary>
        internal bool Continue()
        {
            float age = Time.time - startedAt;
            bool gone = aircraft == null || aircraft.disabled;
            if (gone || age > TraceSeconds)
            {
                CommanderPlugin.Log.LogInfo(
                    $"Launch of {label}, as seconds: metres away, metres up, m/s, nose up, throttle, S = on its sled, F = far from the camera, so flown as one body.{samples}"
                        + (gone ? $" Gone after {age:0} s." : string.Empty));
                return false;
            }

            if (Time.time >= nextAt)
            {
                nextAt = Time.time + SampleSeconds;
                Transform body = aircraft!.transform;
                float nose = Mathf.Asin(Mathf.Clamp(body.forward.y, -1f, 1f)) * Mathf.Rad2Deg;
                samples.Append(
                    $" {age:0.#}: {FastMath.Distance(start, aircraft.GlobalPosition()):0}, {aircraft.radarAlt:0}, {aircraft.speed:0}, "
                        + $"{nose:0}, {aircraft.GetInputs().throttle:0.#}{(CommanderPackRules.IsOnLaunchSled(aircraft) ? " S" : string.Empty)}"
                        + $"{(aircraft.simplePhysics ? " F" : string.Empty)};");
            }

            return true;
        }
    }
}
