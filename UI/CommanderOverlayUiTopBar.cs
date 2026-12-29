using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// The command bar across the top of the screen: the treasury on the left, one tab per window with
/// its hotkey in the middle, settings on the right (game speed is in the SETTINGS title bar). It replaces a
/// floating CMD button that opened a panel of buttons that opened windows: every window is now one
/// click, or one key, away, and the balance being spent is always in view.
/// </summary>
internal sealed partial class CommanderOverlayUi
{
    private const float TopBarHeight = CommanderPanelLayout.TopStripRow;
    private const float TopBarTabWidth = 116f;
    private const float TopBarFundsWidth = 244f;
    private const float TopBarMargin = 20f;
    private const float TopBarSpeedWidth = 40f;
    private const float TopBarControlsWidth = 68f + 96f + 4f + 28f;
    private const float TopBarDiplomacyWidth = 144f;

    /// <summary>The income figure on one line: wrapped, "-$2.75m/min" broke before its last letter.</summary>
    private static GUIStyle? incomeStyle;

    private readonly CommanderAssistUi assistUi = new();
    private readonly CommanderSupplyUi supplyUi = new();
    private readonly CommanderAceUi aceUi = new();
    private Rect topBarRect;
    private Rect topBarHintRect;
    private float topBarSupplyX;
    private float topBarTabsX;
    private float topBarTabsY;
    private float topBarAcesX;
    private float topBarAcesRoom;
    private float topBarSettingsX;
    private string topBarIncome = string.Empty;
    private float nextTopBarIncomeAt;
    private string topBarReserve = string.Empty;
    private float nextTopBarReserveAt;

    /// <summary>
    /// True where the money, the supplies, the tabs and the controls don't fit side by side: the tabs then
    /// get a row of their own. It counts everything a mission can show, so the panels under the strip don't
    /// jump when the supplies appear.
    /// </summary>
    internal static bool TopBarInTwoRows
    {
        get
        {
            float all = (TopBarMargin * 2f) + TopBarFundsWidth + 12f
                + CommanderSupplyUi.BarsWidth + 24f
                + (TopBarTabWidth * 4f) + 12f
                + CommanderAssistUi.BarWidth + 12f + TopBarControlsWidth
                + (DiplomacyShown ? TopBarDiplomacyWidth : 0f);
            return CommanderUiScale.Width < all;
        }
    }

    /// <summary>
    /// The game does not network its clock, so speed is single-player only: never a guest's, and
    /// not the host's once anyone has joined (see <see cref="CommanderNetwork.HostHasGuests"/>).
    /// </summary>
    private static bool CanSetSpeed => !CommanderNetwork.IsGuest && !CommanderNetwork.HostHasGuests;

    /// <summary>The room the assist's switch takes: none where nothing is bought or built, nor in a draft.</summary>
    private static float AssistWidth => CommanderFeatureGate.AdvancedFeaturesEnabled && !CommanderDraftService.IsDraftMission && !CommanderNetwork.IsGuest ? CommanderAssistUi.BarWidth + 12f : 0f;

    /// <summary>The placement or map instruction under the bar, empty when nothing is armed.</summary>
    private string PlacementHint => supplyHeliService.AwaitingTargetSelection
            ? "Click the cargo destination in the world or on the map. Right-click cancels."
        : airCommandService.AwaitingAreaSelection
            ? "Click the mission area on the tactical map or in the world. Right-click cancels."
        : spawnService.AwaitingRallyPointSelection
            ? "Click where the depot's new units should gather, in the world or on the map. Right-click cancels."
        : CommanderAreaFire.AwaitingTarget
            ? "Click the ground or the map to place the fire area. Right-click cancels."
        : CommanderGroupControl.AwaitingTarget
            ? "Click an enemy, or near one on the map, to make it the group's target. Right-click cancels."
            : string.Empty;

    private static string KeyName(KeyCode key)
    {
        return key >= KeyCode.A && key <= KeyCode.Z ? key.ToString() : string.Empty;
    }

