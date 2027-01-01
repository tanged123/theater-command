using System;
using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// The selection as rows for <see cref="CommanderUnitBar"/>: the same orders as this mod's own selection
/// panel, in the same order, for the mod that draws them.
/// </summary>
internal sealed partial class CommanderOverlayUi
{
    private const string AltitudeKey = "altitude";
    private const string AreaKey = "area";
    private const string OrderSizeKey = "order size";

    /// <summary>What a key of the last rows does; the flag says that the add key was held.</summary>
    private readonly Dictionary<string, Action<bool>> barActions = new();

    private readonly Dictionary<string, int> barOrders = new();
    private bool barDrawn;
    private bool commanding;

    /// <summary>What the other mod's bar covers, in this overlay's units.</summary>
    private Rect barRect;

    /// <summary>The ban vote and the draft have the screen to themselves.</summary>
    private bool WholeScreenWindowShown => (CommanderUnitBanService.IsVoting && unitBanUi.Visible)
        || (CommanderDraftService.IsDrafting && draftUi.Visible);

    /// <summary>What <see cref="CommanderUnitBar.FreeRoom"/> hands out.</summary>
    internal Rect FreeRoom()
    {
        if (!commanding || ScreenshotUiHidden)
        {
            return default;
        }

        float margin = CommanderPanelLayout.Margin;
        float side = SidePanelRight;
        float left = side > 0f ? side + margin : CommanderPanelLayout.Edge;
        float right = CommanderUiScale.Width - CommanderPanelLayout.Edge;
        float top = CommanderPanelLayout.Top + (FollowSignShown ? FollowSignHeight + margin : 0f);
        CommanderTacticalMapService? service = CommanderTacticalMapService.Instance;
        if (service != null && service.TryGetOpenMapRect(out Rect map))
        {
            if (service.IsLarge)
            {
                top = map.yMax + margin;
            }
            else if (map.center.x > CommanderUiScale.Width * 0.5f)
            {
                right = map.x - margin;
            }
        }

        float scale = CommanderUiScale.Scale;
        return right > left && CommanderPanelLayout.Bottom > top
            ? Rect.MinMaxRect(left * scale, top * scale, right * scale, CommanderPanelLayout.Bottom * scale)
            : default;
    }

    internal bool ReadBar(List<Unit> units, List<object[]> rows, out Rect room)
    {
        room = default;
        barActions.Clear();
        Unit? lead = selectionService.FocusedSelection;
        if (lead == null || !commanding || ScreenshotUiHidden || WholeScreenWindowShown)
        {
            return false;
        }

        IReadOnlyList<Unit> selected = selectionService.SelectedUnits;
        units.Add(lead);
        for (int i = 0; i < selected.Count; i++)
        {
            if (selected[i] != null && selected[i] != lead)
            {
                units.Add(selected[i]);
            }
        }

        // The panel's lists are made before it is drawn; the other mod may ask right after a click.
        RefreshLoadout();
        TickSelectionOrders();
        room = BarRoom();
        BarStatus(rows, lead, units.Count);
        if (units.Count > 1)
        {
            BarCards(rows);
        }
        else if (!IsContact(lead))
        {
            BarWeapons(rows);
            BarSupplies(rows, lead);
            BarStructure(rows, lead);
            BarHangar(rows);
            BarDepot(rows);
            BarCargoRun(rows, lead);
            BarSling(rows, lead);
            BarDrones(rows, lead);
        }

        BarOrders(rows);
        BarAltitude(rows);
        if (MoreShown)
        {
            for (int i = 0; i < moreItems.Count; i++)
            {
                MoreItem item = moreItems[i];
                BarButton(rows, "more", item.Danger ? "scrap" : $"more {i}", item.Label, item.Tip, () => OrderMore(item), on: item.Picked);
            }
        }

        return true;
    }

    internal void PressBar(string key, bool add)
    {
        if (!BarUnderOwnWindow() && barActions.TryGetValue(key, out Action<bool> action))
        {
            action(add);
        }
    }

    internal void HoldBar(string key)
    {
        if (!BarUnderOwnWindow() && loadoutUnit != null && loadoutFireKeys.Contains(key))
        {
            FireWhileHeld(key);
        }
    }

