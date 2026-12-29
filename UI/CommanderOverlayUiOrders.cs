using System;
using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// The selection box's frame: who is selected, a card per unit type, the six orders that are always in
/// the same place, and the MORE panel with the orders that only some units have.
/// </summary>
internal sealed partial class CommanderOverlayUi
{
    private const float SelectionHeaderHeight = 68f;
    private const float OrderButtonHeight = 34f;
    private const float OrderGap = 6f;
    private const float TypeCardHeight = 46f;
    private const int TypeCardColumns = 4;
    private const int TypeCardRows = 2;
    private const int MoreColumns = 5;

    private readonly List<TypeCard> typeCards = new();
    private readonly List<MoreItem> moreItems = new();
    private int typeCardRevision = -1;
    private int typeCardUnits = -1;
    private float nextTypeCardsAt;
    private int moreRevision = -1;
    private float nextMoreItemsAt;

    /// <summary>Height of the card block of a mixed selection.</summary>
    private float TypeCardsHeight =>
        (Mathf.Clamp((typeCards.Count + TypeCardColumns - 1) / TypeCardColumns, 1, TypeCardRows) * (TypeCardHeight + OrderGap)) + 4f;

    private bool MoreShown => selectionMoreVisible && moreItems.Count > 0 && selectionService.SelectedUnits.Count > 0;

    private bool CanOrderSelection => moveService.HasCommandableSelection || moveService.HasSelectedAircraft;

    private static void ToggleAreaFire()
    {
        if (CommanderAreaFire.AwaitingTarget)
        {
            CommanderAreaFire.Cancel();
        }
        else
        {
            CommanderAreaFire.Arm();
        }
    }

    private static Unit? FirstIrSam(IReadOnlyList<Unit> units)
    {
        for (int i = 0; i < units.Count; i++)
        {
            if (CommanderMoveService.IsIrSam(units[i]) && !CommanderMissionUnits.IsLocked(units[i]))
            {
                return units[i];
            }
        }

        return null;
    }

    private static bool OrderButton(Rect rect, string label, string tip, bool picked)
    {
        return CommanderUiTheme.FitWordButton(rect, new GUIContent(label, tip), picked ? CommanderUiTheme.SelectedButton : CommanderUiTheme.Button);
    }

    /// <summary>Per frame, before the box is measured: its height follows the cards and the panel follows the items.</summary>
    private void TickSelectionOrders()
    {
        RefreshTypeCards();
        if (selectionMoreVisible)
        {
            RefreshMoreItems();
        }
    }

    private void PlaceMorePanel()
    {
        int rows = (moreItems.Count + MoreColumns - 1) / MoreColumns;
        float height = (rows * (OrderButtonHeight + OrderGap)) + 14f;
        selectionMoreRect = new Rect(selectionBarRect.x, selectionBarRect.y - height - 6f, selectionBarRect.width, height);
    }

    private void DrawSelectionBarContent(int count)
    {
        GUI.Box(selectionBarRect, string.Empty, CommanderUiTheme.CutPanel);
        DrawSelectionHeader(count);
        if (count > 1)
        {
            DrawTypeCards();
        }
        else
        {
            DrawLoadout();
            DrawSupplyStore();
            DrawStructureRow();
            DrawHangarRow();
            DrawDepotRow();
            DrawCargoRunRow();
            DrawSlingRow();
        }

        DrawOrderRow();
        DrawAltitudeRow();
        if (MoreShown)
        {
            DrawMorePanel();
        }

        // Drag to resize, right-click for 100 %, like every window's corner.
        CommanderWindowScale.Grip(
            SelectionBarScaleId,
            new Rect(selectionBarRect.xMax - 12f, selectionBarRect.yMax - 12f, 10f, 10f),
            selectionBarRect.size);
        Vector2 screenMin = ToSelectionSpace(Vector2.zero);
        Vector2 screenMax = ToSelectionSpace(new Vector2(CommanderUiScale.Width, CommanderUiScale.Height));
        CommanderUiTheme.DrawTooltip(Rect.MinMaxRect(screenMin.x, screenMin.y, screenMax.x, screenMax.y));
    }