    /// <summary>One window tab: its name, with the hotkey small and to the right; lit while open.</summary>
    private static bool DrawTopBarTab(ref float x, float y, float height, string label, KeyCode key, string tooltip, bool open)
    {
        Rect rect = new(x, y, TopBarTabWidth - 4f, height);
        x += TopBarTabWidth;
        bool clicked = CommanderUiTheme.Press(rect, new GUIContent(label, tooltip), open ? CommanderUiTheme.OpenTab : CommanderUiTheme.Tab);
        if (open)
        {
            CommanderUiTheme.DrawAccentLine(new Rect(rect.x + 8f, rect.yMax + 3f, rect.width - 16f, 2f));
        }

        if (key != KeyCode.None)
        {
            // Just after the name, wherever that ends: at the tab's edge a long name ran into it.
            float nameEnd = rect.center.x + (CommanderUiTheme.Tab.CalcSize(new GUIContent(label)).x * 0.5f);
            Color previous = GUI.contentColor;
            GUI.contentColor = new Color(1f, 1f, 1f, GUI.enabled ? 0.6f : 0.25f);
            GUI.Label(new Rect(nameEnd + 6f, rect.y, 14f, rect.height), KeyName(key), CommanderUiTheme.Caption);
            GUI.contentColor = previous;
        }

        return clicked;
    }

    /// <summary>
    /// Game speed, 1x / 2x / 4x, from <paramref name="x"/> rightward. Host only.
    /// </summary>
    private static void DrawSpeedButtons(float x, float y, float height)
    {
        bool host = CanSetSpeed;
        float live = CommanderNetwork.IsGuest ? CommanderNetwork.HostTimeScale : Time.timeScale;
        bool oldEnabled = GUI.enabled;
        GUI.enabled = oldEnabled && host;
        for (int i = 0; i < TimeScaleSteps.Length; i++)
        {
            float scale = TimeScaleSteps[i];
            if (CommanderUiTheme.Press(
                new Rect(x, y, TopBarSpeedWidth, height),
                new GUIContent($"{scale:0}x", host ? "Game speed." : "Game speed: 1x in multiplayer."),
                Mathf.Approximately(live, scale) ? CommanderUiTheme.SelectedButton : CommanderUiTheme.Button))
            {
                TimeScaleManager.Scale = scale;
            }

            x += TopBarSpeedWidth + 2f;
        }

        GUI.enabled = oldEnabled;
    }

    private void LayoutTopBar()
    {
        bool twoRows = TopBarInTwoRows;
        topBarRect = new Rect(0f, 0f, CommanderUiScale.Width, CommanderPanelLayout.TopStripHeight);
        topBarTabsY = twoRows ? TopBarHeight : 0f;
        float tabs = TopBarTabWidth * (CommanderEconomyService.ResearchEnabled ? 4f : 3f);
        float money = TopBarFundsWidth + 12f;
        topBarSupplyX = TopBarMargin + money;
        if (CommanderSupplyUi.Shown)
        {
            money += CommanderSupplyUi.BarsWidth + 24f;
        }

        float tabsFrom = twoRows ? TopBarMargin : TopBarMargin + money;
        topBarTabsX = Mathf.Max(tabsFrom, Mathf.Round((CommanderUiScale.Width - tabs) * 0.5f));
        float right = AssistWidth + TopBarControlsWidth + (DiplomacyShown ? TopBarDiplomacyWidth : 0f);
        float controlsFrom = twoRows ? TopBarMargin + money : topBarTabsX + tabs + 12f;
        topBarSettingsX = Mathf.Max(controlsFrom, CommanderUiScale.Width - TopBarMargin - right);
        topBarAcesX = topBarTabsX + tabs + 20f;
        topBarAcesRoom = (twoRows ? CommanderUiScale.Width - TopBarMargin : topBarSettingsX - 12f) - topBarAcesX;
    }

