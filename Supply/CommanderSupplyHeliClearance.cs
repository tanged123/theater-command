using HarmonyLib;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// Keeps a cargo helicopter off the ground on its way in. The base game's transport state flies a
/// landing profile meant for flat ground, see the two hooks below.
/// </summary>
internal sealed partial class CommanderSupplyHeliService
{
    /// <summary>How far from its LZ a helicopter may land; beyond, a load is no longer where it was wanted.</summary>
    internal const float LandingSearchMeters = 300f;

    /// <summary>
    /// Where <c>AIHeloTakeoffState</c> hands over to combat (radar altitude over 20 m). A refused
    /// handover returns before the state's <c>Hover</c> call, so holding past this leaves nothing
    /// flying the aircraft.
    /// </summary>
    private const float TakeoffStateExitMeters = 20f;

    private const float HoverObstacleClearanceMeters = 20f;
    private const float ClearanceFinalMeters = 40f;
    private const float ClearanceStepMeters = 20f;
    private const float CruiseLookAheadSeconds = 15f;

    /// <summary>About 6 deg across the airframe: at 12 deg a Tarantula unloaded, slid and rolled over.</summary>
    private const float LevelTolerancePerMeter = 0.1f;

    /// <summary>
    /// Extra height over anything static that is not terrain, e.g. wind turbine blades that probes
    /// can miss.
    /// </summary>
    private const float StructureMarginMeters = 30f;
    private const float ScanRadiusMeters = 10f;
    private const int TouchdownSearchesPerPass = 6;
    private const int MaxRejectedTouchdowns = 36;

    private const float LandingSpotCheckSeconds = 3f;

    /// <summary>Closer than this it is on its way down, and a new spot would only make it wander.</summary>
    private const float LandingCommitMeters = 60f;
    private const int MaxFailedLandingSpots = 4;

    /// <summary>A landing starts down only this close to its spot and this slow, and then sinks at
    /// <see cref="LandingSinkSpeed"/>.</summary>
    private const float LandingSteadyMeters = 12f;

    private const float LandingSteadySpeed = 3f;

    /// <summary>Not steady over the spot after this long, it starts down from where it is.</summary>
    private const float LandingSteadyTimeoutSeconds = 15f;

    /// <summary>Metres per second. The base game asks for 4, where its rotors begin to lose their lift
    /// in their own wash (<c>RotorShaft.VRSThreshold</c>): an Ibis hit the ground at 13 on full throttle.</summary>
    private const float LandingSinkSpeed = 2f;

    /// <summary>Blown further off than this, a landing settles over its spot again before it goes on.</summary>
    private const float LandingRestartMeters = 40f;

    /// <summary>Inside this distance of its spot a cargo run steers by <see cref="CalmCargoRunHover"/>.</summary>
    private const float CalmHoverMeters = 60f;

    /// <summary>Metres per second asked for per metre off the spot.</summary>
    private const float CalmHoverPull = 0.2f;

    /// <summary>The share of the base game's tilt per metre per second of speed error.</summary>
    private const float CalmHoverGain = 0.4f;

    /// <summary>What <c>Autopilot.Hover</c> multiplies the square root of the distance with.</summary>
    private const float BaseHoverPull = 1.5f;

    /// <summary>Short of the 200 m from which <c>Autopilot.Hover</c> turns the nose to its destination.</summary>
    private const float CalmHoverMaxOffset = 130f;

    private static readonly AccessTools.FieldRef<Autopilot, GlobalPosition> HoverDestinationPrev =
        AccessTools.FieldRefAccess<Autopilot, GlobalPosition>("destinationPrev");