    /// <summary>The unit's map icon with its condition under it, its name, and in words how it is and what it does.</summary>
    private void DrawSelectionHeader(int count)
    {
        Unit? focused = selectionService.FocusedSelection;
        if (focused == null)
        {
            return;
        }

        Rect icon = new(selectionBarRect.x + 14f, selectionBarRect.y + 12f, 44f, 34f);
        CommanderUnitGlyph.Draw(icon, focused.definition, IsContact(focused) && focused.NetworkHQ != null);
        float condition = CommanderGameAccess.GetUnitCondition(focused);
        CommanderUiTheme.DrawBar(new Rect(icon.x, icon.yMax + 5f, icon.width, 3f), condition, CommanderUiTheme.StatusColor(condition));

        float x = icon.xMax + 14f;
        float width = selectionBarRect.xMax - 14f - x;
        int group = groupService.GetGroupOf(focused);
        string side = group > 0 ? $"GROUP {group}" : string.Empty;
        float upkeep = count == 1 ? CommanderEconomyService.GetUpkeepPerMinute(focused) : 0f;
        if (upkeep > 0f)
        {
            side += (side.Length > 0 ? "    " : string.Empty) + $"UPKEEP {CommanderEconomyService.FundsLabel(upkeep)}/MIN";
        }

        float sideWidth = side.Length > 0 ? CommanderUiTheme.Caption.CalcSize(new GUIContent(side)).x + 6f : 0f;
        CommanderUiTheme.FitLineLabel(
            new Rect(x, selectionBarRect.y + 8f, width - sideWidth - 10f, 26f),
            count == 1 ? CommanderGameAccess.GetUnitLabel(focused) : $"{count} units",
            CommanderUiTheme.Figure);
        if (sideWidth > 0f)
        {
            GUI.Label(new Rect(selectionBarRect.xMax - 14f - sideWidth, selectionBarRect.y + 8f, sideWidth, 26f), side, CommanderUiTheme.Caption);
        }

        CommanderUiTheme.FitLineLabel(
            new Rect(x, selectionBarRect.y + 34f, width, 24f),
            GetSelectionCardText(),
            selectionCardWarning ? CommanderUiTheme.WarningLabel : CommanderUiTheme.MutedLabel);
    }

    /// <summary>
    /// One card per unit type. Clicking a card narrows the selection to that type; holding the
    /// add-selection key drops it, so a box that caught the wrong thing need not be drawn again.
    /// </summary>
    private void DrawTypeCards()
    {
        const int room = TypeCardColumns * TypeCardRows;
        bool overflow = typeCards.Count > room;
        int shown = overflow ? room - 1 : typeCards.Count;
        float width = (selectionBarRect.width - 28f - ((TypeCardColumns - 1) * OrderGap)) / TypeCardColumns;
        for (int i = 0; i < shown; i++)
        {
            Rect rect = TypeCardRect(i, width);
            TypeCard card = typeCards[i];
            if (CommanderUiTheme.Press(
                rect,
                new GUIContent(string.Empty, $"{card.Name}. Click to select only these; with {CommanderKeys.Name(CommanderSettings.AddModifier.MainKey)} held, to leave them out."),
                CommanderUiTheme.Button))
            {
                if (CommanderShortcutInput.IsPressed(CommanderSettings.AddModifier))
                {
                    selectionService.RemoveType(card.Name);
                }
                else
                {
                    selectionService.KeepOnlyType(card.Name);
                }

                return;
            }

            CommanderUnitGlyph.Draw(new Rect(rect.x + 8f, rect.y + 7f, 32f, 24f), card.Definition);
            float textX = rect.x + 48f;
            string number = card.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
            float numberWidth = CommanderUiTheme.Figure.CalcSize(new GUIContent(number)).x + 4f;
            CommanderUiTheme.ClipLineLabel(new Rect(textX, rect.y + 5f, rect.xMax - textX - numberWidth - 12f, 24f), card.Name, CommanderUiTheme.Label);
            GUI.Label(new Rect(rect.xMax - numberWidth - 6f, rect.y + 5f, numberWidth, 24f), number, CommanderUiTheme.Figure);
            float barWidth = (rect.width - 22f) * 0.5f;
            CommanderUiTheme.DrawBar(new Rect(rect.x + 8f, rect.yMax - 9f, barWidth, 3f), card.Condition, CommanderUiTheme.StatusColor(card.Condition));
            if (card.Ammo >= 0f)
            {
                CommanderUiTheme.DrawBar(new Rect(rect.x + 14f + barWidth, rect.yMax - 9f, barWidth, 3f), card.Ammo, CommanderUiTheme.Accent);
            }
        }

        if (overflow)
        {
            GUI.Label(TypeCardRect(shown, width), $"+{typeCards.Count - shown} more types", CommanderUiTheme.MutedLabel);
        }
    }

