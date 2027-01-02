using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// The AIR side of the BUY panel: buy an aircraft, say what it is for, arm it, launch it.
/// </summary>
/// <remarks>
/// The aircraft comes first, because its task, its loadout and its airfield all depend on it. The panel
/// is one of the three behind <see cref="CommanderBuyTabs"/>. The service knows more modes than there are
/// tasks here, because the enemy commander uses them all.
/// </remarks>
internal sealed partial class CommanderAirCommandUi
{
    internal const int WindowId = 0x434F4143;
    private const float Inset = CommanderUiTheme.Inside;

    /// <summary>An aircraft needs more lines than a vehicle, so this panel may grow taller than the others.</summary>
    private const float MostHeight = 820f;
    private const float MinListHeight = 206f;
    private const float OwnLoadoutHeight = 180f;
    private const float AirbaseRowHeight = 28f;
    private const float TaskRowHeight = 36f;

    private static readonly Vector2 MinSize = new(360f, 420f);

    private static GUIStyle? placeStyle;

    private readonly CommanderAirCommandService service;
    private readonly CommanderShopList list = new("air", opensWithAll: true);
    private Rect windowRect = new(0f, 0f, CommanderBuyTabs.PanelWidth, MostHeight);
    private Vector2 presetScroll;
    private Vector2 loadoutDropdownScroll;
    private Vector2 airbaseScroll;
    private bool revealed;
    private int openHardpointGroup = -1;
    private bool positionInitialized;

    private bool helpVisible;

    /// <summary>How tall the picked aircraft's part and the whole panel came out when they were last drawn.</summary>
    private float sortieHeight = 380f;
    private float wantedHeight = MostHeight;

    internal CommanderAirCommandUi(CommanderAirCommandService service)
    {
        this.service = service;
        Instance = this;
    }

    internal static CommanderAirCommandUi? Instance { get; private set; }

    internal bool Visible { get; private set; }

    internal Rect Area => CommanderWindowScale.Visual(WindowId, windowRect);

    internal void Toggle()
    {
        if (Visible)
        {
            Hide();
        }
        else
        {
            Show();
        }
    }

    internal void Show()
    {
        ShowInternal(null);
    }

    /// <summary>
    /// Opens the window armed for one set of hangar doors: the aircraft list becomes that hangar's
    /// own, so a landing pad offers helicopters and a hangar offers aeroplanes, and the sortie rolls
    /// out of those doors rather than out of whichever hangar the airbase felt like using.
    /// </summary>
    internal void ShowForHangar(Hangar hangar)
    {
        ShowInternal(hangar);
    }

    internal void Hide()
    {
        if (service.AwaitingAreaSelection)
        {
            service.CancelAreaSelection();
        }

        CloseHangarPanel();
        ownLoadouts = false;
        if (job == Job.Cargo)
        {
            Supply?.CancelTargetSelection();
        }

        Supply?.SetUiVisible(false);
        Visible = false;
        list.ReleaseKeyboard();
        EndRename();
        service.Close();
    }

    internal bool HandleMapKey()
    {
        if (!Visible)
        {
            return false;
        }

        Hide();
        return true;
    }

    internal void ResetPosition()
    {
        positionInitialized = false;
    }

    /// <summary>Enter on the buy button. A mission with an area to place is left to the mouse, and
    /// false hands the key to the next open shop. While a dropdown or an area pick is open the key
    /// goes nowhere, the same as the disabled button.</summary>
    internal bool PressBuy()
    {
        if (!Visible || job != Job.Flight || CommanderAirCommandService.RequiresMissionArea(service.SelectedMode))
        {
            return false;
        }

        if (openHardpointGroup < 0 && !service.AwaitingAreaSelection)
        {
            CloseHangarPanel();
            service.BeginAreaSelection();
        }

        return true;
    }

