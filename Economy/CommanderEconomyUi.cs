using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// The BUILD window. NEW lists everything that can be put up, YOURS what stands and what wants
/// a click (a repair, an upgrade, a blueprint without a builder), BASE COMMANDERS the ones hired for a base,
/// and MONEY where the income comes from and goes to.
/// </summary>
internal sealed partial class CommanderEconomyUi
{
    private const int WindowId = 0x434F4D42;
    private const float PanelWidth = 440f;
    private const float Side = 12f;
    private const float RowHeight = 28f;
    private const float TabHeight = 26f;

    private static readonly Vector2 MinSize = new(420f, 300f);
    private static readonly string[] TabNames = { "NEW", "YOURS", "BASE COMMANDERS", "MONEY" };

    /// <summary>What share of the row each tab takes, by how long its name is.</summary>
    private static readonly float[] TabShares = { 0.17f, 0.2f, 0.42f, 0.21f };

    private static GUIStyle? rightCaption;
    private static GUIStyle? rightMuted;

    private readonly CommanderEconomyService service;
    private readonly CommanderRepairService repairService;

    private float listRoom;
    private bool helpVisible;
    private bool positionInitialized;
    private Tab tab;
    private Rect windowRect;
    private Vector2 scroll;

    /// <summary>How tall the open tab's list came out when it was last drawn, for its scroll bar.</summary>
    private float contentHeight;

    /// <summary>How tall the window has to be to show all of the open tab.</summary>
    private float wantedHeight = CommanderPanelLayout.MostSideHeight;

    internal CommanderEconomyUi(CommanderEconomyService service, CommanderRepairService repairService)
    {
        this.service = service;
        this.repairService = repairService;
        Instance = this;
    }

    private enum Tab
    {
        New,
        Yours,
        Commanders,
        Money,
    }

    internal static CommanderEconomyUi? Instance { get; private set; }

    internal bool Visible { get; private set; }

    internal Rect Area => CommanderWindowScale.Visual(WindowId, windowRect);

    private static GUIStyle RightCaption => rightCaption ??= new GUIStyle(CommanderUiTheme.Caption) { alignment = TextAnchor.MiddleRight };

    private static GUIStyle RightMuted => rightMuted ??= new GUIStyle(CommanderUiTheme.MutedLabel) { alignment = TextAnchor.MiddleRight, wordWrap = false };

    private Vector2 DefaultSize => CommanderPanelLayout.SideSize(PanelWidth, wantedHeight);

    internal void Toggle()
    {
        if (Visible)
        {
            Close();
            return;
        }

        Show();
    }

    /// <summary>Opens the list of buildings with one picked, ready to be placed when the side can pay for it.</summary>
    internal void ShowNew(CommanderBuildKind kind, BuildingDefinition? structure)
    {
        if (!Visible)
        {
            Show();
        }

        tab = Tab.New;
        productsOpen = false;
        service.CancelBuild();
        CollectChoices();
        Choice? wanted = choices.Find(choice => choice.Kind == kind && (structure == null || ReferenceEquals(choice.Definition, structure)));
        if (wanted == null)
        {
            return;
        }

        picked = wanted;
        FactionHQ? hq = CommanderGameAccess.GetLocalHq();
        if (GetReason(wanted, hq, PriceOf(wanted, hq)) == null)
        {
            Arm(wanted);
        }
    }

    internal void Hide()
    {
        Close();
    }

    internal void Close()
    {
        Visible = false;
        helpVisible = false;
        productsOpen = false;
        buildings.ReleaseKeyboard();
        products.ReleaseKeyboard();
        service.CancelBuild();
    }

    internal void Draw()
    {
        if (!Visible)
        {
            return;
        }

        CommanderUiTheme.Ensure();
        EnsurePosition();
        windowRect.size = CommanderWindowScale.Size(WindowId, DefaultSize, MinSize);
        windowRect = CommanderWindowScale.Clamp(WindowId, windowRect);
        windowRect = CommanderWindowScale.Window(WindowId, windowRect, DrawWindow, "BUILD");
    }

    internal bool ContainsScreenPoint(Vector2 screenPoint)
    {
        return Visible && CommanderWindowScale.Visual(WindowId, windowRect).Contains(CommanderUiScale.ScreenToGui(screenPoint));
    }

    internal void ResetPosition()
    {
        positionInitialized = false;
        EnsurePosition();
    }