    private Rect TypeCardRect(int index, float width)
    {
        return new Rect(
            selectionBarRect.x + 14f + ((index % TypeCardColumns) * (width + OrderGap)),
            selectionBarRect.y + SelectionHeaderHeight + (index / TypeCardColumns * (TypeCardHeight + OrderGap)),
            width,
            TypeCardHeight);
    }

    private void RefreshTypeCards()
    {
        IReadOnlyList<Unit> units = selectionService.SelectedUnits;

        // Units that die out of the selection are pruned without bumping the revision, so the count is checked too.
        bool changed = typeCardRevision != selectionService.SelectionRevision || typeCardUnits != units.Count;
        if (!changed && !CommanderScheduler.IsDueRealtime(ref nextTypeCardsAt, 0.5f))
        {
            return;
        }

        typeCardRevision = selectionService.SelectionRevision;
        typeCardUnits = units.Count;
        typeCards.Clear();
        if (units.Count < 2)
        {
            return;
        }

        for (int i = 0; i < units.Count; i++)
        {
            string name = CommanderSelectionService.GetTypeKey(units[i]);
            TypeCard? card = null;
            for (int j = 0; j < typeCards.Count && card == null; j++)
            {
                card = typeCards[j].Name == name ? typeCards[j] : null;
            }

            if (card == null)
            {
                card = new TypeCard(name, units[i].definition);
                typeCards.Add(card);
            }

            card.Add(CommanderGameAccess.GetUnitCondition(units[i]), CommanderGameAccess.GetUnitAmmo(units[i]));
        }
    }

    /// <summary>Six orders, always the same six in the same place. What a unit cannot do is greyed out.</summary>
    private void DrawOrderRow()
    {
        bool oldEnabled = GUI.enabled;
        float y = selectionBarRect.yMax - 42f;
        float width = (selectionBarRect.width - 28f - (OrderGap * 5f)) / 6f;
        float x = selectionBarRect.x + 14f;

        // Guns shelling an area have nothing to do with patrols and formations: the row is the area's size
        // instead, and the same while the area is being placed.
        if (CommanderAreaFire.AwaitingTarget || CommanderAreaFire.SelectionInAreaMode(selectionService.SelectedUnits))
        {
            DrawAreaFireRow(new Rect(x, y, selectionBarRect.width - 28f, OrderButtonHeight), width);
            GUI.enabled = oldEnabled;
            return;
        }

        bool commandable = moveService.HasCommandableSelection;
        bool hasAircraft = moveService.HasSelectedAircraft;
        float step = width + OrderGap;
        if (CanOrderSelection)
        {
            GUI.enabled = oldEnabled && commandable;
            DrawStopButton(new Rect(x, y, width, OrderButtonHeight));

            GUI.enabled = oldEnabled;
            bool holding = moveService.SelectionStance == CommanderStance.HoldFire;
            if (OrderButton(new Rect(x + step, y, width, OrderButtonHeight), "HOLD FIRE", "Nobody shoots until you turn it off. Aircraft still fire what you fire by hand.", holding))
            {
                moveService.ToggleSelectionStance(CommanderStance.HoldFire);
            }

            GUI.enabled = oldEnabled && moveService.CanSelectionPatrol;
            if (OrderButton(new Rect(x + (step * 2f), y, width, OrderButtonHeight), "PATROL", "Repeats the route you gave, round and round, until the next order.", moveService.IsSelectionPatrolling))
            {
                moveService.ToggleSelectionPatrol();
            }

            GUI.enabled = oldEnabled;
            if (OrderButton(new Rect(x + (step * 3f), y, width, OrderButtonHeight), CommanderMoveService.FormationLabel, "The formation groups move in. Click for the next one: ring, line, column, wedge. Column suits roads.", picked: false))
            {
                CommanderMoveService.CycleFormation();
            }

            if (OrderButton(new Rect(x + (step * 4f), y, width, OrderButtonHeight), "REPAIR", "Vehicles and ships go to the nearest unit that repairs and rearms them. Aircraft land, refuel and rearm, then go back to their task.", picked: false))
            {
                SendToRepair(commandable, hasAircraft);
            }
        }

        GUI.enabled = oldEnabled;
        if (OrderButton(new Rect(x + (step * 5f), y, width, OrderButtonHeight), "MORE", "The orders only some units have.", selectionMoreVisible))
        {
            selectionMoreVisible = !selectionMoreVisible;
            nextMoreItemsAt = 0f;
        }
    }