    private void DrawTopBar()
    {
        bool advanced = CommanderFeatureGate.AdvancedFeaturesEnabled;
        CommanderUiTheme.DrawStrip(topBarRect);

        float x = topBarRect.x + TopBarMargin;
        float y = topBarRect.y + 4f;
        float height = TopBarHeight - 10f;
        bool draft = advanced && CommanderDraftService.IsDraftMission;
        if (draft)
        {
            // A draft has no money: the bar counts the drafted reserve instead.
            GUI.Label(new Rect(x, topBarRect.y, 70f, TopBarHeight - 2f), CommanderDraftService.IsDrafting ? "POINTS" : "RESERVE", CommanderUiTheme.Caption);
            GUI.Label(new Rect(x + 70f, topBarRect.y, TopBarFundsWidth - 70f, TopBarHeight - 2f), GetDraftReserveLabel(), CommanderUiTheme.Figure);
        }
        else
        {
            GUI.Label(new Rect(x, topBarRect.y, 60f, TopBarHeight - 2f), "FUNDS", CommanderUiTheme.Caption);
            GUI.Label(new Rect(x + 50f, topBarRect.y, 100f, TopBarHeight - 2f), CommanderSpawnService.GetFactionFundsLabel(), CommanderUiTheme.Figure);
            string income = GetIncomeLabel();
            incomeStyle ??= new GUIStyle(CommanderUiTheme.MutedLabel) { wordWrap = false, clipping = TextClipping.Clip };
            GUI.Label(new Rect(x + 146f, topBarRect.y, TopBarFundsWidth - 146f, TopBarHeight - 2f), income, incomeStyle);
            DrawIncomeTick(new Rect(x + 146f, topBarRect.y + TopBarHeight - 8f, Mathf.Min(incomeStyle.CalcSize(new GUIContent(income)).x, TopBarFundsWidth - 146f), 2f));
        }

        if (CommanderSupplyUi.Shown)
        {
            supplyUi.DrawBars(topBarSupplyX, TopBarHeight - 1f);
        }

        aceUi.DrawMark(topBarAcesX, topBarTabsY, topBarAcesRoom, TopBarHeight - 1f);

        x = topBarTabsX;
        y = topBarRect.y + topBarTabsY + 4f;
        bool oldEnabled = GUI.enabled;
        GUI.enabled = oldEnabled && advanced;
        if (draft)
        {
            DrawDraftTabs(ref x, y, height);
        }
        else if (DrawTopBarTab(ref x, y, height, "BUILD", CommanderSettings.OpenBuild.MainKey, "Income buildings, factories, defences and every other structure, plus repairs.", economyUi.Visible))
        {
            ToggleBuild();
        }

        if (!draft
            && CommanderEconomyService.ResearchEnabled
            && DrawTopBarTab(ref x, y, height, "RESEARCH", CommanderSettings.OpenResearch.MainKey, "The tech tree: what your research labs work on next. Labs are built from BUILD > DEFENCE.", researchUi.Visible))
        {
            ToggleResearch();
        }

        if (!draft && DrawTopBarTab(ref x, y, height, "BUY", CommanderSettings.OpenGroundUnits.MainKey, "Vehicles, aircraft and ships.", BuyVisible))
        {
            ToggleBuy();
        }

        // A draft buys nothing, but its air wing still flies from here.
        if (draft && DrawTopBarTab(ref x, y, height, "AIR", CommanderSettings.OpenGroundUnits.MainKey, "Arm and launch the aircraft you drafted.", airCommandUi.Visible))
        {
            ToggleAirCommand();
        }

        GUI.enabled = oldEnabled;
        if (DrawTopBarTab(ref x, y, height, "FORCES", CommanderSettings.OpenOrderOfBattle.MainKey, "What you have and what it is doing, what each base has left, your groups and the log.", forcesUi.Visible))
        {
            ToggleOrderOfBattle();
        }

        x = topBarSettingsX;
        y = topBarRect.y + 4f;
        if (AssistWidth > 0f)
        {
            assistUi.DrawBar(x, y, height);
            x += AssistWidth;
        }

        CommanderTacticalMapService? map = CommanderTacticalMapService.Instance;
        bool mapOpen = map?.IsOpen == true;
        oldEnabled = GUI.enabled;
        GUI.enabled = oldEnabled && ShowTacticalMapUi;
        if (CommanderUiTheme.Press(
            new Rect(x, y, 64f, height),
            new GUIContent("MAP", mapOpen ? "Hides the map." : "Shows the map."),
            mapOpen ? CommanderUiTheme.SelectedButton : CommanderUiTheme.Button))
        {
            map?.Toggle();
        }

        GUI.enabled = oldEnabled;
        x += 68f;

        if (CommanderUiTheme.Press(new Rect(x, y, 96f, height), "SETTINGS", settingsVisible && settingsPage != SettingsPage.Help ? CommanderUiTheme.SelectedButton : CommanderUiTheme.Button))
        {
            ToggleSettings(settingsPage == SettingsPage.Help ? SettingsPage.Game : settingsPage);
        }

        x += 100f;

        // Where building and buying are off, the help page is also where they are turned on.
        bool helpOpen = settingsVisible && settingsPage == SettingsPage.Help;
        if (CommanderUiTheme.Press(
            new Rect(x, y, 28f, height),
            new GUIContent("?", advanced ? "Help." : "Help, and how to turn on building and buying in this mission."),
            helpOpen ? CommanderUiTheme.SelectedButton : CommanderUiTheme.Button))
        {
            ToggleSettings(SettingsPage.Help);
        }

        DrawDiplomacyButton(x + 32f, y, height);

        string hint = PlacementHint;
        topBarHintRect = Rect.zero;
        if (hint.Length > 0)
        {
            (float hintX, float hintWidth) = FreeSpan(Mathf.Min(640f, CommanderUiTheme.Label.CalcSize(new GUIContent(hint)).x + 40f));
            topBarHintRect = new Rect(hintX, CommanderPanelLayout.Top + (FollowSignShown ? FollowSignHeight + 6f : 0f), hintWidth, 30f);
            GUI.Box(topBarHintRect, string.Empty, CommanderUiTheme.Toast);
            CommanderUiTheme.FitLineLabel(new Rect(topBarHintRect.x + 14f, topBarHintRect.y, topBarHintRect.width - 28f, topBarHintRect.height), hint, CommanderUiTheme.Label);
        }

        CommanderUiTheme.DrawTooltip(new Rect(0f, 0f, CommanderUiScale.Width, CommanderUiScale.Height));
    }

