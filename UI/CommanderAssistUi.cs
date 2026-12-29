using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// The assist's place in the top bar: one switch, and beside it a small window with a switch for each area, how much of
/// the treasury stays the player's, and a way to hand units back.
/// </summary>
internal sealed class CommanderAssistUi
{
    /// <summary>How much of the top bar the switch and its opener take.</summary>
    internal const float BarWidth = SwitchWidth + OpenerWidth + 6f;

    private const int WindowId = 0x434F4153;
    private const float SwitchWidth = 88f;
    private const float OpenerWidth = 24f;
    private const float Width = 400f;
    private const float RowHeight = 32f;
    private const float Pad = CommanderUiTheme.Inside;

    private static readonly int[] KeptPercents = { 0, 25, 50, 75 };

    private Rect windowRect;
    private float right;

    internal static CommanderAssist.Area[] Areas { get; } =
    {
        CommanderAssist.Area.Buying,
        CommanderAssist.Area.Supplies,
        CommanderAssist.Area.Building,
        CommanderAssist.Area.Research,
        CommanderAssist.Area.Ground,
        CommanderAssist.Area.Air,
        CommanderAssist.Area.Sea,
    };

    internal bool Visible { get; private set; }

    internal void Hide()
    {
        Visible = false;
    }

    internal bool ContainsScreenPoint(Vector2 screenPoint)
    {
        return Visible && CommanderWindowScale.Visual(WindowId, windowRect).Contains(CommanderUiScale.ScreenToGui(screenPoint));
    }

    /// <summary>The switch in the top bar, and the opener for its window.</summary>
    internal void DrawBar(float x, float y, float height)
    {
        bool on = CommanderAssist.On;
        if (CommanderUiTheme.Press(
            new Rect(x, y, SwitchWidth, height),
            new GUIContent(on ? "Assist on" : "Assist off", on ? "Your AI commander does what you leave to it. Click to stop it." : "Click to let your AI commander do what you don't do yourself."),
            on ? CommanderUiTheme.OpenTab : CommanderUiTheme.Tab))
        {
            CommanderAssist.On = !on;
        }

        Rect opener = new(x + SwitchWidth + 2f, y, OpenerWidth, height);
        if (CommanderUiTheme.Press(opener, new GUIContent(string.Empty, "What the assist may do."), CommanderUiTheme.Tab))
        {
            Visible = !Visible;
        }

        CommanderUiTheme.DrawFoldMark(new Rect(opener.center.x - 4f, opener.y, 9f, opener.height), Visible);
        right = opener.xMax;
    }

    internal void Draw(float top)
    {
        if (!Visible)
        {
            return;
        }

        CommanderUiTheme.Ensure();
        float height = CommanderUiTheme.TitleHeight + 72f + (RowHeight * Areas.Length) + 10f + 24f + 32f + 14f + 32f + Pad;
        float x = right - Width;
        if (CommanderTacticalMapService.Instance?.TryGetOpenMapRect(out Rect map) == true && !CommanderTacticalMapService.Instance.IsLarge)
        {
            // The map is read while these switches are set, so the window opens beside it.
            x = Mathf.Min(x, map.x - CommanderPanelLayout.Margin - Width);
        }

        windowRect = new Rect(Mathf.Max(CommanderPanelLayout.Margin, x), top, Width, height);
        windowRect = CommanderWindowScale.Window(WindowId, windowRect, DrawWindow, "Assist");
    }

    private static void DrawAreas(float width, ref float y)
    {
        bool oldEnabled = GUI.enabled;
        GUI.enabled = oldEnabled && CommanderAssist.On;
        foreach (CommanderAssist.Area area in Areas)
        {
            Rect row = new(Pad, y, width, RowHeight);
            bool may = CommanderAssist.May(area);
            if (CommanderUiTheme.Check(new Rect(row.x, row.y, 130f, row.height), may, new GUIContent(CommanderAssist.NameOf(area)), CommanderUiTheme.Toggle) != may)
            {
                CommanderAssist.Allow(area, !may);
            }

            CommanderUiTheme.ClipLineLabel(new Rect(row.x + 138f, row.y, row.width - 138f, row.height), may ? CommanderAssist.DoingIn(area) : "Yours", CommanderUiTheme.MutedLabel);
            y += RowHeight;
        }

        GUI.enabled = oldEnabled;
    }

    private static void DrawKept(float width, ref float y)
    {
        GUI.Label(new Rect(Pad, y, width, 24f), "Keep for me", CommanderUiTheme.Caption);
        y += 24f;
        float each = (width - (4f * (KeptPercents.Length - 1))) / KeptPercents.Length;
        for (int i = 0; i < KeptPercents.Length; i++)
        {
            int percent = KeptPercents[i];
            string words = percent == 0 ? "Nothing" : $"{percent}%";
            if (CommanderUiTheme.Press(
                new Rect(Pad + (i * (each + 4f)), y, each, 32f),
                new GUIContent(words, percent == 0 ? "The assist may spend all of your funds." : $"{percent}% of your income is set aside. The assist never spends it."),
                CommanderSettings.AssistKeptPercent == percent ? CommanderUiTheme.SelectedButton : CommanderUiTheme.Button))
            {
                CommanderSettings.AssistKeptPercent = percent;
            }
        }

        y += 46f;
    }

    private void DrawWindow(int id)
    {
        float width = windowRect.width - (Pad * 2f);
        float y = CommanderUiTheme.TitleHeight;
        GUI.Label(new Rect(Pad, y, width, 66f), "Your AI commander runs what you tick. Your own orders, and bases with their own commander, are left alone.", CommanderUiTheme.Label);
        y += 72f;
        DrawAreas(width, ref y);
        y += 10f;
        DrawKept(width, ref y);

        int yours = CommanderAssist.CountYours();
        GUI.Label(new Rect(Pad, y, width - 150f, 32f), yours == 1 ? "1 unit is yours" : $"{yours} units are yours", CommanderUiTheme.Label);
        bool oldEnabled = GUI.enabled;
        GUI.enabled = oldEnabled && yours > 0;
        if (CommanderUiTheme.Press(new Rect(Pad + width - 140f, y, 140f, 32f), new GUIContent("Give all back", "Hands every unit you ordered back to the assist."), CommanderUiTheme.Button))
        {
            CommanderAssist.GiveAllBack();
        }

        GUI.enabled = oldEnabled;
    }
}
