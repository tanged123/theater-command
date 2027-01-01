using System;
using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// The parts of the overlay that hold the panels together: one side panel at a time, the span left for
/// the selection between that panel and the map, and the strip of keys along the bottom.
/// </summary>
internal sealed partial class CommanderOverlayUi
{
    private const float SelectionWidth = 860f;

    /// <summary>Several types of unit on an ultrawide screen: a fifth card in each row.</summary>
    private const float WideSelectionWidth = 1080f;
    private const float SelectionMinWidth = 680f;
    private const float LeaveButtonWidth = 116f;

    private static GUIStyle? keyStyle;

    private readonly List<SidePanel> sidePanels = new();
    private readonly Action leaveCommander;
    private SidePanel? openSidePanel;
    private Rect footerRect;
    private float footerWidth = 900f;

    /// <summary>The right edge of the open side panel, 0 without one.</summary>
    internal float SidePanelRight
    {
        get
        {
            Rect panel = openSidePanel?.IsOpen() == true ? openSidePanel.Area() : default;
            return panel.width > 0f && panel.center.x < CommanderUiScale.Width * 0.5f ? panel.xMax : 0f;
        }
    }

    /// <summary>The height of the selection panel, 0 while nothing is selected.</summary>
    internal float SelectionHeight => selectionService.SelectedUnits.Count == 0 ? 0f : barDrawn ? barRect.height : selectionBarRect.height;

    /// <summary>Where NOWT draws the selection, empty while it doesn't.</summary>
    internal Rect BarArea => barDrawn ? barRect : default;

    private static GUIStyle KeyStyle => keyStyle ??= new GUIStyle(CommanderUiTheme.Caption) { normal = { textColor = CommanderUiTheme.Ink(Color.white) } };

    /// <summary>The left edge of the small map window on the right, or of nothing: the screen's own edge.</summary>
    private static float MapLeft => CommanderTacticalMapService.Instance is { IsLarge: false } map
        && map.TryGetOpenMapRect(out Rect box)
        && box.center.x > CommanderUiScale.Width * 0.5f
            ? box.x
            : CommanderUiScale.Width;

    private bool BuyVisible => depotUi.Visible || navalPurchaseUi.Visible || airCommandUi.Visible;

    /// <summary>A place for a line of news along the top: between the windows on the left and the map, never across them.</summary>
    internal (float X, float Width) FreeSpan(float wanted, float minimum = 260f)
    {
        float left = Mathf.Max(SidePanelRight, CommanderLoadoutPanel.Panel.Area.xMax, CommanderCargoPanel.Panel.Area.xMax);
        return CommanderPanelLayout.Between(left, MapLeft, wanted, minimum);
    }

    /// <summary>How wide <see cref="DrawKeyHint"/> gets, without the gap to the next one.</summary>
    private static float KeyHintWidth(string key, string action)
    {
        float cap = KeyStyle.CalcSize(new GUIContent(key)).x + 1f;
        return cap + 7f + CommanderUiTheme.Caption.CalcSize(new GUIContent(action)).x + 2f;
    }

    /// <summary>One key hint: the key in white, what it does after it. Returns where the next one starts.</summary>
    private static float DrawKeyHint(float x, Rect strip, string key, string action)
    {
        float keyWidth = KeyStyle.CalcSize(new GUIContent(key)).x + 1f;
        GUI.Label(new Rect(x, strip.y, keyWidth, strip.height), key, KeyStyle);
        x += keyWidth + 7f;
        float textWidth = CommanderUiTheme.Caption.CalcSize(new GUIContent(action)).x + 2f;
        GUI.Label(new Rect(x, strip.y, textWidth, strip.height), action, CommanderUiTheme.Caption);
        return x + textWidth + 22f;
    }

    /// <summary>The key hints along the bottom, read live so a rebound key shows its new name.</summary>
    private IEnumerable<(string Key, string Action)> FooterHints()
    {
        if (economyService.AwaitingPlacement)
        {
            yield return ("LMB", "Place");
            yield return (CommanderKeys.Name(CommanderSettings.RotateBuilding.MainKey), "Turn");
            yield return (CommanderKeys.Name(CommanderSettings.AddModifier.MainKey), "Place several");
            yield return ("RMB", "Cancel");
            yield break;
        }

        yield return ("Drag RMB", "Turn the view");
        yield return ("RMB", "Move or attack");
        yield return ("Hold RMB", "More orders");
        yield return (CommanderKeys.Name(CommanderSettings.StopOrder.MainKey), "Stop");
        if (CommanderCameraFollowService.Instance?.Enabled != true)
        {
            // While following, the sign at the top names the key.
            yield return ("Hold " + CommanderKeys.Name(CommanderSettings.CameraCenterFollow.MainKey), "Follow");
        }

        yield return (CommanderKeys.Name(CommanderSettings.ToggleUi.MainKey), "Hide panels");
    }

