using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// The aces of both sides: one small mark in the top bar, how many are up on ours and on theirs over a thin line,
/// and the window a click opens with who is up, who is down and what they fly. While no side has any, the line
/// shows how near the next squadron is.
/// </summary>
internal sealed class CommanderAceUi
{
    /// <summary>How much of the top bar the mark takes.</summary>
    internal const float MarkWidth = 92f;

    private const int WindowId = 0x43414345;
    private const float Width = 360f;
    private const float RowHeight = 32f;
    private const float HeadingHeight = 30f;
    private const float Pad = CommanderUiTheme.Inside;
    private const float OutlookHeight = 50f;
    private const float SelectWidth = 58f;
    private const float CallHeight = 34f;
    private const float CallWidth = 130f;
    private const float CallGap = 8f;
    private const float RefreshSeconds = 0.5f;

    private static GUIStyle? figureStyle;
    private static GUIStyle? stateStyle;

    private readonly List<CommanderAceRoster.Squadron> squadrons = new();
    private float nextRead;
    private float rowHeight = RowHeight;
    private string? openOwn;
    private string? openEnemy;
    private float? ownShare;
    private float? enemyShare;
    private bool canCall;
    private bool called;
    private bool shown;
    private bool open;
    private Rect windowRect;

    internal bool ContainsScreenPoint(Vector2 screenPoint)
    {
        return open && CommanderWindowScale.Visual(WindowId, windowRect).Contains(CommanderUiScale.ScreenToGui(screenPoint));
    }

    /// <summary>The mark in the top bar at <paramref name="x"/> in the row that starts at <paramref name="y"/>, left out where <paramref name="room"/> is too small for it.</summary>
    internal void DrawMark(float x, float y, float room, float height)
    {
        Read();
        if (!shown || room < MarkWidth)
        {
            open = false;
            return;
        }

        Rect rect = new(x, y, MarkWidth, height);
        (int ownUp, int ownSize) = Count(own: true);
        (int enemyUp, int enemySize) = Count(own: false);
        if (open)
        {
            DrawFill(rect, Color.white, 0.1f);
        }

        string hint = $"{Describe(own: true, ownUp, ownSize)} {Describe(own: false, enemyUp, enemySize)}";
        if (CommanderUiTheme.Press(rect, new GUIContent(string.Empty, hint), GUIStyle.none))
        {
            open = !open;
        }

        Rect inner = new(rect.x + 6f, rect.y, rect.width - 12f, rect.height);
        Rect line = new(inner.x, inner.y, inner.width, inner.height - 8f);
        GUI.Label(line, "Aces", CommanderUiTheme.Caption);
        if (ownSize + enemySize > 0)
        {
            figureStyle ??= new GUIStyle(CommanderUiTheme.Label) { alignment = TextAnchor.MiddleRight, wordWrap = false };
            DrawFigure(new Rect(line.x, line.y, line.width - 22f, line.height), ownUp, own: true);
            DrawFigure(line, enemyUp, own: false);
        }

        float half = (inner.width - 4f) * 0.5f;
        DrawLine(new Rect(inner.x, rect.yMax - 11f, half, 2f), own: true, ownUp, ownSize);
        DrawLine(new Rect(inner.xMax - half, rect.yMax - 11f, half, 2f), own: false, enemyUp, enemySize);
    }

    /// <summary>The window, under its mark.</summary>
    /// <param name="markX">Where the mark starts.</param>
    /// <param name="right">Where the map window starts, or the edge of the screen: the window stays left of it.</param>
    internal void Draw(float markX, float right)
    {
        if (!open)
        {
            return;
        }

        // Two full squadrons of sixteen would run off the screen, so their rows move closer together.
        rowHeight = RowHeight;
        float most = CommanderUiScale.Height - CommanderPanelLayout.Top - 44f;
        float height = CommanderUiTheme.TitleHeight + HeightOf(own: true) + 6f + HeightOf(own: false) + Pad;
        int rows = squadrons.Sum(squadron => IsOpen(squadron) ? squadron.Aces.Count : 0);
        if (height > most && rows > 0)
        {
            rowHeight -= (height - most) / rows;
            height = most;
        }

        float x = Mathf.Min(markX, right - Width - CommanderPanelLayout.Margin);
        windowRect = new Rect(x, CommanderPanelLayout.Top, Width, height);
        windowRect = CommanderWindowScale.Window(WindowId, windowRect, DrawWindow, "Aces");
    }

    private static Color ColorOf(bool own)
    {
        return own ? CommanderUiTheme.Done : CommanderUiTheme.Danger;
    }

