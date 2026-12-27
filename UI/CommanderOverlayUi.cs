using System;
using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

internal sealed partial class CommanderOverlayUi : ICommanderActivate, ICommanderDeactivate, ICommanderTickActive, ICommanderResetSession
{
    // The UNIT LIST (pins) window and its PINS launcher are hidden; the code
    // is kept. Set to true to bring them back.

    // Window ids must be unique across the mod: IMGUI draws only one window per id, so a clash
    // reads as one window closing the other (UNIT SYSTEMS shared the depot's).
    private const int RadarWindowId = 0x434F5253;
    private const int SettingsWindowId = 0x434F4D53;
    private const int SelectionBarScaleId = 0x434F4D5A;

    private const float LoadoutRowHeight = 22f;
    private const float SupplyRowHeight = 92f;
    private const float StructureRowHeight = 64f;
    private const float HangarRowHeight = 62f;
    private const float CargoRunRowHeight = 62f;
    private const float SlingRowHeight = 94f;
    private const float DepotRowHeight = 100f;

    /// <summary>What the altitude row adds to the bar: its 20 px less the gap above the order row.</summary>
    private const float AltitudeRowHeight = 12f;

    private readonly CommanderOrderMenu orderMenu;
    private readonly CommanderSelectionService selectionService;
    private readonly CommanderMoveService moveService;
    private readonly CommanderGroupService groupService;
    private readonly CommanderSpawnService spawnService;
    private readonly CommanderRadarService radarService;
    private readonly CommanderMobileEmplacementService mobileEmplacementService;
    private readonly CommanderRepairService repairService;
    private readonly CommanderDirectPathService directPathService;
    private readonly CommanderSupplyHeliService supplyHeliService;
    private readonly CommanderAirCommandService airCommandService;
    private readonly CommanderSamSiteService samSiteService;
    private readonly CommanderEconomyService economyService;
    private readonly CommanderSupplyHeliUi supplyHeliUi;
    private readonly CommanderAirCommandUi airCommandUi;
    private readonly CommanderNavalPurchaseUi navalPurchaseUi;
    private readonly CommanderEconomyUi economyUi;
    private readonly CommanderResearchUi researchUi;
    private readonly CommanderDepotUi depotUi;
    private readonly CommanderDraftUi draftUi = new();
    private readonly CommanderUnitBanUi unitBanUi = new();
    private readonly CommanderForcesUi forcesUi;
    private readonly CommanderWorldMarkerRenderer worldMarkerRenderer;
    private readonly Action unlockAdvancedFeatures;

    private readonly Dictionary<Canvas, bool> screenshotCanvasStates = new();
    private readonly List<string> loadoutRows = new();
    private readonly List<string> loadoutNames = new();
    private readonly List<int> loadoutAmmo = new();
    private readonly List<int> loadoutFullAmmo = new();

    /// <summary>Per loadout row, the key its FIRE button sends; empty for a gun row, which has none.</summary>
    private readonly List<string> loadoutFireKeys = new();

    private float pendingUiScale = -1f;
    private float radarContentHeight = 200f;
    private bool radarHelpVisible;
    private bool settingsVisible;
    private bool advancedUnlockConfirmation;
    private SettingsPage settingsPage;
    private CommanderKeys.Row? capturing;
    private bool siteAirbaseDropdownOpen;
    private bool siteThresholdDropdownOpen;
    private int screenshotUiStage;
    private bool reopenTacticalMapAfterScreenshot;
    private bool positionsInitialized;
    private Rect launcherRect;
    private Rect selectionBarRect;
    private Vector2 settingsScroll;
    private Rect radarWindowRect;

    /// <summary>The MORE row above the selection bar: the orders most players rarely need.</summary>
    private Rect selectionMoreRect;
    private bool selectionMoreVisible;
    private Rect settingsWindowRect;
    private Unit? siteUiTarget;
    private string selectionCardText = string.Empty;
    private bool selectionCardWarning;

    /// <summary>What the selection does or suffers, without its condition: the first words of the card.</summary>
    private string selectionStatus = string.Empty;
    private float nextSelectionCardAt;
    private Unit? loadoutUnit;
    private float nextLoadoutAt;
    private float fireHeldUntil;
    private float nextHeldFireAt;

