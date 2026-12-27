using System;
using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// The two jobs in the AIR panel that are not tasks of a combat flight: CARGO, which carries vehicles and
/// supplies to a point, and RESCUE, which fetches downed pilots. Both use the panel's own aircraft list.
/// </summary>
internal sealed partial class CommanderAirCommandUi
{
    private const float CargoRowHeight = 34f;

    private static readonly GUIContent CargoTask = new("CARGO", "Carries vehicles and supplies to a point you click, and lands or drops them there.");
    private static readonly GUIContent RescueTask = new("RESCUE", "A helicopter with a sling hook that brings downed pilots home.");

    /// <summary>Whether a hardpoint takes the sling hook: asked every frame, and the answer walks the prefab.</summary>
    private readonly Dictionary<AircraftDefinition, bool> carriesHook = new();

    private Job job;
    private bool rescueOwn = true;
    private bool rescueEnemy;
    private Vector2 cargoScroll;

    /// <summary>NOWT's cargo panel is open beside this one.</summary>
    private bool cargoPanelOpen;

    /// <summary>The panel needs the map's place, so the map stays closed until the panel is.</summary>
    private bool cargoPanelOverMap;

    /// <summary>The bay whose plain list is open, or -1. Only when NOWT's panel can't be shown.</summary>
    private int cargoListSlot = -1;

    private enum Job
    {
        Flight,
        Cargo,
        Rescue,
    }

    /// <summary>The landing zones are marked in the world while a cargo run is being planned.</summary>
    internal bool ShowsLandingZones => Visible && job == Job.Cargo;

    private static CommanderSupplyHeliService? Supply => CommanderSupplyHeliService.Instance;

    private static float AirframeCost(AircraftDefinition definition)
    {
        FactionHQ? hq = CommanderGameAccess.GetLocalHq();
        return hq != null && hq.GetUnitSupply(definition) > 0 ? 0f : CommanderEconomyService.PriceOf(definition);
    }

    private static void DrawCost(Rect rect, float cost)
    {
        GUI.Label(rect, cost <= 0f ? "Free" : CommanderEconomyService.FundsLabel(cost), CommanderUiTheme.Figure);
    }

    /// <summary>Drop or land, and how high it flies there.</summary>
    private static float DrawDelivery(Rect rect, float y, CommanderSupplyHeliService supply, CommanderSupplyHeliService.CargoAircraftOption aircraft)
    {
        GUI.Label(new Rect(rect.x, y, rect.width, 18f), "DELIVERY", CommanderUiTheme.Caption);
        y += 20f;
        float half = (rect.width - 8f) * 0.5f;
        bool enabled = GUI.enabled;
        GUI.enabled = enabled && supply.SelectedCargoSupportsAirdrop;
        if (CommanderUiTheme.Press(
            new Rect(rect.x, y, half, 32f),
            new GUIContent("AIRDROP", "Drops everything by parachute as it flies over."),
            supply.AirdropDelivery ? CommanderUiTheme.SelectedButton : CommanderUiTheme.Button))
        {
            supply.AirdropDelivery = true;
        }

        GUI.enabled = enabled && aircraft.Rotary;
        if (CommanderUiTheme.Press(
            new Rect(rect.x + half + 8f, y, half, 32f),
            new GUIContent("LAND", aircraft.Rotary ? "Lands on level ground near the point and unloads there." : "Only helicopters and tiltrotors can land away from an airfield."),
            supply.AirdropDelivery ? CommanderUiTheme.Button : CommanderUiTheme.SelectedButton))
        {
            supply.AirdropDelivery = false;
        }

        GUI.enabled = enabled;
        y += 38f;
        if (!aircraft.Rotary)
        {
            CommanderUiTheme.FitLineLabel(new Rect(rect.x, y, rect.width, 22f), "This aircraft can only drop its cargo by parachute.", CommanderUiTheme.MutedLabel);
            y += 26f;
        }

        GUI.Label(new Rect(rect.x, y, 96f, 24f), new GUIContent("Height", "How high it stays over the ground on the way."), CommanderUiTheme.MutedLabel);
        const float step = CommanderSupplyHeliService.TerrainClearanceStepMeters;
        supply.TerrainClearanceMeters = Mathf.Round(
            GUI.HorizontalSlider(
                new Rect(rect.x + 96f, y + 7f, rect.width - 186f, 12f),
                supply.TerrainClearanceMeters,
                0f,
                CommanderSupplyHeliService.MaxTerrainClearanceMeters) / step) * step;
        CommanderUiTheme.FitLineLabel(
            new Rect(rect.xMax - 80f, y, 80f, 24f),
            supply.TerrainClearanceMeters <= 0f ? "Standard" : $"{supply.TerrainClearanceMeters:0} m",
            CommanderUiTheme.Label);
        y += 28f;
        if (aircraft.Rotary)
        {
            supply.FollowRoads = CommanderUiTheme.Check(
                new Rect(rect.x, y, rect.width, 28f),
                supply.FollowRoads,
                new GUIContent("Follow roads on long flights", "Off: helicopters fly the straight line."),
                CommanderUiTheme.Toggle);
            y += 32f;
        }

        return y;
    }