    /// <summary>
    /// <c>AIHeloTransportState</c> cuts its terrain-following height to 30 % inside 1500 m of the
    /// touchdown and to nothing inside 200 m, a profile for flat ground. A cargo run keeps the full
    /// cruise clearance and holds it over the highest ground in the next 10 s of its track, since
    /// radar altitude alone reacts too late on steep slopes.
    /// </summary>
    internal static void HoldCargoRunCruiseClearance(Autopilot autopilot, GlobalPosition destination, ref float altitudeHold, bool followTerrain)
    {
        if (!followTerrain || !TryGetTransportRun(autopilot, out Aircraft? aircraft, out CargoMission? mission))
        {
            return;
        }

        altitudeHold = Mathf.Max(altitudeHold, aircraft!.definition.aircraftParameters.minimumRadarAlt);
        float lookAhead = Mathf.Max(aircraft.speed * CruiseLookAheadSeconds, 300f);
        float clearTop = GetClearTopY(aircraft, mission!, destination, lookAhead);
        if (clearTop > float.NegativeInfinity)
        {
            float groundBelow = aircraft.GlobalPosition().y - aircraft.radarAlt;
            altitudeHold = Mathf.Max(altitudeHold, clearTop - groundBelow + altitudeHold);
        }
    }

    /// <summary>
    /// Inside 300 m the transport state hovers at the touchdown's own height plus 20 m, straight
    /// through whatever stands between: a ridge, a treeline, a roof. The hover height is raised over
    /// the highest of those, so it still descends normally once the way to the point is clear.
    /// </summary>
    internal static void HoldCargoRunHoverClearance(Autopilot autopilot, GlobalPosition destination, ref float altitudeHold)
    {
        if (!TryGetTransportRun(autopilot, out Aircraft? aircraft, out CargoMission? mission))
        {
            return;
        }

        float clearTop = GetClearTopY(aircraft!, mission!, destination, float.MaxValue);
        if (clearTop > float.NegativeInfinity)
        {
            altitudeHold = Mathf.Max(altitudeHold, clearTop + HoverObstacleClearanceMeters - destination.y);
        }

        HoldLandingSink(aircraft!, mission!, destination, ref altitudeHold);
    }

    /// <summary>
    /// <c>Autopilot.Hover</c> asks for a speed of 1.5 times the square root of the distance, which is
    /// steepest right over the spot, and tilts 0.1 for each metre per second it is off that. An
    /// airframe slow to tilt, like the 60 t Behemoth, always answers too late and swings about the
    /// spot at up to 10 m/s. Here the speed falls off evenly with the distance and the tilt is
    /// weaker. The destination passed on is the one from which the base game's own sum gives that
    /// tilt; its height is left alone. Cargo runs land on fixed ground, so the base game's term for a
    /// moving destination is kept at zero.
    /// </summary>
    internal static void CalmCargoRunHover(Autopilot autopilot, ref GlobalPosition destination)
    {
        if (!TryGetTransportRun(autopilot, out Aircraft? aircraft, out CargoMission? mission)
            || mission!.Airdrop
            || mission.RouteTransitActive)
        {
            return;
        }

        Vector3 offset = destination - aircraft!.GlobalPosition();
        offset.y = 0f;
        float distance = offset.magnitude;
        if (distance > CalmHoverMeters)
        {
            return;
        }

        float pull = distance > 0.01f
            ? Mathf.Min(CalmHoverPull * distance, BaseHoverPull * Mathf.Sqrt(distance)) / distance
            : 0f;
        Vector3 velocity = aircraft.rb.velocity;
        Vector3 asked = velocity + (((offset * pull) - velocity) * CalmHoverGain);
        destination = new GlobalPosition(
            destination.x - offset.x + GetHoverOffset(asked.x),
            destination.y,
            destination.z - offset.z + GetHoverOffset(asked.z));
        HoverDestinationPrev(autopilot) = destination;
    }

