using System;
using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

internal sealed partial class CommanderOverlayUi
{
    /// <summary>When MORE's SCRAP button stops being armed. Arm-then-confirm, because
    /// this one takes the whole selection.</summary>
    private float deleteArmedUntil;

    /// <summary>
    /// Time left on the factory's current production run. <c>Factory.GetNextProduction(true)</c> is
    /// the game's own answer, off the same <c>lastProductionTime</c> SyncVar the production
    /// SlowUpdate writes, so this stays right on a client as well as on the host.
    /// </summary>
    private static string FormatCountdown(Factory factory)
    {
        if (factory.ProductionInterval <= 0f)
        {
            return "--:--";
        }

        // Factory.ProduceWarhead never writes lastProductionTime (ProduceUnit does), so after an
        // enrichment plant's first warhead the countdown goes negative and read as a stuck 00:00.
        // The SlowUpdate still fires every interval, so wrapping onto the interval is the true time left.
        return FormatDuration(Mathf.Repeat(factory.GetNextProduction(true), factory.ProductionInterval));
    }

    private static string FormatDuration(float seconds)
    {
        int total = Mathf.Max(Mathf.RoundToInt(seconds), 0);
        return $"{total / 60}:{total % 60:00}";
    }

    private static float DrawUpgradeButton(
        float x,
        float width,
        float y,
        int level,
        float cost,
        float funds,
        bool friendly,
        bool oldEnabled,
        Action upgrade,
        int maxLevel = CommanderEconomyService.MaxLevel)
    {
        if (level >= maxLevel)
        {
            GUI.Label(new Rect(x, y, width, 36f), "Fully upgraded", CommanderUiTheme.MutedLabel);
            return y + 42f;
        }

        GUI.enabled = oldEnabled && friendly && funds >= cost;
        if (CommanderUiTheme.Press(new Rect(x, y, width, 36f), $"Upgrade {CommanderEconomyService.FundsLabel(cost)}", CommanderUiTheme.PrimaryButton))
        {
            upgrade();
        }

        GUI.enabled = oldEnabled;
        return y + 42f;
    }

