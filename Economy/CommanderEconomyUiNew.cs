using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

/// <summary>NEW: one grouped list of everything that can be put up, and the picked one below it.</summary>
internal sealed partial class CommanderEconomyUi
{
    private const float MinBuildListHeight = 180f;

    /// <summary>The headings of the list, in the order a side grows.</summary>
    private static readonly string[] Groups =
    {
        "Income",
        "Production and research",
        "Bases and supply",
        "Radar and defence",
        "Other buildings",
    };

    private static readonly string[] ProductGroups = { "Ground vehicles", "Aircraft", "Naval" };

    private readonly CommanderShopList buildings = new("buildings");
    private readonly CommanderShopList products = new("products");

    /// <summary>Everything on the list. Kept between refreshes, because the list knows the picked line by its choice.</summary>
    private readonly List<Choice> choices = new();

    private Choice? picked;
    private int choicesFrom = -1;
    private bool productsOpen;

    /// <summary>How tall the picked building's part came out when it was last drawn.</summary>
    private float detailHeight = 170f;

    private static string GroupOf(BuildingDefinition definition)
    {
        if (CommanderBuildPreview.IsControlTower(definition))
        {
            return Groups[2];
        }

        return definition.buildingType switch
        {
            BuildingType.FAC => Groups[1],
            BuildingType.DEP or BuildingType.HGR or BuildingType.AMMO => Groups[2],
            BuildingType.RDR or BuildingType.DEF => Groups[3],
            _ => Groups[4],
        };
    }

    private static string? GetReason(Choice choice, FactionHQ? hq, float price)
    {
        if (LockOf(choice, hq) is CommanderProgramme programme)
        {
            return CommanderResearchNeed.Reason(hq, programme);
        }

        return choice.Kind == CommanderBuildKind.LaunchSite && hq != null && CommanderEconomyService.GetLaunchSiteBlock(hq) is { Length: > 0 } block
            ? block
            : CommanderShopDetail.NoRoom(hq, choice.Definition) ?? CommanderShopDetail.Shortfall(hq, price);
    }

    /// <summary>The programme that still keeps the side from a building, or null.</summary>
    private static CommanderProgramme? LockOf(Choice choice, FactionHQ? hq)
    {
        CommanderProgramme? programme = choice.Kind switch
        {
            CommanderBuildKind.LaunchSite => CommanderProgramme.LaunchSite,
            CommanderBuildKind.Structure => CommanderEconomyService.GetRequiredProgramme(choice.Definition),
            _ => null,
        };
        return programme is CommanderProgramme needed && CommanderEconomyService.IsProgrammeLocked(hq, needed) ? needed : null;
    }

    private float PriceOf(Choice choice, FactionHQ? hq)
    {
        float list = choice.Kind switch
        {
            CommanderBuildKind.Structure => CommanderEconomyService.GetStructureCost(choice.Definition),
            CommanderBuildKind.Factory => CommanderEconomyService.GetFactoryBuildCost(service.SelectedProduction),
            _ => CommanderEconomyService.GetBuildCost(choice.Kind),
        };
        return CommanderEconomyService.BuildPriceFor(hq, list);
    }

    private bool IsArmed(Choice choice)
    {
        return service.PendingBuild == choice.Kind
            && (choice.Kind != CommanderBuildKind.Structure || ReferenceEquals(service.PendingStructure, choice.Definition));
    }

    private void Arm(Choice choice)
    {
        if (choice.Kind == CommanderBuildKind.Structure)
        {
            service.BeginStructureBuild(choice.Definition);
        }
        else
        {
            service.BeginBuild(choice.Kind);
        }
    }

    /// <summary>What a line says beside the price: what the building earns or makes.</summary>
    private string DescribeShort(Choice choice)
    {
        if (CommanderEconomyService.IsIncomeKind(choice.Kind))
        {
            return $"+{CommanderEconomyService.FundsLabel(CommanderEconomyService.GetIncomePerMinute(choice.Kind, 1))} a minute";
        }

        return choice.Kind switch
        {
            CommanderBuildKind.Factory => service.SelectedProduction != null ? $"makes {CommanderGameAccess.GetVehicleLabel(service.SelectedProduction)}" : string.Empty,
            CommanderBuildKind.NavalDock => "ships, on the shore",
            CommanderBuildKind.SupplyDepot => CommanderSupply.IsAtMost(CommanderGameAccess.GetLocalHq(), CommanderSupply.Kind.Ground) ? "a reserve" : $"+{CommanderSupply.SupplyDepotGives} ground supply",
            _ => string.Empty,
        };
    }

