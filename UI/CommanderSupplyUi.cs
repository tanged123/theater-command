using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// The three supplies in the top bar, each a figure over a thin bar, and the window a click on one opens:
/// what gives that supply, what uses it, and two buttons that raise it.
/// </summary>
internal sealed class CommanderSupplyUi
{
    /// <summary>How much of the top bar the three take.</summary>
    private const int WindowId = 0x43535550;
    private const float BarWidth = 132f;
    private const float BarGap = 14f;
    private const float Width = 360f;
    private const float RowHeight = 27f;
    private const float HeadingHeight = 28f;
    private const float Pad = CommanderUiTheme.Inside;

    /// <summary>From this share on a bar turns yellow; at the limit it is red.</summary>
    private const float NearlyFull = 0.85f;
    private const float RefreshSeconds = 0.25f;

    private static readonly CommanderSupply.Kind[] WithoutInfantry = { CommanderSupply.Kind.Ground, CommanderSupply.Kind.Air, CommanderSupply.Kind.Sea };
    private static readonly CommanderSupply.Kind[] WithInfantry = { CommanderSupply.Kind.Ground, CommanderSupply.Kind.Air, CommanderSupply.Kind.Sea, CommanderSupply.Kind.Infantry };

    // The bars are always on screen, and counting goes through every unit of the side.
    private static readonly int[] UsedNow = new int[CommanderSupply.KindCount];
    private static readonly int[] LimitNow = new int[CommanderSupply.KindCount];
    private static float nextRead;

    private static GUIStyle? figureStyle;
    private static GUIStyle? rightStyle;
    private static GUIStyle? captionStyle;

    private CommanderSupply.Kind open;
    private Rect windowRect;

    /// <summary>How much of the top bar the figures take.</summary>
    internal static float BarsWidth => (Kinds.Length * (BarWidth + BarGap)) - BarGap;

    /// <summary>False where nothing is limited: missions without the RTS rules, and drafts, which buy nothing.</summary>
    internal static bool Shown
    {
        get
        {
            ReadFigures();
            return LimitNow[(int)CommanderSupply.Kind.Ground] > 0;
        }
    }

    internal bool Visible => open != CommanderSupply.Kind.None;

    private static CommanderSupply.Kind[] Kinds => CommanderInfantry.Exists ? WithInfantry : WithoutInfantry;

    internal void Hide()
    {
        open = CommanderSupply.Kind.None;
    }

    internal bool ContainsScreenPoint(Vector2 screenPoint)
    {
        return Visible && CommanderWindowScale.Visual(WindowId, windowRect).Contains(CommanderUiScale.ScreenToGui(screenPoint));
    }

    /// <summary>The figures in the top bar, from <paramref name="x"/> rightward.</summary>
    internal void DrawBars(float x, float height)
    {
        figureStyle ??= new GUIStyle(CommanderUiTheme.Label) { alignment = TextAnchor.MiddleRight, wordWrap = false };
        foreach (CommanderSupply.Kind kind in Kinds)
        {
            int used = UsedNow[(int)kind];
            int limit = LimitNow[(int)kind];
            Rect rect = new(x, 0f, BarWidth, height);
            if (open == kind)
            {
                DrawFill(rect, Color.white, 0.1f);
            }

            string name = NameOf(kind);
            string hint = $"{name} supply: {used} of {limit} in use. Click to see what gives it and what uses it.";
            if (CommanderUiTheme.Press(rect, new GUIContent(string.Empty, hint), GUIStyle.none))
            {
                open = open == kind ? CommanderSupply.Kind.None : kind;
            }

            Rect inner = new(rect.x + 6f, rect.y, rect.width - 12f, rect.height);
            GUI.Label(new Rect(inner.x, inner.y, inner.width, inner.height - 8f), name, CommanderUiTheme.Caption);
            GUI.Label(new Rect(inner.x, inner.y, inner.width, inner.height - 8f), $"{used} / {limit}", figureStyle);
            Rect track = new(inner.x, rect.yMax - 11f, inner.width, 3f);
            DrawFill(track, Color.white, 0.18f);
            DrawFill(new Rect(track.x, track.y, Mathf.Round(track.width * Mathf.Clamp01(used / Mathf.Max(1f, limit))), track.height), ColorOf(used, limit), 1f);
            x += BarWidth + BarGap;
        }
    }

    /// <summary>The window, under its bar but never over the panel at the left (<paramref name="left"/> is that one's right edge).</summary>
    internal void Draw(float barsX, float left)
    {
        if (!Visible)
        {
            return;
        }

        FactionHQ? hq = CommanderGameAccess.GetLocalHq();
        if (!Shown || hq == null)
        {
            Hide();
            return;
        }

        int rows = CommanderSupply.Sources(hq, open).Count + Mathf.Max(1, CommanderSupply.Uses(hq, open).Count);
        float height = CommanderUiTheme.TitleHeight + (HeadingHeight * 2f) + 6f + (rows * RowHeight) + 10f + CommanderShopDetail.BuyRowHeight + Pad;
        float under = barsX + (((int)open - 1) * (BarWidth + BarGap));
        float x = Mathf.Min(Mathf.Max(under, left + CommanderPanelLayout.Margin), CommanderUiScale.Width - Width - CommanderPanelLayout.Edge);
        windowRect = new Rect(x, CommanderPanelLayout.Top, Width, height);
        windowRect = CommanderWindowScale.Window(WindowId, windowRect, DrawWindow, $"{NameOf(open)} supply");
    }

