using System;
using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// How the player's side can raise a supply: the cheapest building it can level up, and the best new one.
/// The supply window and the shops offer the same two.
/// </summary>
internal static class CommanderSupplyRaise
{
    private const float RefreshSeconds = 0.5f;

    private static readonly Offer?[] Upgrades = new Offer?[CommanderSupply.KindCount];
    private static readonly Offer?[] Buildings = new Offer?[CommanderSupply.KindCount];

    private static float nextRefresh;

    /// <summary>The cheapest level that raises a kind, or null when nothing can be levelled up.</summary>
    internal static Offer? Upgrade(CommanderSupply.Kind kind)
    {
        Refresh();
        return Upgrades[(int)kind];
    }

    /// <summary>The building that gives the most of a kind for its price, or null when none can be built.</summary>
    internal static Offer? NewBuilding(CommanderSupply.Kind kind)
    {
        Refresh();
        return Buildings[(int)kind];
    }

    /// <summary>What to do when a unit doesn't fit, as one sentence.</summary>
    internal static string Advice(FactionHQ hq, UnitDefinition definition)
    {
        CommanderSupply.Kind kind = CommanderSupply.KindOf(definition);
        if (CommanderSupply.Free(hq, kind) >= CommanderSupply.PointsOf(definition) || CommanderSupply.IsBuiltAhead(hq, kind) || CommanderSupply.IsAtMost(hq, kind))
        {
            // The setting for the most aircraft or squads stops it, or enough is on its way: another building changes neither.
            return CommanderSupply.Refusal(hq, definition);
        }

        string another = $"take another base for {CommanderSupply.BaseGives(kind)}";
        return Upgrade(kind) is Offer level ? $"Level up a {level.Name} for {level.Gives} more, or {another}."
            : NewBuilding(kind) is Offer built ? $"Build a {built.Name} for {built.Gives} more, or {another}."
            : $"{char.ToUpperInvariant(another[0])}{another.Substring(1)} more.";
    }

    /// <summary>A button that raises the supply this unit is short of. Draws nothing and returns false when it fits, or nothing helps.</summary>
    internal static bool DrawButton(Rect rect, FactionHQ? hq, UnitDefinition? definition)
    {
        if (hq == null || definition == null || CommanderShopDetail.NoRoom(hq, definition) == null)
        {
            return false;
        }

        CommanderSupply.Kind kind = CommanderSupply.KindOf(definition);
        if (CommanderSupply.Free(hq, kind) >= CommanderSupply.PointsOf(definition) || CommanderSupply.IsBuiltAhead(hq, kind) || (Upgrade(kind) ?? NewBuilding(kind)) is not Offer offer)
        {
            return false;
        }

        DrawOffer(rect, hq, offer, $"{(offer.IsNew ? "Build" : "Level up")} {offer.Short} +{offer.Gives}", CommanderUiTheme.Button);
        return true;
    }

    /// <summary>One of the two offers as a button, its price in the hint.</summary>
    internal static void DrawOffer(Rect rect, FactionHQ hq, Offer offer, string label, GUIStyle style)
    {
        bool oldEnabled = GUI.enabled;
        GUI.enabled = oldEnabled && hq.factionFunds >= offer.Cost;
        string price = CommanderEconomyService.FundsLabel(offer.Cost);
        string hint = offer.IsNew ? $"{offer.Name}, {price}. Opens Build with it picked." : $"The next level of a {offer.Name}, {price}.";
        if (CommanderUiTheme.Press(rect, new GUIContent(label, hint), style))
        {
            offer.Take();
            nextRefresh = 0f;
        }

        GUI.enabled = oldEnabled;
    }

    private static void Refresh()
    {
        if (!CommanderScheduler.IsDueRealtime(ref nextRefresh, RefreshSeconds))
        {
            return;
        }

        Array.Clear(Upgrades, 0, Upgrades.Length);
        Array.Clear(Buildings, 0, Buildings.Length);
        FactionHQ? hq = CommanderGameAccess.GetLocalHq();
        if (hq == null || CommanderEconomyService.Instance is not { } economy)
        {
            return;
        }

        FindUpgrades(hq, economy);
        FindBuildings(hq, economy);
        if (CommanderSupply.IsAtMost(hq, CommanderSupply.Kind.Infantry))
        {
            Upgrades[(int)CommanderSupply.Kind.Infantry] = null;
            Buildings[(int)CommanderSupply.Kind.Infantry] = null;
        }
    }

