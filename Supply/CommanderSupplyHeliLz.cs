using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// Everything about a cargo run that happens <em>after</em> it has launched: moving the landing
/// zone, switching between a touchdown and a fly-by drop, routing the aircraft via a travel point,
/// and releasing the fixed-wing loads. <c>CommanderSupplyPlaneRun</c> flies the fixed-wing run.
/// </summary>
internal sealed partial class CommanderSupplyHeliService
{
    /// <summary>
    /// How far ahead of the zone, in seconds of flight, a helicopter releases its first load. The
    /// base game used four seconds (about 240 m), which let go well before the aircraft reached
    /// the click. A parachuted load still carries some way forward, so this is a lead, not zero;
    /// tune it from the "came to rest ... from its LZ" log lines.
    /// </summary>
    private const float RotaryAirdropLeadSeconds = 1.5f;

    /// <summary>How long a transport may stay over its LZ without unloading before it goes home.</summary>
    private const float StuckOverLzSeconds = 180f;

    private const float RotaryStuckRadiusMeters = 500f;

    /// <summary>Wide enough to hold a fixed-wing transport's turn back for another pass.</summary>
    private const float FixedWingStuckRadiusMeters = 3000f;

    /// <summary>How long a freshly launched run may show empty pylons before it counts as finished.</summary>
    private const float CargoLoadGraceSeconds = 20f;

    private const float CargoRampSeconds = 5f;

    private readonly System.Collections.Generic.List<Aircraft> completedFixedWingRuns = new();

    private readonly System.Collections.Generic.List<Aircraft> runsGoingToReserve = new();

    private readonly System.Collections.Generic.List<Aircraft> stuckRuns = new();

    private Aircraft? pendingLzAircraft;

    private float nextFixedWingTickAt;
    private float nextLaunchLogAt;

    /// <summary>True while the player has SET LZ armed and is about to click a new drop point.</summary>
    internal bool AwaitingLzSelection => pendingLzAircraft != null && !pendingLzAircraft.disabled;

    /// <summary>
    /// True for any AI aircraft of ours with cargo aboard, on a run or not: SET LZ starts a run for
    /// one that has none, such as a transport a capture order took off its run. Not during a sling
    /// lift, which flies the helicopter itself and has its own SET LZ.
    /// </summary>
    internal static bool CanSetLz(Unit? unit)
    {
        return unit is Aircraft aircraft
            && CommanderAirCommandService.IsTaskableAircraft(aircraft)
            && HasDeployableCargo(aircraft)
            && CommanderSlingLiftService.Instance?.IsLifting(aircraft) != true;
    }

    /// <summary>A helicopter lands near the LZ, an aeroplane only at a field of its side that fits it.</summary>
    internal static bool CargoRunCanLand(Unit? unit)
    {
        return unit is Aircraft aircraft
            && (CommanderAirCommandService.IsRotaryAirframe(aircraft.definition)
                || (aircraft.NetworkHQ != null
                    && CommanderAirCommandService.FindUnloadField(aircraft.NetworkHQ, aircraft.definition, aircraft.GlobalPosition(), leaving: null) != null));
    }

    /// <summary>
    /// True when this unit is an aircraft on a commander cargo run that still has something to
    /// deliver. A transport that has emptied its bays is deliberately no longer one: its mission
    /// record outlives the delivery, and while it counted the aircraft could never be given an
    /// ordinary order again.
    /// </summary>
    internal bool IsCargoRunAircraft(Unit? unit)
    {
        return unit is Aircraft aircraft
            && assignedMissions.TryGetValue(aircraft, out CargoMission mission)
            && !mission.Cancelled
            && HasDeployableCargo(aircraft);
    }

    internal bool CargoRunIsAirdrop(Unit? unit)
    {
        return unit is Aircraft aircraft
            && assignedMissions.TryGetValue(aircraft, out CargoMission mission)
            && mission.Airdrop;
    }

    /// <summary>What an aircraft on a cargo run is doing, as an order; empty when it is on none.</summary>
    internal string DescribeOrder(Aircraft aircraft)
    {
        return assignedMissions.TryGetValue(aircraft, out CargoMission mission) && !mission.Cancelled && !mission.DeliveryCompleted
            ? $"Deliver {mission.CargoLabel}"
            : string.Empty;
    }

