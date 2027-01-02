using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace GroundControlRts;

internal sealed class CommanderNavalPurchaseUi
{
    private const int WindowId = 0x434F4D4E;
    private const float Inset = CommanderUiTheme.Inside;
    private const float QueueTileHeight = 44f;
    private const float QueueHeight = QueueTileHeight + 28f;
    private const float MinListHeight = 206f;
    private const int MostAtOnce = 10;

    /// <summary>The groups of the list, largest ships first.</summary>
    private static readonly string[] Groups =
    {
        "Carriers and assault ships",
        "Destroyers and frigates",
        "Corvettes and patrol boats",
        "Submarines",
        "Landing craft",
    };

    private static readonly Vector2 MinSize = new(360f, 360f);

    private readonly CommanderNavalPurchaseService service;
    private readonly CommanderShopList list = new("sea", opensWithAll: true);
    private readonly List<Unit> docks = new();
    private bool helpVisible;
    private Unit? trackedDock;
    private bool positionInitialized;
    private Rect windowRect;
    private int howMany = 1;
    private bool revealed;

    /// <summary>How tall the picked ship's part and the whole panel came out when they were last drawn.</summary>
    private float detailHeight = 160f;
    private float wantedHeight = CommanderPanelLayout.MostSideHeight;

    internal CommanderNavalPurchaseUi(CommanderNavalPurchaseService service)
    {
        this.service = service;
    }

    internal bool Visible { get; private set; }

    internal Rect Area => CommanderWindowScale.Visual(WindowId, windowRect);

    private Vector2 DefaultSize => CommanderPanelLayout.SideSize(CommanderBuyTabs.PanelWidth, wantedHeight);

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
        windowRect = CommanderWindowScale.Window(WindowId, windowRect, DrawWindow, "Buy");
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

        if (CommanderNavalPurchaseService.DockLevel <= 0)
        {
            return "needs a dock";
        }

        if (CommanderEconomyService.IsResearchLocked(hq, ship))
        {
            return CommanderResearchNeed.Reason(hq, ship);
        }

        if (CommanderShopDetail.NoRoom(hq, ship) is string full)
        {
            return full;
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
            if (!CommanderPackRules.InArsenal(ship, hq))
            {
                continue;
            }

            int held = CommanderNavalPurchaseService.GetReserve(hq, ship);
            float cost = CommanderEconomyService.ShipPriceOf(ship, hq);
            string price = held > 0 ? $"{held} free" : CommanderEconomyService.FundsLabel(cost);
            list.Add(new CommanderShopList.Row(ship, GroupOf(ship), ship.unitName, price, GetReason(ship, hq), locked: CommanderEconomyService.IsResearchLocked(hq, ship))
            {
                Family = CommanderUnitFamilies.Of(ship, ship.unitName),
                Cost = cost,
                Held = held,
                HeldWord = "free",
            });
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
        float y = CommanderUiTheme.TitleHeight;
        CommanderBuyTabs.Draw(CommanderBuyTabs.Kind.Sea);
        if (CommanderUiTheme.DrawHelpButton(windowRect.width, ref helpVisible))
        {
            y += 8f + CommanderUiTheme.DrawHelpOverlay(
                new Rect(Inset, y, windowRect.width - (Inset * 2f), 92f),
                "Ships need a naval dock. Build one at the water's edge near a base you hold; each of its three levels opens larger ships. Pick a ship and press Buy, or click it twice. Shift and click buys five. A finished ship launches beside the dock and sails to the rally point.");
        }

        if (CommanderUiTheme.CloseButton(windowRect.width))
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

        float width = windowRect.width - (Inset * 2f);
        CommanderBuySource.Draw(
            new Rect(Inset, y, width, CommanderBuySource.Height),
            docks,
            service.SelectedDock,
            $"level {CommanderNavalPurchaseService.DockLevel} of {CommanderEconomyService.MaxLevel}",
            dock => service.SelectedDock = dock);
        y += CommanderBuySource.Height + 10f;

        List<string>? teamLines = CommanderTeamQueueService.Instance?.Lines;
        float teamHeight = teamLines == null || teamLines.Count == 0 ? 0f : 32f + (Mathf.Min(teamLines.Count, 3) * CommanderDepotUi.TeamLineHeight);
        float queueHeight = IsAnythingQueued() ? QueueHeight : 0f;
        const float rallyHeight = 32f;
        float lower = detailHeight + 6f
            + (queueHeight > 0f ? queueHeight + 6f : 0f)
            + (teamHeight > 0f ? teamHeight + 6f : 0f)
            + rallyHeight + Inset;
        wantedHeight = y + Mathf.Max(MinListHeight, list.WantedHeight) + 6f + lower;

        float listHeight = Mathf.Max(MinListHeight, windowRect.height - y - 6f - lower);
        CommanderShopList.Row? clicked = list.Draw(
            new Rect(Inset, y, width, listHeight), service.SelectedDefinition, "There are no ships to buy in this mission.");
        if (clicked != null)
        {
            Select(clicked.Definition);
            if (clicked.Reason == null && (Event.current.shift || list.DoubleClicked))
            {
                Buy(Event.current.shift ? 5 : 1);
            }
        }

        y += listHeight + 6f;
        DrawDetail(new Rect(Inset, y, width, detailHeight));
        y += detailHeight + 6f;
        if (queueHeight > 0f)
        {
            DrawBuildQueue(new Rect(Inset, y, width, queueHeight));
            y += queueHeight + 6f;
        }

        if (teamHeight > 0f)
        {
            CommanderDepotUi.DrawTeamQueues(new Rect(Inset, y, width, teamHeight), teamLines!);
            y += teamHeight + 6f;
        }

        CommanderShopDetail.DrawRally(
            new Rect(Inset, y, width * 0.5f, rallyHeight),
            service.GetRallyLabel(),
            service.TryGetSelectedRallyPoint(out _),
            service.AwaitingRallySelection,
            service.AwaitingRallySelection ? service.CancelRallySelection : service.BeginRallySelection,
            service.ClearRallyPoint);
        CommanderUiTheme.KeepTooltip();
        GUI.DragWindow(new Rect(0f, 0f, windowRect.width - 128f, CommanderUiTheme.TitleHeight));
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
        float y = CommanderShopDetail.DrawHead(rect, definition.unitName, GroupOf(definition), definition.description);
        y = CommanderShopDetail.DrawFact(rect, y, "Good against", CommanderShopDetail.GoodAgainst(definition));
        y = CommanderShopDetail.DrawFact(rect, y, "Weapons", CommanderShopDetail.WeaponsOf(definition));
        int owned = CommanderShopDetail.CountOwned(definition);
        string onMap = owned == 0 ? "none" : owned.ToString(CultureInfo.InvariantCulture);
        string have = held > 0 ? $"{onMap}, {held} more in reserve" : onMap;
        y = CommanderShopDetail.DrawFact(rect, y, "You have", $"{have}. Built in {CommanderBuildTimes.Format(CommanderBuildTimes.For(definition, hq))}");
        y = CommanderShopDetail.DrawSupply(rect, y, hq, definition);

        string? reason = GetReason(definition, hq);
        bool research = CommanderEconomyService.IsResearchLocked(hq, definition);
        string note = reason == null ? service.StatusText
            : CommanderNavalPurchaseService.DockLevel <= 0 ? "Build a naval dock on the shore first (Build)."
            : research ? CommanderResearchNeed.Describe(hq, definition)
            : CommanderShopDetail.Explain(hq, definition, reason);
        y = CommanderShopDetail.DrawNote(rect, y, note, reason != null) + 3f;
        const float buttonWidth = 170f;
        Rect button = new(rect.xMax - buttonWidth, y, buttonWidth, CommanderShopDetail.BuyRowHeight);
        float priceX = rect.x + CommanderShopDetail.HowManyWidth + 12f;
        float total = CommanderEconomyService.ShipPriceOf(definition, hq) * Mathf.Max(0, howMany - held);
        if (!CommanderSupplyRaise.DrawButton(new Rect(rect.x, y, button.x - rect.x - 8f, button.height), hq, definition))
        {
            howMany = CommanderShopDetail.DrawHowMany(rect.x, y, CommanderShopDetail.BuyRowHeight, howMany, MostAtOnce);
            GUI.Label(new Rect(priceX, y, button.x - priceX - 8f, button.height), CommanderEconomyService.FundsLabel(total), CommanderUiTheme.Figure);
        }

        if (Event.current.type == EventType.Repaint)
        {
            detailHeight = button.yMax - rect.y;
        }

        if (research)
        {
            CommanderResearchNeed.DrawButton(button, hq, definition);
            return;
        }

        bool oldEnabled = GUI.enabled;
        GUI.enabled = oldEnabled && reason == null;
        if (CommanderUiTheme.Press(button, "Buy ›", CommanderUiTheme.PrimaryButton))
        {
            Buy(howMany);
        }

        GUI.enabled = oldEnabled;
    }