    internal CommanderOverlayUi(
        CommanderOrderMenu orderMenu,
        CommanderSelectionService selectionService,
        CommanderMoveService moveService,
        CommanderGroupService groupService,
        CommanderSpawnService spawnService,
        CommanderRadarService radarService,
        CommanderMobileEmplacementService mobileEmplacementService,
        CommanderRepairService repairService,
        CommanderDirectPathService directPathService,
        CommanderSupplyHeliService supplyHeliService,
        CommanderAirCommandService airCommandService,
        CommanderNavalPurchaseService navalPurchaseService,
        CommanderSamSiteAnalyzerService samSiteAnalyzerService,
        CommanderSamSiteService samSiteService,
        CommanderEconomyService economyService,
        Action unlockAdvancedFeatures,
        Action leaveCommander)
    {
        Instance = this;
        this.orderMenu = orderMenu;
        this.selectionService = selectionService;
        this.moveService = moveService;
        this.groupService = groupService;
        this.spawnService = spawnService;
        this.radarService = radarService;
        this.mobileEmplacementService = mobileEmplacementService;
        this.repairService = repairService;
        this.directPathService = directPathService;
        this.supplyHeliService = supplyHeliService;
        this.airCommandService = airCommandService;
        this.samSiteService = samSiteService;
        this.economyService = economyService;
        this.unlockAdvancedFeatures = unlockAdvancedFeatures;
        this.leaveCommander = leaveCommander;
        supplyHeliUi = new CommanderSupplyHeliUi(supplyHeliService);
        airCommandUi = new CommanderAirCommandUi(airCommandService);
        CommanderBuyTabs.Open = OpenBuy;
        airCommandUi.OpenTransport = definition =>
        {
            airCommandUi.Hide();
            supplyHeliUi.ShowFor(definition);
        };
        supplyHeliUi.OpenAirCommand = () =>
        {
            supplyHeliUi.Hide();
            airCommandUi.Show();
        };
        navalPurchaseUi = new CommanderNavalPurchaseUi(navalPurchaseService);
        economyUi = new CommanderEconomyUi(economyService, repairService);
        researchUi = new CommanderResearchUi(economyService);
        depotUi = new CommanderDepotUi(spawnService);
        forcesUi = new CommanderForcesUi(selectionService, groupService, airCommandService);
        worldMarkerRenderer = new CommanderWorldMarkerRenderer(
            selectionService,
            moveService,
            spawnService,
            supplyHeliService,
            samSiteAnalyzerService,
            samSiteService);
        RegisterSidePanels();
    }

    internal static CommanderOverlayUi? Instance { get; private set; }

    internal bool CommanderUiHidden => ScreenshotUiHidden;

    internal bool ShowTacticalMapUi => CommanderFeatureGate.AdvancedFeaturesEnabled
        && !ScreenshotUiHidden;

    private bool ScreenshotUiHidden => screenshotUiStage != 0;

    public void Activate()
    {
        commanding = true;
        supplyHeliUi.Hide();
        airCommandUi.Hide();
        navalPurchaseUi.Hide();
        economyUi.Hide();
        researchUi.Hide();
        depotUi.Reset();
        forcesUi.Hide();
        ResetScreenshotUi();
        settingsVisible = false;
        capturing = null;
        advancedUnlockConfirmation = false;

        // Entering RTS mode during a draft is entering the draft.
        if (CommanderDraftService.IsDrafting)
        {
            draftUi.Show();
        }

        if (CommanderUnitBanService.IsVoting)
        {
            unitBanUi.Show();
        }
    }

    public void Deactivate()
    {
        commanding = false;
        ResetScreenshotUi();
        settingsVisible = false;
        capturing = null;
        advancedUnlockConfirmation = false;
        supplyHeliUi.Hide();
        airCommandUi.Hide();
        navalPurchaseUi.Hide();
        economyUi.Hide();
        researchUi.Hide();
        depotUi.Reset();
        forcesUi.Hide();
    }

