using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// The alerts panel, under the map on the right until the player drags it away. News comes in full and shrinks
/// after a while: the important lines stay as one line each with a bar at the side, the rest is a number in the title
/// bar until the mouse is on the panel. How many units wait for an
/// order or for ammunition stands in the title bar. A click goes where the news is and puts it away. While the player only
/// flies, it shows the important news alone.
/// </summary>
internal sealed class CommanderAlertUi
{
    private const int WindowId = 0x434F4D41;
    private const int MostLines = 5;

    /// <summary>News is new for this long. After that only the important lines stay, each on one line.</summary>
    private const float FreshSeconds = 20f;

    private const float TitleHeight = 28f;
    private const float MajorHeight = 42f;
    private const float RowHeight = 24f;
    private const float BarWidth = 3f;
    private const float CloseWidth = 22f;
    private const float CountSeconds = 3f;

    private readonly CommanderAlertService alertService;
    private readonly System.Func<bool> commanderActive;
    private readonly List<CommanderAlertBook.Entry> lines = new();
    private readonly List<CommanderAlertBook.Entry> all = new();
    private readonly HashSet<CommanderAlertBook.Entry> tall = new();
    private Rect windowRect;
    private bool moved;
    private bool opened;
    private int hidden;
    private string small = string.Empty;
    private int idle;
    private int lowAmmo;
    private float nextCountAt;

    internal CommanderAlertUi(CommanderAlertService alertService, System.Func<bool> commanderActive)
    {
        this.alertService = alertService;
        this.commanderActive = commanderActive;
        Instance = this;
    }

    internal static CommanderAlertUi? Instance { get; private set; }

    /// <summary>The mouse is on the panel: nothing may move or go away under it.</summary>
    internal bool IsHeld { get; private set; }

    private bool Shown => CommanderSettings.AlertWindow && (lines.Count > 0 || hidden > 0 || IsAnyWaiting || small.Length > 0);

    private bool IsAnyWaiting => idle > 0 || lowAmmo > 0;

    internal static Color ToneColor(CommanderAlertBook.Tone tone)
    {
        return tone switch
        {
            CommanderAlertBook.Tone.Bad => CommanderUiTheme.Danger,
            CommanderAlertBook.Tone.Good => CommanderUiTheme.Done,
            CommanderAlertBook.Tone.Ask => CommanderUiTheme.Accent,
            _ => Color.white,
        };
    }

    internal bool ContainsScreenPoint(Vector2 screenPoint)
    {
        return Shown && CommanderWindowScale.Visual(WindowId, windowRect).Contains(CommanderUiScale.ScreenToGui(screenPoint));
    }

    internal void ResetPosition()
    {
        moved = false;
    }

    internal void Draw()
    {
        // Between the passes of one frame the lines must not change.
        if (Event.current.type == EventType.Layout)
        {
            Refresh();
        }

        if (!Shown)
        {
            IsHeld = false;
            return;
        }

        CommanderUiTheme.Ensure();
        float height = TitleHeight + 6f + (small.Length > 0 ? RowHeight : 0f);
        for (int i = 0; i < lines.Count; i++)
        {
            height += HeightOf(lines[i]);
        }

        float width = CommanderWindowScale.Size(WindowId, new Vector2(Mathf.Min(CommanderPanelLayout.RightColumnWidth, CommanderUiScale.Width - 24f), 0f), new Vector2(260f, 30f)).x;
        windowRect = moved ? new Rect(windowRect.x, windowRect.y, width, height) : Docked(width, height);
        windowRect = CommanderWindowScale.Clamp(WindowId, windowRect);
        if (CommanderCargoPanel.Panel.Area.Overlaps(windowRect) || CommanderLoadoutPanel.Panel.Area.Overlaps(windowRect))
        {
            // This window would lie over NOWT's panel, which is drawn under it.
            IsHeld = false;
            return;
        }

        Vector2 before = windowRect.position;
        windowRect = CommanderWindowScale.Window(WindowId, windowRect, DrawWindow, hidden > 0 ? $"ALERTS +{hidden.ToString(CultureInfo.InvariantCulture)}" : "ALERTS");
        moved |= windowRect.position != before;
        IsHeld = ContainsScreenPoint(Input.mousePosition);
    }

    /// <summary>Under the map on the right, or at its place while the map is closed or takes the middle.</summary>
    private static Rect Docked(float width, float height)
    {
        CommanderTacticalMapService? tactical = CommanderTacticalMapService.Instance;
        if (tactical != null
            && !tactical.IsLarge
            && tactical.TryGetOpenMapRect(out Rect map)
            && map.yMax + CommanderPanelLayout.Margin + height <= CommanderPanelLayout.Bottom)
        {
            return new Rect(map.xMax - width, map.yMax + CommanderPanelLayout.Margin, width, height);
        }

        float right = CommanderUiScale.Width - CommanderPanelLayout.Margin;
        return new Rect(right - width, CommanderPanelLayout.Top, width, height);
    }