    internal void SetBar(string key, float value)
    {
        if (BarUnderOwnWindow())
        {
            return;
        }

        switch (key)
        {
            case AltitudeKey when CommanderAirCommandService.Instance != null && HasAltitudeRow:
                OrderAltitude(CommanderAirCommandService.Instance, CommanderAirCommandService.AltitudeAt(value));
                break;
            case AreaKey:
                CommanderAreaFire.SetSelectionDiameter(selectionService.SelectedUnits, Mathf.Round(value / 50f) * 50f);
                break;
            case OrderSizeKey:
                CommanderSupplyStoreService.PurchasePercent = value;
                break;
            default:
                break;
        }
    }

    internal void NoteBarDrawn(bool drawn, Rect screen)
    {
        float scale = CommanderUiScale.Scale;
        barDrawn = drawn;
        barRect = drawn ? new Rect(screen.x / scale, screen.y / scale, screen.width / scale, screen.height / scale) : default;
    }

    private static object[] BarRow(string kind, string place, string key, string label, bool enabled, bool on, string tip, float value, float min, float max, string text, float now)
    {
        return new object[] { kind, place, key, label, enabled, on, tip, value, min, max, text, now };
    }

    private static void BarText(List<object[]> rows, string place, string key, string text)
    {
        if (text.Length > 0)
        {
            rows.Add(BarRow("text", place, key, string.Empty, enabled: true, on: false, string.Empty, 0f, 0f, 0f, text, float.NaN));
        }
    }

    private static void BarSlider(List<object[]> rows, string key, string label, string tip, float value, float min, float max, string text, float now = float.NaN, bool enabled = true)
    {
        rows.Add(BarRow("slider", "slot", key, label, enabled, on: false, tip, value, min, max, text, now));
    }

    private void BarButton(List<object[]> rows, string place, string key, string label, string tip, Action press, bool on = false, bool enabled = true)
    {
        rows.Add(BarRow("button", place, key, label, enabled, on, tip, 0f, 0f, 0f, string.Empty, float.NaN));
        barActions[key] = _ => press();
    }

    /// <summary>
    /// The span between the side window and the map, down to the strip of keys. The map only counts where the bar
    /// would touch it.
    /// </summary>
    private Rect BarRoom()
    {
        float left = SidePanelRight;
        float right = CommanderUiScale.Width;
        float height = Mathf.Max(barRect.height, SelectionHeaderHeight * 3f);
        CommanderTacticalMapService? service = CommanderTacticalMapService.Instance;
        if (service != null
            && service.TryGetOpenMapRect(out Rect map)
            && !service.IsLarge
            && map.center.x > CommanderUiScale.Width * 0.5f
            && map.yMax > CommanderPanelLayout.Bottom - height)
        {
            right = map.x;
        }

        float scale = CommanderUiScale.Scale;
        return Rect.MinMaxRect(left * scale, CommanderPanelLayout.Top * scale, right * scale, (CommanderPanelLayout.Bottom + CommanderPanelLayout.Margin) * scale);
    }

    private bool SelectionContainsScreenPoint(Vector2 screenPoint)
    {
        if (ScreenshotUiHidden)
        {
            return false;
        }

        Vector2 guiPoint = CommanderUiScale.ScreenToGui(screenPoint);
        if (barDrawn)
        {
            return barRect.Contains(guiPoint);
        }

        Vector2 selectionPoint = ToSelectionSpace(guiPoint);
        return (selectionService.SelectedUnits.Count > 0 && selectionBarRect.Contains(selectionPoint))
            || (MoreShown && selectionMoreRect.Contains(selectionPoint));
    }

    private bool BarUnderOwnWindow()
    {
        return WindowContainsScreenPoint(Input.mousePosition);
    }

    private void OrderMore(MoreItem item)
    {
        item.Order();
        nextMoreItemsAt = 0f;
    }

    private void BarStatus(List<object[]> rows, Unit lead, int count)
    {
        _ = GetSelectionCardText();
        BarText(rows, "main", "status", count > 1 ? GroupStatus() : selectionStatus);
        int group = groupService.GetGroupOf(lead);
        string note = group > 0 ? $"Group {group}" : string.Empty;
        float upkeep = count == 1 && !IsContact(lead) ? CommanderEconomyService.GetUpkeepPerMinute(lead) : 0f;
        if (upkeep > 0f)
        {
            note += (note.Length > 0 ? ", upkeep " : "Upkeep ") + $"{CommanderEconomyService.FundsLabel(upkeep)}/min";
        }

        BarText(rows, "main", "note", note);
    }