    private static void FindUpgrades(FactionHQ hq, CommanderEconomyService economy)
    {
        foreach (PersistentID id in hq.factionUnits ?? (IEnumerable<PersistentID>)Array.Empty<PersistentID>())
        {
            if (!id.TryGetUnit(out Unit unit) || unit is not Building || unit.disabled || unit.definition == null)
            {
                continue;
            }

            if (CommanderSupply.IsVehicleDepot(unit.definition))
            {
                int level = CommanderEconomyService.GetDepotLevel(unit);
                if (level < CommanderEconomyService.DepotMaxLevel)
                {
                    Keep(CommanderSupply.Kind.Ground, new Offer("vehicle depot", "Depot", CommanderSupply.VehicleDepotGives, CommanderEconomyService.GetDepotUpgradeCost(level), () => economy.UpgradeDepot(unit)));
                    Keep(CommanderSupply.Kind.Infantry, new Offer("vehicle depot", "Depot", CommanderSupply.VehicleDepotSquads, CommanderEconomyService.GetDepotUpgradeCost(level), () => economy.UpgradeDepot(unit)));
                }
            }
            else if (CommanderEconomyService.IsSupplyDepot(unit))
            {
                int level = economy.GetSupplyDepotLevel(unit);
                if (level < CommanderEconomyService.MaxLevel)
                {
                    Keep(CommanderSupply.Kind.Ground, new Offer("Supply Depot", "Depot", CommanderSupply.SupplyDepotGives, CommanderEconomyService.GetSupplyDepotUpgradeCost(level), () => economy.UpgradeSupplyDepot(unit)));
                }
            }
            else if (economy.IsBuiltNavalDock(unit))
            {
                int level = economy.GetNavalDockLevel(unit);
                if (level < CommanderEconomyService.MaxLevel)
                {
                    Keep(CommanderSupply.Kind.Sea, new Offer("naval dock", "Dock", CommanderSupply.NavalDockGives, CommanderEconomyService.GetNavalDockUpgradeCost(level), () => economy.UpgradeNavalDock(unit)));
                }
            }
        }
    }

    private static void Keep(CommanderSupply.Kind kind, Offer offer)
    {
        if (Upgrades[(int)kind] is not Offer known || offer.Cost / offer.Gives < known.Cost / known.Gives)
        {
            Upgrades[(int)kind] = offer;
        }
    }

    private static void FindBuildings(FactionHQ hq, CommanderEconomyService economy)
    {
        Buildings[(int)CommanderSupply.Kind.Ground] = OfKind(hq, CommanderBuildKind.SupplyDepot, "Supply Depot", CommanderSupply.SupplyDepotGives);
        Buildings[(int)CommanderSupply.Kind.Sea] = OfKind(hq, CommanderBuildKind.NavalDock, "naval dock", CommanderSupply.NavalDockGives);
        IReadOnlyList<BuildingDefinition> catalog = economy.Catalog;
        for (int i = 0; i < catalog.Count; i++)
        {
            BuildingDefinition building = catalog[i];
            (CommanderSupply.Kind kind, int gives) = CommanderSupply.GivesOf(building);
            if (gives == 0 || CommanderEconomyService.IsResearchLocked(hq, building))
            {
                continue;
            }

            float cost = CommanderEconomyService.BuildPriceFor(hq, CommanderEconomyService.GetStructureCost(building));
            KeepNew(kind, building, gives, cost);
            if (CommanderSupply.IsVehicleDepot(building))
            {
                KeepNew(CommanderSupply.Kind.Infantry, building, CommanderSupply.VehicleDepotSquads, cost);
            }
        }
    }

    private static void KeepNew(CommanderSupply.Kind kind, BuildingDefinition building, int gives, float cost)
    {
        if (Buildings[(int)kind] is not Offer known || cost / gives < known.Cost / known.Gives)
        {
            Buildings[(int)kind] = new Offer(CommanderEconomyService.GetStructureLabel(building), "New", gives, cost, () => CommanderEconomyUi.Instance?.ShowNew(CommanderBuildKind.Structure, building), isNew: true);
        }
    }

    private static Offer OfKind(FactionHQ hq, CommanderBuildKind kind, string name, int gives)
    {
        float cost = CommanderEconomyService.BuildPriceFor(hq, CommanderEconomyService.GetBuildCost(kind));
        return new Offer(name, "New", gives, cost, () => CommanderEconomyUi.Instance?.ShowNew(kind, null), isNew: true);
    }

    /// <summary>One way to raise a supply.</summary>
    internal sealed class Offer
    {
        internal Offer(string name, string shortName, int gives, float cost, Action take, bool isNew = false)
        {
            Name = name;
            Short = shortName;
            Gives = gives;
            Cost = cost;
            Take = take;
            IsNew = isNew;
        }

        internal string Name { get; }

        /// <summary>One word for a button.</summary>
        internal string Short { get; }

        internal int Gives { get; }

        internal float Cost { get; }

        internal Action Take { get; }

        /// <summary>A building to place, not a level of one that stands.</summary>
        internal bool IsNew { get; }
    }
}
