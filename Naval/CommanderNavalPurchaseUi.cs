using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace GroundControlRts;

internal sealed class CommanderNavalPurchaseUi
{
    private const int WindowId = 0x434F4D4E;
    private const int DetailSlot = 2;
    private const float DefaultDetailWidth = 372f;
    private const float MinDetailWidth = 330f;
    private const float QueueTileHeight = 54f;
    private const int MostAtOnce = 10;

    /// <summary>The groups of the list, largest ships first.</summary>
    private static readonly string[] Groups =
    {
        "CARRIERS AND ASSAULT SHIPS",
        "DESTROYERS AND FRIGATES",
        "CORVETTES AND PATROL BOATS",
        "SUBMARINES",
        "LANDING CRAFT",
    };

    private static readonly Vector2 MinSize = new(720f, 620f);

    private static GUIStyle? rightCaption;
    private static GUIStyle? descriptionStyle;

    private readonly CommanderNavalPurchaseService service;
    private readonly CommanderShopList list = new("sea");
    private readonly List<Unit> docks = new();
    private bool helpVisible;
    private Unit? trackedDock;
    private bool positionInitialized;
    private Rect windowRect;
    private int howMany = 1;
    private bool revealed;

    internal CommanderNavalPurchaseUi(CommanderNavalPurchaseService service)
    {
        this.service = service;
    }

    internal bool Visible { get; private set; }

    internal Rect Area => CommanderWindowScale.Visual(WindowId, windowRect);

    private static GUIStyle RightCaption => rightCaption ??= new GUIStyle(CommanderUiTheme.Caption) { alignment = TextAnchor.MiddleRight };

    private static GUIStyle DescriptionStyle => descriptionStyle ??= new GUIStyle(CommanderUiTheme.MutedLabel) { alignment = TextAnchor.UpperLeft, clipping = TextClipping.Clip };

    private static Vector2 DefaultSize => CommanderPanelLayout.SideSize(CommanderBuyTabs.PanelWidth);

    internal void Toggle()
    {
        if (Visible)
        {
            Hide();
            return;
        }

        Visible = true;
        helpVisible = false;
        list.Refresh();
        EnsurePosition();
    }

    /// <summary>
    /// Opens when a friendly naval dock is selected and closes when the selection moves off it, the
    /// way DEPOT CONTROL follows a depot.
    /// </summary>
    internal void TrackDock(Unit? dock)
    {
        if (ReferenceEquals(dock, trackedDock))
        {
            return;
        }

        if (dock != null)
        {
            service.SelectedDock = dock;
            Visible = true;
            list.Refresh();
            EnsurePosition();
        }
        else if (trackedDock != null)
        {
            Hide();
        }

        trackedDock = dock;
    }

    internal void Hide()
    {
        Visible = false;
        helpVisible = false;
        list.ReleaseKeyboard();
    }

    /// <summary>Enter buys what the BUY button would; false when this window is shut.</summary>
    internal bool PressBuy()
    {
        if (Visible)
        {
            Buy(howMany);
        }

        return Visible;
    }