    private static Color Faded(Color color, float alpha)
    {
        color.a = alpha;
        return CommanderUiTheme.Ink(color);
    }

    private static float WidthOf(string text)
    {
        return CommanderUiTheme.Label.CalcSize(new GUIContent(text)).x;
    }

    /// <summary>A line of text in one colour, cut with dots where the room ends.</summary>
    private static void Write(Rect rect, string text, Color color)
    {
        Color previous = GUI.contentColor;
        GUI.contentColor = color;
        CommanderUiTheme.ClipLineLabel(rect, text, CommanderUiTheme.Label);
        GUI.contentColor = previous;
    }

    private static void DrawMajor(Rect row, CommanderAlertBook.Entry entry)
    {
        Color tone = ToneColor(entry.Tone);
        CommanderUiTheme.DrawFlat(new Rect(row.x, row.y + 3f, BarWidth, row.height - 6f), tone);
        float x = row.x + BarWidth + 9f;
        float width = row.xMax - x;
        bool two = entry.Words.Length > 0;
        Write(new Rect(x, row.y + (two ? 1f : 10f), width - CloseWidth, 22f), entry.Title, CommanderUiTheme.Ink(Color.white));
        if (two)
        {
            Write(new Rect(x, row.y + 20f, width - CloseWidth, 22f), entry.Words, CommanderUiTheme.Ink(tone));
        }
    }

    private static void DrawNormal(Rect row, CommanderAlertBook.Entry entry)
    {
        if (entry.Rank == CommanderAlertBook.Rank.Major)
        {
            CommanderUiTheme.DrawFlat(new Rect(row.x, row.y + 3f, BarWidth, row.height - 6f), ToneColor(entry.Tone));
        }

        float x = row.x + BarWidth + 9f;
        float room = row.xMax - CloseWidth - x;
        float title = Mathf.Min(room, WidthOf(entry.Title) + 2f);
        Color tone = entry.Tone == CommanderAlertBook.Tone.Plain ? Color.white : ToneColor(entry.Tone);
        Write(new Rect(x, row.y, title, row.height), entry.Title, Faded(tone, 0.9f));
        if (entry.Words.Length > 0 && room - title > 40f)
        {
            Write(new Rect(x + title + 8f, row.y, room - title - 8f, row.height), entry.Words, CommanderUiTheme.Ink(CommanderUiTheme.BodyColor));
        }
    }

    /// <summary>To the unit while it is there and in sight, else to the place the news came from.</summary>
    private static bool TryGoTo(CommanderAlertBook.Entry entry)
    {
        if (entry.Unit != null && CommanderCameraFollowService.Instance?.GoTo(entry.Unit) == true)
        {
            CommanderTacticalMapService.Instance?.CenterOn(entry.Unit.GlobalPosition());
            CommanderTacticalMapService.Instance?.Shrink();
            return true;
        }

        if (entry.Place is GlobalPosition place)
        {
            GoToPlace(entry.Title, place, ToneColor(entry.Tone));
            return true;
        }

        return false;
    }

    /// <summary>The camera and both maps go to the spot, and brackets show for a while where it is.</summary>
    private static void GoToPlace(string words, GlobalPosition place, Color color)
    {
        CommanderCameraFollowService.Instance?.StopFollowing();
        CommanderTacticalMapService? map = CommanderTacticalMapService.Instance;
        map?.JumpCameraToPosition(place);
        map?.CenterOn(place);
        map?.Shrink();
        CommanderAlertPing.Show(words, place, color);
    }

    private void Refresh()
    {
        bool active = commanderActive();
        if (!IsHeld)
        {
            opened = false;
            Collect(active);
        }
        else if (!opened)
        {
            // The mouse asks for the rest. It goes under what is there, so that no line moves away from the mouse.
            opened = true;
            lines.AddRange(all.Where(entry => !lines.Contains(entry)));
            hidden = 0;
            small = active ? alertService.Book.SmallLosses() : string.Empty;
        }

        if (!active)
        {
            idle = 0;
            lowAmmo = 0;
        }
        else if (CommanderScheduler.IsDueRealtime(ref nextCountAt, CountSeconds))
        {
            CommanderForcesUi.CountOwn(out idle, out lowAmmo);
        }
    }