    /// <summary>One line for the selection bar: what is aboard and where it is going.</summary>
    internal string GetCargoRunLabel(Unit? unit)
    {
        if (unit is not Aircraft aircraft)
        {
            return string.Empty;
        }

        int loads = CountDeployableCargo(aircraft);
        if (!IsCargoRunAircraft(aircraft) || !assignedMissions.TryGetValue(aircraft, out CargoMission mission))
        {
            return $"CARGO   {loads} load(s) aboard   |   SET LZ to deliver";
        }

        string delivery = mission.Airdrop ? "FLY-BY DROP"
            : mission.LandingField != null ? $"LANDS AT {GetAirbaseLabel(mission.LandingField).ToUpperInvariant()}"
            : "LANDING";
        float distance = CommanderGameAccess.HorizontalDistance(
            aircraft.transform.position, mission.Target.ToLocalPosition());
        return $"CARGO RUN   {mission.CargoLabel}   |   {loads} load(s)   |   {delivery}   |   LZ {distance / 1000f:0.0} km";
    }

    /// <summary>
    /// Land or fly by. A fixed-wing transport can only land where its side has a runway for it, and
    /// nothing is dropped that has no parachute.
    /// </summary>
    internal void ToggleCargoRunDelivery(Unit? unit)
    {
        if (unit is not Aircraft aircraft || !assignedMissions.TryGetValue(aircraft, out CargoMission mission))
        {
            return;
        }

        if (!mission.Airdrop && !CanDropCargoAboard(aircraft))
        {
            CommanderNotice.Fail("Part of this cargo has no parachute.");
            return;
        }

        if (mission.Airdrop
            && mission.FixedWing
            && CommanderAirCommandService.FindUnloadField(mission.Hq, aircraft.definition, mission.Target, GetFieldLeaving(aircraft, mission)) == null)
        {
            CommanderNotice.Fail($"No other runway of yours is long enough for {CommanderGameAccess.GetUnitLabel(aircraft)}.");
            return;
        }

        mission.Airdrop = !mission.Airdrop;
        RestartCargoApproach(aircraft, mission);
        if (mission.FixedWing)
        {
            SteerFixedWingToLz(aircraft, mission);
        }

        SetStatus(mission.Airdrop
            ? $"{CommanderGameAccess.GetUnitLabel(aircraft)} will drop its load over the LZ."
            : mission.LandingField != null
                ? $"{CommanderGameAccess.GetUnitLabel(aircraft)} will land at {GetAirbaseLabel(mission.LandingField)}."
                : $"{CommanderGameAccess.GetUnitLabel(aircraft)} will land at the LZ.");
    }

    /// <summary>Arms the next world click as this aircraft's new landing zone.</summary>
    internal void BeginLzRetarget(Unit? unit)
    {
        if (unit is not Aircraft aircraft || !CanSetLz(aircraft))
        {
            return;
        }

        CancelTargetSelection(showStatus: false);
        pendingLzAircraft = aircraft;
        SetStatus($"Click the new landing zone for {CommanderGameAccess.GetUnitLabel(aircraft)}.");
    }

    internal void CancelLzRetarget()
    {
        if (pendingLzAircraft == null)
        {
            return;
        }

        pendingLzAircraft = null;
        SetStatus("Landing zone change cancelled.");
    }

    /// <summary>
    /// A travel point given to a cargo aircraft. It becomes a leg on the way to the LZ rather than a
    /// destination of its own, so the delivery is never forgotten.
    /// </summary>
    internal bool TryAddCargoRunWaypoint(Aircraft aircraft, GlobalPosition point, bool append)
    {
        if (!IsCargoRunAircraft(aircraft) || !assignedMissions.TryGetValue(aircraft, out CargoMission mission))
        {
            return false;
        }

        // Air Command holds a fixed-wing run's route line. An airframe it will not take gets the order
        // the ordinary way.
        if (mission.FixedWing && !CommanderAirCommandService.IsTaskableAircraft(aircraft))
        {
            return false;
        }

        if (!append)
        {
            mission.ApproachRoute.Clear();
            mission.ApproachRouteIndex = 0;
        }

        mission.ApproachRoute.Add(point);
        mission.RoutePlanned = true;
        mission.LastLandingCheck = float.NegativeInfinity;
        mission.NextHoverClearanceAt = 0f;
        mission.HoverUnload = false;
        mission.LastTransportOverrideFixedTime = float.NegativeInfinity;
        if (mission.FixedWing)
        {
            SteerFixedWingToLz(aircraft, mission);
        }

        SetStatus($"{CommanderGameAccess.GetUnitLabel(aircraft)} routed via a travel point on the way to its LZ.");
        return true;
    }