    /// <summary>
    /// Leaving RTS mode to fly keeps the speed the player chose; only a new mission puts the clock
    /// back, so nobody drops into the next one already sped up.
    /// </summary>
    public void ResetSession()
    {
        if (!Mathf.Approximately(Time.timeScale, 1f))
        {
            TimeScaleManager.Scale = 1f;
        }
    }

    public void TickActive()
    {
        if (screenshotUiStage == 2)
        {
            MaintainAllUiHidden();
        }

        LayoutTopBar();

        if (!positionsInitialized)
        {
            // Under the tactical map on the right, clear of the game's own weapon readout below it.
            radarWindowRect = new Rect(
                Mathf.Max(12f, CommanderUiScale.Width - 392f),
                Mathf.Min(640f, CommanderUiScale.Height - 440f),
                380f,
                radarContentHeight);
            float settingsWidth = Mathf.Min(SettingsWidth, CommanderUiScale.Width - 24f);
            float settingsHeight = Mathf.Min(SettingsHeight, CommanderUiScale.Height - 24f);
            settingsWindowRect = new Rect(
                Mathf.Max(12f, (CommanderUiScale.Width - settingsWidth) * 0.5f),
                Mathf.Max(12f, (CommanderUiScale.Height - settingsHeight) * 0.5f),
                settingsWidth,
                settingsHeight);
            positionsInitialized = true;
        }
        else
        {
            settingsWindowRect.width = Mathf.Min(SettingsWidth, CommanderUiScale.Width - 24f);
            settingsWindowRect.height = Mathf.Min(SettingsHeight, CommanderUiScale.Height - 24f);
        }

        settingsWindowRect.size = CommanderWindowScale.Size(SettingsWindowId, settingsWindowRect.size, new Vector2(520f, 360f));
        settingsWindowRect = CommanderWindowScale.Clamp(SettingsWindowId, settingsWindowRect);
        bool samSiteFocused = samSiteService.IsConstructionCore(selectionService.FocusedSelection);
        radarWindowRect.width = Mathf.Min(
            samSiteFocused ? 430f : 380f,
            CommanderUiScale.Width - 24f);
        radarWindowRect.height = Mathf.Min(
            samSiteFocused ? 734f : radarContentHeight,
            CommanderUiScale.Height - 64f);
        radarWindowRect.size = CommanderWindowScale.Size(RadarWindowId, radarWindowRect.size, new Vector2(300f, 200f));
        radarWindowRect = CommanderWindowScale.Clamp(RadarWindowId, radarWindowRect);

        // A mixed selection grows the bar upward to fit its type cards; a single unit grows
        // it to fit its loadout instead, two weapons per row.
        RefreshLoadout();
        TickSelectionOrders();

        // A selected supply depot gets its own row: two stock bars and the two BUY buttons. A
        // building this commander put down gets one more: its level, UPGRADE and DESTROY.
        float supplyHeight = IsSupplyDepotSelected ? SupplyRowHeight : 0f;
        float structureHeight = IsStructureSelected ? StructureRowHeight : 0f;
        float hangarHeight = SelectedHangar != null ? HangarRowHeight : 0f;
        float cargoRunHeight = IsCargoRunSelected ? CargoRunRowHeight : 0f;
        float slingHeight = IsSlingHelicopterSelected ? SlingRowHeight : 0f;
        float depotHeight = IsVehicleDepotSelected ? DepotRowHeight : 0f;
        float selectionBarHeight =
            (selectionService.SelectedUnits.Count > 1
                ? SelectionHeaderHeight + TypeCardsHeight
                : 74f + LoadoutHeight + supplyHeight + structureHeight + hangarHeight + depotHeight + cargoRunHeight + slingHeight)
            + (HasAltitudeRow ? AltitudeRowHeight : 0f)
            + 44f;
        selectionBarRect = PlaceSelection(selectionBarHeight);
        PlaceMorePanel();
        forcesUi.Tick();

        unitBanUi.Tick();

        if (CommanderFeatureGate.AdvancedFeaturesEnabled)
        {
            supplyHeliUi.Tick();
            airCommandUi.Tick();
            depotUi.Tick();
            draftUi.Tick();
            Unit? focused = selectionService.FocusedSelection;
            navalPurchaseUi.TrackDock(economyService.IsBuiltNavalDock(focused)
                && CommanderGameAccess.IsFriendlyUnit(focused, CommanderGameAccess.GetLocalHq()) ? focused : null);
        }

        KeepOneSidePanel();

        // A click on a panel must not place the area an aircraft is waiting for.
        airCommandService.SetAreaSelectionBlockingRects(
            airCommandUi.Visible ? airCommandUi.Area : default,
            forcesUi.Visible ? forcesUi.Area : default);
    }