    private void DrawStopButton(Rect rect)
    {
        if (OrderButton(rect, "STOP", $"Cancels every order; they stay where they are ({CommanderSettings.StopOrder}).", picked: false))
        {
            moveService.StopSelectedUnits();
        }
    }

    /// <summary>The order row while guns shell an area: STOP, how wide the area is, and moving it.</summary>
    private void DrawAreaFireRow(Rect row, float buttonWidth)
    {
        IReadOnlyList<Unit> selected = selectionService.SelectedUnits;
        DrawStopButton(new Rect(row.x, row.y, buttonWidth, row.height));
        Rect place = new(row.xMax - buttonWidth, row.y, buttonWidth, row.height);
        float diameter = CommanderAreaFire.GetSelectionDiameter(selected);
        Rect label = new(row.x + buttonWidth + 14f, row.y, 130f, row.height);
        GUI.Label(label, new GUIContent($"Area {diameter:0} m wide", "How wide an area the guns shell. It is kept for the next area."), CommanderUiTheme.Label);
        Rect slider = new(label.xMax + 6f, row.y + 11f, place.x - label.xMax - 20f, 12f);
        float picked = GUI.HorizontalSlider(slider, diameter, CommanderAreaFire.MinDiameterMeters, CommanderAreaFire.MaxDiameterMeters);
        if (!Mathf.Approximately(picked, diameter))
        {
            CommanderAreaFire.SetSelectionDiameter(selected, Mathf.Round(picked / 50f) * 50f);
        }

        bool armed = CommanderAreaFire.AwaitingTarget;
        if (OrderButton(place, armed ? "CLICK A SPOT" : "MOVE AREA", "Click the ground or the map to place the area. Right click cancels.", armed))
        {
            ToggleAreaFire();
        }
    }

    private void DrawMorePanel()
    {
        GUI.Box(selectionMoreRect, string.Empty, CommanderUiTheme.CutPanel);
        float width = (selectionMoreRect.width - 28f - ((MoreColumns - 1) * OrderGap)) / MoreColumns;
        for (int i = 0; i < moreItems.Count; i++)
        {
            MoreItem item = moreItems[i];
            Rect rect = new(
                selectionMoreRect.x + 14f + ((i % MoreColumns) * (width + OrderGap)),
                selectionMoreRect.y + 10f + (i / MoreColumns * (OrderButtonHeight + OrderGap)),
                width,
                OrderButtonHeight);
            GUIStyle style = item.Danger ? CommanderUiTheme.DangerButton : item.Picked ? CommanderUiTheme.SelectedButton : CommanderUiTheme.Button;
            if (CommanderUiTheme.FitWordButton(rect, new GUIContent(item.Label, item.Tip), style))
            {
                item.Order();
                nextMoreItemsAt = 0f;
                return;
            }
        }
    }