    private string DescribeLong(Choice choice, float price)
    {
        if (CommanderEconomyService.IsIncomeKind(choice.Kind))
        {
            float income = CommanderEconomyService.GetIncomePerMinute(choice.Kind, 1);
            return income > 0f
                ? $"Pays back its price in {price / income:0.#} minutes and earns for as long as it stands. It can be upgraded."
                : "Earns nothing in this match.";
        }

        switch (choice.Kind)
        {
            case CommanderBuildKind.Factory:
                return $"Makes one every {CommanderEconomyService.FactoryProductionSeconds / 60f:0.#} minutes. They wait in reserve, and sending them out is free.";
            case CommanderBuildKind.NavalDock:
                return $"Launches every ship you have researched and has to stand at the water's edge. Each level gives {CommanderSupply.NavalDockGives} sea supply.";
            case CommanderBuildKind.ResearchLab:
                return "The tech tree runs at half speed without a lab. Each further one adds half of what the one before it did. Upgrades need at least one.";
            case CommanderBuildKind.SupplyDepot:
                return CommanderSupply.IsAtMost(CommanderGameAccess.GetLocalHq(), CommanderSupply.Kind.Ground)
                    ? "You already have the most ground supply one side can use. Another depot only helps if you lose one."
                    : $"Lets you field a larger army: +{CommanderSupply.SupplyDepotGives} ground supply, and as much again for each of two upgrades. If it is lost, so is its supply.";
            case CommanderBuildKind.LaunchSite:
                return "Launches satellites, bought under Yours. The enemy sees every rocket on its pad and can destroy it there. One per side.";
        }

        BuildingDefinition definition = choice.Definition;
        if (CommanderBuildPreview.IsControlTower(definition))
        {
            return "Starts a forward base: you can build within 1 km of it.";
        }

        return definition.buildingType switch
        {
            BuildingType.DEP => "Sells ground vehicles and sends them out here.",
            BuildingType.HGR => "Aircraft that fit through its doors can start here.",
            BuildingType.AMMO => "Stores ammunition for the units around it. A new one is empty.",
            BuildingType.RDR => "Finds aircraft and missiles far out, for you and for launchers beside it.",
            _ => definition.description ?? string.Empty,
        };
    }

    private int CountStanding(Choice choice)
    {
        if (CommanderEconomyService.IsIncomeKind(choice.Kind))
        {
            for (int i = 0; i < CommanderEconomyService.IncomeKinds.Count; i++)
            {
                if (CommanderEconomyService.IncomeKinds[i] == choice.Kind)
                {
                    return service.GetLedgerIncomeCount(i);
                }
            }
        }

        return choice.Kind switch
        {
            CommanderBuildKind.Factory => service.Factories.Count,
            CommanderBuildKind.NavalDock => service.NavalDocks.Count,
            CommanderBuildKind.ResearchLab => CommanderEconomyService.CountResearchLabs(CommanderGameAccess.GetLocalHq()),
            CommanderBuildKind.SupplyDepot => service.SupplyDepots.Count,
            CommanderBuildKind.LaunchSite => CommanderLaunchService.Instance?.GetStatus().Building != null ? 1 : 0,
            _ => CommanderShopDetail.CountOwned(choice.Definition),
        };
    }

    /// <summary>Collects the choices once, and again when the catalogue has loaded.</summary>
    private void CollectChoices()
    {
        IReadOnlyList<BuildingDefinition> catalog = service.Catalog;
        int from = catalog.Count + (CommanderEconomyService.ResearchEnabled ? 1 : 0);
        if (from == choicesFrom)
        {
            return;
        }

        choicesFrom = from;
        choices.Clear();
        picked = null;
        for (int i = 0; i < CommanderEconomyService.IncomeKinds.Count; i++)
        {
            CommanderBuildKind kind = CommanderEconomyService.IncomeKinds[i];
            AddChoice(kind, CommanderEconomyService.GetIncomeName(kind), Groups[0]);
        }

        AddChoice(CommanderBuildKind.Factory, "Factory", Groups[1]);
        AddChoice(CommanderBuildKind.NavalDock, "Naval Dock", Groups[1]);
        AddChoice(CommanderBuildKind.SupplyDepot, "Supply Depot", Groups[1]);
        if (CommanderEconomyService.ResearchEnabled)
        {
            AddChoice(CommanderBuildKind.ResearchLab, "Research Lab", Groups[1]);
        }

        if (CommanderStarFront.IsLinked)
        {
            AddChoice(CommanderBuildKind.LaunchSite, "Launch Site", Groups[1]);
        }

        for (int i = 0; i < catalog.Count; i++)
        {
            choices.Add(new Choice(CommanderBuildKind.Structure, catalog[i], CommanderEconomyService.GetStructureLabel(catalog[i]), GroupOf(catalog[i])));
        }

        if (choices.Count > 0)
        {
            picked = choices[0];
        }
    }