    /// <summary>What most of a mixed selection is doing: "Moving", or "8 of 12: Moving".</summary>
    private string GroupStatus()
    {
        IReadOnlyList<Unit> selected = selectionService.SelectedUnits;
        barOrders.Clear();
        string most = string.Empty;
        int mostUnits = 0;
        for (int i = 0; i < selected.Count; i++)
        {
            string order = moveService.GetOrderLabel(selected[i]);
            if (order.Length == 0)
            {
                continue;
            }

            int comma = order.IndexOf(", ", StringComparison.Ordinal);
            string kind = comma > 0 ? order.Substring(0, comma) : order;
            barOrders.TryGetValue(kind, out int units);
            barOrders[kind] = ++units;
            if (units > mostUnits)
            {
                most = kind;
                mostUnits = units;
            }
        }

        return mostUnits == selected.Count || mostUnits == 0 ? most : $"{mostUnits} of {selected.Count}: {most}";
    }

    private void BarCards(List<object[]> rows)
    {
        string leadType = CommanderSelectionService.GetTypeKey(selectionService.FocusedSelection!);
        for (int i = 0; i < typeCards.Count; i++)
        {
            TypeCard card = typeCards[i];
            string key = $"type {card.Name}";
            rows.Add(BarRow(
                "card",
                "main",
                key,
                card.Name,
                enabled: true,
                on: card.Name == leadType,
                $"Click to select only these; with {CommanderKeys.Name(CommanderSettings.AddModifier.MainKey)} held, to leave them out.",
                card.Count,
                card.Condition,
                card.Ammo,
                string.Empty,
                float.NaN));
            barActions[key] = add =>
            {
                if (add)
                {
                    selectionService.RemoveType(card.Name);
                }
                else
                {
                    selectionService.KeepOnlyType(card.Name);
                }
            };
        }
    }

    private void BarWeapons(List<object[]> rows)
    {
        bool canFire = !CommanderMissionUnits.IsLocked(loadoutUnit) && CommanderGameAccess.IsFriendlyUnit(loadoutUnit, CommanderGameAccess.GetLocalHq());
        for (int i = 0; i < loadoutRows.Count; i++)
        {
            bool fires = canFire && loadoutFireKeys[i].Length > 0 && loadoutAmmo[i] > 0;
            rows.Add(BarRow("weapon", "side", loadoutFireKeys[i], loadoutNames[i], fires, on: false, FireTip, loadoutAmmo[i], 0f, loadoutFullAmmo[i], string.Empty, float.NaN));
        }
    }

    /// <summary>The same six orders in the same place, or the area's size while guns shell one.</summary>
    private void BarOrders(List<object[]> rows)
    {
        IReadOnlyList<Unit> selected = selectionService.SelectedUnits;
        bool commandable = moveService.HasCommandableSelection;
        bool hasAircraft = moveService.HasSelectedAircraft;
        bool armed = CommanderAreaFire.AwaitingTarget;
        string stopTip = $"Cancels every order; they stay where they are ({CommanderSettings.StopOrder}).";
        if (armed || CommanderAreaFire.SelectionInAreaMode(selected))
        {
            BarButton(rows, "order", "stop", "Stop", stopTip, moveService.StopSelectedUnits);
            BarButton(rows, "order", "move area", armed ? "Click a spot" : "Move area", "Click the ground or the map to place the area. Right click cancels.", ToggleAreaFire, armed);
            float diameter = CommanderAreaFire.GetSelectionDiameter(selected);
            BarSlider(rows, AreaKey, "Area", "How wide an area the guns shell. It is kept for the next area.", diameter, CommanderAreaFire.MinDiameterMeters, CommanderAreaFire.MaxDiameterMeters, $"{diameter:0} m wide");
            return;
        }

        if (CanOrderSelection)
        {
            BarButton(rows, "order", "stop", "Stop", stopTip, moveService.StopSelectedUnits, enabled: commandable);
            BarButton(rows, "order", "hold fire", "Hold fire", "Nobody shoots until you turn it off. Aircraft still fire what you fire by hand.", () => moveService.ToggleSelectionStance(CommanderStance.HoldFire), moveService.SelectionStance == CommanderStance.HoldFire);
            BarButton(rows, "order", "patrol", "Patrol", "Repeats the route you gave, round and round, until the next order.", moveService.ToggleSelectionPatrol, moveService.IsSelectionPatrolling, moveService.CanSelectionPatrol);
            BarButton(rows, "order", "formation", CommanderMoveService.FormationLabel, "The formation groups move in. Click for the next one: ring, line, column, wedge. Column suits roads.", CommanderMoveService.CycleFormation);
            BarButton(rows, "order", "repair", "Repair", "Vehicles and ships go to the nearest unit that repairs and rearms them. Aircraft land, refuel and rearm, then go back to their task.", () => SendToRepair(commandable, hasAircraft));
        }

        if (CommanderAssist.IsYours(selectionService.FocusedSelection))
        {
            BarButton(rows, "order", "give back", "Give to assist", "These units follow you. Click to let your AI commander use them again.", GiveSelectionToAssist);
        }

        BarButton(rows, "order", "more", "More", "The orders only some units have.", ToggleMore, selectionMoreVisible);
    }

