using System;
using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

internal sealed class CommanderDepotUi
{
    /// <summary>One teammate's queue per row, tall enough for the label at full size.</summary>
    internal const float TeamLineHeight = 22f;

    private const int WindowId = 0x434F4D44;

    /// <summary>Network lag on a teammate's clock: two done times this close are the same build.</summary>
    private const float WaitingSlackSeconds = 1f;

    private const float Inset = 10f;
    private const float QueueTileHeight = 38f;
    private const float QueueHeight = QueueTileHeight + 25f;
    private const float MinListHeight = 110f;
    private const int MostAtOnce = 20;

    /// <summary>The groups of the list, in the order a player fills an army.</summary>
    private static readonly string[] Groups =
    {
        "TANKS",
        "ARMOURED CARRIERS",
        "LIGHT VEHICLES",
        "AIR DEFENCE",
        "ARTILLERY",
        "SUPPLY AND SUPPORT",
    };

    private static readonly Vector2 MinSize = new(360f, 360f);

    private static GUIStyle? rightCaption;

    private readonly CommanderSpawnService spawnService;
    private readonly CommanderConvoyUi convoyUi;
    private readonly CommanderShopList list = new("ground");
    private VehicleDepot? trackedDepot;
    private Rect windowRect;
    private bool positionInitialized;
    private VehicleDefinition? detailDefinition;
    private int howMany = 1;
    private bool helpVisible;

    /// <summary>How tall the picked vehicle's part and the whole panel came out when they were last drawn.</summary>
    private float detailHeight = 160f;
    private float wantedHeight = CommanderPanelLayout.MostSideHeight;

    internal CommanderDepotUi(CommanderSpawnService spawnService)
    {
        this.spawnService = spawnService;
        convoyUi = new CommanderConvoyUi(spawnService);
    }

    internal bool Visible { get; private set; }

    internal Rect Area => CommanderWindowScale.Visual(WindowId, windowRect);

    private static GUIStyle RightCaption => rightCaption ??= new GUIStyle(CommanderUiTheme.Caption) { alignment = TextAnchor.MiddleRight };

    /// <summary>One queue picture. <paramref name="buildLeft"/> is the head's build countdown in
    /// seconds, negative for any other tile; the naval dock's queue draws with this too.
    /// <paramref name="clicked"/> is true when the player clicked the tile to cancel one. A tile with
    /// an <paramref name="owner"/> is a teammate's, drawn dimmed, and cannot be cancelled from here.</summary>
    internal static bool DrawQueueTile(ref float x, float y, float width, float height, float limit, UnitDefinition definition, int count, out bool clicked, float buildLeft = -1f, float buildSeconds = 0f, string? owner = null, bool waiting = false)
    {
        clicked = false;
        if (x + width > limit)
        {
            GUI.Label(new Rect(x, y, 40f, height), "...", CommanderUiTheme.MutedLabel);
            return false;
        }

        Rect tile = new(x, y, width, height);
        Color tint = GUI.color;
        if (owner != null)
        {
            GUI.color = new Color(tint.r, tint.g, tint.b, tint.a * 0.6f);
        }

        GUI.Box(tile, GUIContent.none, CommanderUiTheme.Panel);
        CommanderUnitGlyph.Draw(tile, definition);
        if (count > 1)
        {
            GUI.Label(new Rect(tile.x, tile.yMax - 17f, tile.width - 4f, 16f), $"x{count}", RightCaption);
        }

        if (waiting)
        {
            GUI.Label(new Rect(tile.x + 4f, tile.y + 1f, tile.width - 8f, 16f), "WAITING", CommanderUiTheme.Caption);
        }
        else if (buildLeft >= 0f)
        {
            GUI.Label(new Rect(tile.x + 4f, tile.y + 1f, tile.width - 8f, 16f), CommanderBuildTimes.Format(buildLeft), CommanderUiTheme.Caption);
            float done = buildSeconds > 0f ? 1f - Mathf.Clamp01(buildLeft / buildSeconds) : 1f;
            GUI.Box(new Rect(tile.x + 1f, tile.yMax - 4f, (tile.width - 2f) * done, 3f), GUIContent.none, CommanderUiTheme.SelectedButton);
        }

        GUI.color = tint;
        string tooltip = owner != null ? $"Queued by {owner}." : "Click to cancel one and get its money back.";
        bool pressed = GUI.Button(tile, new GUIContent(string.Empty, $"{CommanderGameAccess.GetVehicleLabel(definition)}\n{tooltip}"), GUIStyle.none);
        clicked = pressed && owner == null;
        x += width + 4f;
        return true;
    }