    private void AddChoice(CommanderBuildKind kind, string name, string group)
    {
        BuildingDefinition? definition = service.GetPreviewDefinition(kind);
        if (definition != null)
        {
            choices.Add(new Choice(kind, definition, name, group));
        }
    }

    private void FillBuildings(FactionHQ? hq)
    {
        CollectChoices();
        buildings.Clear();
        for (int i = 0; i < Groups.Length; i++)
        {
            buildings.AddGroup(Groups[i]);
        }

        for (int i = 0; i < choices.Count; i++)
        {
            Choice choice = choices[i];
            float price = PriceOf(choice, hq);
            buildings.Add(new CommanderShopList.Row(
                choice.Definition,
                choice.Group,
                choice.Name,
                CommanderEconomyService.FundsLabel(price),
                GetReason(choice, hq, price),
                note: DescribeShort(choice),
                key: choice,
                symbol: CommanderSymbols.Kind(choice.Kind)));
        }

        buildings.RevealOnce(picked);
    }

    private void DrawNew(Rect body, FactionHQ? hq)
    {
        if (productsOpen)
        {
            DrawProducts(body, hq);
            return;
        }

        if (buildings.NeedsRows)
        {
            FillBuildings(hq);
        }

        Rect listRect = new(body.x, body.y, body.width, Mathf.Max(MinBuildListHeight, body.height - detailHeight - 6f));
        wantedHeight = body.y + Mathf.Max(MinBuildListHeight, buildings.WantedHeight) + 6f + detailHeight + Side;
        CommanderShopList.Row? clicked = buildings.Draw(listRect, picked, "The list of buildings has not loaded yet.");
        if (clicked != null)
        {
            Choice choice = (Choice)clicked.Key;
            bool armed = IsArmed(choice);
            picked = choice;
            service.CancelBuild();
            if (!armed && clicked.Reason == null)
            {
                Arm(choice);
            }
        }

        DrawDetail(new Rect(body.x, listRect.yMax + 6f, body.width, detailHeight), hq);
    }

    private void DrawDetail(Rect rect, FactionHQ? hq)
    {
        Choice? choice = picked;
        if (choice == null)
        {
            return;
        }

        float price = PriceOf(choice, hq);
        float y = CommanderShopDetail.DrawHead(rect, choice.Name, string.Empty, null);
        y = CommanderShopDetail.DrawNote(rect, y, DescribeLong(choice, price), warning: false);
        if (choice.Kind == CommanderBuildKind.Factory)
        {
            DrawProductButton(new Rect(rect.x, y, rect.width, 30f));
            y += 34f;
        }

        y = CommanderShopDetail.DrawFact(rect, y, "You have", CountStanding(choice) == 0 ? "none" : CountStanding(choice).ToString(System.Globalization.CultureInfo.InvariantCulture));
        y = CommanderShopDetail.DrawSupply(rect, y, hq, choice.Definition);
        y = CommanderShopDetail.DrawFact(rect, y, "Building it", $"{CommanderBuildTimes.Format(service.GetBuildSeconds(choice.Definition))} with one builder");

        string? reason = GetReason(choice, hq, price);
        bool armed = IsArmed(choice);
        int free = service.FreeBuilders.Count;
        CommanderProgramme? research = LockOf(choice, hq);
        string note = research is CommanderProgramme missing ? CommanderResearchNeed.Describe(hq, missing) : reason != null ? CommanderShopDetail.Explain(hq, choice.Definition, reason)
            : armed ? "Click a clear spot on the ground."
            : hq != null && service.HasBlueprintWithoutBuilders(hq) ? "A blueprint waits for a builder. Buy an M12 Jackknife, or send one with a right click."
            : service.StatusText.Length > 0 ? service.StatusText
            : free == 0 ? "No builder is free."
            : free == 1 ? "1 builder is free."
            : $"{free} builders are free.";
        y = CommanderShopDetail.DrawNote(rect, y, note, reason != null) + 3f;
        const float buttonWidth = 170f;
        Rect button = new(rect.xMax - buttonWidth, y, buttonWidth, CommanderShopDetail.BuyRowHeight);
        if (armed || !CommanderSupplyRaise.DrawButton(new Rect(rect.x, y, button.x - rect.x - 8f, button.height), hq, choice.Definition))
        {
            GUI.Label(new Rect(rect.x, y, button.x - rect.x - 8f, button.height), CommanderEconomyService.FundsLabel(price), CommanderUiTheme.Figure);
        }

        if (Event.current.type == EventType.Repaint)
        {
            detailHeight = button.yMax - rect.y;
        }

        if (research is CommanderProgramme programme && !armed)
        {
            CommanderResearchNeed.DrawButton(button, hq, programme);
            return;
        }

        bool oldEnabled = GUI.enabled;
        GUI.enabled = oldEnabled && (armed || reason == null);
        if (CommanderUiTheme.Press(button, armed ? "Cancel" : "Place ›", armed ? CommanderUiTheme.Button : CommanderUiTheme.PrimaryButton))
        {
            if (armed)
            {
                service.CancelBuild();
            }
            else
            {
                Arm(choice);
            }
        }

        GUI.enabled = oldEnabled;
    }

