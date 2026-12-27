using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// Movable window for combat alerts, under the tactical map until the player drags it away. Drawn whether
/// or not RTS mode is active. SHOW takes the RTS camera there; a click on the line itself puts it away.
/// </summary>
internal sealed class CommanderAlertUi
{
    private const int WindowId = 0x434F4D41;
    private const float WindowWidth = 380f;
    private const float TitleHeight = 28f;
    private const float ToastHeight = 30f;
    private const float ShowWidth = 70f;

    /// <summary>Row height per alert, measured in <see cref="Draw"/> and drawn in <see cref="DrawWindow"/>.</summary>
    private readonly List<float> toastHeights = new();

    private readonly CommanderAlertService alertService;
    private readonly CommanderSelectionService selectionService;
    private readonly System.Func<bool> commanderActive;
    private Rect windowRect;
    private bool moved;
    private CommanderAlertService.Alert? pendingDismiss;

    internal CommanderAlertUi(
        CommanderAlertService alertService,
        CommanderSelectionService selectionService,
        System.Func<bool> commanderActive)
    {
        this.alertService = alertService;
        this.selectionService = selectionService;
        this.commanderActive = commanderActive;
        Instance = this;
    }

    internal static CommanderAlertUi? Instance { get; private set; }

    internal bool ContainsScreenPoint(Vector2 screenPoint)
    {
        return CommanderSettings.AlertWindow
            && alertService.Alerts.Count > 0
            && CommanderWindowScale.Visual(WindowId, windowRect).Contains(CommanderUiScale.ScreenToGui(screenPoint));
    }

    internal void ResetPosition()
    {
        moved = false;
    }

    internal void Draw()
    {
        int count = alertService.Alerts.Count;
        if (count == 0 || !CommanderSettings.AlertWindow)
        {
            return;
        }

        CommanderUiTheme.Ensure();
        Vector2 min = new(260f, 80f);
        float width = CommanderWindowScale.Size(WindowId, new Vector2(Mathf.Min(WindowWidth, CommanderUiScale.Width - 24f), 0f), min).x;
        float height = CommanderWindowScale.Size(WindowId, new Vector2(width, TitleHeight + 6f + MeasureToasts(width)), min).y;
        windowRect = moved ? new Rect(windowRect.x, windowRect.y, width, height) : Docked(width, height);
        windowRect = CommanderWindowScale.Clamp(WindowId, windowRect);
        Vector2 before = windowRect.position;
        windowRect = CommanderWindowScale.Window(WindowId, windowRect, DrawWindow, "ALERTS");
        moved |= windowRect.position != before;
    }

    /// <summary>Under the map on the right, or at its place while the map is closed.</summary>
    private static Rect Docked(float width, float height)
    {
        if (CommanderTacticalMapService.Instance != null
            && CommanderTacticalMapService.Instance.TryGetOpenMapRect(out Rect map)
            && map.yMax + CommanderPanelLayout.Margin + height <= CommanderPanelLayout.Bottom)
        {
            return new Rect(map.xMax - width, map.yMax + CommanderPanelLayout.Margin, width, height);
        }

        float right = CommanderUiScale.Width - CommanderPanelLayout.Margin;
        return new Rect(right - width, CommanderPanelLayout.Top, width, height);
    }

    private bool CanShow(CommanderAlertService.Alert alert)
    {
        return alert.Place != null && commanderActive();
    }

    private float TextWidth(CommanderAlertService.Alert alert, float width)
    {
        return width - 12f - (CanShow(alert) ? ShowWidth + 4f : 0f);
    }

    private void Show(CommanderAlertService.Alert alert)
    {
        if (alert.Unit != null && !alert.Unit.disabled)
        {
            selectionService.SelectUnit(alert.Unit, false);
            CommanderCameraFollowService.Instance?.FocusSelection();
        }
        else if (alert.Place is GlobalPosition place)
        {
            CommanderTacticalMapService.Instance?.JumpCameraToPosition(place);
        }
    }

    /// <summary>
    /// A toast is as tall as its own text. A supply or capture message is a sentence, and at a
    /// flat 30 px row the sentence wrapped and lost half of both its lines.
    /// </summary>
    private float MeasureToasts(float width)
    {
        IReadOnlyList<CommanderAlertService.Alert> alerts = alertService.Alerts;
        toastHeights.Clear();
        float total = 0f;
        for (int i = 0; i < alerts.Count; i++)
        {
            float height = CommanderUiTheme.RowHeight(CommanderUiTheme.Toast, TextWidth(alerts[i], width), alerts[i].Text, ToastHeight);
            toastHeights.Add(height);
            total += height + 4f;
        }

        return total;
    }

    private void DrawWindow(int windowId)
    {
        IReadOnlyList<CommanderAlertService.Alert> alerts = alertService.Alerts;
        float y = TitleHeight + 2f;
        for (int i = alerts.Count - 1; i >= 0; i--)
        {
            CommanderAlertService.Alert alert = alerts[i];
            float toastHeight = i < toastHeights.Count ? toastHeights[i] : ToastHeight;
            Rect rect = new(6f, y, windowRect.width - 12f, toastHeight);
            y += toastHeight + 4f;

            Color previous = GUI.contentColor;
            GUI.contentColor = CommanderUiTheme.EventColor(alert.Kind);
            bool clicked = GUI.Button(new Rect(rect.x, rect.y, TextWidth(alert, windowRect.width), rect.height), alert.Text, CommanderUiTheme.Toast);
            GUI.contentColor = previous;
            if (CanShow(alert)
                && CommanderUiTheme.Press(new Rect(rect.xMax - ShowWidth, rect.y, ShowWidth, rect.height), "SHOW ›", CommanderUiTheme.Button))
            {
                Show(alert);
                clicked = true;
            }

            if (clicked)
            {
                pendingDismiss = alert;
                break;
            }
        }

        // Puts these away. The next alert opens the box again; the settings can switch it off for good.
        if (GUI.Button(new Rect(windowRect.width - 34f, 3f, 26f, 22f), "X", CommanderUiTheme.ChromeButton))
        {
            alertService.DismissAll();
        }

        GUI.DragWindow(new Rect(0f, 0f, windowRect.width, TitleHeight));

        if (pendingDismiss != null)
        {
            alertService.DismissAlert(pendingDismiss);
            pendingDismiss = null;
        }
    }
}