    private void DrawRadarWindow(int windowId)
    {
        if (!TryGetUnitSystemsTarget(out Unit focusedUnit))
        {
            return;
        }

        CommanderUiTheme.DrawHelpButton(radarWindowRect.width, ref radarHelpVisible);
        float y = CommanderUiTheme.TitleHeight;
        if (radarHelpVisible)
        {
            string help = samSiteService.IsConstructionCore(focusedUnit)
                ? "Build defenses from stored supply. Logistics routes from nearby airbases are planned once from terrain and faction influence, then reused. Show Route displays the selected cached route. Automatic deliveries prefer safer viable routes."
                : CommanderRadarService.IsRadarGuidedLauncher(focusedUnit)
                ? "A radar-guided launcher is aimed by a fire-control truck within 300 m, and that truck needs a radar within 300 m of itself - any radar vehicle or radar station on the base counts. Without both it tracks nothing and never fires."
                : CommanderMobileEmplacementService.IsMoveableTrailer(focusedUnit) || CommanderMobileEmplacementService.IsTowingHauler(focusedUnit)
                    ? "Hitch to hauler sends the nearest idle HLT/MSV Tractor or Flatbed within 300 m to hitch this trailer. Once hitched, move the hauler with normal orders; Drop trailer sets the trailer down where it is."
                : CommanderRepairService.IsRepairUnit(focusedUnit)
                    ? "Basegame repair targeting weighs damage, structure value and distance. Nearest repair instead targets the closest damaged friendly repairable structure on each Basegame repair scan. After build: Stay keeps a builder where its build finished instead of driving back to its post."
                : focusedUnit is Ship
                    ? "Request a paid Basegame UH-90K naval-supply run for this ship. Purchased airframes are refunded after a successful return. Enemy ships cannot request supply."
                : string.Empty;
            y += 6f + CommanderUiTheme.DrawHelpOverlay(
                new Rect(10f, y, radarWindowRect.width - 20f, 108f),
                help);
        }

        bool friendly = CommanderGameAccess.IsFriendlyUnit(focusedUnit, CommanderGameAccess.GetLocalHq());
        if (!friendly)
        {
            GUI.Label(new Rect(12f, y, radarWindowRect.width - 24f, 24f), "Enemy unit, controls unavailable", CommanderUiTheme.MutedLabel);
            y += 30f;
        }

        // A radar-guided launcher with nothing aiming it never fires and says nothing about why.
        if (CommanderRadarService.IsRadarGuidedLauncher(focusedUnit))
        {
            string shortfall = CommanderRadarService.GetLauncherLinkShortfall(focusedUnit);
            GUI.Label(
                new Rect(12f, y, radarWindowRect.width - 24f, 26f),
                shortfall.Length == 0 ? "Fire control linked" : $"Will not fire: {shortfall}",
                shortfall.Length == 0 ? CommanderUiTheme.Figure : CommanderUiTheme.WarningLabel);
            y += 30f;
        }

        bool oldEnabled = GUI.enabled;
        if (samSiteService.IsConstructionCore(focusedUnit))
        {
            y = DrawSamSiteLogistics(focusedUnit, friendly, oldEnabled, y);
        }

        if (CommanderRepairService.IsRepairUnit(focusedUnit))
        {
            GUI.enabled = oldEnabled && friendly;
            bool nearest = repairService.UsesNearestTarget(focusedUnit);
            bool off = repairService.IsRepairOff(focusedUnit);
            if (CommanderUiTheme.Press(
                new Rect(12f, y, radarWindowRect.width - 24f, 36f),
                off ? "Repair: off" : nearest ? "Repair: nearest" : "Repair: priority",
                nearest || off ? CommanderUiTheme.SelectedButton : CommanderUiTheme.Button))
            {
                repairService.CycleRepairMode(focusedUnit, SelectionWith(focusedUnit));
            }

            y += 40f;
            bool stay = repairService.StaysAfterBuild(focusedUnit);
            if (CommanderUiTheme.Press(
                new Rect(12f, y, radarWindowRect.width - 24f, 36f),
                stay ? "After build: stay" : "After build: return",
                stay ? CommanderUiTheme.SelectedButton : CommanderUiTheme.Button))
            {
                repairService.ToggleStayAfterBuild(focusedUnit, SelectionWith(focusedUnit));
            }

            GUI.enabled = oldEnabled;
            y += 40f;
            GUI.Label(new Rect(12f, y, radarWindowRect.width - 24f, 38f), repairService.StatusText, CommanderUiTheme.MutedLabel);
            y += 42f;
        }

        if (focusedUnit is Ship ship)
        {
            GUI.enabled = oldEnabled && friendly;
            if (CommanderUiTheme.Press(
                new Rect(12f, y, radarWindowRect.width - 24f, 36f),
                supplyHeliService.GetNavalSupplyButtonLabel(),
                CommanderUiTheme.PrimaryButton))
            {
                supplyHeliService.RequestNavalSupply(ship);
            }

            GUI.enabled = oldEnabled;
            y += 40f;
            GUI.Label(new Rect(12f, y, radarWindowRect.width - 24f, 38f), supplyHeliService.StatusText, CommanderUiTheme.MutedLabel);
            y += 42f;
        }
        else if (CommanderMobileEmplacementService.IsMoveableTrailer(focusedUnit) || CommanderMobileEmplacementService.IsTowingHauler(focusedUnit))
        {
            Rect hitchButtonRect = new(12f, y, radarWindowRect.width - 24f, 36f);
            bool inJob = mobileEmplacementService.IsInTowJob(focusedUnit, out bool towing);
            if (towing)
            {
                GUI.enabled = oldEnabled && friendly;
                if (CommanderUiTheme.Press(hitchButtonRect, "Drop trailer", CommanderUiTheme.PrimaryButton))
                {
                    mobileEmplacementService.DropTrailer(focusedUnit);
                }
            }
            else
            {
                GUI.enabled = oldEnabled && friendly && !inJob && mobileEmplacementService.HasAvailableHauler(focusedUnit);
                if (CommanderUiTheme.Press(
                    hitchButtonRect,
                    new GUIContent(inJob ? "Hitching..." : "Hitch to hauler", "Idle Tractor or Flatbed required within 300 m."),
                    CommanderUiTheme.PrimaryButton))
                {
                    mobileEmplacementService.BeginHitch();
                }
            }

            GUI.enabled = oldEnabled;
            y += 42f;
            GUI.Label(new Rect(12f, y, radarWindowRect.width - 24f, 42f), mobileEmplacementService.StatusText, CommanderUiTheme.MutedLabel);
            y += 46f;
        }

        // Laid out top down, so y is what the content needed; TickActive sizes the window to it.
        radarContentHeight = y + 8f;
        CommanderUiTheme.DrawTooltip(new Rect(0f, 0f, radarWindowRect.width, radarWindowRect.height));
        GUI.DragWindow(new Rect(0f, 0f, radarWindowRect.width - 44f, CommanderUiTheme.TitleHeight));
    }