    internal void Tick()
    {
        if (Visible && !hangarPanelOverMap && CommanderTacticalMapService.Instance?.IsOpen != true)
        {
            _ = CommanderTacticalMapService.Instance?.Open();
        }

        Vector2 size = CommanderWindowScale.Size(WindowId, CommanderPanelLayout.SideSize(CommanderBuyTabs.PanelWidth, wantedHeight, Mathf.Max(MostHeight, sortieHeight + MinListHeight + 60f)), MinSize);
        if (!positionInitialized)
        {
            windowRect = CommanderPanelLayout.Left(size);
            positionInitialized = true;
        }
        else
        {
            windowRect.size = size;
            windowRect = CommanderWindowScale.Clamp(WindowId, windowRect);
        }

        TickHangarPanel();
    }

    internal bool ContainsScreenPoint(Vector2 screenPoint)
    {
        Vector2 guiPoint = CommanderUiScale.ScreenToGui(screenPoint);
        return Visible && (Area.Contains(guiPoint) || IsOnHangarPanel(guiPoint));
    }

    internal void Draw()
    {
        if (Visible)
        {
            windowRect = CommanderWindowScale.Window(WindowId, windowRect, DrawWindow, "Buy");
        }
    }

    /// <summary>The room for a caption and up to three airfields.</summary>
    private static float AirbasesHeight(int count)
    {
        return 18f + (Mathf.Clamp(count, 1, 3) * AirbaseRowHeight);
    }

    private void ShowInternal(Hangar? hangar)
    {
        bool wasVisible = Visible;
        Visible = true;
        service.Open(hangar);
        Supply?.SetUiVisible(true);
        Supply?.RefreshOptions();
        FitJobToAircraft();
        helpVisible = false;
        list.Refresh();
        service.LaunchCount = 1;
        presetScroll = Vector2.zero;
        airbaseScroll = Vector2.zero;
        openHardpointGroup = -1;
        if (wasVisible)
        {
            return;
        }

        // The mod's own map, not the game's fullscreen map, so picking an area stays inside the RTS layer.
        _ = CommanderTacticalMapService.Instance?.OpenForPlacement();
    }

    private void DrawWindow(int windowId)
    {
        CommanderUiTheme.DrawHelpButton(windowRect.width, ref helpVisible);
        if (CommanderUiTheme.CloseButton(windowRect.width))
        {
            Hide();
            return;
        }

        if (list.NeedsRows)
        {
            FillList();
        }

        bool oldEnabled = GUI.enabled;
        GUI.enabled = oldEnabled && openHardpointGroup < 0 && cargoListSlot < 0 && !service.AwaitingAreaSelection && Supply?.AwaitingTargetSelection != true;
        float y = CommanderUiTheme.TitleHeight;
        CommanderBuyTabs.Draw(CommanderBuyTabs.Kind.Air);
        if (helpVisible)
        {
            y += CommanderUiTheme.DrawHelpOverlay(
                new Rect(Inset, y, windowRect.width - (Inset * 2f), 104f),
                "Pick an aircraft, then its task, its loadout and the airfield it leaves from. The task picks a fitting loadout until you choose one yourself. A yellow line above the button says when the aircraft cannot do its task. An aircraft told to stay ready waits on the ground for your order. Cargo and Rescue need an aircraft with a hold or a sling hook.") + 8f;
        }

        float width = windowRect.width - (Inset * 2f);
        if (service.HangarFilter != null)
        {
            DrawPlace(new Rect(Inset, y, width, 30f));
            y += 38f;
        }

        float lower = service.SelectedOption != null ? sortieHeight + 6f + Inset : Inset;
        wantedHeight = y + Mathf.Max(MinListHeight, list.WantedHeight) + lower;
        float listHeight = Mathf.Max(MinListHeight, windowRect.height - y - lower);
        CommanderShopList.Row? clicked = list.Draw(
            new Rect(Inset, y, width, listHeight), service.SelectedOption?.Definition, "No airfield of yours can send an aircraft now.");
        if (clicked != null)
        {
            Select(clicked.Definition);
        }

        if (service.SelectedOption != null)
        {
            Rect sortie = new(Inset, y + listHeight + 6f, width, sortieHeight);
            float end = DrawSortie(sortie, oldEnabled);
            if (Event.current.type == EventType.Repaint)
            {
                sortieHeight = end - sortie.y;
            }
        }

        GUI.enabled = oldEnabled;
        CommanderUiTheme.KeepTooltip();
        GUI.DragWindow(new Rect(0f, 0f, windowRect.width - 128f, CommanderUiTheme.TitleHeight));
    }