    /// <summary>
    /// The transport state only unloads, and only counts down to its takeoff, below 2 m of radar
    /// altitude, so a helicopter set on unloading from the hover is run here: one load per
    /// <c>DeployNextAssignedCargo</c> call, as on the ground, then the base game's own takeoff once
    /// the last has cleared (the takeoff guard holds it in the state for 8 s after a release).
    /// </summary>
    internal static void TickHoverUnload(AIHeloTransportState state)
    {
        if (Instance == null
            || Instance.assignedMissions.Count == 0
            || AircraftField?.GetValue(state) is not Aircraft aircraft
            || !Instance.assignedMissions.TryGetValue(aircraft, out CargoMission mission)
            || !mission.HoverUnload
            || !mission.TargetOverrideActive)
        {
            return;
        }

        if (HasDeployableCargo(aircraft) || mission.ReleasedCargoCount > mission.ActivatedCargoCount)
        {
            Instance.DeployNextAssignedCargo(state);
            return;
        }

        if (Time.timeSinceLevelLoad - mission.LastCargoReleasedAt > 9f
            && PilotField?.GetValue(state) is Pilot pilot
            && pilot.AIHeloTakeoffState != null)
        {
            mission.HoverUnload = false;
            LogRotaryFinish(aircraft, mission);
            pilot.SwitchState(pilot.AIHeloTakeoffState);
        }
    }

    internal static bool IsFootprintLevel(GlobalPosition center, float radius)
    {
        return GetFootprintDrop(center, radius) <= Mathf.Max(radius * LevelTolerancePerMeter, 0.75f);
    }

    /// <summary>Metres between the lowest and the highest ground under a circle, or infinity where there is no ground.</summary>
    internal static float GetFootprintDrop(GlobalPosition center, float radius)
    {
        float low = float.MaxValue;
        float high = float.MinValue;
        Vector3 local = center.ToLocalPosition();
        for (int i = 0; i <= 8; i++)
        {
            Vector3 offset = i == 0 ? Vector3.zero : Quaternion.Euler(0f, i * 45f, 0f) * (Vector3.forward * radius);
            Vector3 sample = local + offset;
            sample.y = Datum.LocalSeaY + 5000f;
            if (!Physics.Raycast(sample, Vector3.down, out RaycastHit hit, 10000f, PhysicsLayers.StaticsMask, QueryTriggerInteraction.Ignore))
            {
                return float.PositiveInfinity;
            }

            low = Mathf.Min(low, hit.point.y);
            high = Mathf.Max(high, hit.point.y);
        }

        return high - low;
    }

    /// <summary>
    /// The transport state goes down by asking <c>Autopilot.Hover</c> for a height 100 m under the
    /// ground, from up to 100 m out and still moving. This waits over the spot first, then asks for a
    /// height just below the helicopter, which the autopilot turns into a steady sink.
    /// </summary>
    private static void HoldLandingSink(Aircraft aircraft, CargoMission mission, GlobalPosition destination, ref float altitudeHold)
    {
        if (mission.Airdrop || mission.RouteTransitActive || altitudeHold >= 0f)
        {
            return;
        }

        float distance = CommanderGameAccess.HorizontalDistance(aircraft.transform.position, destination.ToLocalPosition());
        if (distance > LandingRestartMeters)
        {
            mission.LandingSinks = false;
            mission.OverLandingSpotSince = -1f;
        }
        else if (mission.OverLandingSpotSince < 0f)
        {
            mission.OverLandingSpotSince = Time.timeSinceLevelLoad;
        }

        if (!mission.LandingSinks && mission.OverLandingSpotSince >= 0f)
        {
            Vector3 track = aircraft.rb.velocity;
            track.y = 0f;
            mission.LandingSinks = (distance < LandingSteadyMeters && track.magnitude < LandingSteadySpeed)
                || Time.timeSinceLevelLoad - mission.OverLandingSpotSince > LandingSteadyTimeoutSeconds;
        }

        if (!mission.LandingSinks)
        {
            altitudeHold = HoverObstacleClearanceMeters;
            return;
        }

        if (!mission.TouchdownLogged && aircraft.radarAlt < 1.5f)
        {
            mission.TouchdownLogged = true;
            CommanderPlugin.Log.LogInfo(
                $"{CommanderGameAccess.GetUnitLabel(aircraft)} touches down at {-aircraft.rb.velocity.y:0.0} m/s, {distance:0} m from its spot.");
        }

        // Hover adds altitudeHold to this height error, and settles where the sink speed equals the sum.
        float error = Mathf.Max(destination.y - aircraft.GlobalPosition().y, -aircraft.radarAlt);
        altitudeHold = -LandingSinkSpeed - error;
    }