    /// <summary>The panel holds only what the selection can do. Rebuilt outside OnGUI, so a list never changes between its passes.</summary>
    private void RefreshMoreItems()
    {
        if (moreRevision == selectionService.SelectionRevision && !CommanderScheduler.IsDueRealtime(ref nextMoreItemsAt, 0.25f))
        {
            return;
        }

        moreRevision = selectionService.SelectionRevision;
        moreItems.Clear();
        if (CanOrderSelection)
        {
            CollectUnitItems();
        }

        CollectDepotItems();
        CollectCameraItems();
        if (radarService.TryGetSelectionRadar(out bool radarOn))
        {
            AddMore(radarOn ? "RADAR ON" : "RADAR OFF", "Off, missiles that home on radars can't find them, but they see nothing on radar either.", !radarOn, radarService.ToggleSelectionRadar);
        }

        if (selectionService.CanDeleteSelection)
        {
            bool sure = Time.unscaledTime <= deleteArmedUntil;
            moreItems.Add(new MoreItem(sure ? "CLICK AGAIN" : "SCRAP", "Removes the selected units for good. No refund.", picked: false, danger: true, ScrapSelection));
        }
    }

    private void CollectUnitItems()
    {
        IReadOnlyList<Unit> selected = selectionService.SelectedUnits;
        AddMore("STAND GROUND", "They stay where they are and shoot what comes in range.", moveService.SelectionStance == CommanderStance.HoldPosition, () => moveService.ToggleSelectionStance(CommanderStance.HoldPosition));
        if (GroupControlAvailable)
        {
            AddMore("FIRE BY HAND", "Pick a target and fire missiles, rockets and bombs type by type.", GroupWindowShown, () => SetGroupWindowShown(!GroupWindowShown));
        }

        if (CommanderAreaFire.SelectionCanAreaFire(selected))
        {
            AddMore("SHELL AREA", "Click a spot: the guns shell the area around it until the next order.", CommanderAreaFire.AwaitingTarget, ToggleAreaFire);
        }

        if (directPathService.HasConfigurableSelection())
        {
            bool offRoad = directPathService.IsSelectionOffRoad();
            AddMore(offRoad ? "OFF ROAD" : "ON ROADS", "Whether they follow roads or drive straight across country.", offRoad, directPathService.ToggleSelection);
        }

        if (radarService.TryGetSelectionIgnoreArtillery(out bool ignoreArtillery))
        {
            AddMore("IGNORE SHELLS", "Lets shells and rockets through and keeps the missiles for aircraft and guided missiles.", ignoreArtillery, radarService.ToggleSelectionIgnoreArtillery);
        }

        Unit? irSam = FirstIrSam(selected);
        if (irSam != null)
        {
            AddMore("MISSILES ONLY", "Shoots only at incoming missiles, not at aircraft.", CommanderMoveService.IsMissileOnly(irSam), ToggleMissilesOnly);
        }

        if (!barDrawn && selected.Count == 1 && selected[0] is Aircraft carrier && CommanderDroneCarriers.CanTell(carrier))
        {
            string now = CommanderDroneCarriers.Current(carrier);
            AddMore("SEND DRONES", "Click this, then an enemy to attack or a place to search. The carrier stays where it is.", CommanderDroneCarriers.IsArmedFor(carrier) || now == CommanderDroneCarriers.SendOrder, () => CommanderDroneCarriers.ToggleSend(carrier));
            AddMore("KEEP DRONES CLOSE", "The drones stay beside the carrier and protect it.", now == CommanderDroneCarriers.KeepOrder, () => CommanderDroneCarriers.ToggleKeep(carrier));
            AddMore("RECALL DRONES", "The drones come back aboard and stay there.", now == CommanderDroneCarriers.RecallOrder, () => CommanderDroneCarriers.ToggleRecall(carrier));
        }

        if (moveService.HasSelectedAircraft)
        {
            AddMore("INTO RESERVE", "They land at the nearest base and go back into the hangar, ready to launch again.", picked: false, moveService.ReserveSelectedAircraft);
        }

        if (moveService.HasCommandableSelection)
        {
            AddMore("HAND TO AI", "The game's own AI picks their moves and targets until your next order.", picked: false, moveService.ResumeAiForSelectedUnits);
        }
    }