    /// <summary>Which hangar the panel was opened from, with the way back to every airfield.</summary>
    private void DrawPlace(Rect rect)
    {
        const float buttonWidth = 120f;
        placeStyle ??= new GUIStyle(CommanderUiTheme.Caption) { alignment = TextAnchor.MiddleRight };
        CommanderUiTheme.FitLineLabel(new Rect(rect.x, rect.y, rect.width - buttonWidth - 10f, rect.height), service.GetHangarFilterLabel(), placeStyle);
        if (CommanderUiTheme.Press(new Rect(rect.xMax - buttonWidth, rect.y, buttonWidth, rect.height), "All airfields", CommanderUiTheme.Button))
        {
            service.SetHangarFilter(null);
            list.Refresh();
        }
    }

    private void FillList()
    {
        list.Clear();
        for (int i = 0; i < Groups.Length; i++)
        {
            list.AddGroup(Groups[i]);
        }

        FactionHQ? hq = CommanderGameAccess.GetLocalHq();
        bool draft = CommanderDraftService.IsDraftMission;
        for (int i = 0; i < service.Options.Count; i++)
        {
            AircraftDefinition definition = service.Options[i].Definition;
            int held = hq == null ? 0 : hq.GetUnitSupply(definition);
            float price = CommanderEconomyService.AirframePriceOf(definition, hq);
            string label = held > 0 ? $"{held} in stock" : draft ? "none left" : CommanderEconomyService.FundsLabel(price);
            string name = CommanderAirCommandService.GetAircraftLabel(definition);
            list.Add(new CommanderShopList.Row(definition, GroupOf(definition), name, label, GetReason(definition, hq, held, price), locked: CommanderEconomyService.IsResearchLocked(hq, definition))
            {
                Family = CommanderUnitFamilies.Of(definition, name),
                Cost = draft ? null : price,
                Held = held,
                HeldWord = "in stock",
            });
        }

        if (!revealed && service.SelectedOption != null)
        {
            revealed = true;
            list.Reveal(service.SelectedOption.Definition);
        }
    }

    private void Select(UnitDefinition definition)
    {
        for (int i = 0; i < service.Options.Count; i++)
        {
            if (ReferenceEquals(service.Options[i].Definition, definition) && i != service.SelectedOptionIndex)
            {
                service.SelectOption(i);
                service.LaunchCount = 1;
                airbaseScroll = Vector2.zero;
                presetScroll = Vector2.zero;
                openHardpointGroup = -1;
                FitJobToAircraft();
                return;
            }
        }
    }

    /// <summary>Everything about the picked aircraft, top to bottom: task, loadout, airfield, launch. Returns the y under it.</summary>
    private float DrawSortie(Rect rect, bool oldEnabled)
    {
        CommanderAirCommandService.AirMissionOption option = service.SelectedOption!;
        AircraftDefinition definition = option.Definition;
        int owned = CommanderShopDetail.CountOwned(definition);
        string name = CommanderAirCommandService.GetAircraftLabel(definition);
        float y = CommanderShopDetail.DrawHead(rect, name, owned > 0 ? $"You have {owned}" : GroupOf(definition), definition.description);
        y = CommanderShopDetail.DrawSupply(rect, y, CommanderGameAccess.GetLocalHq(), definition) + 4f;
        y = DrawTask(rect, y);
        if (job == Job.Cargo)
        {
            return DrawCargoRun(rect, y, oldEnabled);
        }

        if (job == Job.Rescue)
        {
            return DrawRescue(rect, y, oldEnabled);
        }

        FactionHQ? hq = CommanderGameAccess.GetLocalHq();
        string warning = CommanderEconomyService.IsResearchLocked(hq, definition) ? CommanderResearchNeed.Describe(hq, definition)
            : CommanderShopDetail.NoRoom(hq, definition) is string full ? CommanderShopDetail.Explain(hq, definition, full)
            : service.LaunchWarning;
        y = DrawLoadoutSection(rect.x, y, rect.width, OwnLoadoutHeight, out Rect loadoutPanel);
        y = DrawAirbaseSection(rect.x, y, rect.width, AirbasesHeight(service.Airbases.Count));
        y = CommanderShopDetail.DrawNote(rect, y, warning, warning: true);
        if (service.AwaitingAreaSelection || service.WaitingInFlights > 0 || service.StatusText.Length > 0)
        {
            DrawStatus(new Rect(rect.x, y, rect.width, 20f));
            y += 22f;
        }

        y += 3f;
        DrawLaunch(new Rect(rect.x, y, rect.width, CommanderShopDetail.BuyRowHeight), oldEnabled);
        GUI.enabled = oldEnabled;
        DrawLoadoutDropdown(loadoutPanel);
        return y + CommanderShopDetail.BuyRowHeight;
    }