    /// <summary>What is new and what is important; the rest is only counted until the mouse is on the panel.</summary>
    private void Collect(bool active)
    {
        float now = Time.unscaledTime;
        alertService.Book.Show(all, MostLines, majorOnly: !active);
        lines.Clear();
        tall.Clear();
        foreach (CommanderAlertBook.Entry entry in all)
        {
            bool fresh = now - entry.FirstAt < FreshSeconds;
            bool major = entry.Rank == CommanderAlertBook.Rank.Major;
            if (fresh || major)
            {
                lines.Add(entry);
            }

            if (fresh && major)
            {
                tall.Add(entry);
            }
        }

        hidden = all.Count - lines.Count;
        small = string.Empty;
    }

    private float HeightOf(CommanderAlertBook.Entry entry)
    {
        return tall.Contains(entry) ? MajorHeight : RowHeight;
    }

    private void Open(CommanderAlertBook.Entry entry)
    {
        if (commanderActive())
        {
            if (!TryGoTo(entry))
            {
                CommanderOverlayUi.Instance?.ShowFor(entry.Opens);
            }
        }

        Remove(entry);
    }

    private void Remove(CommanderAlertBook.Entry entry)
    {
        alertService.Book.Dismiss(entry, Time.unscaledTime);
        lines.Remove(entry);
    }

    private void DrawWindow(int windowId)
    {
        float y = TitleHeight + 2f;
        for (int i = 0; i < lines.Count; i++)
        {
            CommanderAlertBook.Entry entry = lines[i];
            Rect row = new(6f, y, windowRect.width - 12f, HeightOf(entry));
            y += row.height;
            CommanderUiTheme.DrawListRow(row, picked: false, row.Contains(Event.current.mousePosition));
            if (tall.Contains(entry))
            {
                DrawMajor(row, entry);
            }
            else
            {
                DrawNormal(row, entry);
            }

            if (row.Contains(Event.current.mousePosition)
                && GUI.Button(new Rect(row.xMax - CloseWidth, row.y + 1f, CloseWidth, 22f), new GUIContent("X", "Puts this away."), CommanderUiTheme.ChromeButton))
            {
                Remove(entry);
                return;
            }

            if (GUI.Button(row, new GUIContent(string.Empty, entry.Leads && commanderActive() ? "Click to go there." : string.Empty), GUIStyle.none))
            {
                Open(entry);
                return;
            }
        }

        if (small.Length > 0)
        {
            Rect row = new(6f, y, windowRect.width - 12f, RowHeight);
            CommanderUiTheme.DrawListRow(row, picked: false, row.Contains(Event.current.mousePosition));
            Write(new Rect(row.x + BarWidth + 9f, y, windowRect.width - 30f, RowHeight), small, Faded(CommanderUiTheme.BodyColor, 0.8f));
            if (GUI.Button(row, new GUIContent(string.Empty, commanderActive() ? "Click to go to the last one." : string.Empty), GUIStyle.none)
                && commanderActive()
                && alertService.Book.TryGetSmallLossPlace(out GlobalPosition place))
            {
                GoToPlace("Lost here", place, CommanderUiTheme.Danger);
            }

            y += RowHeight;
        }

        DrawWaiting(windowRect.width - 38f);

        // The next alert opens the panel again; the settings can switch it off for good.
        if (GUI.Button(new Rect(windowRect.width - 34f, 3f, 26f, 22f), new GUIContent("X", "Puts all of these away."), CommanderUiTheme.ChromeButton))
        {
            alertService.Book.Clear(Time.unscaledTime);
            lines.Clear();
            all.Clear();
            hidden = 0;
            small = string.Empty;
        }

        CommanderUiTheme.DrawTooltip(new Rect(0f, 0f, windowRect.width, windowRect.height));
        GUI.DragWindow(new Rect(0f, 0f, windowRect.width, TitleHeight));
    }

    /// <summary>How many units wait, as small buttons in the title bar that end at <paramref name="right"/>.</summary>
    private void DrawWaiting(float right)
    {
        const float lowWidth = 92f;
        const float idleWidth = 60f;
        if (lowAmmo > 0)
        {
            right -= lowWidth;
            if (CommanderUiTheme.FitWordButton(new Rect(right, 3f, lowWidth, 22f), new GUIContent($"{lowAmmo.ToString(CultureInfo.InvariantCulture)} LOW AMMO", "Units with less than 30% of their ammunition. Click for the list."), CommanderUiTheme.Button))
            {
                CommanderOverlayUi.Instance?.ShowForces(lowOnAmmo: true);
            }

            right -= 4f;
        }

        if (idle > 0
            && CommanderUiTheme.FitWordButton(new Rect(right - idleWidth, 3f, idleWidth, 22f), new GUIContent($"{idle.ToString(CultureInfo.InvariantCulture)} IDLE", "Units that wait for an order. Click for the list."), CommanderUiTheme.Button))
        {
            CommanderOverlayUi.Instance?.ShowForces(lowOnAmmo: false);
        }
    }
}