    /// <summary>
    /// Lands the helicopter on the nearest spot to its LZ that <see cref="CommanderLandingGround"/>
    /// finds good, instead of the base game's random points. The spot is looked at again on the way
    /// in, since a vehicle or a wreck may stand on it by then, and changed if it has gone bad. False
    /// when there is none within reach. A player's run then comes home with its load
    /// (<see cref="HasGivenUp"/>); for an AI commander's the base game's search and
    /// <see cref="KeepTouchdownLevel"/> do what they can, since nobody is there to pick another LZ.
    /// </summary>
    private static bool HoldLandingSpot(object destination, Aircraft aircraft, CargoMission mission)
    {
        if (mission.NoLandingSpot || DestinationTouchdownField == null || DestinationSlopeField == null)
        {
            return false;
        }

        if (mission.LandingSpot is GlobalPosition current)
        {
            string? fault = GetLandingSpotFault(aircraft, mission, current);
            if (fault != null && mission.FailedLandingSpots.Count >= MaxFailedLandingSpots)
            {
                // Low over ground that is level: a few metres' fall is better than wandering on.
                mission.HoverUnload = true;
            }
            else if (fault != null)
            {
                CommanderPlugin.Log.LogInfo($"{CommanderGameAccess.GetUnitLabel(aircraft)} gives up its landing spot: {fault}.");
                ReleaseLandingSpot(aircraft, mission);
            }
        }

        if (mission.LandingSpot == null)
        {
            if (!CommanderLandingGround.TryFindNearest(
                    aircraft.maxRadius, aircraft, mission.Target, LandingSearchMeters, spot => IsLandingSpotTaken(aircraft, mission, spot), out GlobalPosition found))
            {
                // At 90 deg the base game's search takes any better point; at 0 it would keep the spot just given up.
                mission.NoLandingSpot = true;
                DestinationSlopeField.SetValue(destination, 90f);
                CommanderPlugin.Log.LogInfo(
                    $"{CommanderGameAccess.GetUnitLabel(aircraft)} found no good landing spot within {LandingSearchMeters:0} m of its LZ.");
                return false;
            }

            mission.LandingSpot = found;
            mission.NextLandingSpotCheckAt = Time.timeSinceLevelLoad + LandingSpotCheckSeconds;
            mission.RestingPasses = 0;
            mission.NextHoverClearanceAt = 0f;
            aircraft.NetworkHQ.RegisterDropZone(found);
            CommanderPlugin.Log.LogInfo(
                $"{CommanderGameAccess.GetUnitLabel(aircraft)} lands {CommanderGameAccess.HorizontalDistance(found.ToLocalPosition(), mission.Target.ToLocalPosition()):0} m from its LZ.");
        }

        // Under 3 deg the base game's own search is satisfied and leaves the point alone.
        DestinationTouchdownField.SetValue(destination, mission.LandingSpot);
        DestinationSlopeField.SetValue(destination, 0f);
        return true;
    }

    /// <summary>Gives the spot back, so that other transports of the side may land there.</summary>
    private static void ReleaseLandingSpot(Aircraft aircraft, CargoMission mission)
    {
        if (mission.LandingSpot is GlobalPosition spot && aircraft.NetworkHQ != null)
        {
            aircraft.NetworkHQ.DeregisterDropZone(spot);
        }

        mission.LandingSpot = null;
        mission.LandingSinks = false;
        mission.OverLandingSpotSince = -1f;
    }

    /// <summary>What is wrong with the spot by now, or null. Once a load is out the spot is final:
    /// the load itself stands on it.</summary>
    private static string? GetLandingSpotFault(Aircraft aircraft, CargoMission mission, GlobalPosition spot)
    {
        if (mission.ReleasedCargoCount > 0)
        {
            return null;
        }

        if (IsRestingAbove(aircraft, mission, spot))
        {
            mission.FailedLandingSpots.Add(spot);
            return $"it rests {aircraft.radarAlt:0} m up on it";
        }

        float distance = CommanderGameAccess.HorizontalDistance(aircraft.transform.position, spot.ToLocalPosition());
        if (distance < LandingCommitMeters || Time.timeSinceLevelLoad < mission.NextLandingSpotCheckAt)
        {
            return null;
        }

        mission.NextLandingSpotCheckAt = Time.timeSinceLevelLoad + LandingSpotCheckSeconds;
        CommanderLandingGround.Problem problem = CommanderLandingGround.Judge(aircraft.maxRadius, aircraft, ref spot);
        return problem == CommanderLandingGround.Problem.None ? null : problem.ToString();
    }