    /// <summary>
    /// Takes an aircraft off its cargo run, cargo still aboard, until SET LZ puts it back on, so an
    /// order that is not a leg on the way to the LZ (a capture landing) can have it. Filed as a route leg instead, the
    /// helicopter flew over the base it was sent to take and carried on to its LZ. An emptied run
    /// comes here too: it is already flying home in the landing state, which nothing else leaves.
    /// </summary>
    internal void EndCargoRun(Aircraft aircraft)
    {
        if (!assignedMissions.TryGetValue(aircraft, out CargoMission mission))
        {
            return;
        }

        // Not cancelled once empty: a load released a moment ago still has to activate, and
        // HoldDeployedCargo destroys whatever a cancelled run drops.
        if (HasDeployableCargo(aircraft))
        {
            CancelMission(aircraft, mission);
        }

        CloseCargoDoors(mission);

        // Left in AIHeloTransportState with the override off, the base game flies its own delivery
        // to whatever it can see. The combat state is the one Air Command steers a helicopter from.
        if (aircraft.pilots != null
            && aircraft.pilots.Length > 0
            && aircraft.pilots[0] != null
            && aircraft.pilots[0].currentState is AIHeloTransportState or AIHeloLandingState or AIPilotTransportState)
        {
            CommanderAirCommandService.ReturnToCombatState(aircraft);
        }

        CommanderPlugin.Log.LogInfo($"{CommanderGameAccess.GetUnitLabel(aircraft)} taken off its cargo run by a new order.");
    }

    /// <summary>
    /// True once a helicopter has emptied its bays and flown out of the unload. Not before: the
    /// takeoff guard refuses a state change that low, so an order given on the LZ would be lost. An
    /// aircraft the player has tasked since the drop is left to that order.
    /// </summary>
    private static bool IsRotaryRunFinished(Aircraft aircraft, CargoMission mission)
    {
        Pilot? pilot = aircraft.pilots != null && aircraft.pilots.Length > 0 ? aircraft.pilots[0] : null;
        return pilot != null
            && !mission.TargetOverrideActive
            && mission.ReleasedCargoCount > 0
            && !HasDeployableCargo(aircraft)
            && pilot.currentState is not AIHeloTransportState
            && pilot.currentState != pilot.AIHeloTakeoffState
            && CommanderAirCommandService.Instance?.IsCommandedAircraft(aircraft) == false;
    }

    private static bool IsPlayerLed(Aircraft aircraft)
    {
        return CommanderAirCommandService.IsHumanLed(aircraft.NetworkHQ, CommanderGameAccess.GetLocalHq());
    }

    /// <summary>
    /// Over its LZ for <see cref="StuckOverLzSeconds"/> without putting down one more load. A helicopter
    /// still unable to land halfway through that unloads from where it hovers. SAM sites and ships have
    /// deliveries that wait for others on purpose, so those are left alone.
    /// </summary>
    private static bool HasGivenUp(Aircraft aircraft, CargoMission mission)
    {
        if (mission.NoLandingSpot && !mission.Airdrop && IsPlayerLed(aircraft))
        {
            return true;
        }

        bool waiting = !mission.LandsOnRunway
            && !IsSamLogisticsMission(mission)
            && mission.NavalTarget == null
            && HasDeployableCargo(aircraft)
            && CommanderGameAccess.HorizontalDistance(aircraft.transform.position, mission.Target.ToLocalPosition())
                < (mission.FixedWing ? FixedWingStuckRadiusMeters : RotaryStuckRadiusMeters);
        if (!waiting || mission.OverLzReleased != mission.ReleasedCargoCount)
        {
            // A fixed-wing transport leaves the circle between passes; only a new load or a new LZ restarts its clock.
            if (!mission.FixedWing || mission.OverLzReleased != mission.ReleasedCargoCount)
            {
                mission.OverLzSince = -1f;
            }

            mission.OverLzReleased = mission.ReleasedCargoCount;
            return false;
        }

        if (mission.OverLzSince < 0f)
        {
            mission.OverLzSince = Time.timeSinceLevelLoad;
        }

        float waited = Time.timeSinceLevelLoad - mission.OverLzSince;
        if (!mission.FixedWing && !mission.Airdrop && !mission.HoverUnload && waited > StuckOverLzSeconds * 0.5f)
        {
            mission.HoverUnload = true;
            CommanderPlugin.Log.LogInfo(
                $"{CommanderGameAccess.GetUnitLabel(aircraft)} could not land at its LZ; unloading from {aircraft.radarAlt:0} m up.");
        }

        return waited > StuckOverLzSeconds;
    }

