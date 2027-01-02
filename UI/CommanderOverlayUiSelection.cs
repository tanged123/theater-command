using System;
using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

internal sealed partial class CommanderOverlayUi
{
    private const string AltitudeTip = "Drag to set cruise altitude. Helicopters use metres above terrain (up to 3000 m). Auto uses the mission default. Terrain clearance and landing approaches can override cruise height.";
    private const string FireTip = "Fires this weapon now: at the unit's current target, or the nearest enemy it can reach. Hold it down to keep firing until this weapon is empty. An aircraft given several targets puts one round on each of them. A bomb drops on the target it was sent at, or on whatever is below. A scouting pod is sent wherever the unit is looking, in range or not.";

    private static readonly string[] RecoveryButtons =
    {
        "Transport",
        "Rescue team",
        "Rescue enemy",
        "Rescue both",
    };

    /// <summary>
    /// True when the one selected unit is a supply depot, i.e. carries the base game's
    /// <c>Rearmer</c>. Read from the layout pass, so it stays a component lookup and nothing more.
    /// </summary>
    internal bool IsSupplyDepotSelected => selectionService.SelectedUnits.Count == 1
        && !IsContact(selectionService.FocusedSelection)
        && CommanderSupplyStoreService.IsSupplyStore(selectionService.FocusedSelection);

    /// <summary>True when the one selected unit is a building this commander put down.</summary>
    internal bool IsStructureSelected => selectionService.SelectedUnits.Count == 1
        && !IsContact(selectionService.FocusedSelection)
        && CommanderEconomyService.IsCommanderBuilt(selectionService.FocusedSelection);

    /// <summary>
    /// The hangar or landing pad the player has clicked on, if it is one their faction holds. This
    /// is what puts a SPAWN AIRCRAFT button on a specific set of doors instead of on the airbase.
    /// </summary>
    internal Hangar? SelectedHangar
    {
        get
        {
            if (!CommanderFeatureGate.AdvancedFeaturesEnabled || selectionService.SelectedUnits.Count != 1)
            {
                return null;
            }

            Unit? unit = selectionService.FocusedSelection;
            Hangar? hangar = CommanderGameAccess.GetHangar(unit);
            return hangar != null && CommanderGameAccess.IsFriendlyUnit(unit, CommanderGameAccess.GetLocalHq())
                ? hangar
                : null;
        }
    }

    /// <summary>True when the one selected unit is an aircraft of ours with droppable cargo aboard.</summary>
    internal bool IsCargoRunSelected => CommanderFeatureGate.AdvancedFeaturesEnabled
        && selectionService.SelectedUnits.Count == 1
        && CommanderSupplyHeliService.CanSetLz(selectionService.FocusedSelection);

    /// <summary>True when the one selected unit is a helicopter of ours carrying the cargo hook.</summary>
    internal bool IsSlingHelicopterSelected => CommanderFeatureGate.AdvancedFeaturesEnabled
        && selectionService.SelectedUnits.Count == 1
        && CommanderSlingLiftService.CanLift(selectionService.FocusedSelection);

    /// <summary>True when the selection holds an aircraft of ours, which gets the altitude slider.</summary>
    internal bool HasAltitudeRow => CommanderFeatureGate.AdvancedFeaturesEnabled && moveService.HasSelectedAircraft;

    internal float LoadoutHeight =>
        loadoutRows.Count > 0 ? ((loadoutRows.Count + 1) / 2 * LoadoutRowHeight) + 4f : 0f;

    /// <summary>True when the one selected unit is a vehicle depot of ours (a naval dock is not).</summary>
    internal bool IsVehicleDepotSelected => selectionService.SelectedUnits.Count == 1
        && spawnService.SelectedDepot != null;

    /// <summary>
    /// The selection bar zooms about the bottom centre of the bar and its portrait, so it stays
    /// docked while it grows or shrinks. Its layout stays in unscaled units; hit tests go through
    /// <see cref="ToSelectionSpace"/>.
    /// </summary>
    private Vector2 SelectionPivot => new(selectionBarRect.center.x, selectionBarRect.yMax);

    /// <summary>Top of the per-unit detail block: below the header, below the loadout rows.</summary>
    private float ContentY => selectionBarRect.y + 68f + LoadoutHeight;