    private void DrawStatus(Rect rect)
    {
        int waiting = service.WaitingInFlights;
        if (service.AwaitingAreaSelection)
        {
            CommanderUiTheme.FitLineLabel(rect, "Click the area on the map or on the ground.", CommanderUiTheme.Label);
        }
        else if (waiting > 0)
        {
            CommanderUiTheme.FitLineLabel(new Rect(rect.x, rect.y, rect.width - 96f, rect.height), $"{waiting} more leave when the runway is free.", CommanderUiTheme.MutedLabel);
            if (CommanderUiTheme.Press(new Rect(rect.xMax - 90f, rect.y, 90f, rect.height), "Call off", CommanderUiTheme.ChromeButton))
            {
                service.CancelWaitingFlights();
            }
        }
        else
        {
            CommanderUiTheme.FitLineLabel(rect, service.StatusText, CommanderUiTheme.MutedLabel);
        }
    }

    private void DrawLaunch(Rect rect, bool oldEnabled)
    {
        FactionHQ? hq = CommanderGameAccess.GetLocalHq();
        bool choosing = service.AwaitingAreaSelection;
        const float buttonWidth = 170f;
        bool full = !choosing && CommanderShopDetail.NoRoom(hq, service.SelectedOption?.Definition) != null;
        bool raising = full && CommanderSupplyRaise.DrawButton(new Rect(rect.x, rect.y, rect.width - buttonWidth - 8f, rect.height), hq, service.SelectedOption?.Definition);
        if (!raising && !CommanderNetwork.IsGuest)
        {
            service.LaunchCount = CommanderShopDetail.DrawHowMany(rect.x, rect.y, rect.height, service.LaunchCount, CommanderAirCommandService.MostInFlight);
        }

        // The number being decided on stands beside the button that spends it.
        float supply = service.GetMissingSupplyCost();
        float cost = (service.SelectedLaunchCost * service.LaunchCount) + supply;
        string breakdown = supply > 0f
            ? $"{service.GetLaunchCostLabel()}  |  plus {CommanderEconomyService.FundsLabel(supply)} for fuel and ammo the depots here lack"
            : service.GetLaunchCostLabel();
        float priceX = rect.x + CommanderShopDetail.HowManyWidth + 12f;
        if (!raising)
        {
            GUI.Label(new Rect(priceX, rect.y, rect.xMax - buttonWidth - 8f - priceX, rect.height), new GUIContent(cost <= 0f ? "Free" : CommanderEconomyService.FundsLabel(cost), breakdown), CommanderUiTheme.Figure);
        }

        if (!choosing && service.SelectedOption is { } locked && CommanderEconomyService.IsResearchLocked(hq, locked.Definition))
        {
            CommanderResearchNeed.DrawButton(new Rect(rect.xMax - buttonWidth, rect.y, buttonWidth, rect.height), hq, locked.Definition);
            return;
        }

        GUI.enabled = oldEnabled && (choosing || (!full && openHardpointGroup < 0 && service.CanLaunchSelected));
        string label = choosing ? "Cancel"
            : CommanderAirCommandService.RequiresMissionArea(service.SelectedMode) ? "Pick area ›"
            : "Launch ›";
        if (CommanderUiTheme.Press(new Rect(rect.xMax - buttonWidth, rect.y, buttonWidth, rect.height), label, choosing ? CommanderUiTheme.SelectedButton : CommanderUiTheme.PrimaryButton))
        {
            if (choosing)
            {
                service.CancelAreaSelection();
            }
            else
            {
                CloseHangarPanel();
                service.BeginAreaSelection();
                list.Refresh();
            }
        }
    }