    private static string CargoWarning(CommanderSupplyHeliService supply, CommanderSupplyHeliService.CargoAircraftOption aircraft)
    {
        FactionHQ? hq = CommanderGameAccess.GetLocalHq();
        if (CommanderEconomyService.IsResearchLocked(hq, aircraft.Definition))
        {
            return CommanderResearchNeed.Describe(hq, aircraft.Definition);
        }

        if (!supply.HasSelectedCargo)
        {
            return "Nothing is loaded yet.";
        }

        if (supply.SelectedAirbase == null)
        {
            return "No airfield of yours can send it now.";
        }

        return !aircraft.Rotary && !supply.SelectedCargoSupportsAirdrop ? "Part of this cargo has no parachute." : string.Empty;
    }

    /// <summary>The free part of the screen beside the BUY panel, down to the selection.</summary>
    private Rect RoomBeside(bool overMap)
    {
        const float margin = CommanderPanelLayout.Margin;
        float left = Area.xMax + margin;
        float right = CommanderUiScale.Width - margin;
        if (!overMap
            && CommanderTacticalMapService.Instance?.TryGetOpenMapRect(out Rect map) == true
            && map.xMax > left)
        {
            right = Mathf.Min(right, map.x - margin);
        }

        float selection = CommanderOverlayUi.Instance?.SelectionHeight ?? 0f;
        float bottom = CommanderPanelLayout.Bottom - (selection > 0f ? selection + margin : 0f);
        return new Rect(left, CommanderPanelLayout.Top, Mathf.Max(0f, right - left), Mathf.Max(0f, bottom - CommanderPanelLayout.Top));
    }

    private void OpenCargoPanel()
    {
        CommanderSupplyHeliService.CargoAircraftOption? aircraft = Supply?.SelectedAircraft;
        FactionHQ? hq = CommanderGameAccess.GetLocalHq();
        if (aircraft == null || hq == null)
        {
            return;
        }

        CloseCargoPanel();
        cargoPanelOpen = TryOpenCargoPanel(aircraft, hq, overMap: false);
        if (!cargoPanelOpen && CommanderTacticalMapService.Instance?.IsOpen == true && TryOpenCargoPanel(aircraft, hq, overMap: true))
        {
            cargoPanelOpen = true;
            cargoPanelOverMap = true;
            CommanderTacticalMapService.Instance?.Close();
        }

        if (!cargoPanelOpen)
        {
            cargoListSlot = 0;
            cargoScroll = Vector2.zero;
        }
    }

    private bool TryOpenCargoPanel(CommanderSupplyHeliService.CargoAircraftOption aircraft, FactionHQ hq, bool overMap)
    {
        return CommanderCargoPanel.Open(
            aircraft.Definition,
            hq,
            Supply!.SelectedAirbase,
            CommanderSupplyHeliService.GetLoads(aircraft),
            RoomBeside(overMap),
            (_, unit) => CommanderSupplyHeliService.RefuseCargo(aircraft, unit),
            CommanderSupplyHeliService.GetCargoUnitCost,
            loads => Supply?.TakeLoads(aircraft, loads),
            ForgetCargoPanel);
    }