    /// <summary>
    /// A ballistic missile launcher holds rearmed rounds outside its magazine until its 300 s reload
    /// ends, so a just-rearmed one read 0 / 2 as if nothing arrived. Only those: a vehicle depot
    /// reads as reloading too.
    /// </summary>
    private static bool IsReloading(Unit unit)
    {
        List<WeaponStation> stations = unit.weaponStations;
        for (int i = 0; unit is GroundVehicle && stations != null && i < stations.Count; i++)
        {
            WeaponStation? station = stations[i];
            if (station?.WeaponInfo != null
                && station.WeaponInfo.massPerRound >= CommanderSupplyStoreService.StrategicRoundKg
                && station.GetAmmoTotal() > station.GetAmmoLoaded())
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Someone else's unit, of which the player knows what their side sees. A spectator knows everything.</summary>
    private static bool IsContact(Unit? unit)
    {
        return unit != null && !CommanderModeController.IsSpectating() && !CommanderGameAccess.IsFriendlyUnit(unit, CommanderGameAccess.GetLocalHq());
    }

    /// <summary>What a contact shows from outside: whose it is, and whether it is damaged.</summary>
    private static string DescribeContact(Unit unit)
    {
        float condition = CommanderGameAccess.GetUnitCondition(unit);
        string state = condition > 0.9f ? "no damage seen" : condition > 0.5f ? "damaged" : "badly damaged";
        return $"{(unit.NetworkHQ != null ? "Enemy" : "Neutral")}, {state}";
    }

    /// <summary>A status the services write in capitals, as the sentence the box shows.</summary>
    private static string Sentence(string status)
    {
        return status.Length < 2 ? status : status.Substring(0, 1).ToUpperInvariant() + System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToLower(status.Substring(1));
    }

    private static int CountAircraftTypes(Hangar hangar)
    {
        int types = 0;
        foreach (AircraftDefinition definition in CommanderHangarStock.Of(hangar))
        {
            types += definition != null ? 1 : 0;
        }

        return types;
    }

    private static string GetWeaponName(WeaponInfo info)
    {
        if (!string.IsNullOrWhiteSpace(info.weaponName))
        {
            return info.weaponName;
        }

        return string.IsNullOrWhiteSpace(info.shortName) ? "Weapon" : info.shortName;
    }

    private static void DrawSupplyBar(Rect rect, string label, float fraction)
    {
        // A caption and a thin gauge under it, the same bar the unit's condition uses.
        GUI.Label(new Rect(rect.x, rect.y, rect.width, rect.height - 6f), $"{label}  {fraction * 100f:0}%", CommanderUiTheme.Caption);
        Color fill = fraction <= 0.25f ? CommanderUiTheme.StatusColor(fraction <= 0.01f ? 0f : 0.5f) : CommanderUiTheme.StatusColor(1f);
        CommanderUiTheme.DrawBar(new Rect(rect.x, rect.yMax - 5f, rect.width, 4f), fraction, fill);
    }

    /// <summary>
    /// How much one BUY delivers, any whole percentage of a shelf from 1 to 100. The price beside it
    /// moves with it and a kilogram costs the same however it is set. Stays enabled on a full
    /// depot: it is a setting, not a purchase.
    /// </summary>
    private static void DrawPurchaseSizeButton(Rect rect, bool enabled)
    {
        bool wasEnabled = GUI.enabled;
        GUI.enabled = enabled;
        GUI.Label(
            new Rect(rect.x, rect.y, 36f, rect.height),
            new GUIContent(
                CommanderSupplyStoreService.PurchaseSizeLabel,
                "How much of the shelf one Buy delivers, at the same price per kilogram. Drag to change."),
            CommanderUiTheme.MutedLabel);
        Rect slider = new(rect.x + 38f, rect.y + (rect.height * 0.5f) - 6f, rect.width - 38f, 12f);
        float picked = GUI.HorizontalSlider(slider, CommanderSupplyStoreService.PurchasePercent, 1f, 100f);
        if (!Mathf.Approximately(picked, CommanderSupplyStoreService.PurchasePercent))
        {
            CommanderSupplyStoreService.PurchasePercent = picked;
        }

        GUI.enabled = wasEnabled;
    }

    private static void DrawAutoBuy(CommanderSupplyStoreService stores, Unit depot, Rect rect, bool fuel)
    {
        bool on = stores.IsAutoBuying(depot, fuel);
        bool picked = CommanderUiTheme.Check(
            rect,
            on,
            new GUIContent(
                fuel ? "Auto fuel" : "Auto ammo",
                $"Keeps this depot's {(fuel ? "fuel" : "ammunition")} at the order size, buying whatever it falls short."),
            CommanderUiTheme.Toggle);
        if (picked != on)
        {
            stores.SetAutoBuy(depot, fuel, picked);
        }
    }

    /// <summary>
    /// One shelf of a selected store: the fill bar, the kilograms under it, and BUY at the chosen
    /// size beside BUY MAX (fill to the top), priced per kilogram alike.
    /// </summary>
    private static void DrawShelf(CommanderSupplyStoreService stores, Unit depot, Rect area, bool fuel, float haveKg, float shelfKg, bool owned, bool truck)
    {
        const float buttonWidth = 104f;
        float fraction = shelfKg > 0f ? haveKg / shelfKg : 0f;
        DrawSupplyBar(new Rect(area.x, area.y, area.width, 22f), fuel ? "Fuel" : "Ammo", fraction);
        float kgWidth = truck ? area.width : area.width - (buttonWidth * 2f) - 8f;

        // Wedged beside the buttons: a wrapped second line would be centred and cut in half.
        CommanderUiTheme.FitLabel(
            new Rect(area.x + 2f, area.y + 27f, kgWidth, 22f),
            $"{haveKg:#,0} / {shelfKg:#,0} kg",
            CommanderUiTheme.MutedLabel);
        if (truck)
        {
            return;
        }

        float roomKg = shelfKg - haveKg;
        (float buyCost, float maxCost) = ShelfPrices(fuel, haveKg, shelfKg);
        string what = fuel ? "a tankful of fuel" : "a load of ammunition";
        bool oldEnabled = GUI.enabled;
        GUI.enabled = oldEnabled && owned && roomKg > 1f;

        // The price is part of the label, so FitButton shrinks a long one rather than wrapping it.
        float buttonX = area.xMax - (buttonWidth * 2f) - 4f;
        bool buy = CommanderUiTheme.FitButton(
            new Rect(buttonX, area.y + 26f, buttonWidth, 26f),
            new GUIContent(
                $"Buy {CommanderEconomyService.FundsLabel(buyCost)}",
                $"Delivers {CommanderSupplyStoreService.PurchaseSizeLabel} of {what} to this depot."),
            CommanderUiTheme.Button);
        bool max = CommanderUiTheme.FitButton(
            new Rect(buttonX + buttonWidth + 4f, area.y + 26f, buttonWidth, 26f),
            new GUIContent(
                $"Max {CommanderEconomyService.FundsLabel(maxCost)}",
                $"Fills this depot's {(fuel ? "fuel" : "ammunition")} shelf to the top."),
            CommanderUiTheme.Button);
        GUI.enabled = oldEnabled;

        if (buy || max)
        {
            BuyShelf(stores, depot, fuel, max);
        }
    }

    /// <summary>What one BUY at the chosen size costs, and filling the shelf to the top.</summary>
    private static (float Buy, float Max) ShelfPrices(bool fuel, float haveKg, float shelfKg)
    {
        float price = fuel
            ? CommanderSupplyStoreService.FuelPurchaseCost(CommanderGameAccess.GetLocalHq())
            : CommanderSupplyStoreService.AmmoPurchaseCost(CommanderGameAccess.GetLocalHq());

        // Fuel is priced per kilogram of the standard shelf, so a bunker's bigger tank is not a discount.
        float priceShelfKg = fuel ? CommanderSupplyStoreService.FuelCapacityKg : shelfKg;
        float perKg = price / Mathf.Max(1f, priceShelfKg * CommanderSettings.SupplyPurchaseFraction);
        return (perKg * shelfKg * CommanderSupplyStoreService.GetPurchaseFraction(), perKg * (shelfKg - haveKg));
    }

    private static void BuyShelf(CommanderSupplyStoreService stores, Unit depot, bool fuel, bool max)
    {
        float percent = max ? 100f : 0f;
        _ = fuel
            ? stores.TryBuyFuel(depot, out string message, percent)
            : stores.TryBuyAmmo(depot, out message, percent);

        // A refusal (short of funds) says so too; a guest's forwarded buy answers later, empty here.
        if (message.Length > 0)
        {
            CommanderAlertService.Instance?.NotifySupply(message, depot);
        }
    }

    private static void LoadFromDump(CommanderSupplyStoreService stores, Unit truck)
    {
        stores.TryLoadFromDump(truck, out string message);
        if (message.Length > 0)
        {
            CommanderAlertService.Instance?.NotifySupply(message, truck);
        }
    }

    private Vector2 ToSelectionSpace(Vector2 guiPoint)
    {
        Vector2 pivot = SelectionPivot;
        return pivot + ((guiPoint - pivot) / CommanderWindowScale.Get(SelectionBarScaleId));
    }

    private void DrawSelectionBar()
    {
        int count = selectionService.SelectedUnits.Count;
        if (count == 0 || barDrawn)
        {
            return;
        }

        float scale = CommanderWindowScale.Get(SelectionBarScaleId);
        Vector3 pivot = SelectionPivot;
        Matrix4x4 previous = GUI.matrix;
        GUI.matrix = previous
            * Matrix4x4.TRS(pivot, Quaternion.identity, new Vector3(scale, scale, 1f))
            * Matrix4x4.TRS(-pivot, Quaternion.identity, Vector3.one);
        try
        {
            DrawSelectionBarContent(count);
        }
        finally
        {
            GUI.matrix = previous;
        }
    }

    /// <summary>
    /// One thin line just above the order row, the same slider as BUY. Every selected
    /// aircraft goes to the height picked, on a mission or on autopilot; AUTO leaves it to the game.
    /// </summary>
    private void DrawAltitudeRow()
    {
        CommanderAirCommandService? air = CommanderAirCommandService.Instance;
        if (!HasAltitudeRow || air == null)
        {
            return;
        }

        Aircraft? lead = FirstTaskableAircraft();
        if (lead == null)
        {
            return;
        }

        const float labelWidth = 70f;
        const float valueWidth = 165f;
        float x = selectionBarRect.x + 14f;
        float width = selectionBarRect.width - 28f;
        float y = selectionBarRect.yMax - 62f;
        float altitude = air.GetMissionAltitude(lead);
        GUI.Label(
            new Rect(x, y, labelWidth, 20f),
            new GUIContent("Altitude", AltitudeTip),
            CommanderUiTheme.MutedLabel);
        float delta = CommanderAirCommandUi.AltitudeSlider(
            new Rect(x + labelWidth, y + 4f, width - labelWidth - valueWidth - 6f, 12f),
            altitude,
            CommanderAirCommandService.HasRotaryPilot(lead));
        CommanderUiTheme.FitLabel(
            new Rect(x + width - valueWidth, y, valueWidth, 20f),
            $"ordered {CommanderAirCommandService.FormatTargetAltitude(altitude)}, now {lead.radarAlt:0} m",
            CommanderUiTheme.MutedLabel);
        if (delta == 0f)
        {
            return;
        }

        OrderAltitude(air, CommanderAirCommandService.StepAltitude(altitude, delta));
    }

    private Aircraft? FirstTaskableAircraft()
    {
        IReadOnlyList<Unit> selected = selectionService.SelectedUnits;
        for (int i = 0; i < selected.Count; i++)
        {
            if (selected[i] is Aircraft aircraft && CommanderAirCommandService.IsTaskableAircraft(aircraft))
            {
                return aircraft;
            }
        }

        return null;
    }

    private void OrderAltitude(CommanderAirCommandService air, float altitude)
    {
        IReadOnlyList<Unit> selected = selectionService.SelectedUnits;
        for (int i = 0; i < selected.Count; i++)
        {
            if (selected[i] is Aircraft aircraft && CommanderAirCommandService.IsTaskableAircraft(aircraft) && air.GetMissionAltitude(aircraft) != altitude)
            {
                air.SetMissionAltitude(aircraft, altitude);
            }
        }
    }

    /// <summary>
    /// Condition, ammo and current order for the selection. Rebuilt a few times a second
    /// because OnGUI runs more than once per frame and the condition walk is not free.
    /// </summary>
    private string GetSelectionCardText()
    {
        if (!CommanderScheduler.IsDueRealtime(ref nextSelectionCardAt, 0.25f))
        {
            return selectionCardText;
        }

        int count = selectionService.SelectedUnits.Count;
        if (count == 0)
        {
            selectionCardText = string.Empty;
            selectionStatus = string.Empty;
            return selectionCardText;
        }

        if (IsContact(selectionService.FocusedSelection))
        {
            selectionCardWarning = false;
            selectionCardText = DescribeContact(selectionService.FocusedSelection!);
            selectionStatus = selectionCardText;
            return selectionCardText;
        }

        float condition = 0f;
        float ammo = 0f;
        int armedUnits = 0;
        float fuel = 0f;
        int fuelledUnits = 0;
        for (int i = 0; i < count; i++)
        {
            Unit unit = selectionService.SelectedUnits[i];
            condition += CommanderGameAccess.GetUnitCondition(unit);
            float unitAmmo = CommanderGameAccess.GetUnitAmmo(unit);
            if (unitAmmo >= 0f)
            {
                ammo += unitAmmo;
                armedUnits++;
            }

            float unitFuel = CommanderGameAccess.GetUnitFuel(unit);
            if (unitFuel >= 0f)
            {
                fuel += unitFuel;
                fuelledUnits++;
            }
        }

        string ammoText = armedUnits > 0 ? $", ammunition {ammo / armedUnits * 100f:0}%" : string.Empty;
        string fuelText = fuelledUnits > 0 ? $", fuel {fuel / fuelledUnits * 100f:0}%" : string.Empty;
        string orderText = string.Empty;
        string serviceText = string.Empty;
        Unit? focused = selectionService.FocusedSelection;
        if (count == 1 && focused != null)
        {
            string order = moveService.GetOrderLabel(focused);
            orderText = order.Length > 0 ? $"{order}    " : string.Empty;
            if (focused is Aircraft aircraft)
            {
                serviceText = CommanderAirCommandService.Instance?.GetServiceStatus(aircraft) ?? string.Empty;
                FlareEjector[] ejectors = aircraft.GetComponentsInChildren<FlareEjector>();
                if (ejectors.Length > 0)
                {
                    int flares = 0;
                    foreach (FlareEjector ejector in ejectors)
                    {
                        flares += ejector.GetAmmo();
                    }

                    fuelText += $", {flares} flares";
                }
            }
            else if (IsReloading(focused))
            {
                serviceText = "Reloading";
            }
        }

        // Refuelling, grounded or low on fuel leads the card, in the warning colour.
        selectionCardWarning = serviceText.Length > 0;
        selectionStatus = selectionCardWarning ? Sentence(serviceText) : orderText.TrimEnd();
        selectionCardText = (selectionCardWarning ? Sentence(serviceText) + "    " : string.Empty)
            + $"{orderText}Condition {condition / count * 100f:0}%{ammoText}{fuelText}";
        return selectionCardText;
    }

    /// <summary>
    /// Rebuilds the per-weapon rows for a single selected unit. Called from Tick, not from OnGUI,
    /// because the bar's height is laid out from the row count before anything is drawn.
    /// </summary>
    private void RefreshLoadout()
    {
        Unit? focused = selectionService.SelectedUnits.Count == 1 ? selectionService.FocusedSelection : null;
        if (focused == null || IsContact(focused))
        {
            loadoutUnit = null;
            loadoutRows.Clear();
            return;
        }

        // Rounds change on every shot, so this is polled rather than event driven, but the walk
        // touches every weapon on the unit - a few times a second is enough for a readout.
        bool sameUnit = ReferenceEquals(focused, loadoutUnit);
        if (sameUnit && !CommanderScheduler.IsDueRealtime(ref nextLoadoutAt, 0.25f))
        {
            return;
        }

        loadoutUnit = focused;
        loadoutRows.Clear();
        loadoutNames.Clear();
        loadoutAmmo.Clear();
        loadoutFullAmmo.Clear();
        loadoutFireKeys.Clear();
        List<WeaponStation> stations = focused.weaponStations;
        if (stations == null)
        {
            return;
        }

        for (int i = 0; i < stations.Count; i++)
        {
            WeaponStation? station = stations[i];
            WeaponInfo? info = station?.WeaponInfo;
            if (station == null || info == null || info.hideInDisplay || station.FullAmmo <= 0)
            {
                continue;
            }

            // One airframe carries the same missile on several stations; merging by name keeps
            // the readout to one row per weapon type instead of one row per pylon. Capped at full
            // because a Laser keeps a serialized ammo of 1000 against a GetFullAmmo of 1.
            string name = GetWeaponName(info);
            int index = loadoutNames.IndexOf(name);
            if (index < 0)
            {
                loadoutNames.Add(name);
                loadoutAmmo.Add(Mathf.Min(station.Ammo, station.FullAmmo));
                loadoutFullAmmo.Add(station.FullAmmo);
                loadoutFireKeys.Add(CommanderFireNow.GetFireKey(info));
            }
            else
            {
                loadoutAmmo[index] += Mathf.Min(station.Ammo, station.FullAmmo);
                loadoutFullAmmo[index] += station.FullAmmo;
            }
        }

        for (int i = 0; i < loadoutNames.Count; i++)
        {
            loadoutRows.Add($"{loadoutNames[i]}   {loadoutAmmo[i]} / {loadoutFullAmmo[i]}");
        }
    }

    /// <summary>
    /// Fuel and ammunition left in the selected depot, one BUY size for both shelves, and a BUY and
    /// BUY MAX per shelf. Every resupply either commander orders is paid out of these two bars, so
    /// this is where a player finds out why an aircraft is sitting on a runway instead of flying.
    /// A supply truck shows its load and no buttons: it fills up at a bunker.
    /// </summary>
    private void DrawSupplyStore()
    {
        CommanderSupplyStoreService? stores = CommanderSupplyStoreService.Instance;
        Unit? depot = selectionService.FocusedSelection;
        if (stores == null || !IsSupplyDepotSelected || depot == null)
        {
            return;
        }

        float y = ContentY;
        float x = selectionBarRect.x + 14f;
        float width = selectionBarRect.width - 28f;
        bool owned = CommanderGameAccess.IsFriendlyUnit(depot, CommanderGameAccess.GetLocalHq());
        bool truck = CommanderSupplyStoreService.IsTruckFed(depot);
        Rearmer? rearmer = CommanderSupplyStoreService.GetRearmer(depot);

        // Line one: how much a BUY delivers, shared by both shelves. A truck or a dump has no BUY,
        // so the line says how it does fill up instead.
        if (CommanderSupplyStoreService.IsDump(depot))
        {
            GUI.Label(
                new Rect(x, y, width, 22f),
                new GUIContent(
                    "Stock: right-click this dump with a munitions or fuel truck selected.",
                    "An ammo dump cannot be bought into. A supply truck sent here unloads what it carries."),
                CommanderUiTheme.MutedLabel);
        }
        else if (truck)
        {
            const float loadWidth = 150f;
            GUI.Label(
                new Rect(x, y, width - loadWidth - 8f, 22f),
                new GUIContent(
                    "Refill: right-click a munitions bunker or fuel depot. A dump is unloaded into.",
                    "A supply truck cannot be bought into. It drives to the building and fills up from that building's stock, or unloads into an ammo dump."),
                CommanderUiTheme.MutedLabel);
            bool oldEnabled = GUI.enabled;
            GUI.enabled = oldEnabled && owned;
            if (CommanderUiTheme.FitButton(
                new Rect(x + width - loadWidth, y - 1f, loadWidth, 24f),
                new GUIContent("Load from dump", "Takes stock back out of the nearest friendly ammo dump within 300 m."),
                CommanderUiTheme.Button))
            {
                LoadFromDump(stores, depot);
            }

            GUI.enabled = oldEnabled;
        }
        else
        {
            GUI.Label(new Rect(x, y, 96f, 22f), "Order size", CommanderUiTheme.MutedLabel);
            float sliderWidth = Mathf.Clamp(width - 100f - 240f, 80f, 260f);
            DrawPurchaseSizeButton(new Rect(x + 100f, y - 1f, sliderWidth, 24f), GUI.enabled && owned);
            bool oldEnabled = GUI.enabled;
            GUI.enabled = oldEnabled && owned;
            float checkX = x + 100f + sliderWidth + 12f;
            DrawAutoBuy(stores, depot, new Rect(checkX, y - 4f, 112f, 30f), fuel: true);
            if (rearmer != null)
            {
                DrawAutoBuy(stores, depot, new Rect(checkX + 116f, y - 4f, 112f, 30f), fuel: false);
            }

            GUI.enabled = oldEnabled;
        }

        // Lines two and three: one column per shelf, the bar with its percentage, and under it the
        // kilograms and the two buttons.
        y += 30f;
        float column = rearmer != null ? (width - 16f) * 0.5f : width;
        DrawShelf(stores, depot, new Rect(x, y, column, 52f), fuel: true, stores.GetFuelKg(depot), CommanderSupplyStoreService.GetFuelCapacityKg(depot), owned, truck);
        if (rearmer != null)
        {
            DrawShelf(stores, depot, new Rect(x + column + 16f, y, column, 52f), fuel: false, rearmer.Capacity, rearmer.GetMaxCapacity(), owned, truck);
        }
    }

    /// <summary>Two columns of "WEAPON  loaded / full" for the single selected unit.</summary>
    private void DrawLoadout()
    {
        if (loadoutRows.Count == 0)
        {
            return;
        }

        const float fireWidth = 52f;
        float columnWidth = (selectionBarRect.width - 34f) * 0.5f;
        float y = selectionBarRect.y + 68f;
        bool oldEnabled = GUI.enabled;
        bool canFire = !CommanderMissionUnits.IsLocked(loadoutUnit) && CommanderGameAccess.IsFriendlyUnit(loadoutUnit, CommanderGameAccess.GetLocalHq());
        for (int i = 0; i < loadoutRows.Count; i++)
        {
            float x = selectionBarRect.x + 14f + (i % 2 == 0 ? 0f : columnWidth + 6f);
            float rowY = y + (i / 2 * LoadoutRowHeight);
            bool hasFire = canFire && i < loadoutFireKeys.Count && loadoutFireKeys[i].Length > 0;
            GUI.Label(
                new Rect(x, rowY, hasFire ? columnWidth - fireWidth - 4f : columnWidth, LoadoutRowHeight),
                loadoutRows[i],
                CommanderUiTheme.MutedLabel);

            // RepeatButton reports true on every GUI pass while held. A gap of a few frames is a
            // new press and fires at once; holding on keeps firing until the rack is empty, with
            // the reloading and still-firing refusals in between kept quiet.
            GUI.enabled = oldEnabled && loadoutAmmo[i] > 0;
            if (hasFire
                && GUI.RepeatButton(
                    new Rect(x + columnWidth - fireWidth, rowY + 1f, fireWidth, LoadoutRowHeight - 2f),
                    new GUIContent("Fire", FireTip),
                    CommanderUiTheme.Button))
            {
                FireWhileHeld(loadoutFireKeys[i]);
            }

            GUI.enabled = oldEnabled;
        }
    }

    /// <summary>Called while the button is down, any number of times a frame.</summary>
    private void FireWhileHeld(string fireKey)
    {
        float now = Time.realtimeSinceStartup;
        bool held = now < fireHeldUntil;
        fireHeldUntil = now + 0.2f;
        if (!held)
        {
            nextHeldFireAt = now + 0.4f;
            CommanderFireNow.Request(loadoutUnit, fireKey);
        }
        else if (now >= nextHeldFireAt)
        {
            nextHeldFireAt = now + 0.25f;
            CommanderFireNow.Request(loadoutUnit, fireKey, quiet: true);
        }
    }

    /// <summary>
    /// Level and upgrade for a building this commander put down — in the selection bar
    /// rather than a window of its own. A separate window holding one DESTROY button was a second
    /// thing to find and dismiss for every shed on the map.
    /// </summary>
    private void DrawStructureRow()
    {
        Unit? building = selectionService.FocusedSelection;
        if (!IsStructureSelected || building == null)
        {
            return;
        }

        float y = ContentY + (IsSupplyDepotSelected ? SupplyRowHeight : 0f);
        float x = selectionBarRect.x + 14f;
        float width = selectionBarRect.width - 28f;
        float half = (width - 8f) * 0.5f;
        bool friendly = CommanderGameAccess.IsFriendlyUnit(building, CommanderGameAccess.GetLocalHq());
        bool oldEnabled = GUI.enabled;
        FactionHQ? hq = CommanderGameAccess.GetLocalHq();
        float funds = hq != null ? hq.factionFunds : 0f;

        GUI.Label(new Rect(x, y, width, 22f), GetStructureSummary(building), CommanderUiTheme.MutedLabel);
        y += 24f;

        if (TryGetUpgrade(building, out BuildingUpgrade offer))
        {
            DrawUpgradeButton(x, half, y, offer.Level, offer.Cost, funds, friendly, oldEnabled, offer.Buy, offer.MaxLevel);
        }
        else
        {
            GUI.Label(new Rect(x, y, half, 36f), "No upgrade", CommanderUiTheme.MutedLabel);
        }

        GUI.enabled = oldEnabled;
        if (friendly)
        {
            DrawRepairButton(new Rect(x + half + 8f, y, half, 36f), building, funds);
        }
    }

    /// <summary>The next level of a building this commander put down. False for one that has no levels.</summary>
    private bool TryGetUpgrade(Unit building, out BuildingUpgrade offer)
    {
        if (economyService.IsIncomeBuilding(building))
        {
            offer = new BuildingUpgrade(
                economyService.GetIncomeLevel(building),
                CommanderEconomyService.MaxLevel,
                economyService.GetIncomeUpgradeCost(building),
                () => economyService.UpgradeIncome(building));
            return true;
        }

        if (economyService.IsBuiltNavalDock(building))
        {
            int level = economyService.GetNavalDockLevel(building);
            offer = new BuildingUpgrade(
                level,
                CommanderEconomyService.MaxLevel,
                CommanderEconomyService.GetNavalDockUpgradeCost(level),
                () => economyService.UpgradeNavalDock(building));
            return true;
        }

        if (building.TryGetComponent(out Factory factory) && factory.ProductionUnit != null)
        {
            int level = economyService.GetFactoryLevel(factory);
            offer = new BuildingUpgrade(
                level,
                CommanderEconomyService.GetFactoryMaxLevel(factory),
                CommanderEconomyService.GetFactoryUpgradeCost(factory, level),
                () => economyService.UpgradeFactory(factory));
            return true;
        }

        offer = default;
        return false;
    }

    private bool WantsRepairCrew(Unit building)
    {
        IReadOnlyList<Unit> damaged = repairService.DamagedBuildings;
        for (int i = 0; i < damaged.Count; i++)
        {
            if (ReferenceEquals(damaged[i], building))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Hires a repair crew for the selected building while it is damaged.</summary>
    private void DrawRepairButton(Rect rect, Unit building, float funds)
    {
        if (!WantsRepairCrew(building))
        {
            return;
        }

        if (repairService.HasCrewAssigned(building))
        {
            GUI.Label(rect, "A repair crew is on its way.", CommanderUiTheme.MutedLabel);
            return;
        }

        bool oldEnabled = GUI.enabled;
        GUI.enabled = oldEnabled && funds >= CommanderRepairService.CrewCost;
        if (CommanderUiTheme.Press(rect, $"Repair {CommanderEconomyService.FundsLabel(CommanderRepairService.CrewCost)}", CommanderUiTheme.Button))
        {
            repairService.SendRepairCrew(building);
        }

        GUI.enabled = oldEnabled;
    }

    /// <summary>
    /// What a selected hangar or landing pad can put in the air, and the button that does it. The
    /// aircraft list is the hangar's own, so a pad offers helicopters and a hangar offers aeroplanes
    /// without this row knowing anything about aircraft types.
    /// </summary>
    private void DrawHangarRow()
    {
        Hangar? hangar = SelectedHangar;
        if (hangar == null)
        {
            return;
        }

        float y = ContentY
            + (IsSupplyDepotSelected ? SupplyRowHeight : 0f)
            + (IsStructureSelected ? StructureRowHeight : 0f);
        float x = selectionBarRect.x + 14f;
        float width = selectionBarRect.width - 28f;
        bool disabled = hangar.Disabled;
        int types = CountAircraftTypes(hangar);
        string state = disabled ? "Wrecked" : hangar.Available ? "Ready" : "Doors busy";
        GUI.Label(
            new Rect(x, y, width, 22f),
            $"{(CommanderGameAccess.IsRotaryHangar(hangar) ? "Landing pad" : "Hangar")}   {state}   |   {types} airframe type(s)",
            CommanderUiTheme.MutedLabel);
        y += 24f;

        bool oldEnabled = GUI.enabled;
        GUI.enabled = oldEnabled && !disabled && types > 0;
        if (CommanderUiTheme.Press(new Rect(x, y, width, 32f), "Spawn aircraft here", CommanderUiTheme.PrimaryButton))
        {
            ShowAirCommandForHangar(hangar);
        }

        GUI.enabled = oldEnabled;
    }

    /// <summary>Where this depot's new units gather, and SET RALLY POINT: click it, then click the spot.</summary>
    private void DrawDepotRow()
    {
        if (!IsVehicleDepotSelected)
        {
            return;
        }

        float y = ContentY
            + (IsSupplyDepotSelected ? SupplyRowHeight : 0f)
            + (IsStructureSelected ? StructureRowHeight : 0f)
            + (SelectedHangar != null ? HangarRowHeight : 0f);
        float x = selectionBarRect.x + 14f;
        float width = selectionBarRect.width - 28f;
        float half = (width - 8f) * 0.5f;

        const float autoWidth = 170f;
        bool autoAttack = spawnService.IsAutoAttackOn();
        GUI.Label(
            new Rect(x, y, width - autoWidth - 8f, 30f),
            autoAttack ? "New units attack: nearest enemy base" : $"New units gather: {spawnService.GetRallyLabel()}",
            CommanderUiTheme.MutedLabel);
        if (CommanderUiTheme.Press(
            new Rect(x + width - autoWidth, y, autoWidth, 30f),
            new GUIContent(
                autoAttack ? "Auto attack: on" : "Auto attack: off",
                "On: every new unit from this depot drives straight at the nearest enemy base and fights its way in. Off: new units wait at the rally point."),
            autoAttack ? CommanderUiTheme.SelectedButton : CommanderUiTheme.Button))
        {
            spawnService.ToggleAutoAttack();
        }

        y += 36f;

        bool armed = spawnService.AwaitingRallyPointSelection;
        if (CommanderUiTheme.Press(
            new Rect(x, y, half, 32f),
            new GUIContent(
                armed ? "Click the spot (cancel)" : "Set rally point",
                "Click this, then click where this depot's new units should drive to, in the 3D world or on the map. Right-click cancels."),
            armed ? CommanderUiTheme.SelectedButton : CommanderUiTheme.Button))
        {
            if (armed)
            {
                spawnService.CancelRallyPointSelection();
            }
            else
            {
                spawnService.BeginRallyPointSelection();
            }
        }

        if (CommanderUiTheme.Press(
            new Rect(x + half + 8f, y, half, 32f),
            new GUIContent("Reset rally point", "New units park on open ground beside the depot again."),
            CommanderUiTheme.Button))
        {
            spawnService.ClearRallyPoint();
        }

        y += 38f;

        Unit? depot = spawnService.SelectedDepot == null ? null : CommanderGameAccess.GetDepotOwner(spawnService.SelectedDepot);
        int level = CommanderEconomyService.GetDepotLevel(depot);
        if (level >= CommanderEconomyService.DepotMaxLevel)
        {
            GUI.Label(new Rect(x, y, width, 32f), $"Depot level {level}, the highest: +{CommanderSupply.VehicleDepotGives * level} ground supply{(CommanderInfantry.Exists ? $", room for {CommanderSupply.VehicleDepotSquads * level} squads" : string.Empty)}.", CommanderUiTheme.MutedLabel);
            return;
        }

        FactionHQ? hq = CommanderGameAccess.GetLocalHq();
        float cost = CommanderEconomyService.GetDepotUpgradeCost(level);
        bool oldEnabled = GUI.enabled;
        GUI.enabled = oldEnabled && depot != null && hq != null && hq.factionFunds >= cost;
        if (CommanderUiTheme.Press(
            new Rect(x, y, width, 32f),
            new GUIContent(
                $"Upgrade depot to level {level + 1} {CommanderEconomyService.FundsLabel(cost)}",
                $"Gives {CommanderSupply.VehicleDepotGain()}."),
            CommanderUiTheme.PrimaryButton)
            && depot != null)
        {
            economyService.UpgradeDepot(depot);
        }

        GUI.enabled = oldEnabled;
    }

    /// <summary>
    /// The controls for a cargo run that is already in the air: where it is delivering, whether it
    /// lands or drops on the way past, and the button that moves the landing zone.
    /// </summary>
    private void DrawCargoRunRow()
    {
        Unit? unit = selectionService.FocusedSelection;
        if (!IsCargoRunSelected || unit == null)
        {
            return;
        }

        float y = ContentY
            + (IsSupplyDepotSelected ? SupplyRowHeight : 0f)
            + (IsStructureSelected ? StructureRowHeight : 0f)
            + (SelectedHangar != null ? HangarRowHeight : 0f);
        float x = selectionBarRect.x + 14f;
        float width = selectionBarRect.width - 28f;
        float half = (width - 8f) * 0.5f;

        GUI.Label(new Rect(x, y, width, 22f), supplyHeliService.GetCargoRunLabel(unit), CommanderUiTheme.MutedLabel);
        y += 24f;

        bool oldEnabled = GUI.enabled;
        bool armed = supplyHeliService.AwaitingLzSelection;
        if (CommanderUiTheme.Press(
            new Rect(x, y, half, 32f),
            armed ? "Click the new LZ" : "Set LZ",
            armed ? CommanderUiTheme.SelectedButton : CommanderUiTheme.PrimaryButton))
        {
            if (armed)
            {
                supplyHeliService.CancelLzRetarget();
            }
            else
            {
                supplyHeliService.BeginLzRetarget(unit);
            }
        }

        // An aeroplane whose side has no runway for it can't land, so the toggle says so rather than
        // offering a choice that would be refused.
        bool canLand = CommanderSupplyHeliService.CargoRunCanLand(unit);
        bool airdrop = supplyHeliService.CargoRunIsAirdrop(unit);

        // Land or fly by belongs to a run, so with no LZ yet the button waits for SET LZ.
        GUI.enabled = oldEnabled && canLand && supplyHeliService.IsCargoRunAircraft(unit);
        if (CommanderUiTheme.Press(
            new Rect(x + half + 8f, y, half, 32f),
            !canLand ? "Fly-by only" : airdrop ? "Fly-by drop" : "Land at LZ",
            airdrop ? CommanderUiTheme.SelectedButton : CommanderUiTheme.Button))
        {
            supplyHeliService.ToggleCargoRunDelivery(unit);
        }

        GUI.enabled = oldEnabled;
    }

    /// <summary>SLING LIFT for a helicopter with the cargo hook: pick a vehicle, then where it goes.</summary>
    private void DrawSlingRow()
    {
        CommanderSlingLiftService? sling = CommanderSlingLiftService.Instance;
        if (!IsSlingHelicopterSelected || sling == null || selectionService.FocusedSelection is not Aircraft helo)
        {
            return;
        }

        float y = ContentY
            + (IsSupplyDepotSelected ? SupplyRowHeight : 0f)
            + (IsStructureSelected ? StructureRowHeight : 0f)
            + (SelectedHangar != null ? HangarRowHeight : 0f)
            + (IsCargoRunSelected ? CargoRunRowHeight : 0f);
        float x = selectionBarRect.x + 14f;
        float width = selectionBarRect.width - 28f;

        // RECOVERY: standing duty picking up downed pilots. On duty, it owns the hook.
        CommanderRecoveryService? recovery = CommanderRecoveryService.Instance;
        CommanderRecoveryService.RecoveryMode current = recovery?.GetMode(helo) ?? CommanderRecoveryService.RecoveryMode.Off;
        float quarter = (width - 12f) / 4f;
        for (int i = 0; i < RecoveryButtons.Length; i++)
        {
            CommanderRecoveryService.RecoveryMode mode = (CommanderRecoveryService.RecoveryMode)i;
            if (CommanderUiTheme.Press(
                new Rect(x + (i * (quarter + 4f)), y, quarter, 28f),
                RecoveryButtons[i],
                current == mode ? CommanderUiTheme.SelectedButton : CommanderUiTheme.Button))
            {
                recovery?.SetMode(helo, mode);
            }
        }

        y += 32f;
        if (current != CommanderRecoveryService.RecoveryMode.Off)
        {
            GUI.Label(new Rect(x, y, width, 22f), recovery!.GetStatusLabel(helo), CommanderUiTheme.MutedLabel);
            return;
        }

        GUI.Label(new Rect(x, y, width, 22f), sling.GetRowLabel(helo), CommanderUiTheme.MutedLabel);
        y += 24f;

        if (!sling.IsLifting(helo))
        {
            bool armed = sling.IsArmedFor(helo);
            if (CommanderUiTheme.Press(
                new Rect(x, y, width, 32f),
                armed ? "Click the vehicle (cancel)" : "Sling lift",
                armed ? CommanderUiTheme.SelectedButton : CommanderUiTheme.PrimaryButton))
            {
                if (armed)
                {
                    sling.CancelSelection();
                }
                else
                {
                    sling.BeginSelection(helo);
                }
            }

            return;
        }

        // SET LZ is the cargo run's button: the lift starts without one, and the LZ can come any time.
        float half = (width - 8f) * 0.5f;
        bool lzArmed = sling.IsLzArmedFor(helo);
        if (CommanderUiTheme.Press(
            new Rect(x, y, half, 32f),
            lzArmed ? "Click the LZ" : "Set LZ",
            lzArmed ? CommanderUiTheme.SelectedButton : CommanderUiTheme.PrimaryButton))
        {
            if (lzArmed)
            {
                sling.CancelSelection();
            }
            else
            {
                sling.BeginLzSelection(helo);
            }
        }

        if (CommanderUiTheme.Press(
            new Rect(x + half + 8f, y, half, 32f),
            sling.IsCarrying(helo) ? "Set it down here" : "Cancel lift",
            CommanderUiTheme.Button))
        {
            sling.CancelJob(helo);
        }
    }

    /// <summary>One line saying what this building is and what its level buys.</summary>
    private string GetStructureSummary(Unit building)
    {
        if (economyService.IsIncomeBuilding(building))
        {
            return economyService.DescribeIncome(building);
        }

        if (economyService.IsBuiltNavalDock(building))
        {
            int level = economyService.GetNavalDockLevel(building);
            return $"Naval dock, level {level}/{CommanderEconomyService.MaxLevel}, "
                + $"+{CommanderSupply.NavalDockGives * level} sea supply";
        }

        if (building.TryGetComponent(out Factory factory) && factory.ProductionUnit != null)
        {
            int level = economyService.GetFactoryLevel(factory);
            return $"{factory.ProductionUnit.code} factory, level {level}/{CommanderEconomyService.GetFactoryMaxLevel(factory)}"
                + $", next {level} in {FormatCountdown(factory)} (every {FormatDuration(factory.ProductionInterval)})";
        }

        if (building.TryGetComponent(out Factory plant) && plant.factoryType == Factory.FactoryType.Nukes
            && plant.ProductionInterval > 0f)
        {
            if (building.NetworkHQ != null && CommanderEconomyService.WorkingWarheadStores(building.NetworkHQ) == 0)
            {
                return "Enrichment plant, no storage, build a munitions bunker";
            }

            return $"Enrichment plant, next warhead in {FormatCountdown(plant)}"
                + $" (every {FormatDuration(plant.ProductionInterval)})"
                + $", uranium in store {CommanderEconomyService.GetFriendlyWarheads()}";
        }

        return CommanderGameAccess.GetUnitLabel(building);
    }

    /// <summary>The next level of a building, and how to buy it.</summary>
    private readonly struct BuildingUpgrade
    {
        internal BuildingUpgrade(int level, int maxLevel, float cost, Action buy)
        {
            Level = level;
            MaxLevel = maxLevel;
            Cost = cost;
            Buy = buy;
        }

        internal int Level { get; }

        internal int MaxLevel { get; }

        internal float Cost { get; }

        internal Action Buy { get; }
    }
}