    private void GiveSelectionToAssist()
    {
        foreach (Unit unit in selectionService.SelectedUnits)
        {
            CommanderAssist.GiveBack(unit);
        }
    }

    private void ToggleMore()
    {
        selectionMoreVisible = !selectionMoreVisible;
        nextMoreItemsAt = 0f;
    }

    private void BarAltitude(List<object[]> rows)
    {
        CommanderAirCommandService? air = CommanderAirCommandService.Instance;
        Aircraft? lead = HasAltitudeRow && air != null ? FirstTaskableAircraft() : null;
        if (air == null || lead == null)
        {
            return;
        }

        float altitude = air.GetMissionAltitude(lead);
        float end = CommanderAirCommandService.HasRotaryPilot(lead)
            ? CommanderAirCommandService.AltitudeSliderPosition(CommanderAirCommandService.MaxHeloAltitudeMeters)
            : 1f;
        BarSlider(
            rows,
            AltitudeKey,
            "Altitude",
            AltitudeTip,
            CommanderAirCommandService.AltitudeSliderPosition(altitude),
            0f,
            end,
            CommanderAirCommandService.FormatTargetAltitude(altitude),
            CommanderAirCommandService.AltitudeSliderPosition(Mathf.Max(1f, lead.radarAlt)));
    }

    private void BarSupplies(List<object[]> rows, Unit depot)
    {
        CommanderSupplyStoreService? stores = CommanderSupplyStoreService.Instance;
        if (stores == null || !IsSupplyDepotSelected)
        {
            return;
        }

        bool owned = CommanderGameAccess.IsFriendlyUnit(depot, CommanderGameAccess.GetLocalHq());
        bool truck = CommanderSupplyStoreService.IsTruckFed(depot);
        bool buys = !truck && !CommanderSupplyStoreService.IsDump(depot);
        if (CommanderSupplyStoreService.IsDump(depot))
        {
            BarText(rows, "main", "refill", "Supply trucks fill this dump: select one and right-click here.");
        }
        else if (truck)
        {
            BarText(rows, "main", "refill", "Right-click a munitions bunker or a fuel depot to fill up.");
            BarButton(rows, "main", "load", "Load from dump", "Takes stock back out of the nearest friendly ammo dump within 300 m.", () => LoadFromDump(stores, depot), enabled: owned);
        }
        else
        {
            BarSlider(rows, OrderSizeKey, "Order size", "How much of the shelf one Buy delivers, at the same price per kilogram.", CommanderSupplyStoreService.PurchasePercent, 1f, 100f, CommanderSupplyStoreService.PurchaseSizeLabel, enabled: owned);
        }

        BarShelf(rows, stores, depot, fuel: true, stores.GetFuelKg(depot), CommanderSupplyStoreService.GetFuelCapacityKg(depot), owned, buys);
        Rearmer? rearmer = CommanderSupplyStoreService.GetRearmer(depot);
        if (rearmer != null)
        {
            BarShelf(rows, stores, depot, fuel: false, rearmer.Capacity, rearmer.GetMaxCapacity(), owned, buys);
        }
    }

