using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

/// <summary>YOURS: blueprints, damaged buildings and upgrades. A click on a name goes there.</summary>
internal sealed partial class CommanderEconomyUi
{
    private const float RowButtonWidth = 150f;

    /// <summary>The blueprint whose CANCEL is armed: two clicks, since it throws the progress away.</summary>
    private CommanderEconomyService.ConstructionSite? cancelArmedSite;

    private static string DescribeProgress(CommanderEconomyService.ConstructionSite site)
    {
        float rate = CommanderEconomyService.GetBuildRate(site);
        string left = rate > 0f ? $"{CommanderBuildTimes.Format((1f - site.Progress) / rate)} left"
            : site.Builders.Count > 0 ? "builder on its way"
            : "no builder";
        return $"{site.Progress * 100f:0}%, {left}";
    }

    private static void GoTo(Unit unit)
    {
        CommanderSelectionService.Instance?.SelectUnit(unit, additive: false);
        CommanderCameraFollowService.Instance?.FocusSelection();
    }

    /// <summary>One line: a name that goes there, a note, and the button on the right. True when the button was pressed.</summary>
    private static bool DrawRow(Rect rect, Unit? unit, string name, string note, string? button, bool enabled, GUIStyle style)
    {
        float right = rect.xMax;
        bool pressed = false;
        if (button != null)
        {
            right -= RowButtonWidth;
            bool oldEnabled = GUI.enabled;
            GUI.enabled = oldEnabled && enabled;
            pressed = CommanderUiTheme.Press(new Rect(right, rect.y + 2f, RowButtonWidth, rect.height - 4f), button, style);
            GUI.enabled = oldEnabled;
            right -= 10f;
        }

        Rect text = new(rect.x, rect.y, right - rect.x, rect.height);
        if (unit != null && GUI.Button(text, GUIContent.none, GUIStyle.none))
        {
            GoTo(unit);
        }

        if (Event.current.type == EventType.Repaint)
        {
            CommanderUiTheme.DrawListRow(rect, picked: false, unit != null && text.Contains(Event.current.mousePosition));
            float nameWidth = CommanderUiTheme.Label.CalcSize(new GUIContent(name)).x + 2f;
            float room = Mathf.Max(text.width * 0.4f, text.width - nameWidth - 16f);
            float noteWidth = Mathf.Min(RightMuted.CalcSize(new GUIContent(note)).x + 2f, room);
            CommanderUiTheme.FitLineLabel(new Rect(text.xMax - noteWidth, rect.y, noteWidth, rect.height), note, RightMuted);
            CommanderUiTheme.FitLineLabel(new Rect(rect.x + 8f, rect.y, text.width - noteWidth - 16f, rect.height), name, CommanderUiTheme.Label);
        }

        return pressed;
    }

    private static bool DrawUpgradeRow(ref float y, float width, Unit unit, string name, string note, int level, int maxLevel, float cost, float funds)
    {
        Rect rect = new(0f, y, width, RowHeight);
        y += RowHeight;
        return level >= maxLevel
            ? DrawRow(rect, unit, name, $"{note}, fully upgraded", null, enabled: false, CommanderUiTheme.Button)
            : DrawRow(rect, unit, name, note, $"UPGRADE {CommanderEconomyService.FundsLabel(cost)}", funds >= cost, CommanderUiTheme.Button);
    }

    private void DrawYours(Rect body, FactionHQ? hq)
    {
        float funds = hq != null ? hq.factionFunds : 0f;
        Rect view = BeginList(body);
        float y = 0f;
        y = DrawBlueprints(view, y, hq);
        y = DrawDamaged(view, y, funds);
        y = DrawLaunches(view, y, funds);
        y = DrawIncomeBuildings(view, y, funds);
        y = DrawSupplyDepots(view, y, funds);
        y = DrawFactories(view, y, funds);
        y = DrawDocks(view, y, funds);
        if (y <= 0f)
        {
            GUI.Label(new Rect(8f, 6f, view.width - 16f, 44f), "Nothing here yet. Your blueprints, damaged buildings and upgrades show up on this page.", CommanderUiTheme.MutedLabel);
        }

        EndList(Mathf.Max(y, 56f));
    }

    private float DrawBlueprints(Rect view, float y, FactionHQ? hq)
    {
        int count = hq != null ? CommanderEconomyService.CountBlueprints(hq) : 0;
        if (count == 0)
        {
            return y;
        }

        y = DrawSection(view, y, "UNDER CONSTRUCTION", count, string.Empty);
        IReadOnlyList<CommanderEconomyService.ConstructionSite> sites = CommanderEconomyService.Blueprints!;

        // Cancelling takes the site off the list, so this only notes which one it was.
        CommanderEconomyService.ConstructionSite? cancelled = null;
        for (int i = 0; i < sites.Count; i++)
        {
            CommanderEconomyService.ConstructionSite site = sites[i];
            if (!ReferenceEquals(site.Hq, hq))
            {
                continue;
            }

            bool armed = ReferenceEquals(cancelArmedSite, site);
            if (DrawRow(
                new Rect(0f, y, view.width, RowHeight),
                null,
                site.Label.Length > 0 ? char.ToUpperInvariant(site.Label[0]) + site.Label.Substring(1) : site.Label,
                armed ? "refunded in full" : DescribeProgress(site),
                armed ? "YES, CANCEL IT" : "CANCEL",
                enabled: true,
                armed ? CommanderUiTheme.DangerButton : CommanderUiTheme.Button))
            {
                cancelled = armed ? site : null;
                cancelArmedSite = armed ? null : site;
            }

            y += RowHeight;
        }

        if (cancelled != null)
        {
            service.CancelBlueprint(cancelled);
        }

        return y + 8f;
    }