    private static void RestartCargoApproach(Aircraft aircraft, CargoMission mission)
    {
        mission.TargetOverrideActive = true;
        mission.Initialized = false;
        mission.RejectedTouchdowns = 0;
        ReleaseLandingSpot(aircraft, mission);
        mission.NoLandingSpot = false;
        mission.FailedLandingSpots.Clear();
        mission.ApproachRoute.Clear();
        mission.ApproachRouteIndex = 0;
        mission.RoutePlanned = false;
        mission.RouteTransitActive = false;
        mission.FoundationLandingSearchInitialized = false;
        mission.PlatformArrivalInitialized = false;
        mission.PlatformArrivalReached = false;
        mission.PlatformApproachComplete = false;
        mission.DeliveryCompleted = false;
        mission.DropRunComplete = false;
        mission.LandingUnloadAt = 0f;
        mission.LandingField = null;
        mission.OverLzSince = -1f;
        mission.VerticalDepartureActive = false;
        mission.LastLzDistance = float.PositiveInfinity;
        mission.AirdropLeg = CommanderAirdropProfile.Leg.Approach;

        // Forces the next AIHeloTransportState pass to recompute rather than reuse its 3 s cache.
        mission.LastLandingCheck = float.NegativeInfinity;
        mission.NextHoverClearanceAt = 0f;
        mission.HoverUnload = false;
        mission.LastTransportOverrideFixedTime = float.NegativeInfinity;
    }

    /// <summary>
    /// Files the approach route and the LZ with Air Command, for the route line and the map pin. The
    /// flying is the game's transport state, see <see cref="FlyAssignedAirdrop"/>.
    /// </summary>
    private static void SteerFixedWingToLz(Aircraft aircraft, CargoMission mission)
    {
        if (mission.LandsOnRunway)
        {
            PickLandingField(aircraft, mission);
        }

        // A guest's transport is only taskable while the guest's faction is the one acting.
        if (!ReferenceEquals(mission.Hq, CommanderGameAccess.GetLocalHq()))
        {
            CommanderNetwork.RunAs(mission.Hq, () => SteerFixedWingToLz(aircraft, mission));
            return;
        }

        CommanderAirCommandService? airCommand = CommanderAirCommandService.Instance;
        if (airCommand == null || !CommanderAirCommandService.IsTaskableAircraft(aircraft))
        {
            CommanderPlugin.Log.LogWarning(
                $"Air Command will not take {CommanderGameAccess.GetUnitLabel(aircraft)} for its cargo run, "
                    + "so it flies there without a route line.");
            return;
        }

        for (int i = mission.ApproachRouteIndex; i < mission.ApproachRoute.Count; i++)
        {
            airCommand.SetAircraftOrder(aircraft, mission.ApproachRoute[i], null, append: i > mission.ApproachRouteIndex);
        }

        bool hasLegs = mission.ApproachRouteIndex < mission.ApproachRoute.Count;
        if (mission.LandingField != null)
        {
            airCommand.SetAircraftLandingOrder(
                aircraft, mission.LandingField, CommanderAirCommandService.LandingIntent.Unload, append: hasLegs, announce: false);
        }
        else
        {
            airCommand.SetAircraftOrder(aircraft, mission.Target, null, append: hasLegs);
        }
    }

    /// <summary>
    /// Replaces the delivery point and throws away everything the old one had worked out — the
    /// approach route, the touchdown search, the platform arrival — so the next override pass plans
    /// the new leg from scratch instead of finishing the old approach at a new coordinate.
    /// </summary>
    private static void SetCargoRunTarget(Aircraft aircraft, CargoMission mission, GlobalPosition target)
    {
        if (mission.DeliveryTargets.Count == 0)
        {
            mission.DeliveryTargets.Add(target);
        }
        else
        {
            mission.DeliveryTargets[0] = target;
        }

        RestartCargoApproach(aircraft, mission);
        if (!mission.FixedWing && aircraft.pilots is { Length: > 0 } && aircraft.pilots[0] is Pilot pilot)
        {
            pilot.flightInfo.LastCargoDelivery = 0f;
        }

        if (mission.FixedWing)
        {
            SteerFixedWingToLz(aircraft, mission);
        }
    }

