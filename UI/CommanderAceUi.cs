using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// The aces of both sides in the top bar, one mark per pilot, and the window a click opens: who is up, who is
/// down and what they fly. While a side has none up, its bar shows how near the next squadron is.
/// </summary>
internal sealed class CommanderAceUi
{
    /// <summary>How much of the top bar the two take where there is room.</summary>
    internal const float BarsWidth = (BarWidth * 2f) + BarGap;

    private const int WindowId = 0x43414345;
    private const float BarWidth = 150f;
    private const float BarGap = 14f;

    /// <summary>Narrower than this a name and its figure run into each other.</summary>
    private const float LeastBarWidth = 118f;
    private const float Width = 330f;
    private const float RowHeight = 28f;
    private const float HeadingHeight = 26f;
    private const float Pad = 12f;
    private const float RefreshSeconds = 0.5f;

    private static GUIStyle? figureStyle;
    private static GUIStyle? stateStyle;
    private static GUIStyle? captionStyle;

    private readonly List<CommanderAceRoster.Squadron> squadrons = new();
    private float nextRead;
    private float? ownShare;
    private float? enemyShare;
    private bool shown;
    private bool open;
    private bool openOwn;
    private Rect windowRect;

    internal bool ContainsScreenPoint(Vector2 screenPoint)
    {
        return open && CommanderWindowScale.Visual(WindowId, windowRect).Contains(CommanderUiScale.ScreenToGui(screenPoint));
    }

    /// <summary>Both bars in the top bar, from <paramref name="x"/> rightward, in the room there is.</summary>
    internal void DrawBars(float x, float room, float height)
    {
        Read();
        float width = (Mathf.Min(room, BarsWidth) - BarGap) * 0.5f;
        if (!shown || width < LeastBarWidth)
        {
            open = false;
            return;
        }

        DrawBar(new Rect(x, 0f, width, height), own: true);
        DrawBar(new Rect(x + width + BarGap, 0f, width, height), own: false);
    }