    private static bool IsLandingSpotTaken(Aircraft aircraft, CargoMission mission, GlobalPosition spot)
    {
        foreach (GlobalPosition failed in mission.FailedLandingSpots)
        {
            if (CommanderGameAccess.ApproximatelyEqual(failed, spot, aircraft.maxRadius))
            {
                return true;
            }
        }

        return !aircraft.NetworkHQ.IsDropZoneClear(spot);
    }

    /// <summary>
    /// The game's touchdown search accepts any spot whose single ground probe reads under 20 deg, which
    /// on a slope can leave the belly above the 2 m unload height forever. A spot is kept only if the
    /// ground under the whole airframe is level to 2 m; otherwise the search is sent on (slope 90 makes
    /// <c>UpdateTouchdownPoint</c> look again). A helicopter resting on its spot still above 2 m has
    /// that spot thrown out the same way.
    /// </summary>
    private static void KeepTouchdownLevel(object destination, Aircraft aircraft, CargoMission mission)
    {
        if (DestinationTouchdownField == null || DestinationSlopeField == null || UpdateTouchdownPointMethod == null)
        {
            return;
        }

        float radius = Mathf.Max(aircraft.maxRadius, 4f);
        if (DestinationTouchdownField.GetValue(destination) is GlobalPosition current
            && IsRestingAbove(aircraft, mission, current))
        {
            // Nowhere level left to try: put the load down from where it is, 2-10 m up.
            if (mission.RejectedTouchdowns >= MaxRejectedTouchdowns)
            {
                if (!mission.HoverUnload)
                {
                    mission.HoverUnload = true;
                    CommanderPlugin.Log.LogInfo(
                        $"{CommanderGameAccess.GetUnitLabel(aircraft)} found no level ground near its LZ; unloading from {aircraft.radarAlt:0} m up.");
                }

                return;
            }

            if (mission.CheckedTouchdownLevel)
            {
                mission.CheckedTouchdownLevel = false;
                CommanderPlugin.Log.LogInfo(
                    $"{CommanderGameAccess.GetUnitLabel(aircraft)} is resting {aircraft.radarAlt:0} m up on its touchdown spot; looking for another.");
            }
        }

        for (int i = 0; i < TouchdownSearchesPerPass; i++)
        {
            if (DestinationTouchdownField.GetValue(destination) is not GlobalPosition touchdown)
            {
                return;
            }

            if (!CommanderGameAccess.ApproximatelyEqual(touchdown, mission.CheckedTouchdown, 0.5f))
            {
                mission.CheckedTouchdown = touchdown;
                mission.CheckedTouchdownLevel = IsFootprintLevel(touchdown, radius);
                mission.RestingPasses = 0;
            }

            // Nothing level within 150 m: take the base game's spot rather than wander for ever.
            if (mission.CheckedTouchdownLevel || mission.RejectedTouchdowns >= MaxRejectedTouchdowns)
            {
                return;
            }

            mission.RejectedTouchdowns++;
            DestinationSlopeField.SetValue(destination, 90f);
            UpdateTouchdownPointMethod.Invoke(destination, new object[] { mission.Target, mission.Target, 150f, aircraft });
        }
    }

    /// <summary>Two override passes (about 3 s) stopped right over the spot, unable to get lower.</summary>
    private static bool IsRestingAbove(Aircraft aircraft, CargoMission mission, GlobalPosition touchdown)
    {
        bool resting = aircraft.radarAlt > 2f
            && aircraft.radarAlt < 10f
            && aircraft.speed < 1.5f
            && CommanderGameAccess.HorizontalDistance(aircraft.transform.position, touchdown.ToLocalPosition()) < 30f;
        mission.RestingPasses = resting ? mission.RestingPasses + 1 : 0;
        return mission.RestingPasses >= 2;
    }