    /// <summary>A selected depot sets how every vehicle it builds from now on rolls out.</summary>
    private void CollectDepotItems()
    {
        CommanderSpawnService.DepotSpawnQueue? queue = spawnService.GetSelectedQueue();
        if (queue == null)
        {
            return;
        }

        AddMore(queue.OffRoad ? "NEW: OFF ROAD" : "NEW: ON ROADS", "Whether the vehicles built here follow roads or drive straight across country.", queue.OffRoad, () => queue.OffRoad = !queue.OffRoad);
        AddMore(queue.RadarOff ? "NEW: RADAR OFF" : "NEW: RADAR ON", "Whether the vehicles built here roll out with their radar on.", queue.RadarOff, () => queue.RadarOff = !queue.RadarOff);
        AddMore("NEW: HOLD FIRE", "Whether the vehicles built here hold their fire until you say otherwise.", queue.HoldFire, () => queue.HoldFire = !queue.HoldFire);
    }

    /// <summary>The camera goes along with the unit, or looks out of it.</summary>
    private void CollectCameraItems()
    {
        CommanderCameraFollowService? camera = CommanderCameraFollowService.Instance;
        if (camera == null || !camera.CanFollow)
        {
            return;
        }

        AddMore("FOLLOW", "The camera goes along with the unit. Drag with the right button to circle it.", camera.IsCircling(selectionService.FocusedSelection), camera.Toggle);
        AddMore("VIEW FROM IT", "Look out from the unit itself.", camera.IsAboard(selectionService.FocusedSelection), camera.TogglePov);
    }

    private void AddMore(string label, string tip, bool picked, Action order)
    {
        moreItems.Add(new MoreItem(label, tip, picked, danger: false, order));
    }

    private void SendToRepair(bool commandable, bool hasAircraft)
    {
        if (commandable)
        {
            moveService.RetreatSelectedUnits();
        }

        if (hasAircraft)
        {
            moveService.ResupplySelectedAircraft();
        }
    }

    /// <summary>Every selected launcher follows the first one's new state, so a mixed selection ends up in step.</summary>
    private void ToggleMissilesOnly()
    {
        IReadOnlyList<Unit> selected = selectionService.SelectedUnits;
        Unit? first = FirstIrSam(selected);
        bool before = first != null && CommanderMoveService.IsMissileOnly(first);
        for (int i = 0; i < selected.Count; i++)
        {
            if (CommanderMoveService.IsIrSam(selected[i]) && !CommanderMissionUnits.IsLocked(selected[i]) && CommanderMoveService.IsMissileOnly(selected[i]) == before)
            {
                moveService.ToggleMissileOnly(selected[i]);
            }
        }
    }

    /// <summary>Two clicks, because there is no refund and no way back.</summary>
    private void ScrapSelection()
    {
        if (Time.unscaledTime <= deleteArmedUntil)
        {
            selectionService.DeleteSelectedUnits();
            deleteArmedUntil = 0f;
        }
        else
        {
            deleteArmedUntil = Time.unscaledTime + 3f;
        }
    }

    /// <summary>A unit type in a mixed selection: how many, and their average condition and ammunition.</summary>
    private sealed class TypeCard
    {
        private float condition;
        private float ammo;
        private int armed;

        internal TypeCard(string name, UnitDefinition? definition)
        {
            Name = name;
            Definition = definition;
        }

        internal string Name { get; }

        internal UnitDefinition? Definition { get; }

        internal int Count { get; private set; }

        internal float Condition => condition / Mathf.Max(1, Count);

        /// <summary>From 0 to 1, or -1 for a type without weapons.</summary>
        internal float Ammo => armed > 0 ? ammo / armed : -1f;

        internal void Add(float unitCondition, float unitAmmo)
        {
            Count++;
            condition += unitCondition;
            if (unitAmmo >= 0f)
            {
                ammo += unitAmmo;
                armed++;
            }
        }
    }

    private sealed class MoreItem
    {
        internal MoreItem(string label, string tip, bool picked, bool danger, Action order)
        {
            Label = label;
            Tip = tip;
            Picked = picked;
            Danger = danger;
            Order = order;
        }

        internal string Label { get; }

        internal string Tip { get; }

        internal bool Picked { get; }

        internal bool Danger { get; }

        internal Action Order { get; }
    }
}