    private void ForgetCargoPanel()
    {
        cargoPanelOpen = false;
        cargoPanelOverMap = false;
    }

    private void CloseCargoPanel()
    {
        cargoListSlot = -1;
        if (cargoPanelOpen)
        {
            CommanderCargoPanel.Close();
        }

        ForgetCargoPanel();
    }

    /// <summary>Keeps NOWT's panel beside this one, and forgets it once it has closed itself.</summary>
    private void TickCargoPanel()
    {
        if (!cargoPanelOpen)
        {
            return;
        }

        if (cargoPanelOverMap && CommanderTacticalMapService.Instance?.IsOpen == true)
        {
            // The player opened the map again, and it would cover the panel.
            CloseCargoPanel();
            return;
        }

        CommanderCargoPanel.Move(RoomBeside(cargoPanelOverMap));
        if (!CommanderCargoPanel.IsOpen)
        {
            ForgetCargoPanel();
        }
    }

    private bool CarriesHook(AircraftDefinition definition)
    {
        if (!carriesHook.TryGetValue(definition, out bool hook))
        {
            hook = CommanderAirCommandService.BuildSlingLoadout(definition) != null;
            carriesHook[definition] = hook;
        }

        return hook;
    }

    /// <summary>Another aircraft was picked: a transport opens on its cargo, and a job it can't do is dropped.</summary>
    private void FitJobToAircraft()
    {
        CloseCargoPanel();
        AircraftDefinition? definition = service.SelectedOption?.Definition;
        bool cargo = definition != null && Supply?.SelectAircraft(definition) == true;
        if (cargo && GroupOf(definition!) == TransportGroup)
        {
            job = Job.Cargo;
        }
        else if ((job == Job.Cargo && !cargo) || (job == Job.Rescue && (definition == null || !CarriesHook(definition))))
        {
            job = Job.Flight;
        }
    }

    private void SelectJob(Job picked)
    {
        CloseCargoPanel();
        job = picked;
        openHardpointGroup = -1;
        if (picked != Job.Flight && service.SelectedOption != null)
        {
            Supply?.SelectAircraft(service.SelectedOption.Definition);
        }
    }

    /// <summary>The buttons after the flight's own tasks.</summary>
    private void DrawOtherTasks(Rect cargoButton, Rect rescueButton)
    {
        AircraftDefinition? definition = service.SelectedOption?.Definition;
        bool oldEnabled = GUI.enabled;
        GUI.enabled = oldEnabled && definition != null && Supply?.CanCarry(definition) == true;
        if (CommanderUiTheme.FitWordButton(cargoButton, CargoTask, job == Job.Cargo ? CommanderUiTheme.SelectedButton : CommanderUiTheme.Button))
        {
            SelectJob(Job.Cargo);
        }

        GUI.enabled = oldEnabled && definition != null && CarriesHook(definition);
        if (CommanderUiTheme.FitWordButton(rescueButton, RescueTask, job == Job.Rescue ? CommanderUiTheme.SelectedButton : CommanderUiTheme.Button))
        {
            SelectJob(Job.Rescue);
        }

        GUI.enabled = oldEnabled;
    }