    /// <summary>Per-unit toggles apply to every selected unit, not just the focused one.</summary>
    private IEnumerable<Unit> SelectionWith(Unit focused)
    {
        yield return focused;
        foreach (Unit unit in selectionService.SelectedUnits)
        {
            if (unit != null && !ReferenceEquals(unit, focused))
            {
                yield return unit;
            }
        }
    }

    private float DrawSamSiteLogistics(
        Unit focusedUnit,
        bool friendly,
        bool oldEnabled,
        float y)
    {
        if (!ReferenceEquals(siteUiTarget, focusedUnit))
        {
            siteUiTarget = focusedUnit;
            siteAirbaseDropdownOpen = false;
            siteThresholdDropdownOpen = false;
        }

        float contentWidth = radarWindowRect.width - 24f;
        string supplyLabel = $"{samSiteService.GetConstructionSiteSupply(focusedUnit)}"
            + $", queue {samSiteService.GetConstructionQueueCount(focusedUnit)}";
        GUI.Label(
            new Rect(12f, y, contentWidth, 26f),
            supplyLabel,
            CommanderUiTheme.Header);
        y += 34f;

        float buttonWidth = (contentWidth - 8f) / 3f;
        GUI.enabled = oldEnabled
            && friendly
            && samSiteService.CanQueueConstruction(
                focusedUnit,
                CommanderSamSiteService.SiteBuildType.SamBattery);
        if (CommanderUiTheme.Press(
            new Rect(12f, y, buttonWidth, 36f),
            "SAM 40K",
            CommanderUiTheme.PrimaryButton))
        {
            samSiteService.QueueConstruction(
                focusedUnit,
                CommanderSamSiteService.SiteBuildType.SamBattery);
        }

        GUI.enabled = oldEnabled
            && friendly
            && samSiteService.CanQueueConstruction(
                focusedUnit,
                CommanderSamSiteService.SiteBuildType.Irm);
        if (CommanderUiTheme.Press(
            new Rect(16f + buttonWidth, y, buttonWidth, 36f),
            "IR 2K",
            CommanderUiTheme.Button))
        {
            samSiteService.QueueConstruction(
                focusedUnit,
                CommanderSamSiteService.SiteBuildType.Irm);
        }

        GUI.enabled = oldEnabled
            && friendly
            && samSiteService.CanQueueConstruction(
                focusedUnit,
                CommanderSamSiteService.SiteBuildType.Gun23mm);
        if (CommanderUiTheme.Press(
            new Rect(20f + (buttonWidth * 2f), y, buttonWidth, 36f),
            "23MM 2K",
            CommanderUiTheme.Button))
        {
            samSiteService.QueueConstruction(
                focusedUnit,
                CommanderSamSiteService.SiteBuildType.Gun23mm);
        }

        GUI.enabled = oldEnabled;
        y += 48f;

        IReadOnlyList<CommanderSupplyHeliService.SamSiteAirbaseOption> airbases =
            samSiteService.GetConstructionSiteAirbases(focusedUnit);
        Airbase? selectedAirbase = samSiteService.GetConstructionSiteAirbase(focusedUnit);
        CommanderSupplyHeliService.SamSiteAirbaseOption? selectedOption = null;
        for (int i = 0; i < airbases.Count; i++)
        {
            if (ReferenceEquals(airbases[i].Airbase, selectedAirbase))
            {
                selectedOption = airbases[i];
                break;
            }
        }

        GUI.Label(new Rect(12f, y, contentWidth, 22f), "Logistics airbase", CommanderUiTheme.MutedLabel);
        y += 22f;
        string selectedLabel = selectedOption != null
            ? $"{selectedOption.Label}  ({selectedOption.Distance / 1000f:0.0} km)"
            : "No compatible airbase";
        if (CommanderUiTheme.Press(
            new Rect(12f, y, contentWidth, 34f),
            selectedLabel,
            siteAirbaseDropdownOpen ? CommanderUiTheme.SelectedButton : CommanderUiTheme.Button))
        {
            siteAirbaseDropdownOpen = !siteAirbaseDropdownOpen;
            siteThresholdDropdownOpen = false;
        }

        y += 38f;

        if (siteAirbaseDropdownOpen)
        {
            for (int i = 0; i < airbases.Count; i++)
            {
                CommanderSupplyHeliService.SamSiteAirbaseOption option = airbases[i];
                string capability = option.SupportsSupply && option.SupportsJacknife
                    ? "Supply + Jacknife"
                    : option.SupportsSupply ? "Supply" : "Jacknife";
                string safety = option.Safe ? "Safe" : "Forward";
                if (CommanderUiTheme.Press(
                    new Rect(12f, y, contentWidth, 30f),
                    $"{option.Label}  |  {option.Distance / 1000f:0.0} km  |  {capability}  |  {safety} {option.Risk:P0}",
                    ReferenceEquals(option.Airbase, selectedAirbase) ? CommanderUiTheme.SelectedButton : CommanderUiTheme.Button))
                {
                    samSiteService.SelectConstructionSiteAirbase(focusedUnit, i);
                    siteAirbaseDropdownOpen = false;
                }

                y += 32f;
            }
        }

        float halfWidth = (contentWidth - 6f) * 0.5f;
        bool automaticSupply = samSiteService.GetAutomaticSupplyEnabled(focusedUnit);
        GUI.enabled = oldEnabled && friendly;
        if (CommanderUiTheme.Press(
            new Rect(12f, y, halfWidth, 34f),
            automaticSupply ? "Auto supply: on" : "Auto supply: off",
            automaticSupply ? CommanderUiTheme.SelectedButton : CommanderUiTheme.Button))
        {
            samSiteService.ToggleAutomaticSupply(focusedUnit);
        }

        float threshold = samSiteService.GetAutomaticSupplyThreshold(focusedUnit);
        if (CommanderUiTheme.Press(
            new Rect(18f + halfWidth, y, halfWidth, 34f),
            $"Below {threshold:0}",
            siteThresholdDropdownOpen ? CommanderUiTheme.SelectedButton : CommanderUiTheme.Button))
        {
            siteThresholdDropdownOpen = !siteThresholdDropdownOpen;
            siteAirbaseDropdownOpen = false;
        }

        GUI.enabled = oldEnabled;
        y += 38f;

        bool customRoute = samSiteService.GetConstructionCustomRouteEnabled(focusedUnit);
        bool routeVisible = samSiteService.IsConstructionSupplyRouteVisible(focusedUnit);
        GUI.enabled = oldEnabled && friendly;
        if (CommanderUiTheme.Press(
            new Rect(12f, y, halfWidth, 32f),
            customRoute ? "Custom route: on" : "Custom route: off",
            customRoute ? CommanderUiTheme.SelectedButton : CommanderUiTheme.Button))
        {
            samSiteService.ToggleConstructionCustomRoute(focusedUnit);
        }

        GUI.enabled = oldEnabled
            && friendly
            && customRoute
            && samSiteService.CanShowConstructionSupplyRoute(focusedUnit);
        if (CommanderUiTheme.Press(
            new Rect(18f + halfWidth, y, halfWidth, 32f),
            routeVisible ? "Hide supply route" : "Show supply route",
            routeVisible ? CommanderUiTheme.SelectedButton : CommanderUiTheme.Button))
        {
            samSiteService.ToggleConstructionSupplyRoute(focusedUnit);
        }

        GUI.enabled = oldEnabled;
        y += 36f;

        if (siteThresholdDropdownOpen)
        {
            float optionWidth = contentWidth / CommanderSamSiteService.SupplyThresholdOptions.Length;
            for (int i = 0; i < CommanderSamSiteService.SupplyThresholdOptions.Length; i++)
            {
                float option = CommanderSamSiteService.SupplyThresholdOptions[i];
                if (CommanderUiTheme.Press(
                    new Rect(12f + (optionWidth * i), y, optionWidth - 2f, 30f),
                    option >= 1000f ? $"{option / 1000f:0}K" : $"{option:0}",
                    Mathf.Approximately(option, threshold) ? CommanderUiTheme.SelectedButton : CommanderUiTheme.Button))
                {
                    samSiteService.SetAutomaticSupplyThreshold(focusedUnit, option);
                    siteThresholdDropdownOpen = false;
                }
            }

            y += 34f;
        }

        GUI.enabled = oldEnabled
            && friendly
            && samSiteService.CanRequestConstructionSupply(focusedUnit);
        if (CommanderUiTheme.Press(
            new Rect(12f, y, contentWidth, 36f),
            "Request supply",
            CommanderUiTheme.PrimaryButton))
        {
            samSiteService.RequestConstructionSupply(focusedUnit);
        }

        GUI.enabled = oldEnabled;
        y += 46f;

        int incomingJacknifes = samSiteService.GetIncomingConstructionJacknifes(focusedUnit);
        string incomingLabel = incomingJacknifes > 0 ? $" +{incomingJacknifes} inbound" : string.Empty;
        GUI.Label(
            new Rect(12f, y, halfWidth, 34f),
            $"Jacknife {samSiteService.GetConstructionSiteJacknifes(focusedUnit)}/2{incomingLabel}",
            CommanderUiTheme.Header);
        GUI.enabled = oldEnabled
            && friendly
            && samSiteService.CanRequestConstructionJacknife(focusedUnit);
        if (CommanderUiTheme.Press(
            new Rect(18f + halfWidth, y, halfWidth, 34f),
            "Request Jacknife",
            CommanderUiTheme.Button))
        {
            samSiteService.RequestConstructionJacknife(focusedUnit);
        }

        GUI.enabled = oldEnabled;
        y += 44f;

        GUI.Label(
            new Rect(12f, y, contentWidth, 42f),
            samSiteService.GetConstructionJacknifeStatus(focusedUnit),
            CommanderUiTheme.Label);
        y += 44f;

        GUI.Label(
            new Rect(12f, y, contentWidth, 70f),
            samSiteService.GetConstructionSiteStatus(focusedUnit),
            CommanderUiTheme.MutedLabel);
        return y + 74f;
    }

    /// <summary>Radar is switched from the selection bar, so a radar alone no longer opens this window.</summary>
    private bool TryGetUnitSystemsTarget(out Unit unit)
    {
        unit = selectionService.FocusedSelection!;
        if (unit == null || unit.disabled)
        {
            return false;
        }

        return unit is Ship
            || CommanderRadarService.IsRadarGuidedLauncher(unit)
            || CommanderRepairService.IsRepairUnit(unit)
            || CommanderMobileEmplacementService.IsMoveableTrailer(unit)
            || CommanderMobileEmplacementService.IsTowingHauler(unit)
            || samSiteService.IsConstructionCore(unit);
    }
}