    /// <summary>The line that says what the next factory makes, and opens the list to change it.</summary>
    private void DrawProductButton(Rect rect)
    {
        UnitDefinition? product = service.SelectedProduction;
        GUI.Label(new Rect(rect.x, rect.y, 104f, rect.height), "Makes", CommanderUiTheme.Caption);
        bool oldEnabled = GUI.enabled;
        GUI.enabled = oldEnabled && product != null;
        if (CommanderUiTheme.Press(
            new Rect(rect.x + 104f, rect.y, rect.width - 104f, rect.height),
            new GUIContent(
                product != null ? $"{CommanderGameAccess.GetVehicleLabel(product)} ›" : "Nothing available",
                "Pick what this factory makes. It is fixed once the factory stands."),
            CommanderUiTheme.Button))
        {
            productsOpen = true;
            products.Refresh();
            buildings.ReleaseKeyboard();
        }

        GUI.enabled = oldEnabled;
    }

    /// <summary>What a factory can make, in place of the buildings until one is picked.</summary>
    private void DrawProducts(Rect body, FactionHQ? hq)
    {
        IReadOnlyList<UnitDefinition> options = service.ProductionOptions;
        if (products.NeedsRows)
        {
            products.Clear();
            for (int i = 0; i < ProductGroups.Length; i++)
            {
                products.AddGroup(ProductGroups[i]);
            }

            for (int i = 0; i < options.Count; i++)
            {
                float price = CommanderEconomyService.BuildPriceFor(hq, CommanderEconomyService.GetFactoryBuildCost(options[i]));
                products.Add(new CommanderShopList.Row(
                    options[i],
                    CommanderEconomyService.GetProductCategory(options[i]),
                    CommanderGameAccess.GetVehicleLabel(options[i]),
                    CommanderEconomyService.FundsLabel(price),
                    CommanderShopDetail.Shortfall(hq, price)));
            }

            products.RevealOnce(service.SelectedProduction);
        }

        wantedHeight = body.y + 26f + products.WantedHeight + 38f + Side;
        GUI.Label(new Rect(body.x, body.y, body.width, 22f), "What the new factory makes, and what the factory costs", CommanderUiTheme.MutedLabel);
        CommanderShopList.Row? clicked = products.Draw(
            new Rect(body.x, body.y + 26f, body.width, body.height - 26f - 38f), service.SelectedProduction, "There is nothing a factory could make.");
        bool back = CommanderUiTheme.Press(new Rect(body.x, body.yMax - 32f, 130f, 32f), "‹ Buildings", CommanderUiTheme.Button);
        for (int i = 0; clicked != null && i < options.Count; i++)
        {
            if (ReferenceEquals(options[i], clicked.Definition))
            {
                service.SelectProduction(i);
                back = true;
                break;
            }
        }

        if (back)
        {
            productsOpen = false;
            products.ReleaseKeyboard();
            buildings.Refresh();
        }
    }

    /// <summary>One line of the list: an income building, factory, dock or lab by its kind, or a building of the game's catalogue.</summary>
    private sealed class Choice
    {
        internal Choice(CommanderBuildKind kind, BuildingDefinition definition, string name, string group)
        {
            Kind = kind;
            Definition = definition;
            Name = name;
            Group = group;
        }

        internal CommanderBuildKind Kind { get; }

        internal BuildingDefinition Definition { get; }

        internal string Name { get; }

        internal string Group { get; }
    }
}