    /// <summary>A cargo run from its load to the launch button.</summary>
    private void DrawCargoRun(Rect rect, float y, bool oldEnabled)
    {
        CommanderSupplyHeliService? supply = Supply;
        CommanderSupplyHeliService.CargoAircraftOption? aircraft = supply?.SelectedAircraft;
        if (supply == null || aircraft == null)
        {
            return;
        }

        float listTop = y + 20f;
        y = DrawLoad(rect, y, supply, aircraft);
        y = DrawDelivery(rect, y, supply, aircraft);
        y = DrawDeparture(rect, y, supply);

        string warning = CargoWarning(supply, aircraft);
        if (warning.Length > 0)
        {
            float height = CommanderUiTheme.WarningLabel.CalcHeight(new GUIContent(warning), rect.width) + 4f;
            GUI.Label(new Rect(rect.x, y, rect.width, height), warning, CommanderUiTheme.WarningLabel);
            y += height;
        }

        bool choosing = supply.AwaitingTargetSelection;
        string status = supply.StatusText.Length > 0 ? supply.StatusText : "Hold Shift on the click to send another run.";
        CommanderUiTheme.FitLineLabel(new Rect(rect.x, y, rect.width, 22f), status, choosing ? CommanderUiTheme.Label : CommanderUiTheme.MutedLabel);
        y += 24f;

        float cargo = CommanderSupplyHeliService.GetSelectedCargoCost(aircraft);
        float airframe = AirframeCost(aircraft.Definition);
        string aircraftPart = airframe > 0f ? $"Aircraft {CommanderEconomyService.FundsLabel(airframe)}" : "Aircraft from stock";
        CommanderUiTheme.FitLineLabel(new Rect(rect.x, y, rect.width, 22f), $"{aircraftPart}, cargo {CommanderEconomyService.FundsLabel(cargo)}", CommanderUiTheme.MutedLabel);
        y += 26f;
        DrawCost(new Rect(rect.x, y, rect.width - 226f, 40f), airframe + cargo);
        GUI.enabled = oldEnabled && (choosing || (cargoListSlot < 0 && warning.Length == 0));
        string label = choosing ? "CANCEL" : supply.AirdropDelivery ? "PICK THE DROP POINT ›" : "PICK THE LANDING ZONE ›";
        if (CommanderUiTheme.Press(new Rect(rect.xMax - 220f, y, 220f, 40f), label, choosing ? CommanderUiTheme.SelectedButton : CommanderUiTheme.PrimaryButton))
        {
            if (choosing)
            {
                supply.CancelTargetSelection();
            }
            else
            {
                CloseCargoPanel();
                supply.BeginSelectedCargoRun();
            }
        }

        GUI.enabled = oldEnabled;
        DrawPlainCargoList(new Rect(rect.x, listTop, rect.width, Mathf.Min(420f, rect.yMax - listTop)), supply, aircraft);
    }

    /// <summary>What is aboard, and the way into the cargo panel.</summary>
    private float DrawLoad(Rect rect, float y, CommanderSupplyHeliService supply, CommanderSupplyHeliService.CargoAircraftOption aircraft)
    {
        GUI.Label(new Rect(rect.x, y, rect.width, 18f), "CARGO", CommanderUiTheme.Caption);
        y += 20f;
        const float height = 92f;
        Rect box = new(rect.x, y, rect.width, height);
        if (Event.current.type == EventType.Repaint)
        {
            CommanderUiTheme.DrawListRow(box, supply.HasSelectedCargo, hovered: false);
            CommanderUiTheme.DrawOutline(box);
        }

        (int loads, float mass, string text) = CommanderSupplyHeliService.DescribeLoads(aircraft);
        string title = loads == 0 ? "Empty" : $"{loads} {(loads == 1 ? "load" : "loads")}, {UnitConverter.WeightReading(mass)}";
        CommanderUiTheme.FitLineLabel(new Rect(box.x + 12f, box.y + 8f, box.width - 136f, 28f), title, CommanderUiTheme.Figure);
        GUI.Label(new Rect(box.x + 12f, box.y + 40f, box.width - 24f, height - 44f), loads == 0 ? "Pick what it carries." : text, CommanderUiTheme.MutedLabel);
        if (CommanderUiTheme.Press(new Rect(box.xMax - 116f, box.y + 8f, 106f, 30f), cargoPanelOpen ? "CLOSE" : loads == 0 ? "LOAD" : "CHANGE", CommanderUiTheme.SelectedButton))
        {
            if (cargoPanelOpen)
            {
                CloseCargoPanel();
            }
            else
            {
                OpenCargoPanel();
            }
        }

        y += height + 6f;
        float third = rect.width / 3f;
        supply.IncludeEcm = CommanderUiTheme.Check(
            new Rect(rect.x, y, third - 6f, 28f), supply.IncludeEcm, new GUIContent("Jammer", "Fits a jammer on a free hardpoint, if this aircraft can carry one."), CommanderUiTheme.Toggle);
        supply.IncludeCountermeasures = CommanderUiTheme.Check(
            new Rect(rect.x + third, y, third - 6f, 28f), supply.IncludeCountermeasures, new GUIContent("Flares", "Fits flares and chaff on a free hardpoint."), CommanderUiTheme.Toggle);
        supply.FillRemainingHardpoints = CommanderUiTheme.Check(
            new Rect(rect.x + (third * 2f), y, third, 28f), supply.FillRemainingHardpoints, new GUIContent("Weapons", "Arms every hardpoint the cargo leaves free."), CommanderUiTheme.Toggle);
        return y + 36f;
    }

