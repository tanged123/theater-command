using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// The BUILD window. NEW BUILDING lists everything that can be put up, YOURS what stands and what wants
/// a click (a repair, an upgrade, a blueprint without a builder), COMMANDERS the ones hired for a base,
/// and MONEY where the income comes from and goes to.
/// </summary>
internal sealed partial class CommanderEconomyUi
{
    private const int WindowId = 0x434F4D42;
    private const float PanelWidth = 640f;
    private const float Side = 14f;
    private const float RowHeight = 34f;
    private const float TabHeight = 28f;

    private static readonly Vector2 MinSize = new(560f, 560f);
    private static readonly string[] TabNames = { "NEW BUILDING", "YOURS", "COMMANDERS", "MONEY" };

    private static GUIStyle? rightCaption;
    private static GUIStyle? rightMuted;

    private readonly CommanderEconomyService service;
    private readonly CommanderRepairService repairService;

    private bool helpVisible;
    private bool positionInitialized;
    private Tab tab;
    private Rect windowRect;
    private Vector2 scroll;

    /// <summary>How tall the open tab's list came out when it was last drawn, for its scroll bar.</summary>
    private float contentHeight;

    internal CommanderEconomyUi(CommanderEconomyService service, CommanderRepairService repairService)
    {
        this.service = service;
        this.repairService = repairService;
    }

    private enum Tab
    {
        New,
        Yours,
        Commanders,
        Money,
    }

    internal bool Visible { get; private set; }

    internal Rect Area => CommanderWindowScale.Visual(WindowId, windowRect);

    private static Vector2 DefaultSize => CommanderPanelLayout.SideSize(PanelWidth);

    private static GUIStyle RightCaption => rightCaption ??= new GUIStyle(CommanderUiTheme.Caption) { alignment = TextAnchor.MiddleRight };

    private static GUIStyle RightMuted => rightMuted ??= new GUIStyle(CommanderUiTheme.MutedLabel) { alignment = TextAnchor.MiddleRight, wordWrap = false };

    internal void Toggle()
    {
        if (Visible)
        {
            Close();
            return;
        }

        Visible = true;
        helpVisible = false;
        buildings.Refresh();
        EnsurePosition();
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

    private void DrawWindow(int windowId)
    {
        float y = 36f;
        if (CommanderUiTheme.DrawHelpButton(windowRect.width, ref helpVisible))
        {
            string help = "Pick a building and click the ground. You pay for a blueprint, and a free M12 Jackknife within 3 km drives there and puts it up; "
                + "several work faster. Further away, select a Jackknife and right-click the blueprint. "
                + $"{CommanderSettings.CancelBlueprint} over a blueprint takes it back and refunds it in full.";
            y += CommanderUiTheme.DrawHelpOverlay(new Rect(Side, y, windowRect.width - (Side * 2f), 92f), help) + 10f;
        }

        if (CommanderUiTheme.Press(new Rect(windowRect.width - 34f, 3f, 26f, 22f), "X", CommanderUiTheme.ChromeButton))
        {
            Close();
            return;
        }

        FactionHQ? hq = CommanderGameAccess.GetLocalHq();
        y = DrawTabs(y);
        Rect body = new(Side, y, windowRect.width - (Side * 2f), windowRect.height - y - 14f);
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
        float width = (windowRect.width - (Side * 2f)) / TabNames.Length;
        for (int i = 0; i < TabNames.Length; i++)
        {
            Tab value = (Tab)i;

            // The number is what waits for a click: damaged buildings, and ranks to claim.
            int waiting = value == Tab.Yours ? repairService.DamagedBuildings.Count : value == Tab.Commanders ? service.PendingRankUps() : 0;
            string label = waiting > 0 ? $"{TabNames[i]} {waiting}" : TabNames[i];
            if (CommanderUiTheme.PressTab(new Rect(Side + (i * width), y, width, TabHeight), label, tab == value) && tab != value)
            {
                tab = value;
                scroll = Vector2.zero;
                contentHeight = 0f;
                productsOpen = false;
                buildings.ReleaseKeyboard();
                products.ReleaseKeyboard();
                service.CancelBuild();
            }
        }

        return y + TabHeight + 10f;
    }

    /// <summary>Opens the scrolled part of a tab. Its rows add up <see cref="contentHeight"/> for the next frame.</summary>
    private Rect BeginList(Rect rect)
    {
        bool scrolls = contentHeight > rect.height;
        Rect viewRect = new(0f, 0f, rect.width - (scrolls ? 18f : 0f), Mathf.Max(rect.height, contentHeight));
        scroll = GUI.BeginScrollView(rect, scroll, viewRect);
        return viewRect;
    }

    private void EndList(float height)
    {
        contentHeight = height;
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