    /// <summary>Completes an armed SET LZ, as an airdrop if <paramref name="drop"/> says so.</summary>
    private void CompleteLzRetarget(GlobalPosition target, bool drop)
    {
        Aircraft? aircraft = pendingLzAircraft;
        pendingLzAircraft = null;
        if (!CanSetLz(aircraft))
        {
            SetStatus("That aircraft has nothing left to deliver.");
            return;
        }

        ApplyLz(aircraft!, target);
        if (drop && !CargoRunIsAirdrop(aircraft))
        {
            ToggleCargoRunDelivery(aircraft);
        }
    }

    /// <summary>
    /// The LZ for an aircraft with cargo aboard, whatever it was doing. A run cancelled by a capture
    /// order resumes, and an aircraft that never had a run (launched from AIR COMMAND) gets one.
    /// Cancelled is cleared first: <c>ShouldRefuseTransportState</c> reads it the moment the Air
    /// Command order is dropped and the pilot goes back to the combat state.
    /// </summary>
    private void ApplyLz(Aircraft aircraft, GlobalPosition target)
    {
        if (CommanderNetwork.Forward("cargo.lz", CommanderNetwork.Id(aircraft), CommanderNetwork.Position(target)))
        {
            return;
        }

        if (!assignedMissions.TryGetValue(aircraft, out CargoMission mission))
        {
            Airbase? home = CommanderAirCommandService.FindNearestOwnedAirbase(aircraft);
            if (home == null)
            {
                CommanderNotice.Fail($"{CommanderGameAccess.GetUnitLabel(aircraft)} has no friendly field to fly a cargo run from.");
                return;
            }

            bool fixedWing = !CommanderAirCommandService.IsRotaryAirframe(aircraft.definition);
            mission = new CargoMission(
                aircraft.NetworkHQ,
                "Cargo",
                highTerrainClearance: false,
                terrainClearanceMeters: 0f,
                airdrop: fixedWing,
                purchasedWithFunds: false,
                purchaseCost: 0f,
                CountDeployableCargo(aircraft),
                new[] { target },
                depositAtSamCore: false,
                depositSiteId: -1,
                foundationSiteId: -1,
                jacknifeSiteId: -1,
                home)
            {
                AssignedAt = Time.timeSinceLevelLoad,
                FixedWing = fixedWing,
            };
            assignedMissions[aircraft] = mission;
        }
        else if (mission.Cancelled)
        {
            mission.Cancelled = false;
            if (mission.HighTerrainClearance && !TryBindTerrainAutopilot(aircraft, mission))
            {
                pendingTerrainAutopilotBindings.Add(aircraft);
            }
        }

        CommanderAirCommandService.Instance?.ReleaseForCargoRun(aircraft);
        SetCargoRunTarget(aircraft, mission, target);
        if (!CommanderNetwork.IsHandlingGuest)
        {
            SetStatus($"{CommanderGameAccess.GetUnitLabel(aircraft)} landing zone set.");
        }
    }

    private void HostSetLz(FactionHQ hq, string[] args)
    {
        if (CommanderNetwork.TryUnit(args, 1, out Unit unit)
            && unit is Aircraft aircraft
            && ReferenceEquals(aircraft.NetworkHQ, hq)
            && CanSetLz(aircraft)
            && CommanderNetwork.TryPosition(args, 2, out GlobalPosition target))
        {
            ApplyLz(aircraft, target);
        }
    }