    private static float DrawSection(Rect viewRect, float rowY, string title, int count, string emptyText)
    {
        rowY = CommanderUiTheme.DrawSection(new Rect(8f, rowY + 8f, viewRect.width - 16f, 20f), title);
        if (count == 0)
        {
            // Measured, not a fixed row: the naval dock's note wraps to two lines and was cut in half.
            float height = Mathf.Max(20f, CommanderUiTheme.MutedLabel.CalcHeight(new GUIContent(emptyText), viewRect.width - 24f));
            GUI.Label(new Rect(10f, rowY, viewRect.width - 24f, height), emptyText, CommanderUiTheme.MutedLabel);
            rowY += height + 4f;
        }

        return rowY;
    }

    private void Show()
    {
        Visible = true;
        helpVisible = false;
        buildings.Refresh();
        EnsurePosition();
    }

    private void DrawWindow(int windowId)
    {
        float y = 34f;
        if (CommanderUiTheme.DrawHelpButton(windowRect.width, ref helpVisible))
        {
            string help = "Pick a building and click the ground. You pay for a blueprint, and a free M12 Jackknife within 3 km drives there and puts it up; "
                + "several work faster. Further away, select a Jackknife and right-click the blueprint. "
                + $"{CommanderSettings.CancelBlueprint} over a blueprint takes it back and refunds it in full.";
            y += CommanderUiTheme.DrawHelpOverlay(new Rect(Side, y, windowRect.width - (Side * 2f), 92f), help) + 8f;
        }

        if (CommanderUiTheme.Press(new Rect(windowRect.width - 34f, 3f, 26f, 22f), "X", CommanderUiTheme.ChromeButton))
        {
            Close();
            return;
        }

        FactionHQ? hq = CommanderGameAccess.GetLocalHq();
        y = DrawTabs(y);
        Rect body = new(Side, y, windowRect.width - (Side * 2f), windowRect.height - y - Side);
        switch (tab)
        {
            case Tab.Yours:
                DrawYours(body, hq);
                break;
            case Tab.Commanders:
                DrawCommanders(body, hq);
                break;
            case Tab.Money:
                DrawMoney(body, hq);
                break;
            default:
                DrawNew(body, hq);
                break;
        }

        CommanderUiTheme.DrawTooltip(new Rect(0f, 0f, windowRect.width, windowRect.height));
        GUI.DragWindow(new Rect(0f, 0f, windowRect.width - 72f, 28f));
    }

    private float DrawTabs(float y)
    {
        float x = Side;
        for (int i = 0; i < TabNames.Length; i++)
        {
            Tab value = (Tab)i;

            float width = (windowRect.width - (Side * 2f)) * TabShares[i];

            // The number is what waits for a click: damaged buildings, and ranks to claim.
            int waiting = value == Tab.Yours ? repairService.DamagedBuildings.Count : value == Tab.Commanders ? service.PendingRankUps() : 0;
            string label = waiting > 0 ? $"{TabNames[i]} {waiting}" : TabNames[i];
            if (CommanderUiTheme.PressTab(new Rect(x, y, width, TabHeight), label, tab == value) && tab != value)
            {
                tab = value;
                scroll = Vector2.zero;
                productsOpen = false;
                buildings.ReleaseKeyboard();
                products.ReleaseKeyboard();
                service.CancelBuild();
            }

            x += width;
        }

        return y + TabHeight + 8f;
    }

    /// <summary>Opens the scrolled part of a tab. Its rows add up <see cref="contentHeight"/> for the next frame.</summary>
    private Rect BeginList(Rect rect)
    {
        bool scrolls = contentHeight > rect.height + 0.5f;
        listRoom = rect.height;
        Rect viewRect = new(0f, 0f, rect.width - (scrolls ? 18f : 0f), Mathf.Max(rect.height, contentHeight));
        scroll = GUI.BeginScrollView(rect, scroll, viewRect);
        return viewRect;
    }

    private void EndList(float height)
    {
        contentHeight = height;
        wantedHeight = windowRect.height - listRoom + height;
        GUI.EndScrollView();
    }

    private void EnsurePosition()
    {
        if (positionInitialized)
        {
            return;
        }

        windowRect = CommanderPanelLayout.Left(CommanderWindowScale.Size(WindowId, DefaultSize, MinSize));
        positionInitialized = true;
    }
}
