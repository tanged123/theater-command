using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// The parts of the command view that marks of the world must stay off: the map and the panels NOWT draws.
/// They lie under everything this mod draws, so a mark there would be written across them. This mod's own
/// windows need no such care, because they are drawn after the marks.
/// </summary>
internal static class CommanderScreenCover
{
    /// <summary>A mark is hidden a little before its point is under a panel, because its brackets and words reach further.</summary>
    private const float SideReach = 60f;
    private const float UpReach = 20f;

    private static readonly List<Rect> Panels = new();
    private static readonly List<Vector2> Hidden = new();

    /// <summary>Notes where the panels are. Called once before the marks of a frame.</summary>
    internal static void Refresh()
    {
        Panels.Clear();
        if (CommanderTacticalMapService.Instance?.TryGetOpenMapRect(out Rect map) == true)
        {
            Panels.Add(map);
        }

        Add(CommanderOverlayUi.Instance?.BarArea ?? default);
        Add(CommanderLoadoutPanel.Panel.Area);
        Add(CommanderCargoPanel.Panel.Area);
    }

    /// <summary>Outside the command view no panel is in the way.</summary>
    internal static void Clear()
    {
        Panels.Clear();
    }

    /// <summary>Whether a mark at <paramref name="point"/> would be written across a panel.</summary>
    internal static bool Hides(Vector2 point)
    {
        for (int i = 0; i < Panels.Count; i++)
        {
            Rect panel = Panels[i];
            if (point.x > panel.x - SideReach && point.x < panel.xMax + SideReach && point.y > panel.y - UpReach && point.y < panel.yMax + UpReach)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>A line of the world, left out where it runs under a panel.</summary>
    internal static void DrawLine(Vector2 from, Vector2 to, Color color, float thickness = 2f)
    {
        Hidden.Clear();
        for (int i = 0; i < Panels.Count; i++)
        {
            if (TryClip(from, to, Panels[i], out Vector2 span))
            {
                Hidden.Add(span);
            }
        }

        Hidden.Sort(static (a, b) => a.x.CompareTo(b.x));
        float at = 0f;
        for (int i = 0; i < Hidden.Count; i++)
        {
            if (Hidden[i].x > at)
            {
                CommanderUiTheme.DrawLine(Vector2.Lerp(from, to, at), Vector2.Lerp(from, to, Hidden[i].x), color, thickness);
            }

            at = Mathf.Max(at, Hidden[i].y);
        }

        if (at < 1f)
        {
            CommanderUiTheme.DrawLine(Vector2.Lerp(from, to, at), to, color, thickness);
        }
    }

    /// <summary>Tests the clipping, because a slip in it would only show as a line missing somewhere in a match.</summary>
    internal static void SelfCheck()
    {
        Rect panel = new(10f, 10f, 10f, 10f);
        bool through = TryClip(new Vector2(0f, 15f), new Vector2(40f, 15f), panel, out Vector2 span)
            && Mathf.Approximately(span.x, 0.25f)
            && Mathf.Approximately(span.y, 0.5f);
        bool past = !TryClip(new Vector2(0f, 5f), new Vector2(40f, 5f), panel, out _);
        bool within = TryClip(new Vector2(12f, 12f), new Vector2(18f, 18f), panel, out Vector2 all) && all == new Vector2(0f, 1f);
        if (!through || !past || !within)
        {
            CommanderPlugin.Log.LogError("Screen cover: lines are cut wrong at panels.");
        }
    }

    private static void Add(Rect panel)
    {
        if (panel.width > 0f)
        {
            Panels.Add(panel);
        }
    }

    /// <summary>Which part of the line is inside the rectangle, as fractions of its length.</summary>
    private static bool TryClip(Vector2 from, Vector2 to, Rect rect, out Vector2 span)
    {
        float enter = 0f;
        float leave = 1f;
        Vector2 step = to - from;
        bool crosses = ClipAxis(from.x, step.x, rect.x, rect.xMax, ref enter, ref leave)
            && ClipAxis(from.y, step.y, rect.y, rect.yMax, ref enter, ref leave);
        span = new Vector2(enter, leave);
        return crosses;
    }

    private static bool ClipAxis(float from, float step, float low, float high, ref float enter, ref float leave)
    {
        if (Mathf.Abs(step) < 0.0001f)
        {
            return from > low && from < high;
        }

        float a = (low - from) / step;
        float b = (high - from) / step;
        enter = Mathf.Max(enter, Mathf.Min(a, b));
        leave = Mathf.Min(leave, Mathf.Max(a, b));
        return enter < leave;
    }
}