    private float DrawDeparture(Rect rect, float y, CommanderSupplyHeliService supply)
    {
        IReadOnlyList<CommanderSupplyHeliService.AirbaseOption> airbases = supply.AirbaseOptions;
        int selected = -1;
        for (int i = 0; i < airbases.Count; i++)
        {
            if (ReferenceEquals(airbases[i].Airbase, supply.SelectedAirbase))
            {
                selected = i;
            }
        }

        if (selected < 0 && airbases.Count > 0)
        {
            supply.SelectAirbase(0);
        }

        float height = 20f + (Mathf.Clamp(airbases.Count, 1, 3) * AirbaseRowHeight);
        y = DrawAirbaseRows(
            new Rect(rect.x, y, rect.width, height), "FROM AIRFIELD", airbases.Count, i => (airbases[i].Label, airbases[i].Ready, airbases[i].Distance), selected, supply.SelectAirbase);
        if (job != Job.Cargo)
        {
            return y;
        }

        supply.UseOtherAirfields = CommanderUiTheme.Check(
            new Rect(rect.x, y, rect.width, 28f),
            supply.UseOtherAirfields,
            new GUIContent("Use another airfield if this one is busy", "Off: the run waits for a free hangar here."),
            CommanderUiTheme.Toggle);
        return y + 32f;
    }

    /// <summary>Whose pilots, from where, and off it goes: a rescue helicopter needs no point to fly to.</summary>
    private void DrawRescue(Rect rect, float y, bool oldEnabled)
    {
        CommanderSupplyHeliService? supply = Supply;
        AircraftDefinition definition = service.SelectedOption!.Definition;
        if (supply == null)
        {
            return;
        }

        GUI.Label(new Rect(rect.x, y, rect.width, 18f), "WHOM", CommanderUiTheme.Caption);
        y += 20f;
        float half = (rect.width - 8f) * 0.5f;
        if (CommanderUiTheme.Press(
            new Rect(rect.x, y, half, 32f),
            new GUIContent("OUR PILOTS", "Each one brought back to a base you hold pays $10m."),
            rescueOwn ? CommanderUiTheme.SelectedButton : CommanderUiTheme.Button))
        {
            rescueOwn = !rescueOwn;
        }

        if (CommanderUiTheme.Press(
            new Rect(rect.x + half + 8f, y, half, 32f),
            new GUIContent("ENEMY PILOTS", "Each one brought back shows every enemy unit within 15 km of where they were found."),
            rescueEnemy ? CommanderUiTheme.SelectedButton : CommanderUiTheme.Button))
        {
            rescueEnemy = !rescueEnemy;
        }

        y += 40f;
        GUI.Label(new Rect(rect.x, y, rect.width, 44f), "It flies to each downed pilot, winches them aboard and brings them to your nearest base.", CommanderUiTheme.MutedLabel);
        y += 50f;
        y = DrawDeparture(rect, y, supply);

        FactionHQ? hq = CommanderGameAccess.GetLocalHq();
        string warning = CommanderEconomyService.IsResearchLocked(hq, definition) ? CommanderResearchNeed.Describe(hq, definition)
            : !rescueOwn && !rescueEnemy ? "Pick whose pilots it fetches."
            : supply.SelectedAirbase == null ? "No airfield of yours can send it now."
            : string.Empty;
        CommanderUiTheme.FitLineLabel(
            new Rect(rect.x, y, rect.width, 22f), warning.Length > 0 ? warning : service.StatusText, warning.Length > 0 ? CommanderUiTheme.WarningLabel : CommanderUiTheme.MutedLabel);
        y += 24f;
        float cost = AirframeCost(definition);
        DrawCost(new Rect(rect.x, y, rect.width - 196f, 40f), cost);
        GUI.enabled = oldEnabled && warning.Length == 0;
        if (CommanderUiTheme.Press(new Rect(rect.xMax - 190f, y, 190f, 40f), "LAUNCH ›", CommanderUiTheme.PrimaryButton))
        {
            CommanderRecoveryService.RecoveryMode whom = !rescueEnemy ? CommanderRecoveryService.RecoveryMode.Team
                : rescueOwn ? CommanderRecoveryService.RecoveryMode.Both
                : CommanderRecoveryService.RecoveryMode.Enemy;
            service.LaunchRescue(definition, supply.SelectedAirbase!, whom);
            list.Refresh();
        }

        GUI.enabled = oldEnabled;
    }