    /// <summary>What teammates have queued: theirs to cancel, so this only reads.</summary>
    /// <param name="rect">The box; it shows as many rows as fit.</param>
    /// <param name="lines">One line per teammate's queue.</param>
    internal static void DrawTeamQueues(Rect rect, List<string> lines)
    {
        GUI.Box(rect, string.Empty, CommanderUiTheme.Inset);
        int rows = Mathf.Clamp(Mathf.FloorToInt((rect.height - 24f) / TeamLineHeight), 1, lines.Count);
        int hidden = lines.Count - rows;
        GUI.Label(new Rect(rect.x + 10f, rect.y + 2f, rect.width - 20f, 18f), hidden > 0 ? $"TEAM QUEUES  (+{hidden} MORE)" : "TEAM QUEUES", CommanderUiTheme.Caption);
        for (int i = 0; i < rows; i++)
        {
            // One line, never wrapped, so the text keeps its size.
            CommanderUiTheme.FitLineLabel(new Rect(rect.x + 10f, rect.y + 22f + (i * TeamLineHeight), rect.width - 20f, TeamLineHeight), lines[i], CommanderUiTheme.Label);
        }
    }

    internal void ResetPosition()
    {
        positionInitialized = false;
    }

    internal void Reset()
    {
        trackedDepot = null;
        Visible = false;
        helpVisible = false;
        convoyUi.Hide();
        list.ReleaseKeyboard();
    }

    internal void Tick()
    {
        VehicleDepot? selectedDepot = spawnService.SelectedDepot;
        if (!ReferenceEquals(selectedDepot, trackedDepot))
        {
            trackedDepot = selectedDepot;
            Visible = selectedDepot != null;
            helpVisible = false;
            list.Refresh();
        }
        else if (selectedDepot == null)
        {
            Visible = false;
        }

        if (!Visible)
        {
            list.ReleaseKeyboard();
            if (convoyUi.Visible)
            {
                convoyUi.Hide();
            }
        }

        Vector2 size = CommanderWindowScale.Size(
            WindowId,
            CommanderPanelLayout.SideSize(CommanderBuyTabs.PanelWidth, wantedHeight),
            MinSize);
        if (!positionInitialized)
        {
            windowRect = CommanderPanelLayout.Left(size);
            positionInitialized = true;
        }
        else
        {
            windowRect.size = size;
        }

        windowRect = CommanderWindowScale.Clamp(WindowId, windowRect);
    }

    /// <summary>Enter buys what the BUY button would: the picked vehicle, as many as asked for.</summary>
    internal void PressBuy()
    {
        if (Visible && detailDefinition != null)
        {
            Buy(detailDefinition, howMany);
        }
    }

    internal bool ContainsScreenPoint(Vector2 screenPoint)
    {
        Vector2 guiPoint = CommanderUiScale.ScreenToGui(screenPoint);
        return Visible && (CommanderWindowScale.Visual(WindowId, windowRect).Contains(guiPoint) || convoyUi.ContainsScreenPoint(screenPoint));
    }