    internal void Draw()
    {
        if (!Visible)
        {
            return;
        }

        EnsurePosition();
        windowRect.size = CommanderWindowScale.Size(WindowId, DefaultSize, MinSize);
        windowRect = CommanderWindowScale.Clamp(WindowId, windowRect);
        windowRect = CommanderWindowScale.Window(WindowId, windowRect, DrawWindow, "BUY");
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

    /// <summary>Which heading of the list a ship stands under.</summary>
    private static string GroupOf(ShipDefinition definition)
    {
        if (CommanderPackRules.IsSubmarine(definition))
        {
            return Groups[3];
        }

        return definition.shipType switch
        {
            ShipType.CV or ShipType.LHA or ShipType.LFD => Groups[0],
            ShipType.DDG or ShipType.FFG => Groups[1],
            ShipType.LC => Groups[4],
            _ => Groups[2],
        };
    }

    /// <summary>Why the dock does not sell <paramref name="ship"/> now, in a few words, or null when it does.</summary>
    private static string? GetReason(ShipDefinition ship, FactionHQ? hq)
    {
        if (CommanderUnitBanService.IsBanned(ship))
        {
            return "banned here";
        }

        int dockLevel = CommanderNavalPurchaseService.DockLevel;
        if (dockLevel <= 0)
        {
            return "needs a dock";
        }

        if (CommanderEconomyService.IsResearchLocked(hq, ship))
        {
            return CommanderResearchNeed.Reason(hq, ship);
        }

        if (!CommanderNavalPurchaseService.IsUnlocked(ship, dockLevel))
        {
            return $"needs dock level {CommanderNavalPurchaseService.GetRequiredDockLevel(ship)}";
        }

        return CommanderNavalPurchaseService.GetReserve(hq, ship) > 0
            ? null
            : CommanderShopDetail.Shortfall(hq, CommanderEconomyService.ShipPriceOf(ship, hq));
    }

    private void FillList()
    {
        list.Clear();
        for (int i = 0; i < Groups.Length; i++)
        {
            list.AddGroup(Groups[i]);
        }

        FactionHQ? hq = CommanderGameAccess.GetLocalHq();
        IReadOnlyList<ShipDefinition> ships = service.ShipDefinitions;
        for (int i = 0; i < ships.Count; i++)
        {
            ShipDefinition ship = ships[i];
            int held = CommanderNavalPurchaseService.GetReserve(hq, ship);
            string price = held > 0 ? $"{held} free" : CommanderEconomyService.FundsLabel(CommanderEconomyService.ShipPriceOf(ship, hq));
            list.Add(new CommanderShopList.Row(ship, GroupOf(ship), ship.unitName, price, GetReason(ship, hq)));
        }

        if (!revealed)
        {
            revealed = true;
            list.Reveal(service.SelectedDefinition);
        }
    }

    private void Select(UnitDefinition definition)
    {
        if (!ReferenceEquals(service.SelectedDefinition, definition))
        {
            howMany = 1;
        }

        IReadOnlyList<ShipDefinition> ships = service.ShipDefinitions;
        for (int i = 0; i < ships.Count; i++)
        {
            if (ReferenceEquals(ships[i], definition))
            {
                service.SelectDefinition(i);
                return;
            }
        }
    }

    private void Buy(int count)
    {
        for (int n = count; n > 0; n--)
        {
            service.BeginPurchase();
        }

        list.Refresh();
    }

    private void DrawWindow(int windowId)
    {
        float y = 36f;
        if (CommanderUiTheme.DrawHelpButton(windowRect.width, ref helpVisible))
        {
            y = 36f + 10f + CommanderUiTheme.DrawHelpOverlay(
                new Rect(12f, 36f, windowRect.width - 24f, 92f),
                "Ships need a naval dock. Build one at the water's edge near a base you hold; each of its three levels opens larger ships. Pick a ship and press BUY, or click it twice. Shift and click buys five. A finished ship launches beside the dock and sails to the rally point.");
        }

        if (CommanderUiTheme.Press(new Rect(windowRect.width - 34f, 3f, 26f, 22f), "X", CommanderUiTheme.ChromeButton))
        {
            Hide();
            return;
        }

        if (list.NeedsRows)
        {
            FillList();
        }

        CommanderEconomyService.Instance?.CopyOwnDocks(docks);
        if (service.SelectedDock == null && docks.Count > 0)
        {
            service.SelectedDock = docks[0];
        }

        CommanderBuySource.Draw(
            new Rect(330f, y, windowRect.width - 342f, CommanderBuySource.Height),
            docks,
            service.SelectedDock,
            $"level {CommanderNavalPurchaseService.DockLevel} of {CommanderEconomyService.MaxLevel}",
            dock => service.SelectedDock = dock);
        y = CommanderBuyTabs.Draw(y, windowRect.width, CommanderBuyTabs.Kind.Sea);

        float maxDetail = windowRect.width - 340f;
        float detailWidth = CommanderWindowScale.Section(WindowId, DetailSlot, DefaultDetailWidth, MinDetailWidth, maxDetail);
        float height = windowRect.height - y - 14f;
        CommanderShopList.Row? clicked = list.Draw(
            new Rect(12f, y, windowRect.width - 24f - detailWidth - 14f, height), service.SelectedDefinition, "There are no ships to buy in this mission.");
        if (clicked != null)
        {
            Select(clicked.Definition);
            if (clicked.Reason == null && (Event.current.shift || list.DoubleClicked))
            {
                Buy(Event.current.shift ? 5 : 1);
            }
        }

        Rect right = new(windowRect.width - 12f - detailWidth, y, detailWidth, height);
        CommanderWindowScale.Splitter(WindowId, DetailSlot, new Rect(right.x - 11f, y, 8f, height), alongX: true, inverted: true, detailWidth, MinDetailWidth, maxDetail);
        const float queueHeight = QueueTileHeight + 26f;
        const float rallyHeight = 24f + 28f;
        List<string>? teamLines = CommanderTeamQueueService.Instance?.Lines;
        float teamHeight = teamLines == null || teamLines.Count == 0 ? 0f : 28f + (Mathf.Min(teamLines.Count, 3) * CommanderDepotUi.TeamLineHeight);
        float lower = queueHeight + 8f + rallyHeight + (teamHeight > 0f ? teamHeight + 8f : 0f);
        DrawDetail(new Rect(right.x, right.y, right.width, right.height - lower - 8f));
        float lowerY = right.yMax - lower;
        DrawBuildQueue(new Rect(right.x, lowerY, right.width, queueHeight));
        lowerY += queueHeight + 8f;
        if (teamHeight > 0f)
        {
            CommanderDepotUi.DrawTeamQueues(new Rect(right.x, lowerY, right.width, teamHeight), teamLines!);
            lowerY += teamHeight + 8f;
        }

        DrawRally(new Rect(right.x, lowerY, right.width, rallyHeight));
        CommanderUiTheme.DrawTooltip(new Rect(0f, 0f, windowRect.width, windowRect.height));
        GUI.DragWindow(new Rect(0f, 0f, windowRect.width - 72f, 28f));
    }

    private void DrawRally(Rect rect)
    {
        CommanderUiTheme.FitLineLabel(new Rect(rect.x, rect.y, rect.width, 22f), $"New ships gather at: {service.GetRallyLabel()}", CommanderUiTheme.MutedLabel);
        float half = (rect.width - 6f) * 0.5f;
        if (CommanderUiTheme.Press(new Rect(rect.x, rect.y + 24f, half, 28f), new GUIContent("SET RALLY POINT", "Click, then click the water where this dock's new ships should gather. Each one gets a place of its own."), CommanderUiTheme.Button))
        {
            service.BeginRallySelection();
        }

        if (CommanderUiTheme.Press(new Rect(rect.x + half + 6f, rect.y + 24f, half, 28f), new GUIContent("CLEAR RALLY POINT", "New ships wait beside the dock."), CommanderUiTheme.Button))
        {
            service.ClearRallyPoint();
        }
    }

    /// <summary>The picked ship: what it is, what it is for, and the button that buys it.</summary>
    private void DrawDetail(Rect rect)
    {
        ShipDefinition? definition = service.SelectedDefinition;
        if (definition == null)
        {
            return;
        }

        FactionHQ? hq = CommanderGameAccess.GetLocalHq();
        int held = CommanderNavalPurchaseService.GetReserve(hq, definition);
        float y = CommanderShopDetail.DrawHead(rect, definition, definition.unitName, GroupOf(definition), 96f);
        y = CommanderShopDetail.DrawFact(rect, y, "Good against", CommanderShopDetail.GoodAgainst(definition));
        y = CommanderShopDetail.DrawFact(rect, y, "Weapons", CommanderShopDetail.WeaponsOf(definition));
        int owned = CommanderShopDetail.CountOwned(definition);
        string onMap = owned == 0 ? "none" : owned.ToString(CultureInfo.InvariantCulture);
        y = CommanderShopDetail.DrawFact(rect, y, "You have", held > 0 ? $"{onMap}, {held} more in reserve" : onMap);
        y = CommanderShopDetail.DrawFact(rect, y, "Build time", CommanderBuildTimes.Format(CommanderBuildTimes.For(definition, hq)));

        const float footer = 118f;
        if (!string.IsNullOrWhiteSpace(definition.description) && rect.yMax - footer - y > 40f)
        {
            GUI.Label(new Rect(rect.x, y + 6f, rect.width, rect.yMax - footer - y - 10f), definition.description, DescriptionStyle);
        }

        y = rect.yMax - footer;
        howMany = CommanderShopDetail.DrawHowMany(rect, y + 6f, howMany, MostAtOnce);
        string? reason = GetReason(definition, hq);
        string note = reason == null ? service.StatusText
            : CommanderNavalPurchaseService.DockLevel <= 0 ? "Build a naval dock on the shore first (BUILD)."
            : CommanderEconomyService.IsResearchLocked(hq, definition) ? CommanderResearchNeed.Describe(hq, definition)
            : char.ToUpperInvariant(reason[0]) + reason.Substring(1) + ".";
        CommanderUiTheme.FitLineLabel(new Rect(rect.x, y + 40f, rect.width, 22f), note, reason != null ? CommanderUiTheme.WarningLabel : CommanderUiTheme.MutedLabel);
        y += 68f;
        float total = CommanderEconomyService.ShipPriceOf(definition, hq) * Mathf.Max(0, howMany - held);
        GUI.Label(new Rect(rect.x, y, rect.width * 0.5f, 40f), CommanderEconomyService.FundsLabel(total), CommanderUiTheme.Figure);
        if (CommanderEconomyService.IsResearchLocked(hq, definition))
        {
            CommanderResearchNeed.DrawButton(new Rect(rect.xMax - 190f, y, 190f, 40f), hq, definition);
            return;
        }

        bool oldEnabled = GUI.enabled;
        GUI.enabled = oldEnabled && reason == null;
        if (CommanderUiTheme.Press(new Rect(rect.xMax - 170f, y, 170f, 40f), "BUY ›", CommanderUiTheme.PrimaryButton))
        {
            Buy(howMany);
        }

        GUI.enabled = oldEnabled;
    }

    /// <summary>Hulls waiting at the dock, as the depot window shows its queue: the first one
    /// carries the build countdown.</summary>
    private void DrawBuildQueue(Rect rect)
    {
        GUI.Box(rect, string.Empty, CommanderUiTheme.Inset);
        GUI.Label(new Rect(rect.x + 10f, rect.y + 2f, 120f, 18f), "ON THE WAY", CommanderUiTheme.Caption);
        IReadOnlyList<ShipDefinition> queue = service.BuildQueue;
        if (CommanderUiTheme.Press(new Rect(rect.xMax - 78f, rect.y, 78f, 19f), new GUIContent("CLEAR", "Empties the build queue and gives the money back."), CommanderUiTheme.ChromeButton))
        {
            service.ClearBuildQueue();
        }

        List<CommanderTeamQueueService.TeamRun>? teamRuns = CommanderTeamQueueService.Instance?.Runs;
        Unit? dock = service.SelectedDock;
        bool teamQueued = false;
        for (int i = 0; dock != null && teamRuns != null && i < teamRuns.Count && !teamQueued; i++)
        {
            teamQueued = ReferenceEquals(teamRuns[i].Depot, dock);
        }

        if (queue.Count == 0 && !teamQueued)
        {
            GUI.Label(new Rect(rect.x + 10f, rect.y + 22f, rect.width - 20f, rect.height - 26f), "Nothing on the way.", CommanderUiTheme.MutedLabel);
            return;
        }

        float x = rect.x + 10f;
        const float tileHeight = QueueTileHeight;
        float limit = rect.xMax - 10f;
        if (!DrawOwnQueue(queue, ref x, rect.y, tileHeight, limit))
        {
            return;
        }

        // Teammates' hulls at this dock: theirs to cancel, so these only show.
        for (int i = 0; dock != null && teamRuns != null && i < teamRuns.Count; i++)
        {
            CommanderTeamQueueService.TeamRun run = teamRuns[i];
            if (!ReferenceEquals(run.Depot, dock))
            {
                continue;
            }

            float teamLeft = run.BuildDoneAt >= 0f ? Mathf.Max(0f, run.BuildDoneAt - Time.time) : -1f;
            if (!CommanderDepotUi.DrawQueueTile(ref x, rect.y + 20f, tileHeight * 1.4f, tileHeight, limit, run.Definition, run.Count, out _, teamLeft, 0f, run.Owner))
            {
                return;
            }
        }
    }

    /// <summary>False when the row is full or a click just changed the queue.</summary>
    private bool DrawOwnQueue(IReadOnlyList<ShipDefinition> queue, ref float x, float rectY, float tileHeight, float limit)
    {
        bool blocked = service.LaunchBlocked;
        string? held = service.HeldReason;
        float buildLeft = blocked || held != null ? -1f : service.BuildLeft;
        for (int i = 0; i < queue.Count; i++)
        {
            float tileX = x;
            bool fits = CommanderDepotUi.DrawQueueTile(ref x, rectY + 20f, tileHeight * 1.4f, tileHeight, limit, queue[i], 1, out bool clicked, i == 0 ? buildLeft : -1f, service.BuildSeconds);
            if (clicked)
            {
                service.CancelQueued(i);
                return false;
            }

            if (!fits)
            {
                return false;
            }

            // Built, but no clear water to launch into: a countdown stuck at 0:01 read as a hang.
            if (i == 0 && blocked)
            {
                GUI.Label(new Rect(tileX + 4f, rectY + 21f, (tileHeight * 1.4f) - 8f, 16f), new GUIContent("NO WATER", "No clear water beside the dock. Move the ships waiting there, or set a rally point."), CommanderUiTheme.Caption);
            }
            else if (i == 0 && held != null)
            {
                GUI.Label(new Rect(tileX + 4f, rectY + 21f, (tileHeight * 1.4f) - 8f, 16f), new GUIContent("ON HOLD", held), CommanderUiTheme.Caption);
            }
        }

        return true;
    }

    private void EnsurePosition()
    {
        if (positionInitialized)
        {
            return;
        }

        Vector2 size = CommanderWindowScale.Size(WindowId, DefaultSize, MinSize);
        windowRect = CommanderPanelLayout.Left(size);
        positionInitialized = true;
    }
}
