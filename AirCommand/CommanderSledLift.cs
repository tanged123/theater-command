using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// Lifts the nose of a computer-flown FQ-102 Hydra that its rocket sled only pushes along the ground.
/// </summary>
/// <remarks>
/// The sled turns the nose up with a torque of at most 16 kNm. A drone that lies flat on the sled needs about
/// 40 kNm before its nose leaves the ground, so without some lift it slides on its belly until it stops. Two
/// launches in a row did that at a field far from the camera. The push here acts at the nose, on the way out
/// of the hangar and never inside it, and ends as soon as the nose is up or the drone is off the ground.
/// </remarks>
internal static class CommanderSledLift
{
    /// <summary>Clear of the longest hangar's doors, measured from where the drone appeared.</summary>
    private const float StartMeters = 25f;

    /// <summary>Faster than any carrier sails, so a drone still waiting on a moving deck is left alone.</summary>
    private const float StartSpeed = 20f;

    /// <summary>Above this the drone flies and the sled can hold its nose by itself.</summary>
    private const float FlyingMeters = 3f;

    /// <summary>The push is gone at this angle. The sled itself aims for 15 degrees.</summary>
    private const float TargetDegrees = 14f;

    /// <summary>Share of the drone's weight for each degree that is missing.</summary>
    private const float PushPerDegree = 0.1f;

    /// <summary>Most of the drone's weight that is pushed with. About 0.45 is needed to lift the nose at all.</summary>
    private const float MostPush = 0.8f;

    /// <summary>Takes this share of the weight off the push for each degree a second the nose already rises.</summary>
    private const float PushPerDegreeASecond = 0.02f;

    /// <summary>How far ahead of the drone's middle its nose is.</summary>
    private const float NoseMeters = 3.1f;

    /// <summary>The sled fires at most 17.5 s after the drone appears and burns for 6 s.</summary>
    private const float WatchSeconds = 40f;

    private static readonly List<Launch> Launches = new();
    private static bool logged;

    /// <summary>Forgets every drone when a match ends.</summary>
    internal static void Reset()
    {
        Launches.Clear();
        logged = false;
    }

    /// <summary>Watches a drone that has just joined its side. Other aircraft are left alone.</summary>
    internal static void Begin(Unit unit)
    {
        if (unit is Aircraft aircraft && aircraft.Player == null && CommanderSledLane.UsesSled(aircraft.definition))
        {
            Launches.Add(new Launch(aircraft, aircraft.GlobalPosition(), Time.time + WatchSeconds));
        }
    }

    /// <summary>Pushes where it is needed. Called once each physics step.</summary>
    internal static void FixedTick()
    {
        for (int i = Launches.Count - 1; i >= 0; i--)
        {
            Launch launch = Launches[i];
            Aircraft aircraft = launch.Aircraft;
            if (aircraft == null || aircraft.disabled || Time.time > launch.Until)
            {
                Launches.RemoveAt(i);
                continue;
            }

            if (aircraft.rb != null
                && aircraft.LocalSim
                && aircraft.speed > StartSpeed
                && aircraft.radarAlt < FlyingMeters
                && FastMath.OutOfRange(launch.Start, aircraft.GlobalPosition(), StartMeters)
                && CommanderPackRules.IsOnLaunchSled(aircraft))
            {
                Push(aircraft);
            }
        }
    }

    /// <summary>How hard to push, as a share of the drone's weight.</summary>
    /// <param name="noseDegrees">How far the nose points up.</param>
    /// <param name="risingDegreesASecond">How fast it is rising.</param>
    internal static float PushShare(float noseDegrees, float risingDegreesASecond)
    {
        float wanted = ((TargetDegrees - noseDegrees) * PushPerDegree) - (risingDegreesASecond * PushPerDegreeASecond);
        return Mathf.Clamp(wanted, 0f, MostPush);
    }

    private static void Push(Aircraft aircraft)
    {
        Transform body = aircraft.transform;
        float nose = Mathf.Asin(Mathf.Clamp(body.forward.y, -1f, 1f)) * Mathf.Rad2Deg;

        // Turning about the right wing by a positive angle lowers the nose.
        float rising = -Vector3.Dot(aircraft.rb.angularVelocity, body.right) * Mathf.Rad2Deg;
        float share = PushShare(nose, rising);
        if (share <= 0f)
        {
            return;
        }

        float weight = aircraft.GetMass() * -Physics.gravity.y;
        aircraft.rb.AddForceAtPosition(Vector3.up * (share * weight), body.position + (body.forward * NoseMeters));
        if (!logged)
        {
            logged = true;
            CommanderPlugin.Log.LogInfo(
                $"{CommanderGameAccess.GetUnitLabel(aircraft)} slides flat on its sled at {aircraft.speed:0} m/s; its nose gets a push. Others are not named.");
        }
    }

    private readonly struct Launch
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="Launch"/> struct.
        /// </summary>
        internal Launch(Aircraft aircraft, GlobalPosition start, float until)
        {
            Aircraft = aircraft;
            Start = start;
            Until = until;
        }

        internal Aircraft Aircraft { get; }

        internal GlobalPosition Start { get; }

        internal float Until { get; }
    }
}