    private static void DrawFill(Rect rect, Color color, float alpha)
    {
        Color previous = GUI.color;
        GUI.color = new Color(color.r, color.g, color.b, alpha);
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = previous;
    }

    private static void DrawFigure(Rect rect, int up, bool own)
    {
        Color previous = GUI.contentColor;
        GUI.contentColor = CommanderUiTheme.Ink(ColorOf(own));
        GUI.Label(rect, up.ToString(CultureInfo.InvariantCulture), figureStyle!);
        GUI.contentColor = previous;
    }

    /// <summary>What is said while no squadron of that side is up.</summary>
    private string Outlook(bool own, float? share)
    {
        if (own && called)
        {
            return "Your aces are called. They come once the enemy has aircraft in the air.";
        }

        if (own && canCall)
        {
            return "Your aces are ready. Calling them empties the bar.";
        }

        string who = own ? "Aces join your side" : "Enemy aces come";
        string whose = own ? "the enemy has" : "your side has";
        return share is not float part ? "No aces come in this mission."
            : part >= 1f ? $"{(own ? "Aces can join your side" : "Enemy aces can come")} at any moment."
            : $"{who} once {whose} shot down enough: {Mathf.FloorToInt(part * 100f)}% there.";
    }

    private static void DrawAce(Rect rect, CommanderAceRoster.Ace ace, bool own)
    {
        // The list is read twice a second, so an aircraft may be gone by now.
        Aircraft? aircraft = ace.Aircraft != null && !ace.Aircraft.disabled ? ace.Aircraft : null;
        if (aircraft != null && GUI.Button(rect, GUIContent.none, GUIStyle.none))
        {
            CommanderCameraFollowService.Instance?.GoTo(aircraft);
            CommanderTacticalMapService.Instance?.Shrink();
        }

        if (Event.current.type != EventType.Repaint)
        {
            return;
        }

        CommanderUiTheme.DrawListRow(rect, picked: false, aircraft != null && rect.Contains(Event.current.mousePosition));
        if (aircraft != null)
        {
            CommanderUnitGlyph.Draw(new Rect(rect.x, rect.y, 30f, rect.height), aircraft.definition, hostile: !own);
        }

        stateStyle ??= new GUIStyle(CommanderUiTheme.MutedLabel) { alignment = TextAnchor.MiddleRight, wordWrap = false };
        string state = !ace.Up ? "Down" : aircraft != null ? aircraft.definition.unitName : "Not in sight";
        CommanderUiTheme.FitLineLabel(new Rect(rect.x + 36f, rect.y, 120f, rect.height), ace.Name, ace.Up ? CommanderUiTheme.Label : CommanderUiTheme.MutedLabel);
        CommanderUiTheme.FitLineLabel(new Rect(rect.x + 160f, rect.y, rect.width - 164f, rect.height), state, stateStyle);
    }

    private void Read()
    {
        if (!CommanderScheduler.IsDueRealtime(ref nextRead, RefreshSeconds))
        {
            return;
        }

        FactionHQ? hq = CommanderGameAccess.GetLocalHq();
        shown = hq != null && CommanderFeatureGate.AdvancedFeaturesEnabled && CommanderAces.IsLinked;
        squadrons.Clear();
        if (!shown)
        {
            return;
        }

        CommanderAceRoster.Read(hq!, squadrons);
        enemyShare = CommanderAces.ThreatShare(hq!);
        ownShare = CommanderAces.OpponentOf(hq!) is FactionHQ enemy ? CommanderAces.ThreatShare(enemy) : null;
        canCall = CommanderAces.CanCall(hq!);
        called = CommanderAces.IsCalled(hq!);
    }

    /// <summary>A side's only squadron always shows its pilots. Of several, one at a time does, the one last clicked.</summary>
    private bool IsOpen(CommanderAceRoster.Squadron squadron)
    {
        return !IsFoldable(squadron.Own) || squadron.Name == (squadron.Own ? openOwn : openEnemy);
    }

    private bool IsFoldable(bool own)
    {
        return squadrons.Count(squadron => squadron.Own == own) > 1;
    }

