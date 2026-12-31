using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// The rockets of every side that are on their way, one line each under the top strip: whose it is, how far it is
/// and how long until it gets further. It takes the place of the line Star Front writes there itself.
/// </summary>
internal sealed class CommanderRocketUi
{
    private const float RowHeight = 34f;
    private const float Pad = 16f;
    private const float SymbolSize = 20f;
    private const float ClockWidth = 56f;
    private const float RefreshSeconds = 0.25f;

    /// <summary>What a row holds besides its two texts: symbol, clock and the gaps.</summary>
    private const float RoomBeside = (Pad * 2f) + SymbolSize + 10f + 16f + 8f + ClockWidth;

    private static GUIStyle? clockStyle;

    private readonly List<CommanderStarFront.Flight> flights = new();
    private float nextRead;

    /// <summary>Where it was drawn last, empty while no rocket is on its way.</summary>
    internal Rect Area { get; private set; }

    internal void Draw(float top)
    {
        if (Event.current.type == EventType.Layout && Time.unscaledTime >= nextRead)
        {
            nextRead = Time.unscaledTime + RefreshSeconds;
            CommanderStarFront.CopyFlights(flights);
        }

        if (flights.Count == 0)
        {
            Area = default;
            return;
        }

        float wanted = 260f;
        for (int i = 0; i < flights.Count; i++)
        {
            wanted = Mathf.Max(wanted, WidthOf(CommanderUiTheme.Label, TitleOf(flights[i])) + WidthOf(CommanderUiTheme.Caption, NextOf(flights[i].Stage)) + RoomBeside);
        }

        (float x, float width) = CommanderOverlayUi.Instance?.FreeSpan(wanted) ?? (20f, wanted);
        Area = new Rect(x, top, width, RowHeight * flights.Count);
        CommanderUiTheme.DrawStrip(Area);
        for (int i = 0; i < flights.Count; i++)
        {
            DrawRow(new Rect(x, top + (i * RowHeight), width, RowHeight), flights[i]);
        }

        CommanderUiTheme.KeepTooltip();
    }

    private static void DrawRow(Rect row, in CommanderStarFront.Flight flight)
    {
        Unit? rocket = flight.Rocket;
        bool findable = rocket != null && IsKnown(rocket);
        string hint = (flight.Load == CommanderStarFront.Load.Strike ? "Carries a strike satellite." : "Carries a radar satellite.") + (findable ? " Click to go there." : string.Empty);
        if (CommanderUiTheme.Press(row, new GUIContent(string.Empty, hint), GUIStyle.none) && findable)
        {
            CommanderCameraFollowService.Instance?.GoTo(rocket!);
        }

        if (CommanderSymbols.Programme("Building.rocket") is Texture2D symbol)
        {
            Color previous = GUI.color;
            GUI.color = flight.Own ? CommanderUiTheme.Done : CommanderUiTheme.Danger;
            GUI.DrawTexture(new Rect(row.x + Pad, row.y + ((row.height - SymbolSize) * 0.5f), SymbolSize, SymbolSize), symbol);
            GUI.color = previous;
        }

        // The clock always fits. The words before it go first where the windows leave little room, the title last.
        string next = NextOf(flight.Stage);
        string title = TitleOf(flight);
        float nextWidth = WidthOf(CommanderUiTheme.Caption, next);
        float clockX = row.xMax - Pad - ClockWidth;
        float titleX = row.x + Pad + SymbolSize + 10f;
        float titleRoom = clockX - 8f - nextWidth - 16f - titleX;
        if (WidthOf(CommanderUiTheme.Label, title) > titleRoom + 1f)
        {
            titleRoom = clockX - 8f - titleX;
        }
        else
        {
            GUI.Label(new Rect(clockX - 8f - nextWidth, row.y, nextWidth, row.height), next, CommanderUiTheme.Caption);
        }

        CommanderUiTheme.ClipLineLabel(new Rect(titleX, row.y, titleRoom, row.height), title, CommanderUiTheme.Label);
        clockStyle ??= new GUIStyle(CommanderUiTheme.Figure) { alignment = TextAnchor.MiddleRight };
        GUI.Label(new Rect(clockX, row.y, ClockWidth, row.height), CommanderLaunchService.Clock(flight.SecondsLeft), clockStyle);
    }

    private static bool IsKnown(Unit rocket)
    {
        FactionHQ? hq = CommanderGameAccess.GetLocalHq();
        return CommanderGameAccess.IsFriendlyUnit(rocket, hq) || (hq != null && hq.TryGetKnownPosition(rocket, out _));
    }

    private static string TitleOf(in CommanderStarFront.Flight flight)
    {
        string whose = flight.Own ? "Your" : flight.Side;
        return flight.Stage switch
        {
            CommanderStarFront.Stage.OnPad => $"{whose} rocket on the pad",
            CommanderStarFront.Stage.Climbing => $"{whose} rocket climbing",
            CommanderStarFront.Stage.Deploying => $"{whose} strike satellite in orbit",
            _ => $"{whose} strike falling",
        };
    }

    private static string NextOf(CommanderStarFront.Stage stage)
    {
        return stage switch
        {
            CommanderStarFront.Stage.OnPad => "Launch in",
            CommanderStarFront.Stage.Climbing => "In orbit in",
            _ => "Impact in",
        };
    }

    private static float WidthOf(GUIStyle style, string text)
    {
        return style.CalcSize(new GUIContent(text)).x + 2f;
    }
}