    private float DrawDamaged(Rect view, float y, float funds)
    {
        IReadOnlyList<Unit> damaged = repairService.DamagedBuildings;
        if (damaged.Count == 0)
        {
            return y;
        }

        y = DrawSection(view, y, "NEEDS REPAIR", damaged.Count, string.Empty);
        Unit? repair = null;
        for (int i = 0; i < damaged.Count; i++)
        {
            Unit building = damaged[i];
            if (building == null)
            {
                continue;
            }

            bool sent = repairService.HasCrewAssigned(building);
            if (DrawRow(
                new Rect(0f, y, view.width, RowHeight),
                building,
                CommanderGameAccess.GetUnitLabel(building),
                $"{CommanderGameAccess.GetUnitCondition(building) * 100f:0}%{(sent ? ", crew on its way" : string.Empty)}",
                sent ? null : $"SEND CREW {CommanderEconomyService.FundsLabel(CommanderRepairService.CrewCost)}",
                funds >= CommanderRepairService.CrewCost,
                CommanderUiTheme.Button))
            {
                repair = building;
            }

            y += RowHeight;
        }

        if (repair != null)
        {
            repairService.SendRepairCrew(repair);
        }

        if (!string.IsNullOrWhiteSpace(repairService.StatusText))
        {
            GUI.Label(new Rect(8f, y + 2f, view.width - 16f, 24f), repairService.StatusText, CommanderUiTheme.MutedLabel);
            y += 26f;
        }

        return y + 8f;
    }

    private float DrawIncomeBuildings(Rect view, float y, float funds)
    {
        if (service.Mines.Count == 0)
        {
            return y;
        }

        y = DrawSection(view, y, "INCOME", service.Mines.Count, string.Empty);
        for (int i = 0; i < service.Mines.Count; i++)
        {
            Unit building = service.Mines[i];
            if (building == null)
            {
                continue;
            }

            CommanderBuildKind kind = service.GetIncomeKind(building);
            int level = service.GetIncomeLevel(building);
            string note = $"level {level}, +{CommanderEconomyService.FundsLabel(CommanderEconomyService.GetIncomePerMinute(kind, level))} a minute";
            if (DrawUpgradeRow(ref y, view.width, building, CommanderEconomyService.GetIncomeName(kind), note, level, CommanderEconomyService.MaxLevel, service.GetIncomeUpgradeCost(building), funds))
            {
                service.UpgradeIncome(building);
            }
        }

        return y + 8f;
    }

    private float DrawSupplyDepots(Rect view, float y, float funds)
    {
        if (service.SupplyDepots.Count == 0)
        {
            return y;
        }

        y = DrawSection(view, y, "SUPPLY DEPOTS", service.SupplyDepots.Count, string.Empty);
        for (int i = 0; i < service.SupplyDepots.Count; i++)
        {
            Unit depot = service.SupplyDepots[i];
            if (depot == null)
            {
                continue;
            }

            int level = service.GetSupplyDepotLevel(depot);
            if (DrawUpgradeRow(
                ref y,
                view.width,
                depot,
                "Supply Depot",
                $"level {level}, +{CommanderSupply.SupplyDepotGives * level} ground supply",
                level,
                CommanderEconomyService.MaxLevel,
                CommanderEconomyService.GetSupplyDepotUpgradeCost(level),
                funds))
            {
                service.UpgradeSupplyDepot(depot);
            }
        }

        return y + 8f;
    }

    private float DrawFactories(Rect view, float y, float funds)
    {
        if (service.Factories.Count == 0)
        {
            return y;
        }

        y = DrawSection(view, y, "FACTORIES", service.Factories.Count, string.Empty);
        for (int i = 0; i < service.Factories.Count; i++)
        {
            Factory factory = service.Factories[i];
            if (factory == null || factory.ProductionUnit == null || !factory.TryGetComponent(out Unit building))
            {
                continue;
            }

            int level = service.GetFactoryLevel(factory);
            string note = $"level {level}, {level} every {CommanderBuildTimes.Format(factory.ProductionInterval)}";
            if (DrawUpgradeRow(
                ref y,
                view.width,
                building,
                $"{CommanderGameAccess.GetVehicleLabel(factory.ProductionUnit)} factory",
                note,
                level,
                CommanderEconomyService.GetFactoryMaxLevel(factory),
                CommanderEconomyService.GetFactoryUpgradeCost(factory, level),
                funds))
            {
                service.UpgradeFactory(factory);
            }
        }

        return y + 8f;
    }

    private float DrawDocks(Rect view, float y, float funds)
    {
        if (service.NavalDocks.Count == 0)
        {
            return y;
        }

        y = DrawSection(view, y, "NAVAL DOCKS", service.NavalDocks.Count, string.Empty);
        for (int i = 0; i < service.NavalDocks.Count; i++)
        {
            Unit dock = service.NavalDocks[i];
            if (dock == null)
            {
                continue;
            }

            int level = service.GetNavalDockLevel(dock);
            if (DrawUpgradeRow(
                ref y,
                view.width,
                dock,
                $"Naval dock, level {level}",
                CommanderNavalPurchaseService.GetLevelUnlockLabel(level),
                level,
                CommanderEconomyService.MaxLevel,
                CommanderEconomyService.GetNavalDockUpgradeCost(level),
                funds))
            {
                service.UpgradeNavalDock(dock);
            }
        }

        return y + 8f;
    }
}
