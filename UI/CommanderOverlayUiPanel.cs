using BepInEx.Configuration;
using UnityEngine;

namespace GroundControlRts;

internal sealed partial class CommanderOverlayUi
{
    private static readonly float[] TimeScaleSteps = { 1f, 2f, 4f };

    /// <summary>
    /// The window keys. Called from the input controller's keyboard pass, so they work wherever the
    /// cursor is, and skipped while Settings is waiting for a key to bind.
    /// </summary>
    internal void HandleWindowHotkeys()
    {
        if (capturing != null || ScreenshotUiHidden)
        {
            return;
        }

        if (CommanderShortcutInput.IsDown(CommanderSettings.OpenOrderOfBattle))
        {
            ToggleOrderOfBattle();
        }

        // Not while paused: a speed key would run a game the player has stopped.
        if (Time.timeScale > 0f && CanSetSpeed)
        {
            KeyboardShortcut[] speedKeys = { CommanderSettings.GameSpeed1, CommanderSettings.GameSpeed2, CommanderSettings.GameSpeed4 };
            for (int i = 0; i < speedKeys.Length; i++)
            {
                if (CommanderShortcutInput.IsDown(speedKeys[i]))
                {
                    TimeScaleManager.Scale = TimeScaleSteps[i];
                }
            }
        }

        if (!CommanderFeatureGate.AdvancedFeaturesEnabled)
        {
            return;
        }

        if (CommanderShortcutInput.IsDown(CommanderSettings.ToggleTacticalMap) && ShowTacticalMapUi)
        {
            CommanderTacticalMapService.Instance?.Toggle();
        }

        if (CommanderShortcutInput.IsDown(CommanderSettings.OpenBuild))
        {
            ToggleBuild();
        }

        // R is also the rotate key: while a building is being sited, it turns the blueprint.
        if (CommanderShortcutInput.IsDown(CommanderSettings.OpenResearch) && !economyService.AwaitingPlacement)
        {
            ToggleResearch();
        }

        if (CommanderShortcutInput.IsDown(CommanderSettings.OpenGroundUnits))
        {
            ToggleBuy();
        }
    }

    /// <summary>
    /// Enter presses the open window's buy button. One press buys one thing: the shop under the
    /// cursor if there is one, else AIR COMMAND, the naval dock and the depot in that order.
    /// </summary>
    internal void HandleBuyKey()
    {
        if (capturing != null
            || ScreenshotUiHidden
            || CommanderShortcutInput.ModTextFieldOpen
            || !CommanderFeatureGate.AdvancedFeaturesEnabled
            || !(Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)))
        {
            return;
        }

        Vector2 mouse = Input.mousePosition;
        if (navalPurchaseUi.ContainsScreenPoint(mouse))
        {
            navalPurchaseUi.PressBuy();
        }
        else if (depotUi.ContainsScreenPoint(mouse))
        {
            depotUi.PressBuy();
        }
        else if (!airCommandUi.PressBuy() && !navalPurchaseUi.PressBuy())
        {
            depotUi.PressBuy();
        }
    }

    /// <summary>Forces, with only the units that wait for an order or for ammunition.</summary>
    internal void ShowForces(bool lowOnAmmo)
    {
        forcesUi.ShowWaiting(lowOnAmmo);
    }

    /// <summary>The Research window on the page that holds <paramref name="tech"/>.</summary>
    internal void ShowResearch(CommanderTech tech)
    {
        if (!researchUi.Visible)
        {
            ToggleResearch();
        }

        researchUi.Show(tech);
    }

    /// <summary>The window for news that has no place on the map.</summary>
    internal void ShowFor(CommanderAlertBook.Opens opens)
    {
        if (opens == CommanderAlertBook.Opens.Research && !researchUi.Visible)
        {
            ToggleResearch();
        }
        else if (opens == CommanderAlertBook.Opens.Supplies)
        {
            forcesUi.ShowBases();
        }
    }

    private void ToggleBuild()
    {
        if (CommanderDraftService.IsDraftMission)
        {
            CommanderNotice.Fail("A draft match has no money and no building.");
            return;
        }

        economyUi.Toggle();
    }

    private void ToggleResearch()
    {
        if (!CommanderEconomyService.ResearchEnabled || CommanderDraftService.IsDraftMission)
        {
            CommanderNotice.Fail(CommanderDraftService.IsDraftMission ? "A draft match has no research." : "Research is off in this match.");
            return;
        }

        researchUi.Toggle();
    }

    private void ToggleOrderOfBattle()
    {
        forcesUi.Toggle();
    }

    /// <summary>BUY shuts what is open, or comes back to the tab it was left on.</summary>
    private void ToggleBuy()
    {
        if (depotUi.Visible)
        {
            CloseDepot();
        }
        else if (airCommandUi.Visible)
        {
            airCommandUi.Hide();
        }
        else if (navalPurchaseUi.Visible)
        {
            navalPurchaseUi.Hide();
        }
        else
        {
            OpenBuy(CommanderDraftService.IsDraftMission ? CommanderBuyTabs.Kind.Air : CommanderBuyTabs.Last);
        }
    }

    private void OpenBuy(CommanderBuyTabs.Kind kind)
    {
        // The side panels share one place, so opening this one shuts the last (KeepOneSidePanel).
        switch (kind)
        {
            case CommanderBuyTabs.Kind.Air:
                if (!airCommandUi.Visible)
                {
                    ToggleAirCommand();
                }

                break;
            case CommanderBuyTabs.Kind.Sea:
                if (!navalPurchaseUi.Visible)
                {
                    navalPurchaseUi.Toggle();
                }

                break;
            default:
                if (!depotUi.Visible)
                {
                    spawnService.SelectNearestDepot();
                }

                break;
        }
    }

    private void ToggleAirCommand()
    {
        if (airCommandUi.Visible)
        {
            airCommandUi.Hide();
            return;
        }

        supplyHeliUi.Hide();
        economyUi.Hide();
        depotUi.Reset();
        airCommandService.PreferAirbaseOf(selectionService.SelectedUnits);
        airCommandUi.Show();
    }
}