    /// <summary>How far off a destination has to be for <c>Autopilot.Hover</c> to ask for this speed along one axis.</summary>
    private static float GetHoverOffset(float speed)
    {
        float root = speed / BaseHoverPull;
        return Mathf.Clamp(root * Mathf.Abs(root), -CalmHoverMaxOffset, CalmHoverMaxOffset);
    }

    private static bool TryGetTransportRun(Autopilot autopilot, out Aircraft? aircraft, out CargoMission? mission)
    {
        aircraft = autopilot.aircraft;
        mission = null;
        return Instance != null
            && Instance.assignedMissions.Count > 0
            && aircraft != null
            && Instance.assignedMissions.TryGetValue(aircraft, out mission)
            && mission.TargetOverrideActive
            && !mission.FixedWing
            && aircraft.pilots != null
            && aircraft.pilots.Length > 0
            && aircraft.pilots[0].currentState is AIHeloTransportState;
    }

    /// <summary>
    /// The highest static hit (terrain, buildings) every 20 m along the line toward the
    /// destination, up to <paramref name="maxDistance"/> and short of its last 40 m, refreshed five
    /// times a second. NegativeInfinity once only the final 40 m is left, so the descent onto the
    /// point is the base game's own. Cruise and hover never run in the same tick, so one cache serves both.
    /// </summary>
    private static float GetClearTopY(Aircraft aircraft, CargoMission mission, GlobalPosition destination, float maxDistance)
    {
        if (Time.time < mission.NextHoverClearanceAt)
        {
            return mission.HoverClearTopY;
        }

        mission.NextHoverClearanceAt = Time.time + 0.2f;
        Vector3 from = aircraft.transform.position;
        Vector3 flat = destination.ToLocalPosition() - from;
        flat.y = 0f;
        float length = Mathf.Min(flat.magnitude - ClearanceFinalMeters, maxDistance);
        float top = float.NegativeInfinity;
        if (length > 0f)
        {
            Vector3 step = flat.normalized;
            Vector3 track = aircraft.rb.linearVelocity;
            track.y = 0f;
            if (maxDistance < float.MaxValue && track.sqrMagnitude > 100f
                && Vector3.Dot(step, track.normalized) < 0.995f)
            {
                // Across a turn the nose can already point clear while momentum carries us into a ridge.
                float drift = Mathf.Min(maxDistance, track.magnitude * 7f);
                for (float d = ClearanceStepMeters; d <= drift; d += ClearanceStepMeters)
                {
                    Vector3 sample = from + (track.normalized * d);
                    sample.y = Datum.LocalSeaY + 5000f;
                    if (Physics.SphereCast(
                        sample,
                        ScanRadiusMeters,
                        Vector3.down,
                        out RaycastHit obstacle,
                        10000f,
                        PhysicsLayers.StaticsMask | PhysicsLayers.ShipsMask,
                        QueryTriggerInteraction.Ignore))
                    {
                        top = Mathf.Max(top, obstacle.point.ToGlobalPosition().y + StructureMarginMeters);
                    }
                }
            }

            for (float d = 0f; d <= length; d += ClearanceStepMeters)
            {
                Vector3 sample = from + (step * d);
                sample.y = Datum.LocalSeaY + 5000f;

                // Ships too: off a carrier the cruise hold is radar altitude over the deck, under the
                // island, and Ibises flew into their own carrier (Leviathan, 2026-11-06).
                if (Physics.SphereCast(sample, ScanRadiusMeters, Vector3.down, out RaycastHit hit, 10000f, PhysicsLayers.StaticsMask | PhysicsLayers.ShipsMask, QueryTriggerInteraction.Ignore))
                {
                    bool terrain = GameAssets.i != null && hit.collider.sharedMaterial == GameAssets.i.terrainMaterial;
                    top = Mathf.Max(top, hit.point.ToGlobalPosition().y + (terrain ? 0f : StructureMarginMeters));
                }
            }
        }

        mission.HoverClearTopY = top;
        return top;
    }
}
