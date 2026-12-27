using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// Picking where a cargo run goes, for a new run and for SET LZ alike. A run that lands shows under
/// the mouse whether it can (<see cref="CommanderLandingPick"/>), and a place that is no good or
/// lies in range of enemy air defence raises a question instead of an order.
/// </summary>
internal sealed partial class CommanderSupplyHeliService
{
    private readonly CommanderLandingPick landingPick = new();
    private readonly CommanderRunwayPick runwayPick = new();
    private readonly CommanderMapClickTracker destinationMapClicks = new();
    private readonly List<CommanderOrderMenu.Line> landingAnswers = new();

    private string landingQuestion = string.Empty;

    /// <summary>While the player reads the question, the rings it is about stay where they are.</summary>
    internal bool LandingQuestionOpen { private get; set; }

    /// <summary>The selected aeroplane has an airfield to land at other than the one it starts from.</summary>
    internal bool HasFieldToLandAt => SelectedAircraft != null
        && CommanderGameAccess.GetLocalHq() is FactionHQ hq
        && CommanderAirCommandService.FindUnloadField(hq, SelectedAircraft.Definition, default, SelectedAirbase) != null;

    /// <summary>The question the last click raised, handed out once.</summary>
    internal bool TakeLandingQuestion(out string heading, out IReadOnlyList<CommanderOrderMenu.Line> answers)
    {
        heading = landingQuestion;
        answers = landingAnswers;
        landingQuestion = string.Empty;
        return heading.Length > 0;
    }

    /// <summary>The ring or the runway for the place under the mouse. False while no landing place is being picked in the world.</summary>
    internal bool DrawLandingPick(Camera camera)
    {
        if (runwayPick.HasPoint && PicksRunway(out AircraftDefinition? definition, out _, out _, out _))
        {
            runwayPick.Draw(camera, definition!);
            return true;
        }

        if (!landingPick.HasSpot || !PicksLanding(out _, out float radius, out _, out _))
        {
            return false;
        }

        landingPick.Draw(camera, radius);
        return true;
    }

    /// <summary>A click in the world while a destination is being picked. False when none is.</summary>
    internal bool TrySpawnAtWorldPoint(Vector2 screenPosition)
    {
        if (!AwaitingTargetSelection)
        {
            return false;
        }

        if (CommanderGameAccess.TryRaycastWorldPosition(screenPosition, out GlobalPosition target))
        {
            PickDestination(target);
        }
        else
        {
            SetStatus("No valid terrain point was found. Click visible terrain or a surface.");
        }

        return true;
    }

    private void TickLandingPick()
    {
        if (!AwaitingTargetSelection)
        {
            ClearPicks();
            destinationMapClicks.Reset();
            return;
        }

        if (LandingQuestionOpen)
        {
            destinationMapClicks.Reset();
            return;
        }

        DynamicMap? map = SceneSingleton<DynamicMap>.i;
        bool overMap = map != null && DynamicMap.mapMaximized && map.IsCursorInMapRectangle();
        if (map != null && DynamicMap.mapMaximized && destinationMapClicks.Tick(map, out GlobalPosition target))
        {
            PickDestination(CommanderGameAccess.SnapToTerrain(target));
            return;
        }

        Vector2 mouse = Input.mousePosition;
        if (overMap || CommanderOverlayUi.Instance?.ContainsScreenPoint(mouse) == true)
        {
            ClearPicks();
        }
        else if (PicksRunway(out AircraftDefinition? definition, out FactionHQ? side, out Airbase? leaving, out _))
        {
            runwayPick.Follow(mouse, definition!, side!, leaving);
        }
        else if (PicksLanding(out Aircraft? self, out float radius, out FactionHQ? hq, out _))
        {
            landingPick.Follow(mouse, radius, self, hq!);
        }
        else
        {
            ClearPicks();
        }
    }

    private void ClearPicks()
    {
        landingPick.Clear();
        runwayPick.Clear();
    }

    /// <summary>True when an aeroplane is being sent that lands on a runway.</summary>
    private bool PicksRunway(out AircraftDefinition? definition, out FactionHQ? hq, out Airbase? leaving, out bool canDrop)
    {
        definition = null;
        hq = CommanderGameAccess.GetLocalHq();
        leaving = null;
        canDrop = false;
        if (hq == null)
        {
            return false;
        }

        if (AwaitingLzSelection)
        {
            Aircraft self = pendingLzAircraft!;
            definition = self.definition;
            canDrop = !CommanderNetwork.IsGuest && CanDropCargoAboard(self);
            if (CommanderAirCommandService.IsRotaryAirframe(self.definition)
                || !assignedMissions.TryGetValue(self, out CargoMission mission)
                || !mission.LandsOnRunway)
            {
                return false;
            }

            leaving = GetFieldLeaving(self, mission);
            return true;
        }

        if (pendingTargetSelection == null)
        {
            return false;
        }

        definition = pendingTargetSelection.Aircraft.Definition;
        leaving = pendingTargetSelection.Airbase;
        canDrop = pendingTargetSelection.CanDrop;
        return !pendingTargetSelection.Aircraft.Rotary && !pendingTargetSelection.Airdrop;
    }