    private void TickFixedWingDrops()
    {
        if (assignedMissions.Count == 0
            || !CommanderScheduler.IsDue(ref nextFixedWingTickAt, 0.25f))
        {
            return;
        }

        foreach (System.Collections.Generic.KeyValuePair<Aircraft, CargoMission> entry in assignedMissions)
        {
            Aircraft aircraft = entry.Key;
            CargoMission mission = entry.Value;
            if (aircraft == null
                || aircraft.disabled
                || mission.Cancelled
                || mission.DropRunComplete)
            {
                continue;
            }

            if (HasGivenUp(aircraft, mission))
            {
                stuckRuns.Add(aircraft);
                continue;
            }

            if (!mission.FixedWing)
            {
                if (IsRotaryRunFinished(aircraft, mission))
                {
                    mission.DropRunComplete = true;
                    runsGoingToReserve.Add(aircraft);
                }

                continue;
            }

            if (mission.LandsOnRunway)
            {
                if (TickPlaneLanding(aircraft, mission, stuckRuns))
                {
                    FinishPlaneRun(aircraft, mission);
                }

                continue;
            }

            if (!TrySelectNextCargoWeapon(aircraft, out WeaponStation station, out Weapon cargoWeapon))
            {
                // An empty rack this early is the loadout still being built, not a finished run:
                // WeaponManager spawns the stores asynchronously, so for the first seconds after a
                // launch every cargo pylon reads empty. Concluding "delivered" here would delete the
                // mission before the aeroplane had ever carried anything.
                if (mission.ReleasedCargoCount == 0
                    && Time.timeSinceLevelLoad - mission.AssignedAt < CargoLoadGraceSeconds)
                {
                    continue;
                }

                // The last load still slides down the ramp and is only a unit of its own once it is out.
                if (Time.timeSinceLevelLoad - mission.LastCargoReleasedAt < CargoRampSeconds)
                {
                    continue;
                }

                FinishPlaneRun(aircraft, mission);
                continue;
            }

            if (mission.ExpectedCargoLoads == 0)
            {
                mission.ExpectedCargoLoads = CountDeployableCargo(aircraft);
            }

            HoldTransportState(aircraft);
            TraceAirdrop(aircraft, mission);
            if (mission.AirdropLeg != CommanderAirdropProfile.Leg.GoAround
                && CommanderGameAccess.HorizontalDistance(aircraft.transform.position, mission.Target.ToLocalPosition())
                    < CommanderAirdropProfile.OpenDoorsMeters)
            {
                OpenCargoDoors(aircraft, mission);
            }

            if (mission.AirdropLeg != CommanderAirdropProfile.Leg.RunIn)
            {
                continue;
            }

            float ahead = CommanderAirdropProfile.DistanceAhead(
                aircraft.transform.position, mission.Target.ToLocalPosition(), mission.AirdropHeading);
            if (Time.timeSinceLevelLoad < mission.NextCargoReleaseAt
                || !CommanderAirdropProfile.IsReleaseWindow(ahead, aircraft.speed, mission.ExpectedCargoLoads))
            {
                continue;
            }

            if (!TryReleaseLoad(aircraft, station, cargoWeapon, mission))
            {
                continue;
            }

            mission.NextCargoReleaseAt = Time.timeSinceLevelLoad + CommanderAirdropProfile.DropIntervalSeconds;
            CommanderPlugin.Log.LogInfo(
                $"{CommanderGameAccess.GetUnitLabel(aircraft)} dropped load {mission.ReleasedCargoCount} "
                    + $"of {mission.ExpectedCargoLoads} on its LZ from {aircraft.radarAlt:0} m "
                    + $"at {aircraft.speed:0} m/s.");
        }

        for (int i = 0; i < completedFixedWingRuns.Count; i++)
        {
            assignedMissions.Remove(completedFixedWingRuns[i]);
        }

        completedFixedWingRuns.Clear();

        for (int i = 0; i < stuckRuns.Count; i++)
        {
            CommanderPlugin.Log.LogWarning(
                $"{CommanderGameAccess.GetUnitLabel(stuckRuns[i])} could not unload at its LZ and goes home with its cargo.");
            bool sendHome = assignedMissions.TryGetValue(stuckRuns[i], out CargoMission stuck) && (stuck.FixedWing || stuck.NoLandingSpot);
            if (stuck != null && stuck.NoLandingSpot && ReferenceEquals(stuck.Hq, CommanderGameAccess.GetLocalHq()))
            {
                CommanderNotice.Fail($"{CommanderGameAccess.GetUnitLabel(stuckRuns[i])} found no place to land and brings its cargo home.");
            }

            EndCargoRun(stuckRuns[i]);
            if (sendHome)
            {
                // Without an order it would circle the zone it could not unload at.
                runsGoingToReserve.Add(stuckRuns[i]);
            }
        }

        stuckRuns.Clear();

        // Outside the loop: the order goes through EndCargoRun, which reads this same dictionary.
        for (int i = 0; i < runsGoingToReserve.Count; i++)
        {
            // An AI faction's builder run keeps the base game's trip home, which stocks the airframe.
            Aircraft aircraft = runsGoingToReserve[i];
            if (IsPlayerLed(aircraft))
            {
                CommanderNetwork.RunAs(
                    aircraft.NetworkHQ, () => CommanderAirCommandService.Instance?.ReserveAircraft(aircraft, announce: false));
            }
        }

        runsGoingToReserve.Clear();
    }

