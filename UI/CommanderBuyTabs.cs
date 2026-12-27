using System;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// The GROUND, AIR and SEA tabs. Buying is one panel to the player: the three kinds are drawn by their
/// own classes in the same place and size, and these tabs step between them.
/// </summary>
internal static class CommanderBuyTabs
{
    /// <summary>Every buying panel has this width, so that a tab changes what is in it and nothing else.</summary>
    internal const float PanelWidth = 860f;

    internal const float Height = 32f;

    private const float TabWidth = 96f;
    private static readonly string[] Names = { "GROUND", "AIR", "SEA" };

    internal enum Kind
    {
        Ground,
        Air,
        Sea,
    }

    /// <summary>Opens another kind; set by the overlay, which owns the three panels.</summary>
    internal static Action<Kind>? Open { get; set; }

    /// <summary>The kind that opened last, which the BUY button and its key come back to.</summary>
    internal static Kind Last { get; set; }

    /// <summary>Draws the tabs with <paramref name="current"/> lit. Returns the y under them.</summary>
    internal static float Draw(float y, float width, Kind current)
    {
        if (CommanderDraftService.IsDraftMission)
        {
            // A draft has nothing to buy: its vehicles and its aircraft have buttons of their own.
            return y + Height + 6f;
        }

        Last = current;
        for (int i = 0; i < Names.Length; i++)
        {
            Kind kind = (Kind)i;
            if (CommanderUiTheme.PressTab(new Rect(12f + (i * TabWidth), y, TabWidth, Height - 4f), Names[i], kind == current) && kind != current)
            {
                Open?.Invoke(kind);
            }
        }

        CommanderUiTheme.DrawRule(new Rect(12f + (Names.Length * TabWidth), y + Height - 5f, width - 24f - (Names.Length * TabWidth), 1f));
        return y + Height + 6f;
    }
}