    private void BarShelf(List<object[]> rows, CommanderSupplyStoreService stores, Unit depot, bool fuel, float haveKg, float shelfKg, bool owned, bool buys)
    {
        string what = fuel ? "fuel" : "ammunition";
        rows.Add(BarRow("stock", "main", what, what, enabled: true, on: false, string.Empty, haveKg, 0f, shelfKg, $"{haveKg:#,0} of {shelfKg:#,0} kg", float.NaN));
        if (!buys)
        {
            return;
        }

        bool room = owned && shelfKg - haveKg > 1f;
        (float buyCost, float maxCost) = ShelfPrices(fuel, haveKg, shelfKg);
        BarButton(rows, "main", $"buy {what}", $"Buy {CommanderEconomyService.FundsLabel(buyCost)}", $"Delivers {CommanderSupplyStoreService.PurchaseSizeLabel} of a full shelf to this depot.", () => BuyShelf(stores, depot, fuel, max: false), enabled: room);
        BarButton(rows, "main", $"fill {what}", $"Max {CommanderEconomyService.FundsLabel(maxCost)}", $"Fills this depot's {what} to the top.", () => BuyShelf(stores, depot, fuel, max: true), enabled: room);
        bool auto = stores.IsAutoBuying(depot, fuel);
        BarButton(rows, "main", $"auto {what}", "Auto", $"Keeps this depot's {what} at the order size, buying whatever it falls short.", () => stores.SetAutoBuy(depot, fuel, !auto), auto, owned);
    }

    private void BarStructure(List<object[]> rows, Unit building)
    {
        if (!IsStructureSelected)
        {
            return;
        }

        FactionHQ? hq = CommanderGameAccess.GetLocalHq();
        float funds = hq != null ? hq.factionFunds : 0f;
        bool friendly = CommanderGameAccess.IsFriendlyUnit(building, hq);
        BarText(rows, "main", "building", GetStructureSummary(building));
        if (TryGetUpgrade(building, out BuildingUpgrade offer) && offer.Level < offer.MaxLevel)
        {
            BarButton(rows, "main", "upgrade", $"Upgrade to level {offer.Level + 1} {CommanderEconomyService.FundsLabel(offer.Cost)}", "Raises what this building gives.", offer.Buy, enabled: friendly && funds >= offer.Cost);
        }

        if (friendly && WantsRepairCrew(building))
        {
            bool coming = repairService.HasCrewAssigned(building);
            BarButton(rows, "main", "crew", coming ? "Crew on its way" : $"Repair {CommanderEconomyService.FundsLabel(CommanderRepairService.CrewCost)}", "Hires a crew that drives here and repairs the building.", () => repairService.SendRepairCrew(building), enabled: !coming && funds >= CommanderRepairService.CrewCost);
        }
    }

    private void BarHangar(List<object[]> rows)
    {
        Hangar? hangar = SelectedHangar;
        if (hangar == null)
        {
            return;
        }

        int types = CountAircraftTypes(hangar);
        string state = hangar.Disabled ? "wrecked" : hangar.Available ? "ready" : "doors busy";
        BarText(rows, "main", "hangar", $"{(CommanderGameAccess.IsRotaryHangar(hangar) ? "Landing pad" : "Hangar")}, {state}, {types} aircraft {(types == 1 ? "type" : "types")}");
        BarButton(rows, "main", "launch", "Launch aircraft here", "Opens Buy with what this hangar can launch.", () => ShowAirCommandForHangar(hangar), enabled: !hangar.Disabled && types > 0);
    }

    private void BarDepot(List<object[]> rows)
    {
        if (!IsVehicleDepotSelected)
        {
            return;
        }

        bool attacks = spawnService.IsAutoAttackOn();
        BarButton(rows, "main", "attack", "Auto attack", "On: every new unit from this depot drives straight at the nearest enemy base. Off: new units wait at the rally point.", spawnService.ToggleAutoAttack, attacks);

        Unit? depot = spawnService.SelectedDepot == null ? null : CommanderGameAccess.GetDepotOwner(spawnService.SelectedDepot);
        int level = CommanderEconomyService.GetDepotLevel(depot);
        if (depot == null || level >= CommanderEconomyService.DepotMaxLevel)
        {
            return;
        }

        FactionHQ? hq = CommanderGameAccess.GetLocalHq();
        float cost = CommanderEconomyService.GetDepotUpgradeCost(level);
        BarButton(rows, "main", "upgrade depot", $"Upgrade to level {level + 1} {CommanderEconomyService.FundsLabel(cost)}", $"Gives {CommanderSupply.GroundGain(hq, CommanderSupply.VehicleDepotGives)}.", () => economyService.UpgradeDepot(depot), enabled: hq != null && hq.factionFunds >= cost);
    }

