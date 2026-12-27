using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// What a spectator sees of a match between AI commanders: one panel at the top right with how each side
/// stands, from <see cref="CommanderMatchRecord"/>. It takes no clicks.
/// </summary>
internal static class CommanderSpectatorUi
{
    private const float Margin = 24f;
    private const float Top = 100f;
    private const float Width = 420f;
    private const float Padding = 16f;
    private const float RowHeight = 28f;
    private const float SideHeight = 40f + (RowHeight * 5f) + 14f;

    internal static void Draw()
    {
        IReadOnlyList<CommanderMatchRecord.Standing>? sides = CommanderMatchRecord.Instance?.Standings;
        if (sides == null || sides.Count == 0 || Event.current.type != EventType.Repaint)
        {
            return;
        }

        Rect panel = new(CommanderUiScale.Width - Margin - Width, Top, Width, (Padding * 2f) + (SideHeight * sides.Count) - 14f);
        GUI.Box(panel, string.Empty, CommanderUiTheme.CutPanel);
        float y = panel.y + Padding;
        foreach (CommanderMatchRecord.Standing side in sides)
        {
            if (side.Hq != null)
            {
                DrawSide(new Rect(panel.x + Padding, y, Width - (Padding * 2f), SideHeight), side);
            }

            y += SideHeight;
        }
    }

    private static void DrawSide(Rect rect, CommanderMatchRecord.Standing side)
    {
        GUI.Label(new Rect(rect.x, rect.y, rect.width, 30f), side.Hq.faction.factionName.ToUpperInvariant(), CommanderUiTheme.Header);
        CommanderUiTheme.DrawRule(new Rect(rect.x, rect.y + 34f, rect.width, 1f));
        float y = rect.y + 40f;
        DrawRow(rect, ref y, "FUNDS", $"{CommanderEconomyService.FundsLabel(side.Hq.factionFunds)}   +{CommanderEconomyService.FundsLabel(side.Income)}/min");
        DrawRow(rect, ref y, "FORCES", $"{side.Aircraft} aircraft, {side.Vehicles} vehicles, {side.Ships} ships");
        DrawRow(rect, ref y, "BUILDINGS", side.Buildings.ToString(System.Globalization.CultureInfo.InvariantCulture));
        DrawRow(rect, ref y, "LOSSES", CommanderEconomyService.FundsLabel(side.Lost));
        DrawRow(rect, ref y, "RESEARCH", side.Researched == 0 ? "None yet" : $"{side.Researched}, latest {side.LatestTech}");
    }

    private static void DrawRow(Rect side, ref float y, string caption, string value)
    {
        const float CaptionWidth = 104f;
        GUI.Label(new Rect(side.x, y, CaptionWidth, RowHeight), caption, CommanderUiTheme.Caption);
        CommanderUiTheme.FitLineLabel(new Rect(side.x + CaptionWidth, y, side.width - CaptionWidth, RowHeight), value, CommanderUiTheme.Label);
        y += RowHeight;
    }
}