    internal void Draw()
    {
        if (!Visible || spawnService.SelectedDepot == null)
        {
            return;
        }

        CommanderUiTheme.Ensure();
        windowRect = CommanderWindowScale.Window(WindowId, windowRect, DrawWindow, CommanderDraftService.IsDraftMission ? "RESERVE" : "BUY");
        windowRect = CommanderWindowScale.Clamp(WindowId, windowRect);
        convoyUi.Draw();
    }

    /// <summary>Which heading of the list a vehicle stands under.</summary>
    private static string GroupOf(VehicleDefinition definition)
    {
        return CommanderGameAccess.GetVehicleCategoryLabel(definition) switch
        {
            "MBT" => Groups[0],
            "AFV" => Groups[1],
            "Light Vehicle" or "UGV" => Groups[2],
            "AAA" or "IR SAM" or "Radar SAM" or "Radar" => Groups[3],
            "Artillery" => Groups[4],
            _ => Groups[5],
        };
    }

    /// <summary>"2, 3 more in reserve": what is on the map and what waits to be sent out.</summary>
    private static string DescribeOwned(VehicleDefinition definition, int held)
    {
        int owned = CommanderShopDetail.CountOwned(definition);
        string onMap = owned == 0 ? "none" : owned.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return held > 0 ? $"{onMap}, {held} more in reserve" : onMap;
    }

    private void Buy(VehicleDefinition definition, int count)
    {
        for (int n = count; n > 0; n--)
        {
            spawnService.QueueVehicle(definition);
        }

        list.Refresh();
    }

    /// <summary>Why this depot does not sell <paramref name="vehicle"/> now, in a few words, or null when it does.</summary>
    private string? GetReason(VehicleDefinition vehicle, FactionHQ? hq)
    {
        if (spawnService.IsLockedAtSelectedDepot(vehicle))
        {
            return CommanderEconomyService.IsResearchLocked(hq, vehicle)
                ? CommanderResearchNeed.Reason(hq, vehicle)
                : $"needs depot level {CommanderEconomyService.GetRequiredDepotLevel(vehicle)}";
        }

        if (CommanderShopDetail.NoRoom(hq, vehicle) is string full)
        {
            return full;
        }

        return CommanderFactionVehicleService.GetReserveCount(vehicle) > 0
            ? null
            : CommanderShopDetail.Shortfall(hq, CommanderFactionVehicleService.GetPurchaseCost(vehicle));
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
        List<VehicleDefinition> vehicles = spawnService.GetFilteredVehicleDefinitions("All");
        for (int i = 0; i < vehicles.Count; i++)
        {
            VehicleDefinition vehicle = vehicles[i];
            int held = CommanderFactionVehicleService.GetReserveCount(vehicle);
            string price = draft ? $"{held} left"
                : held > 0 ? $"{held} free"
                : CommanderEconomyService.FundsLabel(CommanderFactionVehicleService.GetPurchaseCost(vehicle));
            list.Add(new CommanderShopList.Row(vehicle, GroupOf(vehicle), CommanderGameAccess.GetVehicleLabel(vehicle), price, GetReason(vehicle, hq)));
        }

        if ((detailDefinition == null || !vehicles.Contains(detailDefinition)) && vehicles.Count > 0)
        {
            detailDefinition = vehicles[0];
            list.Reveal(detailDefinition);
        }
    }