    private void BarCargoRun(List<object[]> rows, Unit unit)
    {
        if (!IsCargoRunSelected)
        {
            return;
        }

        bool armed = supplyHeliService.AwaitingLzSelection;
        bool canLand = CommanderSupplyHeliService.CargoRunCanLand(unit);
        bool airdrop = supplyHeliService.CargoRunIsAirdrop(unit);
        BarText(rows, "main", "cargo", supplyHeliService.GetCargoRunLabel(unit));
        BarButton(rows, "main", "zone", armed ? "Click the new zone" : "Set landing zone", "Click this, then click where the load should go.", armed ? supplyHeliService.CancelLzRetarget : () => supplyHeliService.BeginLzRetarget(unit), armed);
        BarButton(rows, "main", "delivery", !canLand || airdrop ? "Drop in flight" : "Land there", "Whether it lands to unload or drops the load as it flies over. Aeroplanes land on your nearest runway that fits.", () => supplyHeliService.ToggleCargoRunDelivery(unit), airdrop, canLand && supplyHeliService.IsCargoRunAircraft(unit));
    }

    /// <summary>What a carrier's drones do. By default they work for the carrier's own task.</summary>
    private void BarDrones(List<object[]> rows, Unit unit)
    {
        if (unit is not Aircraft carrier || !CommanderDroneCarriers.CanTell(carrier))
        {
            return;
        }

        bool armed = CommanderDroneCarriers.IsArmedFor(carrier);
        string now = CommanderDroneCarriers.Current(carrier);
        BarText(rows, "main", "drones", now.Length == 0 ? "Its drones help with its task." : "Its drones follow your order. Click it again to end it.");
        BarButton(rows, "main", "drones send", armed ? "CLICK A TARGET" : "SEND DRONES", "Click this, then an enemy to attack or a place to search. The carrier stays where it is.", () => CommanderDroneCarriers.ToggleSend(carrier), armed || now == CommanderDroneCarriers.SendOrder);
        BarButton(rows, "main", "drones keep", "KEEP CLOSE", "The drones stay beside the carrier and protect it.", () => CommanderDroneCarriers.ToggleKeep(carrier), now == CommanderDroneCarriers.KeepOrder);
        BarButton(rows, "main", "drones recall", "RECALL DRONES", "The drones come back aboard and stay there.", () => CommanderDroneCarriers.ToggleRecall(carrier), now == CommanderDroneCarriers.RecallOrder);
    }

    private void BarSling(List<object[]> rows, Unit unit)
    {
        CommanderSlingLiftService? sling = CommanderSlingLiftService.Instance;
        if (!IsSlingHelicopterSelected || sling == null || unit is not Aircraft helo)
        {
            return;
        }

        CommanderRecoveryService? recovery = CommanderRecoveryService.Instance;
        CommanderRecoveryService.RecoveryMode current = recovery?.GetMode(helo) ?? CommanderRecoveryService.RecoveryMode.Off;
        bool rescues = current != CommanderRecoveryService.RecoveryMode.Off;
        BarText(rows, "main", "hook", rescues ? recovery!.GetStatusLabel(helo) : sling.GetRowLabel(helo));
        if (!rescues && !sling.IsLifting(helo))
        {
            bool armed = sling.IsArmedFor(helo);
            BarButton(rows, "main", "lift", armed ? "Click the vehicle" : "Sling lift", "Click this, then the vehicle it should lift.", armed ? sling.CancelSelection : () => sling.BeginSelection(helo), armed);
        }
        else if (!rescues)
        {
            bool armed = sling.IsLzArmedFor(helo);
            BarButton(rows, "main", "lift zone", armed ? "Click the zone" : "Set landing zone", "Click this, then click where the vehicle should go.", armed ? sling.CancelSelection : () => sling.BeginLzSelection(helo), armed);
            BarButton(rows, "main", "end lift", sling.IsCarrying(helo) ? "Set it down here" : "Cancel lift", "Ends the lift.", () => sling.CancelJob(helo));
        }

        for (int i = 0; i < RecoveryButtons.Length; i++)
        {
            CommanderRecoveryService.RecoveryMode mode = (CommanderRecoveryService.RecoveryMode)i;
            BarButton(rows, "main", $"rescue {i}", RecoveryButtons[i], "What this helicopter does by itself: carry loads, or fetch downed pilots.", () => recovery?.SetMode(helo, mode), current == mode);
        }
    }
}