    internal bool ContainsScreenPoint(Vector2 screenPoint)
    {
        return WindowContainsScreenPoint(screenPoint) || SelectionContainsScreenPoint(screenPoint);
    }

    /// <summary>A window, a strip or a menu of this overlay is at the point; the selection does not count.</summary>
    internal bool WindowContainsScreenPoint(Vector2 screenPoint)
    {
        Vector2 guiPoint = CommanderUiScale.ScreenToGui(screenPoint);
        bool advanced = CommanderFeatureGate.AdvancedFeaturesEnabled;
        if (ScreenshotUiHidden)
        {
            return false;
        }

        if (unitBanUi.ContainsScreenPoint(screenPoint) || (advanced && draftUi.ContainsScreenPoint(screenPoint)))
        {
            return true;
        }

        if (orderMenu.ContainsScreenPoint(screenPoint))
        {
            return true;
        }

        if (airCommandUi.Visible)
        {
            return (advanced && airCommandUi.ContainsScreenPoint(screenPoint))
                || topBarRect.Contains(guiPoint)
                || footerRect.Contains(guiPoint)
                || (settingsVisible && CommanderWindowScale.Visual(SettingsWindowId, settingsWindowRect).Contains(guiPoint));
        }

        return footerRect.Contains(guiPoint)
            || CommanderAlertUi.Instance?.ContainsScreenPoint(screenPoint) == true
            || CommanderTutorialUi.Instance?.ContainsScreenPoint(screenPoint) == true
            || topBarRect.Contains(guiPoint)
            || DiplomacyContains(guiPoint)
            || (advanced && TryGetUnitSystemsTarget(out _) && CommanderWindowScale.Visual(RadarWindowId, radarWindowRect).Contains(guiPoint))
            || (GroupWindowShown && CommanderWindowScale.Visual(GroupWindowId, groupWindowRect).Contains(guiPoint))
            || forcesUi.ContainsScreenPoint(screenPoint)
            || (advanced && depotUi.ContainsScreenPoint(screenPoint))
            || (advanced && supplyHeliUi.ContainsScreenPoint(screenPoint))
            || (advanced && airCommandUi.ContainsScreenPoint(screenPoint))
            || (advanced && navalPurchaseUi.ContainsScreenPoint(screenPoint))
            || (advanced && economyUi.ContainsScreenPoint(screenPoint))
            || (advanced && researchUi.ContainsScreenPoint(screenPoint))
            || (settingsVisible && CommanderWindowScale.Visual(SettingsWindowId, settingsWindowRect).Contains(guiPoint));
    }

    internal void DrawInactiveLauncher(Action activateCommander)
    {
        CommanderUiTheme.Ensure();
        float centerY = CommanderUiScale.Height * 0.5f;
        launcherRect = new Rect(10f, centerY - 42f, 52f, 84f);
        EventType activationEvent = Event.current.type;
        if (CommanderUiTheme.Press(launcherRect, "CMD", CommanderUiTheme.PrimaryButton)
            && activationEvent == EventType.MouseUp)
        {
            GUI.FocusControl(null);
            activateCommander();
        }

        if (CommanderUnitBanService.IsVoting)
        {
            unitBanUi.DrawInactiveBanner(activateCommander);
        }
        else if (CommanderFeatureGate.AdvancedFeaturesEnabled)
        {
            draftUi.DrawInactiveBanner(activateCommander);
        }
    }

