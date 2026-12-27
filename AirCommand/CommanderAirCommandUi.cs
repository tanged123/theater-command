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
    private const int MissionWindowId = 0x434F414D;
    private const int DetailSlot = 2;
    private const float DefaultDetailWidth = 440f;
    private const float MinDetailWidth = 380f;
    private const float MinLoadoutHeight = 180f;
    private const float AirbaseRowHeight = 28f;

    private static readonly Vector2 MinSize = new(740f, 700f);
    private static readonly Vector2 MinMissionSize = new(300f, 160f);

    private static GUIStyle? placeStyle;

    private readonly CommanderAirCommandService service;
    private readonly CommanderShopList list = new("air");
    private readonly List<Aircraft> missionAircraft = new();
    private readonly List<Aircraft> idleAircraft = new();
    private Rect windowRect = new(0f, 0f, 820f, 760f);
    private float missionContentHeight = 160f;
    private Vector2 presetScroll;
    private Vector2 loadoutDropdownScroll;
    private Vector2 airbaseScroll;
    private bool revealed;
    private int openHardpointGroup = -1;
    private bool positionInitialized;

    private bool helpVisible;
    private Rect missionWindowRect;
    private Vector2 missionScroll;
    private bool missionPositionInitialized;
    private bool openedMap;

    internal CommanderAirCommandUi(CommanderAirCommandService service)
    {
        this.service = service;
        Instance = this;
    }

    internal static CommanderAirCommandUi? Instance { get; private set; }

    internal bool Visible { get; private set; }

    internal Rect Area => CommanderWindowScale.Visual(WindowId, windowRect);

    /// <summary>The TRANSPORT button's handoff: cargo runs have their own planner (SUPPLY RUN), and
    /// the overlay that owns both windows supplies how to open it on an airframe.</summary>
    internal System.Action<AircraftDefinition?>? OpenTransport { get; set; }

    // The mission list is its own window: it outlives the AIR COMMAND window so the player can see
    // and re-task what is already flying without reopening the whole launch panel. It starts
    // closed — at mission start there is nothing flying for it to list.
    internal bool MissionsVisible { get; private set; }

    internal void ShowMissions()
    {
        MissionsVisible = true;
    }

    internal void ToggleMissions()
    {
        MissionsVisible = !MissionsVisible;
    }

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

        Visible = false;
        list.ReleaseKeyboard();
        EndRename();
        service.SetUiVisible(false);
        service.SetHangarFilter(null);

        // Only put the map away if this window is what put it up, and only when the player was not
        // running the tactical map anyway.
        if (openedMap && !CommanderSettings.ShowTacticalMap)
        {
            CommanderTacticalMapService.Instance?.Close();
        }

        openedMap = false;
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
        missionPositionInitialized = false;
    }

    /// <summary>Enter on the buy button. A mission with an area to place is left to the mouse, and
    /// false hands the key to the next open shop. While a dropdown or an area pick is open the key
    /// goes nowhere, the same as the disabled button.</summary>
    internal bool PressBuy()
    {
        if (!Visible || CommanderAirCommandService.RequiresMissionArea(service.SelectedMode))
        {
            return false;
        }

        if (openHardpointGroup < 0 && !service.AwaitingAreaSelection)
        {
            service.BeginAreaSelection();
        }

        return true;
    }

    internal void Tick()
    {
        if (Visible && CommanderTacticalMapService.Instance?.IsOpen != true)
        {
            openedMap |= CommanderTacticalMapService.Instance?.Open() == true;
        }

        Vector2 size = CommanderWindowScale.Size(WindowId, CommanderPanelLayout.SideSize(CommanderBuyTabs.PanelWidth), MinSize);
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

        // Edges and grip like AIR COMMAND: width and height drag on their own, the list fills what is left.
        Vector2 missionSize = CommanderWindowScale.Size(
            MissionWindowId,
            new Vector2(326f, Mathf.Min(missionContentHeight, (CommanderUiScale.Height - 64f) / CommanderWindowScale.Get(MissionWindowId))),
            MinMissionSize);
        if (!missionPositionInitialized)
        {
            // Beside the AIR COMMAND window rather than against the right edge, which the tactical map uses.
            missionWindowRect = new Rect(
                Mathf.Min(windowRect.xMax + 8f, Mathf.Max(12f, CommanderUiScale.Width - missionSize.x - 16f)),
                52f,
                missionSize.x,
                missionSize.y);
            missionPositionInitialized = true;
        }
        else
        {
            missionWindowRect.size = missionSize;
            missionWindowRect = CommanderWindowScale.Clamp(MissionWindowId, missionWindowRect);
        }

        service.CollectMissionAircraft(missionAircraft);
        if (Visible || MissionsVisible)
        {
            // Scans every faction unit, so keep it to the frames the list is actually shown.
            service.CollectIdleAircraft(idleAircraft);
        }
    }

    internal bool ContainsScreenPoint(Vector2 screenPoint)
    {
        Vector2 guiPoint = CommanderUiScale.ScreenToGui(screenPoint);
        return (Visible && CommanderWindowScale.Visual(WindowId, windowRect).Contains(guiPoint))
            || (MissionsVisible && CommanderWindowScale.Visual(MissionWindowId, missionWindowRect).Contains(guiPoint));
    }

    internal void Draw()
    {
        if (!Visible && !MissionsVisible)
        {
            return;
        }

        SetBlockingRects();
        if (Visible)
        {
            windowRect = CommanderWindowScale.Window(WindowId, windowRect, DrawWindow, "BUY");
        }

        if (MissionsVisible)
        {
            missionWindowRect = CommanderWindowScale.Window(MissionWindowId, missionWindowRect, DrawMissionWindow, "AIR MISSIONS");
        }

        SetBlockingRects();
    }

    private void ShowInternal(Hangar? hangar)
    {
        bool wasVisible = Visible;
        Visible = true;
        service.SetUiVisible(true);
        service.SetHangarFilter(hangar);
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
        openedMap = CommanderTacticalMapService.Instance?.OpenForPlacement() == true;
    }

    /// <summary>A window that is not drawn must not swallow an area-selection click, so a hidden one
    /// hands over an empty rect rather than its last position.</summary>
    private void SetBlockingRects()
    {
        service.SetAreaSelectionBlockingRects(
            Visible ? CommanderWindowScale.Visual(WindowId, windowRect) : default,
            MissionsVisible ? CommanderWindowScale.Visual(MissionWindowId, missionWindowRect) : default);
    }

    private void DrawWindow(int windowId)
    {
        CommanderUiTheme.DrawHelpButton(windowRect.width, ref helpVisible);
        if (CommanderUiTheme.Press(new Rect(windowRect.width - 34f, 3f, 26f, 22f), "X", CommanderUiTheme.ChromeButton))
        {
            Hide();
            return;
        }

        if (list.NeedsRows)
        {
            FillList();
        }

        bool oldEnabled = GUI.enabled;
        GUI.enabled = oldEnabled && openHardpointGroup < 0 && !service.AwaitingAreaSelection;
        float y = 36f;
        if (helpVisible)
        {
            y += CommanderUiTheme.DrawHelpOverlay(
                new Rect(12f, y, windowRect.width - 24f, 104f),
                "Pick an aircraft, then its task, its loadout and the airfield it leaves from. The task picks a fitting loadout until you choose one yourself. A yellow line above the button says when the aircraft cannot do its task. An aircraft told to stay ready waits on the ground for your order.") + 10f;
        }

        DrawPlace(new Rect(320f, y, windowRect.width - 332f, 26f));
        y = CommanderBuyTabs.Draw(y, windowRect.width, CommanderBuyTabs.Kind.Air);
        float maxDetail = windowRect.width - 320f;
        float detailWidth = CommanderWindowScale.Section(WindowId, DetailSlot, DefaultDetailWidth, MinDetailWidth, maxDetail);
        float height = windowRect.height - y - 14f;
        CommanderShopList.Row? clicked = list.Draw(
            new Rect(12f, y, windowRect.width - 24f - detailWidth - 14f, height), service.SelectedOption?.Definition, "No airfield of yours can send an aircraft now.");
        if (clicked != null)
        {
            Select(clicked.Definition);
        }

        Rect right = new(windowRect.width - 12f - detailWidth, y, detailWidth, height);
        CommanderWindowScale.Splitter(WindowId, DetailSlot, new Rect(right.x - 11f, y, 8f, height), alongX: true, inverted: true, detailWidth, MinDetailWidth, maxDetail);
        if (service.SelectedOption != null)
        {
            DrawSortie(right, oldEnabled);
        }

        GUI.enabled = oldEnabled;
        CommanderUiTheme.DrawTooltip(new Rect(0f, 0f, windowRect.width, windowRect.height));
        GUI.DragWindow(new Rect(0f, 0f, windowRect.width - 72f, 28f));
    }

    /// <summary>Which hangar the panel was opened from, with the way back to every airfield.</summary>
    private void DrawPlace(Rect rect)
    {
        if (service.HangarFilter == null)
        {
            return;
        }

        const float buttonWidth = 130f;
        placeStyle ??= new GUIStyle(CommanderUiTheme.Caption) { alignment = TextAnchor.MiddleRight };
        CommanderUiTheme.FitLineLabel(new Rect(rect.x, rect.y, rect.width - buttonWidth - 10f, rect.height), service.GetHangarFilterLabel().ToUpperInvariant(), placeStyle);
        if (CommanderUiTheme.Press(new Rect(rect.xMax - buttonWidth, rect.y, buttonWidth, rect.height), "ALL AIRFIELDS", CommanderUiTheme.Button))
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
            list.Add(new CommanderShopList.Row(definition, GroupOf(definition), CommanderAirCommandService.GetAircraftLabel(definition), label, GetReason(definition, hq, held, price)));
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
                return;
            }
        }
    }

    /// <summary>Everything about the picked aircraft, top to bottom: task, loadout, airfield, launch.</summary>
    private void DrawSortie(Rect rect, bool oldEnabled)
    {
        CommanderAirCommandService.AirMissionOption option = service.SelectedOption!;
        AircraftDefinition definition = option.Definition;
        float y = CommanderShopDetail.DrawHead(rect, definition, CommanderAirCommandService.GetAircraftLabel(definition), GroupOf(definition), 76f);
        int owned = CommanderShopDetail.CountOwned(definition);
        y = CommanderShopDetail.DrawFact(rect, y, "You have", owned == 0 ? "none" : owned.ToString(System.Globalization.CultureInfo.InvariantCulture));
        y = DrawTask(rect, y);

        string warning = service.LaunchWarning;
        float warningHeight = warning.Length > 0
            ? CommanderUiTheme.WarningLabel.CalcHeight(new GUIContent(warning), rect.width) + 4f
            : 0f;
        const float buttonBlock = 34f + 24f + 44f;
        float airbaseHeight = 20f + (Mathf.Clamp(service.Airbases.Count, 1, 3) * AirbaseRowHeight);
        float loadoutHeight = Mathf.Max(MinLoadoutHeight, rect.yMax - y - 24f - 32f - airbaseHeight - 8f - buttonBlock - warningHeight - 8f);
        y = DrawLoadoutSection(rect.x, y, rect.width, loadoutHeight, out Rect loadoutPanel);
        y = DrawAirbaseSection(rect.x, y, rect.width, airbaseHeight);
        if (!CommanderNetwork.IsGuest)
        {
            service.LaunchCount = CommanderShopDetail.DrawHowMany(rect, y, service.LaunchCount, CommanderAirCommandService.MostInFlight);
        }

        y += 34f;
        if (warning.Length > 0)
        {
            GUI.Label(new Rect(rect.x, y, rect.width, warningHeight), warning, CommanderUiTheme.WarningLabel);
            y += warningHeight;
        }

        DrawStatus(new Rect(rect.x, y, rect.width, 22f));
        y += 24f;
        DrawLaunch(new Rect(rect.x, y, rect.width, 40f), oldEnabled);
        GUI.enabled = oldEnabled;
        DrawLoadoutDropdown(loadoutPanel);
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
            if (CommanderUiTheme.Press(new Rect(rect.xMax - 90f, rect.y, 90f, rect.height), "CALL OFF", CommanderUiTheme.ChromeButton))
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
        // The number being decided on stands beside the button that spends it.
        float cost = service.SelectedLaunchCost * service.LaunchCount;
        GUI.Label(new Rect(rect.x, rect.y, rect.width - 196f, rect.height), new GUIContent(cost <= 0f ? "Free" : CommanderEconomyService.FundsLabel(cost), service.GetLaunchCostLabel()), CommanderUiTheme.Figure);
        bool choosing = service.AwaitingAreaSelection;
        GUI.enabled = oldEnabled && (choosing || (openHardpointGroup < 0 && service.CanLaunchSelected));
        string label = choosing ? "CANCEL"
            : CommanderAirCommandService.RequiresMissionArea(service.SelectedMode) ? "PICK AREA ›"
            : "LAUNCH ›";
        if (CommanderUiTheme.Press(new Rect(rect.xMax - 190f, rect.y, 190f, rect.height), label, choosing ? CommanderUiTheme.SelectedButton : CommanderUiTheme.PrimaryButton))
        {
            if (choosing)
            {
                service.CancelAreaSelection();
            }
            else
            {
                service.BeginAreaSelection();
                list.Refresh();
            }
        }
    }

    /// <summary>What the aircraft is for, then how high and how far around the point it works.</summary>
    private float DrawTask(Rect rect, float y)
    {
        GUI.Label(new Rect(rect.x, y, rect.width, 18f), "TASK", CommanderUiTheme.Caption);
        y += 20f;
        const int columns = 4;
        float width = (rect.width - (6f * (columns - 1))) / columns;
        for (int i = 0; i <= Tasks.Length; i++)
        {
            Rect button = new(rect.x + ((i % columns) * (width + 6f)), y + ((i / columns) * 34f), width, 30f);
            if (i == Tasks.Length)
            {
                // Not a task of the launch: cargo runs and pilot rescue are planned in their own panel.
                if (CommanderUiTheme.FitWordButton(button, new GUIContent("CARGO", "Carries vehicles, supplies or troops, or brings home a downed pilot. Opens the transport planner with this aircraft."), CommanderUiTheme.Button))
                {
                    OpenTransport?.Invoke(service.SelectedOption?.Definition);
                }

                continue;
            }

            (CommanderAirCommandService.AirCommandMode mode, string label, string tooltip) = Tasks[i];
            if (CommanderUiTheme.FitWordButton(button, new GUIContent(label, tooltip), service.SelectedMode == mode ? CommanderUiTheme.SelectedButton : CommanderUiTheme.Button))
            {
                service.SelectMode(mode);
                openHardpointGroup = -1;
            }
        }

        y += (((Tasks.Length + columns) / columns) * 34f) + 4f;
        if (!CommanderAirCommandService.RequiresMissionArea(service.SelectedMode))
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
            y += 28f;
        }

        GUI.Label(new Rect(rect.x, y, 96f, 24f), "Area", CommanderUiTheme.MutedLabel);
        float radius = RadiusSlider(new Rect(rect.x + 96f, y + 7f, sliderWidth, 12f), service.SelectedMissionRadiusKm);
        if (radius != 0f)
        {
            service.StepMissionRadius(radius);
        }

        CommanderUiTheme.FitLineLabel(new Rect(rect.xMax - 80f, y, 80f, 24f), $"{service.SelectedMissionRadiusKm:0} km", CommanderUiTheme.Label);
        y += 28f;
        if (service.SelectedMode == CommanderAirCommandService.AirCommandMode.AirGuard)
        {
            CommanderAirCommandService.TargetOrdnance = CommanderUiTheme.Check(
                new Rect(rect.x, y, rect.width, 28f), CommanderAirCommandService.TargetOrdnance, "Shoot at missiles too", CommanderUiTheme.Toggle);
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
    /// The ready-made loadouts, which are one click, or every set of hardpoints by hand. The second
    /// starts from the loadout chosen in the first.
    /// </summary>
    private float DrawLoadoutSection(float x, float y, float width, float height, out Rect loadoutPanel)
    {
        float half = width * 0.5f;
        bool presets = !service.AdvancedLoadout;
        if (CommanderUiTheme.PressTab(new Rect(x, y, half, 26f), "LOADOUTS", presets))
        {
            service.SetAdvancedLoadout(false);
            presetScroll = Vector2.zero;
        }

        if (CommanderUiTheme.PressTab(new Rect(x + half, y, half, 26f), new GUIContent("CHOOSE WEAPONS", "Sets every hardpoint by hand, starting from the loadout that is picked."), !presets))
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
        GUI.Label(new Rect(x, y, width, 18f), service.HangarFilter != null ? "FROM HANGAR" : "FROM AIRFIELD", CommanderUiTheme.Caption);
        Rect view = new(x, y + 20f, width, height - 20f);
        float content = service.Airbases.Count * AirbaseRowHeight;
        bool scrolls = content > view.height + 1f;
        float rowWidth = view.width - (scrolls ? 16f : 0f);
        if (service.Airbases.Count == 0)
        {
            GUI.Label(new Rect(x, view.y, width, 24f), "No airfield of yours can take it.", CommanderUiTheme.WarningLabel);
        }

        airbaseScroll = GUI.BeginScrollView(view, airbaseScroll, new Rect(0f, 0f, rowWidth, Mathf.Max(content, view.height)));
        for (int i = 0; i < service.Airbases.Count; i++)
        {
            CommanderAirCommandService.AirbaseOption airbase = service.Airbases[i];
            Rect row = new(0f, i * AirbaseRowHeight, rowWidth, AirbaseRowHeight);
            if (GUI.Button(row, GUIContent.none, GUIStyle.none))
            {
                service.SelectAirbase(i);
            }

            bool picked = i == service.SelectedAirbaseIndex;
            if (Event.current.type == EventType.Repaint)
            {
                CommanderUiTheme.DrawListRow(row, picked, row.Contains(Event.current.mousePosition));
            }

            const float distanceWidth = 90f;
            placeStyle ??= new GUIStyle(CommanderUiTheme.Caption) { alignment = TextAnchor.MiddleRight };
            CommanderUiTheme.FitLineLabel(new Rect(row.x + 10f, row.y, row.width - distanceWidth - 24f, row.height), airbase.Ready ? airbase.Label : $"{airbase.Label} (busy)", CommanderUiTheme.Label);
            GUI.Label(new Rect(row.xMax - distanceWidth - 10f, row.y, distanceWidth, row.height), UnitConverter.DistanceReading(airbase.Distance) ?? $"{airbase.Distance:F0} m", placeStyle);
        }

        GUI.EndScrollView();
        return y + height + 8f;
    }
}