    private void RegisterSidePanels()
    {
        sidePanels.Add(new SidePanel(() => economyUi.Visible, economyUi.Close, () => economyUi.Area));
        sidePanels.Add(new SidePanel(() => researchUi.Visible, researchUi.Hide, () => researchUi.Area));
        sidePanels.Add(new SidePanel(() => depotUi.Visible, CloseDepot, () => depotUi.Area));
        sidePanels.Add(new SidePanel(() => navalPurchaseUi.Visible, navalPurchaseUi.Hide, () => navalPurchaseUi.Area));
        sidePanels.Add(new SidePanel(() => airCommandUi.Visible, airCommandUi.Hide, () => airCommandUi.Area));
        sidePanels.Add(new SidePanel(() => forcesUi.Visible, forcesUi.Hide, () => forcesUi.Area));
    }

    /// <summary>The depot's window follows the selection, so closing it lets go of the depot too.</summary>
    private void CloseDepot()
    {
        selectionService.DeselectAll();
        depotUi.Reset();
    }

    /// <summary>The side panels share one place: opening one closes the one that was open.</summary>
    private void KeepOneSidePanel()
    {
        SidePanel? opened = null;
        for (int i = 0; i < sidePanels.Count; i++)
        {
            if (sidePanels[i].IsOpen() && sidePanels[i] != openSidePanel)
            {
                opened = sidePanels[i];
            }
        }

        if (opened != null)
        {
            openSidePanel = opened;
            for (int i = 0; i < sidePanels.Count; i++)
            {
                if (sidePanels[i] != opened && sidePanels[i].IsOpen())
                {
                    sidePanels[i].Close();
                }
            }
        }
        else if (openSidePanel?.IsOpen() == false)
        {
            openSidePanel = null;
        }
    }

    /// <summary>The selection stands between the open side panel and the map, as wide as they leave it.</summary>
    private Rect PlaceSelection(float height)
    {
        float left = SidePanelRight;
        float right = CommanderUiScale.Width;
        if (CommanderTacticalMapService.Instance != null
            && CommanderTacticalMapService.Instance.TryGetOpenMapRect(out Rect map)
            && map.center.x > CommanderUiScale.Width * 0.5f
            && map.yMax > CommanderPanelLayout.Bottom - height)
        {
            right = map.x;
        }

        float minimum = Mathf.Min(SelectionMinWidth, CommanderUiScale.Width - (CommanderPanelLayout.Edge * 2f));
        float wanted = selectionService.SelectedUnits.Count > 1 ? CommanderPanelLayout.Wider(SelectionWidth, WideSelectionWidth) : SelectionWidth;
        (float x, float width) = CommanderPanelLayout.Between(left, right, wanted, minimum);
        return new Rect(x, CommanderPanelLayout.Bottom - height, width, height);
    }

    private void DrawFooter()
    {
        footerRect = new Rect(
            0f,
            CommanderUiScale.Height - CommanderPanelLayout.BottomStripHeight,
            footerWidth,
            CommanderPanelLayout.BottomStripHeight);
        CommanderUiTheme.DrawStrip(footerRect);
        Rect leave = new(CommanderPanelLayout.Edge, footerRect.y, LeaveButtonWidth, footerRect.height);
        if (CommanderUiTheme.Press(
            leave,
            new GUIContent("‹ Back to base", $"Leaves the command view ({CommanderSettings.ToggleCommander})."),
            CommanderUiTheme.OpenTab))
        {
            leaveCommander();
            return;
        }

        if (Event.current.type != EventType.Repaint)
        {
            return;
        }

        float x = leave.xMax + 20f;
        foreach ((string key, string action) in FooterHints())
        {
            if (x + KeyHintWidth(key, action) > CommanderUiScale.Width)
            {
                // A narrow screen shows as many hints as fit whole.
                break;
            }

            x = DrawKeyHint(x, footerRect, key, action);
        }

        // As wide as what is on it: the rest of the bottom edge belongs to the battlefield.
        footerWidth = x;
    }

    /// <summary>A panel that opens down the left side of the screen.</summary>
    private sealed class SidePanel
    {
        internal SidePanel(Func<bool> isOpen, Action close, Func<Rect> area)
        {
            IsOpen = isOpen;
            Close = close;
            Area = area;
        }

        internal Func<bool> IsOpen { get; }

        internal Action Close { get; }

        internal Func<Rect> Area { get; }
    }
}