    /// <summary>The squadron over its pilots, with a button that selects those the player's side sees.</summary>
    private void DrawHeading(Rect rect, CommanderAceRoster.Squadron squadron)
    {
        float right = 0f;
        if (squadron.Seen.Count > 0)
        {
            right = SelectWidth + 8f;
            Rect button = new(rect.xMax - SelectWidth, rect.y + 2f, SelectWidth, rect.height - 4f);
            if (CommanderUiTheme.Press(button, new GUIContent("Select", "Selects all of them in sight."), CommanderUiTheme.ChromeButton))
            {
                CommanderSelectionService.Instance?.SelectUnits(squadron.Seen.Where(static unit => unit != null && !unit.disabled).ToList(), CommanderShortcutInput.IsPressed(CommanderSettings.AddModifier));
            }
        }

        Rect line = new(rect.x, rect.y, rect.width - right, rect.height);
        if (IsFoldable(squadron.Own))
        {
            bool unfolded = IsOpen(squadron);
            if (GUI.Button(line, GUIContent.none, GUIStyle.none))
            {
                string? next = unfolded ? null : squadron.Name;
                (openOwn, openEnemy) = squadron.Own ? (next, openEnemy) : (openOwn, next);
            }

            CommanderUiTheme.DrawFoldMark(new Rect(line.x + 10f, line.y, 10f, line.height), unfolded);
        }
        else
        {
            GUI.DrawTexture(new Rect(line.x + 7f, line.center.y - 8f, 16f, 16f), CommanderAceMark.Picture);
        }

        string side = squadron.Own ? "Ours" : "Theirs";
        CommanderUiTheme.FitLineLabel(new Rect(line.x + 36f, line.y, line.width - 36f, line.height), $"{side}: {squadron.Name}, {squadron.Left}/{squadron.Size}", CommanderUiTheme.Caption);
    }

    private (int Up, int Size) Count(bool own)
    {
        int up = 0;
        int size = 0;
        foreach (CommanderAceRoster.Squadron squadron in squadrons)
        {
            if (squadron.Own == own)
            {
                up += squadron.Left;
                size += squadron.Size;
            }
        }

        return (up, size);
    }

    private string Describe(bool own, int up, int size)
    {
        return size == 0 ? Outlook(own, own ? ownShare : enemyShare) : $"{(own ? "Our aces" : "Enemy aces")}: {up} of {size} up.";
    }

    /// <summary>How much of a side's aces is left; without any, fainter, how near the next squadron is. Ours lights up
    /// once they can be called.</summary>
    private void DrawLine(Rect track, bool own, int up, int size)
    {
        float share = size > 0 ? up / (float)size : (own ? ownShare : enemyShare) ?? 0f;
        DrawFill(track, Color.white, 0.14f);
        bool bright = size > 0 || (own && canCall);
        DrawFill(new Rect(track.x, track.y, Mathf.Round(track.width * share), track.height), ColorOf(own), bright ? 0.9f : 0.4f);
    }

    private float HeightOf(bool own)
    {
        float height = 0f;
        foreach (CommanderAceRoster.Squadron squadron in squadrons)
        {
            if (squadron.Own == own)
            {
                height += HeadingHeight + (IsOpen(squadron) ? squadron.Aces.Count * rowHeight : 0f);
            }
        }

        return (height > 0f ? height : HeadingHeight + OutlookHeight) + (own && canCall ? CallHeight + (CallGap * 2f) : 0f);
    }

    private void DrawWindow(int id)
    {
        if (CommanderUiTheme.CloseButton(windowRect.width))
        {
            open = false;
            return;
        }

        float y = DrawSide(CommanderUiTheme.TitleHeight, own: true) + 6f;
        DrawSide(y, own: false);
    }

    private float DrawSide(float y, bool own)
    {
        float width = windowRect.width - (Pad * 2f);
        bool any = false;
        foreach (CommanderAceRoster.Squadron squadron in squadrons)
        {
            if (squadron.Own != own)
            {
                continue;
            }

            any = true;
            DrawHeading(new Rect(Pad, y, width, HeadingHeight), squadron);
            y += HeadingHeight;
            if (!IsOpen(squadron))
            {
                continue;
            }

            foreach (CommanderAceRoster.Ace ace in squadron.Aces)
            {
                DrawAce(new Rect(Pad, y, width, rowHeight), ace, own);
                y += rowHeight;
            }
        }

        if (!any)
        {
            GUI.Label(new Rect(Pad, y, width, HeadingHeight), own ? "Ours" : "Theirs", CommanderUiTheme.Caption);
            GUI.Label(new Rect(Pad, y + HeadingHeight, width, OutlookHeight), Outlook(own, own ? ownShare : enemyShare), CommanderUiTheme.MutedLabel);
            y += HeadingHeight + OutlookHeight;
        }

        if (own && canCall)
        {
            y += CallGap;
            if (CommanderUiTheme.Press(new Rect(Pad, y, CallWidth, CallHeight), new GUIContent("Call aces", "A squadron joins your side as soon as the enemy has an aircraft in the air."), CommanderUiTheme.PrimaryButton)
                && CommanderGameAccess.GetLocalHq() is FactionHQ hq)
            {
                CommanderAces.Call(hq);
                nextRead = 0f;
            }

            y += CallHeight + CallGap;
        }

        return y;
    }
}