    /// <summary>True when the destination being picked is a place for a helicopter to land at.</summary>
    private bool PicksLanding(out Aircraft? self, out float radius, out FactionHQ? hq, out bool canDrop)
    {
        self = null;
        radius = 0f;
        hq = CommanderGameAccess.GetLocalHq();
        canDrop = false;
        if (hq == null)
        {
            return false;
        }

        if (AwaitingLzSelection)
        {
            self = pendingLzAircraft!;
            radius = self.maxRadius;

            // The order a guest sends for a new LZ has no room for the way of delivery.
            canDrop = !CommanderNetwork.IsGuest;
            return CommanderAirCommandService.IsRotaryAirframe(self.definition) && !CargoRunIsAirdrop(self);
        }

        if (pendingTargetSelection == null)
        {
            return false;
        }

        radius = CommanderLandingGround.RadiusOf(pendingTargetSelection.Aircraft.Definition);
        canDrop = pendingTargetSelection.CanDrop;
        return pendingTargetSelection.Aircraft.Rotary && !pendingTargetSelection.Airdrop;
    }

    private void PickDestination(GlobalPosition target)
    {
        bool another = CommanderShortcutInput.IsPressed(CommanderSettings.AddModifier);
        if (PicksRunway(out AircraftDefinition? definition, out FactionHQ? side, out Airbase? leaving, out bool mayDrop))
        {
            runwayPick.Look(target, definition!, side!, leaving);
            AskAboutRunway(target, definition!, mayDrop, another);
            return;
        }

        if (!PicksLanding(out Aircraft? self, out float radius, out FactionHQ? hq, out bool canDrop))
        {
            SendTo(target, drop: false, another);
            return;
        }

        landingPick.Look(target, radius, self, hq!, search: true);
        bool good = landingPick.Problem == CommanderLandingGround.Problem.None;
        if (good && landingPick.Threat == null)
        {
            SendTo(landingPick.Spot, drop: false, another);
            return;
        }

        landingAnswers.Clear();
        string anyway = landingPick.Threat != null ? " anyway" : string.Empty;
        if (good)
        {
            GlobalPosition here = landingPick.Spot;
            landingAnswers.Add(new CommanderOrderMenu.Line($"Land here{anyway}", () => SendTo(here, drop: false, another), "at your risk"));
        }
        else if (landingPick.Nearest is GlobalPosition nearest)
        {
            landingAnswers.Add(new CommanderOrderMenu.Line(
                $"Land at the good spot{anyway}", () => SendTo(nearest, drop: false, another), $"{landingPick.DistanceTo(nearest):0} m away"));
        }

        if (canDrop)
        {
            landingAnswers.Add(new CommanderOrderMenu.Line("Airdrop here", () => SendTo(target, drop: true, another), "by parachute"));
        }

        string reason = landingPick.Threat != null && (good || landingPick.Nearest != null)
            ? $"Covered by {CommanderGameAccess.GetUnitLabel(landingPick.Threat)}"
            : CommanderLandingGround.Describe(landingPick.Problem);
        if (landingAnswers.Count == 0)
        {
            CommanderNotice.Fail($"{reason}, and no good spot within {LandingSearchMeters:0} m. Pick another place.");
            return;
        }

        landingQuestion = reason.ToUpperInvariant();
    }

    /// <summary>
    /// Always asked: the aeroplane lands somewhere else than the point that was clicked, and on the
    /// map nothing has shown where yet.
    /// </summary>
    private void AskAboutRunway(GlobalPosition target, AircraftDefinition definition, bool canDrop, bool another)
    {
        landingAnswers.Clear();
        if (runwayPick.Field != null)
        {
            string anyway = runwayPick.Threat != null ? " anyway" : string.Empty;
            landingAnswers.Add(new CommanderOrderMenu.Line(
                $"Land at {GetAirbaseLabel(runwayPick.Field)}{anyway}",
                () => SendTo(target, drop: false, another),
                $"{CommanderRunwayPick.DistanceLabel(runwayPick.DriveMeters)} left to drive"));
        }

        if (canDrop)
        {
            landingAnswers.Add(new CommanderOrderMenu.Line("Airdrop here", () => SendTo(target, drop: true, another), "by parachute"));
        }

        if (landingAnswers.Count == 0)
        {
            CommanderNotice.Fail("No other runway of yours is long enough for this aircraft.");
            return;
        }

        landingQuestion = runwayPick.Threat != null
            ? $"COVERED BY {CommanderGameAccess.GetUnitLabel(runwayPick.Threat).ToUpperInvariant()}"
            : definition.unitName.ToUpperInvariant();
    }

    /// <summary>Gives the order: the new LZ, or the run waiting to be launched.</summary>
    private void SendTo(GlobalPosition target, bool drop, bool another)
    {
        landingAnswers.Clear();
        ClearPicks();
        if (pendingLzAircraft != null)
        {
            CompleteLzRetarget(target, drop);
        }
        else
        {
            LaunchPendingRun(target, drop, another);
        }
    }

    private void LaunchPendingRun(GlobalPosition target, bool drop, bool another)
    {
        PendingTargetSelection? selection = pendingTargetSelection;
        if (selection == null)
        {
            return;
        }

        selection.Targets.Add(target);
        if (!another)
        {
            pendingTargetSelection = null;
        }

        SpawnCargoRun(
            selection.Aircraft,
            selection.Loadout,
            selection.CargoLabel,
            selection.Airbase,
            selection.HighTerrainClearance,
            selection.TerrainClearanceMeters,
            selection.Airdrop || drop,
            selection.SupportSummary,
            selection.UseOtherAirfields,
            selection.Targets,
            selection.FollowRoads);
        if (another)
        {
            selection.Targets.Clear();
            SetStatus("Supply run queued. Hold Shift and click another destination, or release Shift for the final run.");
        }
    }
}