    /// <summary>What the aircraft is for, then how high and how far around the point it works.</summary>
    private float DrawTask(Rect rect, float y)
    {
        const int columns = 3;
        float width = (rect.width - (6f * (columns - 1))) / columns;
        Rect Place(int i)
        {
            return new Rect(rect.x + ((i % columns) * (width + 6f)), y + ((i / columns) * TaskRowHeight), width, TaskRowHeight - 4f);
        }

        int tasks = CommanderAirTasks.All.Length;
        for (int i = 0; i < tasks; i++)
        {
            CommanderAirTasks.Task task = CommanderAirTasks.All[i];
            bool picked = job == Job.Flight && service.SelectedMode == task.Mode;
            if (CommanderUiTheme.Press(Place(i), new GUIContent(task.Label, task.Tooltip), picked ? CommanderUiTheme.SelectedButton : CommanderUiTheme.Button))
            {
                SelectJob(Job.Flight);
                service.SelectMode(task.Mode);
            }
        }

        DrawOtherTasks(Place(tasks), Place(tasks + 1));
        y += (((tasks + 1 + columns) / columns) * TaskRowHeight) + 2f;
        if (job != Job.Flight || !CommanderAirCommandService.RequiresMissionArea(service.SelectedMode))
        {
            return y;
        }

        float sliderWidth = rect.width - 96f - 90f;
        if (service.SupportsTargetAltitude())
        {
            GUI.Label(new Rect(rect.x, y, 96f, 24f), "Height", CommanderUiTheme.MutedLabel);
            float altitude = AltitudeSlider(new Rect(rect.x + 96f, y + 7f, sliderWidth, 12f), service.SelectedTargetAltitude);
            if (altitude != 0f)
            {
                service.StepTargetAltitude(altitude);
            }

            CommanderUiTheme.FitLineLabel(new Rect(rect.xMax - 80f, y, 80f, 24f), CommanderAirCommandService.FormatTargetAltitude(service.SelectedTargetAltitude), CommanderUiTheme.Label);
            y += 24f;
        }

        GUI.Label(new Rect(rect.x, y, 96f, 24f), "Area", CommanderUiTheme.MutedLabel);
        float radius = RadiusSlider(new Rect(rect.x + 96f, y + 7f, sliderWidth, 12f), service.SelectedMissionRadiusKm);
        if (radius != 0f)
        {
            service.StepMissionRadius(radius);
        }

        CommanderUiTheme.FitLineLabel(new Rect(rect.xMax - 80f, y, 80f, 24f), $"{service.SelectedMissionRadiusKm:0} km", CommanderUiTheme.Label);
        y += 26f;
        if (service.SelectedMode == CommanderAirCommandService.AirCommandMode.AirGuard)
        {
            CommanderAirCommandService.TargetOrdnance = CommanderUiTheme.Check(
                new Rect(rect.x, y, rect.width, 26f), CommanderAirCommandService.TargetOrdnance, "Shoot at missiles too", CommanderUiTheme.Toggle);
            y += 32f;
        }

        if (service.SelectedOption != null && CommanderAirCommandService.IsRotaryAirframe(service.SelectedOption.Definition))
        {
            CommanderSettings.HeloMissionFollowRoads = CommanderUiTheme.Check(
                new Rect(rect.x, y, rect.width, 28f),
                CommanderSettings.HeloMissionFollowRoads,
                new GUIContent("Follow roads on long flights", "Off: helicopters fly the straight line."),
                CommanderUiTheme.Toggle);
            y += 32f;
        }

        return y;
    }