    /// <summary>One bay's loads as plain rows over the panel, for a game without NOWT's cargo panel.</summary>
    private void DrawPlainCargoList(Rect popup, CommanderSupplyHeliService supply, CommanderSupplyHeliService.CargoAircraftOption aircraft)
    {
        if (cargoListSlot < 0 || cargoListSlot >= aircraft.CargoSlots.Count)
        {
            return;
        }

        CommanderSupplyHeliService.CargoSlotOption slot = aircraft.CargoSlots[cargoListSlot];
        GUI.Box(popup, string.Empty, CommanderUiTheme.Window);
        (float mass, float limit) = CommanderSupplyHeliService.GetBayMass(aircraft.HardpointSets[slot.HardpointIndex], slot.SelectedMount);
        CommanderUiTheme.FitLineLabel(
            new Rect(popup.x + 12f, popup.y + 6f, popup.width - 190f, 28f),
            $"{slot.Label}  {UnitConverter.WeightReading(mass)} of {UnitConverter.WeightReading(limit)}",
            CommanderUiTheme.Label);
        if (aircraft.CargoSlots.Count > 1
            && CommanderUiTheme.Press(new Rect(popup.xMax - 172f, popup.y + 6f, 84f, 28f), "NEXT BAY", CommanderUiTheme.Button))
        {
            cargoListSlot = (cargoListSlot + 1) % aircraft.CargoSlots.Count;
            cargoScroll = Vector2.zero;
        }

        if (CommanderUiTheme.Press(new Rect(popup.xMax - 82f, popup.y + 6f, 74f, 28f), "DONE", CommanderUiTheme.SelectedButton))
        {
            cargoListSlot = -1;
            return;
        }

        Rect view = new(popup.x + 8f, popup.y + 40f, popup.width - 16f, popup.height - 48f);
        float content = (slot.Mounts.Count + 1) * CargoRowHeight;
        cargoScroll = GUI.BeginScrollView(view, cargoScroll, new Rect(0f, 0f, view.width - 18f, Mathf.Max(view.height, content)));
        if (CommanderUiTheme.Press(new Rect(0f, 0f, view.width - 20f, CargoRowHeight - 4f), "EMPTY THIS BAY", CommanderUiTheme.Button))
        {
            supply.SelectCargoMount(cargoListSlot, -1);
        }

        for (int i = 0; i < slot.Mounts.Count; i++)
        {
            if (CommanderUiTheme.Press(
                new Rect(0f, (i + 1) * CargoRowHeight, view.width - 20f, CargoRowHeight - 4f),
                CommanderSupplyHeliService.GetCargoRowLabel(slot.Mounts[i]),
                CommanderUiTheme.Button))
            {
                supply.AddCargo(cargoListSlot, i);
            }
        }

        GUI.EndScrollView();
    }
}
