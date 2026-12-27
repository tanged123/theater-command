using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// The numbers of an aeroplane's airdrop: how high, how fast, how steep a turn, and when to let go.
/// Plain maths without a scene. Height and drop speed are the game's own from
/// <c>AIPilotTransportState.AirdropCargo</c>.
/// </summary>
internal static class CommanderAirdropProfile
{
    /// <summary>Spacing between loads, so a stack does not leave the aircraft as one lump.</summary>
    internal const float DropIntervalSeconds = 1.5f;

    /// <summary>The game's drop height. The parachutes open a second after the load is out.</summary>
    internal const float DropHeightMeters = 200f;

    /// <summary>From here on the aeroplane holds its heading, wings level, until it is past the zone.</summary>
    internal const float RunInMeters = 2000f;

    /// <summary>The ramp needs its seconds to open, so it starts before the run-in.</summary>
    internal const float OpenDoorsMeters = 4000f;

    /// <summary><c>CargoRamp.autoOpenSpeed</c>, a little below.</summary>
    private const float RampSpeed = 115f;

    /// <summary>How far a load still travels forward after it is let go, in seconds of flight.</summary>
    private const float ThrowSeconds = 1.5f;

    private const float LateReleaseMeters = 300f;

    private const float MaxAlignmentErrorDegrees = 12f;

    /// <summary>What a clean jet loses with the throttle closed; there is no airbrake on a transport.</summary>
    private const float SlowdownMetersPerSecondSquared = 1f;

    private const float DescentSlope = 0.1f;

    private const float MinimumBankDegrees = 20f;

    /// <summary>The bank the game's transport state asks for.</summary>
    private const float MaximumBankDegrees = 60f;

    private const float RunInBankDegrees = 25f;

    internal enum Leg
    {
        /// <summary>On the way to the next travel point or to the zone.</summary>
        Approach,

        /// <summary>Lined up, heading held, loads leaving.</summary>
        RunIn,

        /// <summary>Straight on and away, to come back for another pass.</summary>
        GoAround,
    }

    /// <summary>
    /// The game's drop speed, but no faster than a cargo ramp opens at, unless the aeroplane needs it to fly.
    /// </summary>
    internal static float DropSpeed(float takeoffSpeed)
    {
        return Mathf.Max(Mathf.Min(takeoffSpeed * 1.5f, RampSpeed), takeoffSpeed * 1.25f);
    }

    /// <summary>Distance from the zone at which the aeroplane starts to slow down and descend.</summary>
    internal static float SlowdownDistance(float speed, float dropSpeed, float heightToLose)
    {
        float braking = Mathf.Max(0f, (speed * speed) - (dropSpeed * dropSpeed)) / (2f * SlowdownMetersPerSecondSquared);
        return Mathf.Max(5000f, RunInMeters + 1000f + Mathf.Max(braking, Mathf.Max(0f, heightToLose) / DescentSlope));
    }

    /// <summary>
    /// The height to ask the terrain follower for. It aims at that height a fixed way ahead, so a
    /// transport asked to come down from 3 km at once would dive at 50 degrees.
    /// </summary>
    internal static float HeightTarget(float wanted, float radarAltitude, float speed, float limitG)
    {
        float lookAhead = Mathf.Max(speed, 100f) * 6f * (9f / Mathf.Max(limitG, 1f));
        return Mathf.Max(wanted, radarAltitude - (lookAhead * DescentSlope));
    }

    /// <summary>
    /// The steepest turn it can hold without sinking, with a third of its lift in hand. The game allows
    /// a loaded C-75 the same 60 degrees at 120 m/s as at 250.
    /// </summary>
    internal static float BankLimit(float speed, float landingSpeed, float limitG, bool runIn)
    {
        float ratio = speed / Mathf.Max(landingSpeed, 1f);
        float usable = Mathf.Min(limitG, ratio * ratio) * 0.7f;
        float bank = usable <= 1f ? 0f : Mathf.Acos(1f / usable) * Mathf.Rad2Deg;
        return Mathf.Clamp(bank, MinimumBankDegrees, runIn ? RunInBankDegrees : MaximumBankDegrees);
    }

    /// <summary>How far out a go-around flies before it turns back: room for the turn and a straight run-in.</summary>
    internal static float GoAroundDistance(float speed, float bankDegrees)
    {
        float radius = speed * speed / (9.81f * Mathf.Tan(bankDegrees * Mathf.Deg2Rad));
        return Mathf.Max(5000f, RunInMeters + 1000f + (2f * radius));
    }

    /// <summary>Lined up on the zone and slow enough to drop on it.</summary>
    internal static bool CanStartRunIn(Vector3 velocity, Vector3 toZone, float dropSpeed)
    {
        velocity.y = 0f;
        toZone.y = 0f;
        return velocity.magnitude < Mathf.Max(dropSpeed * 1.35f, RampSpeed * 1.1f) && Vector3.Angle(velocity, toZone) < MaxAlignmentErrorDegrees;
    }

    /// <summary>Metres to the zone along the heading held; negative once it is behind.</summary>
    internal static float DistanceAhead(Vector3 position, Vector3 zone, Vector3 heading)
    {
        Vector3 offset = zone - position;
        offset.y = 0f;
        return Vector3.Dot(offset, heading);
    }

    /// <summary>
    /// True while a load let go now comes down near the zone. The first of several leaves early, so
    /// that the middle one lands on the zone.
    /// </summary>
    internal static bool IsReleaseWindow(float distanceAhead, float speed, int loads)
    {
        float stick = Mathf.Max(loads - 1, 0) * 0.5f * DropIntervalSeconds * speed;
        float thrown = ThrowSeconds * speed;
        return distanceAhead <= thrown + stick && distanceAhead >= thrown - stick - LateReleaseMeters;
    }

    internal static bool IsPastZone(float distanceAhead, float speed, int loads)
    {
        return distanceAhead < 0f && !IsReleaseWindow(distanceAhead, speed, loads);
    }
}