    private static void ReadFigures()
    {
        if (!CommanderScheduler.IsDueRealtime(ref nextRead, RefreshSeconds))
        {
            return;
        }

        FactionHQ? hq = CommanderDraftService.IsDraftMission ? null : CommanderGameAccess.GetLocalHq();
        foreach (CommanderSupply.Kind kind in Kinds)
        {
            LimitNow[(int)kind] = CommanderSupply.Limit(hq, kind);
            UsedNow[(int)kind] = hq != null && LimitNow[(int)kind] > 0 ? CommanderSupply.Used(hq, kind) : 0;
        }
    }

    private static string NameOf(CommanderSupply.Kind kind)
    {
        return kind switch
        {
            CommanderSupply.Kind.Ground => "Ground",
            CommanderSupply.Kind.Air => "Air",
            CommanderSupply.Kind.Infantry => "Infantry",
            _ => "Sea",
        };
    }

    private static Color ColorOf(int used, int limit)
    {
        return used >= limit ? CommanderUiTheme.Danger : used >= limit * NearlyFull ? CommanderUiTheme.Accent : CommanderUiTheme.Done;
    }

    private static void DrawFill(Rect rect, Color color, float alpha)
    {
        Color previous = GUI.color;
        GUI.color = new Color(color.r, color.g, color.b, alpha);
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = previous;
    }

    private static float DrawList(float y, float width, string heading, IReadOnlyList<CommanderSupply.Entry> entries, string sign)
    {
        rightStyle ??= new GUIStyle(CommanderUiTheme.Label) { alignment = TextAnchor.MiddleRight, wordWrap = false };
        GUI.Label(new Rect(Pad, y, width, HeadingHeight), heading, CommanderUiTheme.Caption);
        y += HeadingHeight;
        for (int i = 0; i < entries.Count; i++)
        {
            CommanderSupply.Entry entry = entries[i];
            string label = entry.Label == "Headquarters" ? entry.Label : $"{entry.Label}: {entry.Count}";
            CommanderUiTheme.FitLineLabel(new Rect(Pad, y, width - 60f, RowHeight), label, CommanderUiTheme.MutedLabel);
            GUI.Label(new Rect(Pad, y, width, RowHeight), sign + entry.Supply.ToString(CultureInfo.InvariantCulture), rightStyle);
            y += RowHeight;
        }

        if (entries.Count == 0)
        {
            GUI.Label(new Rect(Pad, y, width, RowHeight), "Nothing yet.", CommanderUiTheme.MutedLabel);
            y += RowHeight;
        }

        return y;
    }

    private void DrawWindow(int id)
    {
        FactionHQ? hq = CommanderGameAccess.GetLocalHq();
        if (CommanderUiTheme.CloseButton(windowRect.width) || hq == null || !Visible)
        {
            Hide();
            return;
        }

        int used = CommanderSupply.Used(hq, open);
        int limit = CommanderSupply.Limit(hq, open);
        float width = windowRect.width - (Pad * 2f);
        captionStyle ??= new GUIStyle(CommanderUiTheme.Caption) { alignment = TextAnchor.MiddleRight };
        string state = used > limit ? $"{used} used, {used - limit} over" : $"{used} used, {limit - used} free";
        string hint = string.Empty;
        if (CommanderSupply.IsGrowing(hq, open))
        {
            state = $"{used} of {limit}, +{CommanderSettings.GroundSupplyPerMinute} a minute";
            hint = $"Your buildings give {CommanderSupply.Given(hq, open)}. The rest is on its way.";
        }
        else if (used > limit)
        {
            hint = "What is over the limit costs up to twice its upkeep.";
        }
        else if (CommanderSupply.IsAtMost(hq, open))
        {
            hint = $"{limit} is the most for one side, from Settings (Performance).";
        }

        GUI.Label(new Rect(Pad, 11f, width - 34f, 24f), new GUIContent(state, hint), captionStyle);

        float y = DrawList(CommanderUiTheme.TitleHeight, width, "What gives it", CommanderSupply.Sources(hq, open), "+") + 6f;
        y = DrawList(y, width, "What uses it", CommanderSupply.Uses(hq, open), string.Empty) + 10f;
        DrawButtons(new Rect(Pad, y, width, CommanderShopDetail.BuyRowHeight), hq);
        CommanderUiTheme.KeepTooltip();
    }

    private void DrawButtons(Rect rect, FactionHQ hq)
    {
        CommanderSupplyRaise.Offer? level = CommanderSupplyRaise.Upgrade(open);
        CommanderSupplyRaise.Offer? built = CommanderSupplyRaise.NewBuilding(open);
        float half = level != null && built != null ? (rect.width - 8f) * 0.5f : rect.width;
        if (level != null)
        {
            CommanderSupplyRaise.DrawOffer(new Rect(rect.x, rect.y, half, rect.height), hq, level, $"Level up +{level.Gives}", CommanderUiTheme.Button);
        }

        if (built != null)
        {
            CommanderSupplyRaise.DrawOffer(new Rect(rect.xMax - half, rect.y, half, rect.height), hq, built, $"Build new +{built.Gives}", CommanderUiTheme.PrimaryButton);
        }
    }
}