    private void DrawWindow(int windowId)
    {
        float y = 34f;
        bool draft = CommanderDraftService.IsDraftMission;
        CommanderBuyTabs.Draw(CommanderBuyTabs.Kind.Ground);
        if (CommanderUiTheme.DrawHelpButton(windowRect.width, ref helpVisible))
        {
            string help = draft
                ? "DRAFT: nothing is for sale. The list is what is left of the army you drafted; the battle queued all of it across your depots when it started. Pick a vehicle and send another one out of this depot, or clear the queue to keep its units in reserve."
                : $"Pick a vehicle and press BUY, or click it twice. Shift and click buys five. Every unit takes a build time and draws fuel and ammo from the depots within {CommanderSettings.SupplyStoreRangeKm:0} km. New units gather at the rally point: right-click the ground with the depot selected to move it.";
            y += CommanderUiTheme.DrawHelpOverlay(new Rect(Inset, y, windowRect.width - (Inset * 2f), 92f), help) + 8f;
        }

        if (CommanderUiTheme.Press(new Rect(windowRect.width - 34f, 3f, 26f, 22f), "X", CommanderUiTheme.ChromeButton))
        {
            Visible = false;
            list.ReleaseKeyboard();
            return;
        }

        if (list.NeedsRows)
        {
            FillList();
        }

        VehicleDepot? depot = spawnService.SelectedDepot;
        int level = depot != null ? CommanderEconomyService.GetDepotLevel(CommanderGameAccess.GetDepotOwner(depot)) : 1;
        float width = windowRect.width - (Inset * 2f);
        CommanderBuySource.Draw(
            new Rect(Inset, y, width, CommanderBuySource.Height),
            spawnService.OwnDepots(),
            depot != null ? CommanderGameAccess.GetDepotOwner(depot) : null,
            $"level {level}",
            spawnService.SelectDepot,
            spawnService.FindDepotNearerToRally(),
            spawnService.SelectDepotKeepingRally);
        y += CommanderBuySource.Height + 6f;

        List<string>? teamLines = CommanderTeamQueueService.Instance?.Lines;
        float teamHeight = teamLines == null || teamLines.Count == 0 ? 0f : 28f + (Mathf.Min(teamLines.Count, 3) * TeamLineHeight);
        float queueHeight = IsAnythingQueued() ? QueueHeight : 0f;
        float ordersHeight = HasReserveOrders() ? 58f : 28f;
        float lower = detailHeight + 6f
            + (queueHeight > 0f ? queueHeight + 6f : 0f)
            + (teamHeight > 0f ? teamHeight + 6f : 0f)
            + ordersHeight + Inset;
        wantedHeight = y + Mathf.Max(MinListHeight, list.WantedHeight) + 6f + lower;

        float listHeight = Mathf.Max(MinListHeight, windowRect.height - y - 6f - lower);
        CommanderShopList.Row? clicked = list.Draw(new Rect(Inset, y, width, listHeight), detailDefinition, draft ? "Nothing is left in your reserve." : "This depot has nothing to sell.");
        if (clicked != null)
        {
            if (!ReferenceEquals(detailDefinition, clicked.Definition))
            {
                howMany = 1;
            }

            detailDefinition = (VehicleDefinition)clicked.Definition;
            if (clicked.Reason == null && (Event.current.shift || list.DoubleClicked))
            {
                Buy(detailDefinition, Event.current.shift ? 5 : 1);
            }
        }

        y += listHeight + 6f;
        DrawDetail(new Rect(Inset, y, width, detailHeight));
        y += detailHeight + 6f;
        if (queueHeight > 0f)
        {
            DrawQueue(new Rect(Inset, y, width, queueHeight));
            y += queueHeight + 6f;
        }

        if (teamHeight > 0f)
        {
            DrawTeamQueues(new Rect(Inset, y, width, teamHeight), teamLines!);
            y += teamHeight + 6f;
        }

        DrawDepotOrders(new Rect(Inset, y, width, ordersHeight));
        CommanderUiTheme.DrawTooltip(new Rect(0f, 0f, windowRect.width, windowRect.height));
        GUI.DragWindow(new Rect(0f, 0f, windowRect.width - 72f, 28f));
    }