    /// <summary>
    /// The run is over, so the record goes with it: an aeroplane still listed is one whose move orders
    /// this service keeps stealing.
    /// </summary>
    private void FinishPlaneRun(Aircraft aircraft, CargoMission mission)
    {
        mission.DropRunComplete = true;
        mission.DeliveryCompleted = true;
        CloseCargoDoors(mission);
        completedFixedWingRuns.Add(aircraft);
        runsGoingToReserve.Add(aircraft);
        CommanderPlugin.Log.LogInfo(
            $"{CommanderGameAccess.GetUnitLabel(aircraft)} finished its cargo run with "
                + $"{mission.ReleasedCargoCount} load(s) {(mission.Airdrop ? "dropped" : "unloaded")}; it is an ordinary aircraft again.");
    }

    private static void LogRotaryFinish(Aircraft aircraft, CargoMission mission)
    {
        CommanderPlugin.Log.LogInfo(
            $"{CommanderGameAccess.GetUnitLabel(aircraft)} finished its cargo run with "
                + $"{mission.ReleasedCargoCount} load(s) {(mission.Airdrop ? "dropped" : "unloaded")}.");
    }

    /// <summary>
    /// A rotary run that never leaves its pad logs nothing after "Cargo run assigned", so an
    /// airdrop that sat on a helipad for two minutes left no trace at all. The first minute of
    /// every rotary run is written once a second until it is 60 m up.
    /// </summary>
    private void LogRotaryLaunches()
    {
        if (assignedMissions.Count == 0 || !CommanderScheduler.IsDue(ref nextLaunchLogAt, 1f))
        {
            return;
        }

        foreach (System.Collections.Generic.KeyValuePair<Aircraft, CargoMission> entry in assignedMissions)
        {
            Aircraft aircraft = entry.Key;
            CargoMission mission = entry.Value;
            if (aircraft == null || aircraft.disabled || mission.FixedWing || mission.LaunchLogDone)
            {
                continue;
            }

            float age = Time.timeSinceLevelLoad - mission.AssignedAt;
            if (aircraft.radarAlt > 60f || age > 60f)
            {
                mission.LaunchLogDone = true;
            }

            Pilot? pilot = aircraft.pilots != null && aircraft.pilots.Length > 0 ? aircraft.pilots[0] : null;
            ControlInputs inputs = aircraft.GetInputs();
            CommanderPlugin.Log.LogInfo(
                $"Cargo launch: {CommanderGameAccess.GetUnitLabel(aircraft)} #{aircraft.persistentID.Id} +{age:0} s, "
                    + $"{(mission.Airdrop ? "airdrop" : "landing")}, state {pilot?.currentState?.GetType().Name ?? "none"}, "
                    + $"height {aircraft.radarAlt:0.0} m, speed {aircraft.speed:0.0} m/s, climb {aircraft.rb.velocity.y:0.0} m/s, "
                    + $"throttle {inputs.throttle:0.00}, brake {inputs.brake:0.00}, gear {(aircraft.gearDeployed ? "down" : "up")}, "
                    + $"override {(mission.TargetOverrideActive ? "on" : "off")}, cargo {CountDeployableCargo(aircraft)}.");
        }
    }

    private void CancelMission(Aircraft? aircraft, CargoMission mission)
    {
        mission.TargetOverrideActive = false;
        mission.Cancelled = true;
        mission.CargoClearancePending = false;
        if (aircraft == null)
        {
            return;
        }

        if (aircraft.autopilot != null)
        {
            terrainClearanceAutopilots.Remove(aircraft.autopilot);
            assignedAutopilotAircraft.Remove(aircraft.autopilot);
        }

        pendingTerrainAutopilotBindings.Remove(aircraft);
    }
}