    /// <summary>
    /// What is loaded, with the way into NOWT's weapon picker. Without that picker: the ready-made
    /// loadouts, which are one click, or every set of hardpoints by hand. The second
    /// starts from the loadout chosen in the first.
    /// </summary>
    private float DrawLoadoutSection(float x, float y, float width, float height, out Rect loadoutPanel)
    {
        if (!ownLoadouts && CommanderLoadoutPanel.Panel.Works)
        {
            loadoutPanel = default;
            return DrawLoadoutBox(new Rect(x, y, width, height));
        }

        float half = width * 0.5f;
        bool presets = !service.AdvancedLoadout;
        if (CommanderUiTheme.PressTab(new Rect(x, y, half, 26f), "Loadouts", presets))
        {
            service.SetAdvancedLoadout(false);
            presetScroll = Vector2.zero;
        }

        if (CommanderUiTheme.PressTab(new Rect(x + half, y, half, 26f), new GUIContent("Choose weapons", "Sets every hardpoint by hand, starting from the loadout that is picked."), !presets))
        {
            service.SetAdvancedLoadout(true);
            pylonScroll = Vector2.zero;
        }

        y += 32f;

        // Another aircraft or the other tab takes the row away, and the keyboard must come back.
        if (renamingPreset != null && (service.AdvancedLoadout || !service.HasPreset(renamingPreset)))
        {
            EndRename();
        }

        loadoutPanel = new Rect(x, y, width, height);
        GUI.Box(loadoutPanel, string.Empty, CommanderUiTheme.Inset);
        if (presets)
        {
            DrawPresetList(loadoutPanel);
        }
        else
        {
            DrawPylonLoadout(loadoutPanel);
        }

        return y + height + 8f;
    }

    /// <summary>Where it leaves from. One row when the panel was opened from a hangar.</summary>
    private float DrawAirbaseSection(float x, float y, float width, float height)
    {
        return DrawAirbaseRows(
            new Rect(x, y, width, height),
            service.HangarFilter != null ? "From hangar" : "From airfield",
            service.Airbases.Count,
            i => (service.Airbases[i].Label, service.Airbases[i].Ready, service.Airbases[i].Distance),
            service.SelectedAirbaseIndex,
            service.SelectAirbase);
    }

    /// <summary>A caption over the airfields to choose from, nearest view first. Returns the y under them.</summary>
    private float DrawAirbaseRows(
        Rect rect, string caption, int count, System.Func<int, (string Label, bool Ready, float Distance)> airbaseAt, int selected, System.Action<int> select)
    {
        GUI.Label(new Rect(rect.x, rect.y, rect.width, 22f), caption, CommanderUiTheme.Caption);
        placeStyle ??= new GUIStyle(CommanderUiTheme.Caption) { alignment = TextAnchor.MiddleRight };
        GUI.Label(new Rect(rect.x, rect.y, rect.width - 10f, 22f), "Distance from your view", placeStyle);
        Rect view = new(rect.x, rect.y + 24f, rect.width, rect.height - 24f);
        float content = count * AirbaseRowHeight;
        bool scrolls = content > view.height + 1f;
        float rowWidth = view.width - (scrolls ? 12f : 0f);
        if (count == 0)
        {
            GUI.Label(new Rect(rect.x, view.y, rect.width, 24f), "No airfield of yours can take it.", CommanderUiTheme.WarningLabel);
        }

        airbaseScroll = GUI.BeginScrollView(view, airbaseScroll, new Rect(0f, 0f, rowWidth, Mathf.Max(content, view.height)));
        for (int i = 0; i < count; i++)
        {
            (string label, bool ready, float distance) = airbaseAt(i);
            Rect row = new(0f, i * AirbaseRowHeight, rowWidth, AirbaseRowHeight);
            if (GUI.Button(row, GUIContent.none, GUIStyle.none))
            {
                select(i);
            }

            if (Event.current.type == EventType.Repaint)
            {
                CommanderUiTheme.DrawListRow(row, i == selected, row.Contains(Event.current.mousePosition));
            }

            const float distanceWidth = 90f;
            CommanderUiTheme.FitLineLabel(new Rect(row.x + 10f, row.y, row.width - distanceWidth - 24f, row.height), ready ? label : $"{label} (busy)", CommanderUiTheme.Label);
            GUI.Label(new Rect(row.xMax - distanceWidth - 10f, row.y, distanceWidth, row.height), UnitConverter.DistanceReading(distance) ?? $"{distance:F0} m", placeStyle);
        }

        GUI.EndScrollView();
        return rect.yMax + 6f;
    }
}