    /// <summary>The picked vehicle: what it is, what it is for, and the button that buys it.</summary>
    private void DrawDetail(Rect rect)
    {
        VehicleDefinition? definition = detailDefinition;
        if (definition == null)
        {
            return;
        }

        FactionHQ? hq = CommanderGameAccess.GetLocalHq();
        bool draft = CommanderDraftService.IsDraftMission;
        int held = CommanderFactionVehicleService.GetReserveCount(definition);
        float y = CommanderShopDetail.DrawHead(
            rect, CommanderGameAccess.GetVehicleLabel(definition), CommanderGameAccess.GetVehicleCategoryLabel(definition).ToUpperInvariant(), definition.description);
        y = CommanderShopDetail.DrawFact(rect, y, "Good against", CommanderShopDetail.GoodAgainst(definition));
        y = CommanderShopDetail.DrawFact(rect, y, "Weapons", CommanderShopDetail.WeaponsOf(definition));
        y = CommanderShopDetail.DrawFact(rect, y, "Needs", CommanderShopDetail.NeedsOf(definition));
        y = CommanderShopDetail.DrawFact(rect, y, "You have", $"{DescribeOwned(definition, held)}. Built in {CommanderBuildTimes.Format(held > 0 ? 0f : CommanderBuildTimes.For(definition, hq))}");
        y = CommanderShopDetail.DrawSupply(rect, y, hq, definition);
        string takes = string.Empty;
        float supply = 0f;
        if (CommanderFeatureGate.AdvancedFeaturesEnabled)
        {
            // What the depots around lack comes with the unit, at its price.
            if (spawnService.SelectedDepot?.attachedUnit is Unit depot && CommanderSupplyStoreService.Instance is { } stores)
            {
                stores.TryGetMissingCost(hq, depot.GlobalPosition(), definition, howMany, out supply, out _);
            }

            takes = $"Takes {CommanderSupplyStoreService.GetSpawnFuelKg(definition, hq):0} kg fuel and {CommanderSupplyStoreService.GetSpawnAmmoKg(definition, hq):0} kg ammo each.";
            y = CommanderShopDetail.DrawFact(rect, y, "Supplies", supply > 0f ? $"the depots are short, {CommanderEconomyService.FundsLabel(supply)} more" : string.Empty);
        }

        int warheads = CommanderFactionVehicleService.GetWarheadCost(definition);
        if (warheads > 0)
        {
            y = CommanderShopDetail.DrawFact(rect, y, "Warheads", $"{warheads} of the {CommanderEconomyService.GetFriendlyWarheads()} you have");
        }

        string? reason = GetReason(definition, hq);
        bool research = spawnService.IsLockedAtSelectedDepot(definition) && CommanderEconomyService.IsResearchLocked(hq, definition);
        string note = research ? CommanderResearchNeed.Describe(hq, definition) : reason != null ? CommanderShopDetail.Explain(hq, definition, reason) : spawnService.StatusText;
        y = CommanderShopDetail.DrawNote(rect, y, note, reason != null) + 3f;
        string price = draft ? $"{held} left"
            : CommanderEconomyService.FundsLabel((CommanderFactionVehicleService.GetPurchaseCost(definition) * Mathf.Max(0, howMany - held)) + supply);
        const float buttonWidth = 160f;
        Rect button = new(rect.xMax - buttonWidth, y, buttonWidth, CommanderShopDetail.BuyRowHeight);
        float priceX = rect.x + CommanderShopDetail.HowManyWidth + 12f;
        if (!CommanderSupplyRaise.DrawButton(new Rect(rect.x, y, button.x - rect.x - 8f, button.height), hq, definition))
        {
            howMany = CommanderShopDetail.DrawHowMany(rect.x, y, CommanderShopDetail.BuyRowHeight, howMany, MostAtOnce);
            GUI.Label(new Rect(priceX, y, button.x - priceX - 8f, button.height), new GUIContent(price, takes), CommanderUiTheme.Figure);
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
        if (CommanderUiTheme.Press(button, draft ? "SEND OUT ›" : "BUY ›", CommanderUiTheme.PrimaryButton))
        {
            Buy(definition, howMany);
        }

        GUI.enabled = oldEnabled;
    }

    private bool HasReserveOrders()
    {
        return spawnService.CountUnqueuedReserve() > 0 || spawnService.IsAutoReserveDepotSelected();
    }

    /// <summary>What this depot does with its units: where they gather, which group they join, the reserve.</summary>
    private void DrawDepotOrders(Rect rect)
    {
        bool draft = CommanderDraftService.IsDraftMission;
        float width = (rect.width - (draft ? 6f : 12f)) / (draft ? 2f : 3f);
        float y = rect.y;
        CommanderShopDetail.DrawRally(
            new Rect(rect.x, y, width, 28f),
            spawnService.GetRallyLabel(),
            spawnService.GetSelectedQueue() is { HasRallyPoint: true, IsDefaultRallyPoint: false },
            spawnService.AwaitingRallyPointSelection,
            spawnService.AwaitingRallyPointSelection ? spawnService.CancelRallyPointSelection : spawnService.BeginRallyPointSelection,
            spawnService.ClearRallyPoint);
        int reinforceGroup = spawnService.GetReinforceGroup();
        if (CommanderUiTheme.FitWordButton(
            new Rect(rect.x + width + 6f, y, width, 28f),
            new GUIContent(reinforceGroup == 0 ? "NO GROUP" : $"GROUP {reinforceGroup}", "Puts every unit this depot builds into that control group. Click to step through them."),
            reinforceGroup == 0 ? CommanderUiTheme.Button : CommanderUiTheme.SelectedButton))
        {
            if (reinforceGroup == 9)
            {
                spawnService.ClearReinforceGroup();
            }
            else
            {
                spawnService.CycleReinforceGroup();
            }
        }

        if (!draft && CommanderUiTheme.FitWordButton(
            new Rect(rect.x + ((width + 6f) * 2f), y, width, 28f),
            new GUIContent("PRESETS", "Save a group of vehicles with where each one stands, and buy the whole group in one click."),
            convoyUi.Visible ? CommanderUiTheme.SelectedButton : CommanderUiTheme.Button))
        {
            convoyUi.Toggle();
        }

        if (!HasReserveOrders())
        {
            return;
        }

        y += 30f;
        float half = (rect.width - 6f) * 0.5f;
        int reserve = spawnService.CountUnqueuedReserve();
        bool oldEnabled = GUI.enabled;
        GUI.enabled = oldEnabled && reserve > 0;
        if (CommanderUiTheme.Press(
            new Rect(rect.x, y, half, 28f),
            new GUIContent($"SEND RESERVE ({reserve})", "Queues every vehicle in your reserve, such as what your factories made, at this depot. They are free."),
            CommanderUiTheme.Button))
        {
            spawnService.SpawnReserveAtSelectedDepot();
        }

        GUI.enabled = oldEnabled;
        if (CommanderUiTheme.Press(
            new Rect(rect.x + half + 6f, y, half, 28f),
            new GUIContent("ALWAYS SEND IT", "While lit, new reserve vehicles leave through this depot as soon as they are made. One depot at a time."),
            spawnService.IsAutoReserveDepotSelected() ? CommanderUiTheme.SelectedButton : CommanderUiTheme.Button))
        {
            spawnService.ToggleAutoReserveAtSelectedDepot();
        }
    }

    private bool IsAnythingQueued()
    {
        if (spawnService.GetSelectedQueue()?.PendingDefinitions.Count > 0)
        {
            return true;
        }

        List<CommanderTeamQueueService.TeamRun>? teamRuns = CommanderTeamQueueService.Instance?.Runs;
        for (int i = 0; teamRuns != null && i < teamRuns.Count; i++)
        {
            if (ReferenceEquals(teamRuns[i].Depot, spawnService.SelectedDepot))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The waiting units as small pictures, one per run of the same type, with a count.</summary>
    private void DrawQueue(Rect rect)
    {
        GUI.Box(rect, string.Empty, CommanderUiTheme.Inset);
        GUI.Label(new Rect(rect.x + 10f, rect.y + 1f, 140f, 18f), "ON THE WAY", CommanderUiTheme.Caption);
        if (CommanderUiTheme.Press(new Rect(rect.xMax - 78f, rect.y, 78f, 19f), new GUIContent("CLEAR", "Empties this depot's queue and gives the money back."), CommanderUiTheme.ChromeButton))
        {
            spawnService.ClearQueue();
        }

        CommanderSpawnService.DepotSpawnQueue? queue = spawnService.GetSelectedQueue();
        List<CommanderTeamQueueService.TeamRun>? teamRuns = CommanderTeamQueueService.Instance?.Runs;
        float x = rect.x + 10f;
        float tileY = rect.y + 20f;
        const float tileHeight = QueueTileHeight;
        const float tileWidth = tileHeight * 1.4f;
        float limit = rect.xMax - 10f;

        // The depot builds one unit at a time for the whole team: bookings behind the first are
        // already pushed back, so only the one done soonest is building; the rest show WAITING.
        float activeDoneAt = queue != null && queue.BuildDoneAt > 0f ? queue.BuildDoneAt : float.MaxValue;
        for (int i = 0; teamRuns != null && i < teamRuns.Count; i++)
        {
            if (ReferenceEquals(teamRuns[i].Depot, spawnService.SelectedDepot) && teamRuns[i].BuildDoneAt >= 0f)
            {
                activeDoneAt = Mathf.Min(activeDoneAt, teamRuns[i].BuildDoneAt);
            }
        }

        if (queue != null && !DrawOwnQueue(queue, ref x, tileY, tileWidth, tileHeight, limit, activeDoneAt))
        {
            return;
        }

        for (int i = 0; teamRuns != null && i < teamRuns.Count; i++)
        {
            CommanderTeamQueueService.TeamRun run = teamRuns[i];
            if (ReferenceEquals(run.Depot, spawnService.SelectedDepot))
            {
                float teamLeft = run.BuildDoneAt >= 0f ? Mathf.Max(0f, run.BuildDoneAt - Time.time) : -1f;
                bool waiting = run.BuildDoneAt >= 0f && run.BuildDoneAt > activeDoneAt + WaitingSlackSeconds;
                if (!DrawQueueTile(ref x, tileY, tileWidth, tileHeight, limit, run.Definition, run.Count, out _, teamLeft, 0f, run.Owner, waiting))
                {
                    return;
                }
            }
        }
    }

    /// <summary>False when the row is full or a click just changed the queue.</summary>
    private bool DrawOwnQueue(CommanderSpawnService.DepotSpawnQueue queue, ref float x, float tileY, float tileWidth, float tileHeight, float limit, float activeDoneAt)
    {
        int runStart = 0;

        // The countdown rides on the first picture, the unit being built. A click on a run cancels its
        // last unit, so the one being built keeps its clock unless it is the only one in the run.
        float buildLeft = queue.BuildDoneAt > 0f ? queue.BuildDoneAt - Time.time : -1f;
        bool waiting = buildLeft >= 0f && (queue.BuildDoneAt > activeDoneAt + WaitingSlackSeconds || buildLeft > queue.BuildSeconds + WaitingSlackSeconds);
        List<VehicleDefinition> pending = queue.PendingDefinitions;
        for (int i = 1; i <= pending.Count; i++)
        {
            if (i < pending.Count && pending[i] == pending[runStart])
            {
                continue;
            }

            bool fits = DrawQueueTile(ref x, tileY, tileWidth, tileHeight, limit, pending[runStart], i - runStart, out bool clicked, buildLeft, queue.BuildSeconds, null, waiting);
            if (clicked)
            {
                spawnService.CancelQueued(i - 1);
                return false;
            }

            if (!fits)
            {
                return false;
            }

            buildLeft = -1f;
            waiting = false;
            runStart = i;
        }

        return true;
    }
}