    /// <summary>The window, under its bar.</summary>
    /// <param name="barsX">Where the bars start.</param>
    /// <param name="room">How much room they have.</param>
    /// <param name="right">Where the map window starts, or the edge of the screen: the window stays left of it.</param>
    internal void Draw(float barsX, float room, float right)
    {
        if (!open)
        {
            return;
        }

        float height = 28f + 8f + Pad;
        bool any = false;
        foreach (CommanderAceRoster.Squadron squadron in squadrons)
        {
            if (squadron.Own == openOwn)
            {
                any = true;
                height += HeadingHeight + (squadron.Aces.Count * RowHeight);
            }
        }

        if (!any)
        {
            height += 44f;
        }

        float under = barsX + (openOwn ? 0f : (Mathf.Min(room, BarsWidth) + BarGap) * 0.5f);
        float x = Mathf.Min(under, right - Width - CommanderPanelLayout.Margin);
        windowRect = new Rect(x, CommanderPanelLayout.Top, Width, height);
        windowRect = CommanderWindowScale.Window(WindowId, windowRect, DrawWindow, openOwn ? "OUR ACES" : "ENEMY ACES");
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

    /// <summary>What the bar says while no squadron of that side is up.</summary>
    private static string Outlook(bool own, float? share)
    {
        string who = own ? "Aces join your side" : "Enemy aces come";
        string whose = own ? "the enemy has" : "your side has";
        return share is not float part ? "No more aces come in this mission."
            : part >= 1f ? $"{(own ? "Aces can join your side" : "Enemy aces can come")} at any moment."
            : $"{who} once {whose} shot down enough: {Mathf.FloorToInt(part * 100f)}% there.";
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
    }

    private void DrawBar(Rect rect, bool own)
    {
        int size = 0;
        int up = 0;
        foreach (CommanderAceRoster.Squadron squadron in squadrons)
        {
            if (squadron.Own == own)
            {
                size += squadron.Size;
                up += squadron.Left;
            }
        }

        if (open && openOwn == own)
        {
            DrawFill(rect, CommanderUiTheme.Accent, 0.12f);
        }

        float? share = own ? ownShare : enemyShare;
        string hint = size == 0 ? Outlook(own, share) : $"{up} of {size} {(own ? "aces on your side" : "enemy aces")} up. Click to see who.";
        if (CommanderUiTheme.Press(rect, new GUIContent(string.Empty, hint), GUIStyle.none))
        {
            open = !open || openOwn != own;
            openOwn = own;
        }

        figureStyle ??= new GUIStyle(CommanderUiTheme.Label) { alignment = TextAnchor.MiddleRight, wordWrap = false };
        captionStyle ??= new GUIStyle(CommanderUiTheme.Caption) { alignment = TextAnchor.MiddleRight };
        Rect inner = new(rect.x + 6f, rect.y, rect.width - 12f, rect.height);
        Rect line = new(inner.x, inner.y, inner.width, inner.height - 7f);
        GUI.Label(line, own ? "OUR ACES" : "ENEMY ACES", CommanderUiTheme.Caption);
        if (size > 0)
        {
            GUI.Label(line, $"{up} / {size}", figureStyle);
        }
        else
        {
            GUI.Label(line, share is float part ? $"{Mathf.FloorToInt(part * 100f)}%" : "NONE", captionStyle);
        }

        DrawMarks(new Rect(inner.x, rect.yMax - 8f, inner.width, 3f), own, size, share ?? 0f);
    }

    /// <summary>One piece of the bar per pilot, lit while up; without a squadron, how near the next one is.</summary>
    private void DrawMarks(Rect track, bool own, int size, float share)
    {
        if (size == 0)
        {
            DrawFill(track, Color.white, 0.18f);
            DrawFill(new Rect(track.x, track.y, Mathf.Round(track.width * share), track.height), ColorOf(own), 0.45f);
            return;
        }

        float step = (track.width + 3f) / size;
        int at = 0;
        foreach (CommanderAceRoster.Squadron squadron in squadrons)
        {
            if (squadron.Own != own)
            {
                continue;
            }

            foreach (CommanderAceRoster.Ace ace in squadron.Aces)
            {
                Rect mark = new(track.x + (at * step), track.y, step - 3f, track.height);
                DrawFill(mark, ace.Up ? ColorOf(own) : Color.white, ace.Up ? 1f : 0.18f);
                at++;
            }
        }
    }

    private void DrawWindow(int id)
    {
        if (CommanderUiTheme.Press(new Rect(windowRect.width - 34f, 3f, 26f, 22f), "X", CommanderUiTheme.ChromeButton))
        {
            open = false;
            return;
        }

        float width = windowRect.width - (Pad * 2f);
        float y = 34f;
        bool any = false;
        foreach (CommanderAceRoster.Squadron squadron in squadrons)
        {
            if (squadron.Own != openOwn)
            {
                continue;
            }

            any = true;
            CommanderUiTheme.FitLineLabel(new Rect(Pad, y, width, HeadingHeight), $"{squadron.Name.ToUpperInvariant()}, {squadron.Left} OF {squadron.Size} UP", CommanderUiTheme.Caption);
            y += HeadingHeight;
            foreach (CommanderAceRoster.Ace ace in squadron.Aces)
            {
                DrawAce(new Rect(Pad, y, width, RowHeight), ace);
                y += RowHeight;
            }
        }

        if (!any)
        {
            GUI.Label(new Rect(Pad, y, width, 44f), Outlook(openOwn, openOwn ? ownShare : enemyShare), CommanderUiTheme.MutedLabel);
        }
    }

    private void DrawAce(Rect rect, CommanderAceRoster.Ace ace)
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
            CommanderUnitGlyph.Draw(new Rect(rect.x, rect.y, 30f, rect.height), aircraft.definition, hostile: !openOwn);
        }

        stateStyle ??= new GUIStyle(CommanderUiTheme.MutedLabel) { alignment = TextAnchor.MiddleRight, wordWrap = false };
        string state = !ace.Up ? "Down" : aircraft != null ? aircraft.definition.unitName : "Not in sight";
        CommanderUiTheme.FitLineLabel(new Rect(rect.x + 36f, rect.y, 120f, rect.height), ace.Name, ace.Up ? CommanderUiTheme.Label : CommanderUiTheme.MutedLabel);
        CommanderUiTheme.FitLineLabel(new Rect(rect.x + 160f, rect.y, rect.width - 164f, rect.height), state, stateStyle);
    }
}