    /// <summary>
    /// A draft's BUILD and GROUND tabs: nothing is built or bought, so they open the draft and the
    /// drafted reserve instead. Each is live only in its own phase.
    /// </summary>
    private void DrawDraftTabs(ref float x, float y, float height)
    {
        bool drafting = CommanderDraftService.IsDrafting;
        bool oldEnabled = GUI.enabled;
        GUI.enabled = oldEnabled && drafting;
        if (DrawTopBarTab(ref x, y, height, "DRAFT", KeyCode.None, drafting ? "Spend the points on your army, air wing and supply before the battle starts." : "Locked in: the battle has started.", draftUi.Visible))
        {
            if (draftUi.Visible)
            {
                draftUi.Hide();
            }
            else
            {
                draftUi.Show();
            }
        }

        GUI.enabled = oldEnabled && !drafting;
        if (DrawTopBarTab(ref x, y, height, "RESERVE", CommanderSettings.OpenGroundUnits.MainKey, "Selects your nearest depot and lists what is left of your drafted ground units.", depotUi.Visible))
        {
            if (depotUi.Visible)
            {
                selectionService.DeselectAll();
                depotUi.Reset();
            }
            else
            {
                spawnService.SelectNearestDepot();
            }
        }

        GUI.enabled = oldEnabled;
    }

    private string GetDraftReserveLabel()
    {
        if (CommanderScheduler.IsDueRealtime(ref nextTopBarReserveAt, 1f))
        {
            FactionHQ? hq = CommanderGameAccess.GetLocalHq();
            int ground = 0;
            int air = 0;
            if (hq != null)
            {
                foreach (KeyValuePair<VehicleDefinition, FactionHQ.RuntimeSupply> entry in hq.VehicleSupply)
                {
                    ground += Mathf.Max(0, entry.Value.Count);
                }

                foreach (KeyValuePair<AircraftDefinition, FactionHQ.RuntimeSupply> entry in hq.AircraftSupply)
                {
                    air += Mathf.Max(0, entry.Value.Count);
                }
            }

            CommanderDraftService? service = CommanderDraftService.Instance;
            topBarReserve = CommanderDraftService.IsDrafting && service != null
                ? $"{CommanderDraftUi.Points(service.GetSpent())} / {CommanderDraftUi.Points(service.Budget)}"
                : $"{ground} GND  {air} AIR";
        }

        return topBarReserve;
    }

    /// <summary>A hairline under the income figure that fills toward the next payout, then flashes
    /// as the money lands. Nothing is drawn where this machine does not run the income clock.</summary>
    private void DrawIncomeTick(Rect rect)
    {
        float progress = economyService.IncomeTickProgress;
        if (progress < 0f || topBarIncome == "no income")
        {
            return;
        }

        Color previous = GUI.color;
        Color accent = CommanderUiTheme.Accent;
        GUI.color = new Color(accent.r, accent.g, accent.b, 0.18f);
        GUI.DrawTexture(rect, Texture2D.whiteTexture);

        // The first half second after a payout the whole line flashes bright and fades.
        float flash = progress < 0.035f ? 1f - (progress / 0.035f) : 0f;
        GUI.color = new Color(accent.r, accent.g, accent.b, 0.75f);
        GUI.DrawTexture(new Rect(rect.x, rect.y, Mathf.Round(rect.width * progress), rect.height), Texture2D.whiteTexture);
        if (flash > 0f)
        {
            GUI.color = new Color(accent.r, accent.g, accent.b, flash);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
        }

        GUI.color = previous;
    }

    private string GetIncomeLabel()
    {
        if (CommanderScheduler.IsDueRealtime(ref nextTopBarIncomeAt, 1f))
        {
            // Net of defence upkeep: the gross figure promised money the guns were already spending.
            float net = economyService.FriendlyNetIncomePerMinute;
            topBarIncome = net == 0f && economyService.FriendlyGrossIncomePerMinute == 0f
                ? "no income"
                : $"{CommanderEconomyService.SignedFundsLabel(net)}/min";
        }

        return topBarIncome;
    }
}