    private bool IsAnythingQueued()
    {
        if (service.BuildQueue.Count > 0)
        {
            return true;
        }

        List<CommanderTeamQueueService.TeamRun>? teamRuns = CommanderTeamQueueService.Instance?.Runs;
        for (int i = 0; service.SelectedDock != null && teamRuns != null && i < teamRuns.Count; i++)
        {
            if (ReferenceEquals(teamRuns[i].Depot, service.SelectedDock))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Hulls waiting at the dock, as the depot window shows its queue: the first one
    /// carries the build countdown.</summary>
    private void DrawBuildQueue(Rect rect)
    {
        GUI.Label(new Rect(rect.x, rect.y, 140f, 22f), "On the way", CommanderUiTheme.Caption);
        IReadOnlyList<ShipDefinition> queue = service.BuildQueue;
        if (CommanderUiTheme.Press(new Rect(rect.xMax - 60f, rect.y, 60f, 22f), new GUIContent("Clear", "Empties the build queue and gives the money back."), CommanderUiTheme.ChromeButton))
        {
            service.ClearBuildQueue();
        }

        List<CommanderTeamQueueService.TeamRun>? teamRuns = CommanderTeamQueueService.Instance?.Runs;
        Unit? dock = service.SelectedDock;
        float x = rect.x;
        const float tileHeight = QueueTileHeight;
        float limit = rect.xMax;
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
            if (!CommanderDepotUi.DrawQueueTile(ref x, rect.y + 24f, tileHeight * 1.4f, tileHeight, limit, run.Definition, run.Count, out _, teamLeft, 0f, run.Owner))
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
            bool fits = CommanderDepotUi.DrawQueueTile(ref x, rectY + 24f, tileHeight * 1.4f, tileHeight, limit, queue[i], 1, out bool clicked, i == 0 ? buildLeft : -1f, service.BuildSeconds);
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
                GUI.Label(new Rect(tileX + 4f, rectY + 25f, (tileHeight * 1.4f) - 8f, 20f), new GUIContent("No water", "No clear water beside the dock. Move the ships waiting there, or set a rally point."), CommanderUiTheme.Caption);
            }
            else if (i == 0 && held != null)
            {
                GUI.Label(new Rect(tileX + 4f, rectY + 25f, (tileHeight * 1.4f) - 8f, 20f), new GUIContent("On hold", held), CommanderUiTheme.Caption);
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