    internal void Draw()
    {
        if (ScreenshotUiHidden)
        {
            return;
        }

        CommanderUiTheme.Ensure();
        bool advanced = CommanderFeatureGate.AdvancedFeaturesEnabled;
        if (CommanderSettings.ShowWorldMarkers)
        {
            worldMarkerRenderer.Draw(supplyHeliUi.Visible && supplyHeliUi.ShowLz);
        }

        // Drawn before the Air Command early-out: the balance is what the player spends in that window.
        DrawTopBar();
        DrawFooter();

        // Before the Air Command early-out, for the same reason the funds box is: the window a
        // refusal came from is usually the window that is covering the screen.
        CommanderNotice.Draw();

        // So is the unit ban vote, which comes first: nothing spawns until it locks.
        if (CommanderUnitBanService.IsVoting)
        {
            unitBanUi.Draw();
            if (unitBanUi.Visible)
            {
                DrawSettingsWindowIfVisible();
                return;
            }
        }

        // The draft is the whole game until the battle starts: while its window is up nothing else
        // is drawn beside it, and hidden it leaves a pill at the top of the screen to bring it back.
        if (advanced && CommanderDraftService.IsDrafting)
        {
            draftUi.Draw();
            if (draftUi.Visible)
            {
                DrawSettingsWindowIfVisible();
                return;
            }
        }

        if (advanced && airCommandUi.Visible)
        {
            airCommandUi.Draw();

            DrawSelectionBar();

            DrawSettingsWindowIfVisible();
            orderMenu.Draw();
            return;
        }

        DrawDiplomacyWindowIfVisible();

        if (advanced && TryGetUnitSystemsTarget(out _))
        {
            string title = samSiteService.IsConstructionCore(selectionService.FocusedSelection)
                ? "SAM SITE LOGISTICS"
                : "UNIT SYSTEMS";
            radarWindowRect = CommanderWindowScale.Window(RadarWindowId, radarWindowRect, DrawRadarWindow, title);
        }

        forcesUi.Draw();

        if (advanced)
        {
            depotUi.Draw();
            supplyHeliUi.Draw();
            airCommandUi.Draw();
            navalPurchaseUi.Draw();
            economyUi.Draw();
            researchUi.Draw();
        }

        DrawSelectionBar();

        DrawGroupWindowIfVisible();
        DrawSettingsWindowIfVisible();
        orderMenu.Draw();
    }

    internal void ToggleScreenshotUi()
    {
        if (screenshotUiStage == 0)
        {
            screenshotUiStage = 1;
            reopenTacticalMapAfterScreenshot = CommanderTacticalMapService.Instance?.IsOpen == true;
            if (reopenTacticalMapAfterScreenshot)
            {
                CommanderTacticalMapService.Instance?.Close();
            }

            return;
        }

        if (screenshotUiStage == 1)
        {
            screenshotUiStage = 2;
            MaintainAllUiHidden();
            return;
        }

        RestoreBaseUi();
        screenshotUiStage = 0;
        if (reopenTacticalMapAfterScreenshot)
        {
            CommanderTacticalMapService.Instance?.Open();
        }

        reopenTacticalMapAfterScreenshot = false;
    }

    /// <summary>Opens AIR COMMAND already pointed at one set of hangar doors.</summary>
    private void ShowAirCommandForHangar(Hangar hangar)
    {
        airCommandUi.ShowForHangar(hangar);
    }

    private void MaintainAllUiHidden()
    {
        Canvas[] canvases = UnityEngine.Object.FindObjectsOfType<Canvas>();
        for (int i = 0; i < canvases.Length; i++)
        {
            Canvas canvas = canvases[i];
            if (!screenshotCanvasStates.ContainsKey(canvas))
            {
                screenshotCanvasStates.Add(canvas, canvas.enabled);
            }

            canvas.enabled = false;
        }
    }

    private void RestoreBaseUi()
    {
        foreach (KeyValuePair<Canvas, bool> entry in screenshotCanvasStates)
        {
            if (entry.Key != null)
            {
                entry.Key.enabled = entry.Value;
            }
        }

        screenshotCanvasStates.Clear();
    }

    private void ResetScreenshotUi()
    {
        RestoreBaseUi();
        screenshotUiStage = 0;
        reopenTacticalMapAfterScreenshot = false;
    }
}
