using System;
using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// The list of orders that opens beside the cursor while the order button is held. The button can be
/// released over a line, or released beside the list and the line clicked; a click elsewhere closes it.
/// </summary>
/// <remarks>
/// The clicks are read in <see cref="Tick"/> and not by IMGUI, because the button that opened the list is
/// still down then. The list is a window only so that it swallows the mouse over whatever lies under it.
/// </remarks>
internal sealed class CommanderOrderMenu
{
    private const int WindowId = 0x434F4F4D;
    private const float HeaderHeight = 32f;
    private const float RowHeight = 32f;
    private const float Padding = 12f;
    private const float MinWidth = 240f;
    private const float MaxWidth = 440f;

    /// <summary>Beside the cursor, not under it, so that letting go without moving picks nothing.</summary>
    private const float CursorGap = 14f;

    private readonly List<Line> lines = new();
    private Rect rect;
    private string title = string.Empty;
    private int hovered = -1;
    private bool focusPending;

    internal bool IsOpen { get; private set; }

    /// <summary>Opens at a screen point with the lines given; the first one is what a short click would have done.</summary>
    internal void Open(Vector2 screenPoint, string heading, IReadOnlyList<Line> choices)
    {
        lines.Clear();
        lines.AddRange(choices);
        title = heading;
        hovered = -1;
        IsOpen = lines.Count > 0;
        focusPending = true;
        Vector2 cursor = CommanderUiScale.ScreenToGui(screenPoint);
        rect = new Rect(cursor.x + CursorGap, cursor.y + CursorGap, MinWidth, HeaderHeight + (lines.Count * RowHeight) + 6f);
    }

    internal void Close()
    {
        IsOpen = false;
        hovered = -1;
        lines.Clear();
    }

    /// <summary>Follows the mouse. <paramref name="released"/> is the order button let go after opening the list with it.</summary>
    internal void Tick(Vector2 screenPoint, bool released, bool clicked)
    {
        if (!IsOpen)
        {
            return;
        }

        Vector2 cursor = CommanderUiScale.ScreenToGui(screenPoint);
        hovered = LineAt(cursor);
        if (hovered >= 0 && (released || clicked))
        {
            Action order = lines[hovered].Order;
            Close();
            order();
        }
        else if (clicked && !rect.Contains(cursor))
        {
            Close();
        }
    }

    internal bool ContainsScreenPoint(Vector2 screenPoint)
    {
        return IsOpen && rect.Contains(CommanderUiScale.ScreenToGui(screenPoint));
    }

    internal void Draw()
    {
        if (!IsOpen)
        {
            return;
        }

        CommanderUiTheme.Ensure();
        rect.width = MeasureWidth();
        rect.x = Mathf.Clamp(rect.x, 4f, Mathf.Max(4f, CommanderUiScale.Width - rect.width - 4f));
        rect.y = Mathf.Clamp(rect.y, 4f, Mathf.Max(4f, CommanderUiScale.Height - rect.height - 4f));
        GUI.Window(WindowId, rect, DrawWindow, string.Empty, CommanderUiTheme.CutPanel);
        if (focusPending)
        {
            GUI.BringWindowToFront(WindowId);
            focusPending = false;
        }
    }

    private int LineAt(Vector2 cursor)
    {
        if (cursor.x < rect.x || cursor.x > rect.xMax || cursor.y < rect.y + HeaderHeight)
        {
            return -1;
        }

        int line = (int)((cursor.y - rect.y - HeaderHeight) / RowHeight);
        return line < lines.Count ? line : -1;
    }

    private float MeasureWidth()
    {
        float width = CommanderUiTheme.Header.CalcSize(new GUIContent(title)).x + (Padding * 2f);
        for (int i = 0; i < lines.Count; i++)
        {
            float line = CommanderUiTheme.Figure.CalcSize(new GUIContent(lines[i].Label)).x
                + CommanderUiTheme.MutedLabel.CalcSize(new GUIContent(Note(i))).x
                + (Padding * 2f) + 24f;
            width = Mathf.Max(width, line);
        }

        return Mathf.Ceil(Mathf.Clamp(width, MinWidth, MaxWidth));
    }

    private string Note(int index)
    {
        return lines[index].Note.Length > 0 ? lines[index].Note : index == 0 ? "short click" : string.Empty;
    }

    private void DrawWindow(int windowId)
    {
        CommanderUiTheme.FitLineLabel(new Rect(Padding, 2f, rect.width - (Padding * 2f), HeaderHeight - 4f), title, CommanderUiTheme.Header);
        CommanderUiTheme.DrawQuietLine(new Rect(0f, HeaderHeight - 1f, rect.width, 1f));
        for (int i = 0; i < lines.Count; i++)
        {
            Rect row = new(1f, HeaderHeight + (i * RowHeight), rect.width - 2f, RowHeight);
            CommanderUiTheme.DrawListRow(row, picked: false, hovered: i == hovered);
            float noteWidth = CommanderUiTheme.MutedLabel.CalcSize(new GUIContent(Note(i))).x + 4f;
            float textWidth = row.width - (Padding * 2f) - noteWidth;
            GUI.contentColor = i == 0 ? CommanderUiTheme.Ink(CommanderUiTheme.Accent) : Color.white;
            CommanderUiTheme.FitLineLabel(
                new Rect(Padding, row.y, textWidth, row.height),
                lines[i].Label,
                CommanderUiTheme.Figure);
            GUI.contentColor = Color.white;
            GUI.Label(new Rect(row.xMax - Padding - noteWidth, row.y, noteWidth, row.height), Note(i), CommanderUiTheme.MutedLabel);
        }
    }

    /// <summary>One order: what it says, a short remark at its right end, and what it does.</summary>
    internal readonly struct Line
    {
        internal Line(string label, Action order, string note = "")
        {
            Label = label;
            Order = order;
            Note = note;
        }

        internal string Label { get; }

        internal Action Order { get; }

        internal string Note { get; }
    }
}
