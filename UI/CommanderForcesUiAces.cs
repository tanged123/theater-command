using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace GroundControlRts;

/// <summary>UNITS, the ace squadrons of both sides, above the player's own units.</summary>
internal sealed partial class CommanderForcesUi
{
    private readonly List<CommanderAceRoster.Squadron> aces = new();

    private float AcesHeight => aces.Count == 0 ? 0f : HeaderHeight + (aces.Count * RowHeight);

    /// <summary>Aces are listed by squadron, so they are left out of the list by type.</summary>
    private static bool IsAce(Unit unit)
    {
        return unit is Aircraft aircraft && CommanderAces.IsAce(aircraft);
    }

    /// <summary>What is left of it, and what it flies as far as it is seen. The colour of its name says whose it is.</summary>
    private static string DescribeAces(CommanderAceRoster.Squadron squadron)
    {
        string count = squadron.Left < squadron.Size ? $"{squadron.Left} of {squadron.Size} left" : $"{squadron.Size} up";
        return squadron.Seen.Count == 0 ? $"{count}, not in sight"
            : $"{squadron.Seen[0].definition.unitName}, {count}";
    }

    /// <summary>Enemy squadrons only stand under ALL and ENEMY, and a squadron takes no orders, so other filters hide them.</summary>
    private void RefreshAces(FactionHQ hq)
    {
        CommanderAceRoster.Read(hq, aces);
        if (filter == Filter.Enemy)
        {
            aces.RemoveAll(static squadron => squadron.Own);
        }
        else if (filter != Filter.All)
        {
            aces.Clear();
        }
    }

    private float DrawAces(float width)
    {
        if (aces.Count == 0)
        {
            return 0f;
        }

        GUI.Label(new Rect(FoldWidth, 0f, 200f, HeaderHeight), "ACE SQUADRONS", CommanderUiTheme.Caption);
        GUI.Label(new Rect(width - 68f, 0f, 60f, HeaderHeight), aces.Count.ToString(CultureInfo.InvariantCulture), RightCaption);
        for (int i = 0; i < aces.Count; i++)
        {
            DrawSquadron(new Rect(0f, HeaderHeight + (i * RowHeight), width, RowHeight), aces[i]);
        }

        return AcesHeight;
    }

    private void DrawSquadron(Rect rect, CommanderAceRoster.Squadron squadron)
    {
        bool seen = squadron.Seen.Count > 0;
        if (seen && GUI.Button(rect, GUIContent.none, GUIStyle.none))
        {
            Pick(squadron.Seen, squadron.Name);
        }

        if (Event.current.type != EventType.Repaint)
        {
            return;
        }

        CommanderUiTheme.DrawListRow(rect, picked: false, seen && rect.Contains(Event.current.mousePosition));
        if (seen && squadron.Seen[0] != null)
        {
            CommanderUnitGlyph.Draw(new Rect(rect.x + FoldWidth, rect.y, 34f, rect.height), squadron.Seen[0].definition, hostile: !squadron.Own);
        }

        GUI.DrawTexture(new Rect(rect.x + 2f, rect.center.y - 8f, 16f, 16f), CommanderAceMark.Picture);
        float noteWidth = rect.width * 0.5f;
        Color previous = GUI.contentColor;
        GUI.contentColor = CommanderUiTheme.Ink(CommanderUiTheme.EventColor(squadron.Own ? CommanderAlertService.LogKind.Arrival : CommanderAlertService.LogKind.Attack));
        CommanderUiTheme.FitLineLabel(new Rect(rect.x + FoldWidth + 42f, rect.y, rect.width - noteWidth - FoldWidth - 58f, rect.height), squadron.Name, NameStyle);
        GUI.contentColor = previous;
        CommanderUiTheme.FitLineLabel(new Rect(rect.xMax - noteWidth - 8f, rect.y, noteWidth, rect.height), DescribeAces(squadron), RightMuted);
    }
}
