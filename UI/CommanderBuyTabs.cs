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
    internal const float PanelWidth = 400f;

    private const float FirstTab = 58f;
    private const float TabWidth = 66f;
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

    /// <summary>Draws the tabs into the panel's title bar, with <paramref name="current"/> lit.</summary>
    internal static void Draw(Kind current)
    {
        if (CommanderDraftService.IsDraftMission)
        {
            // A draft has nothing to buy: its vehicles and its aircraft have buttons of their own.
            return;
        }

        Last = current;
        for (int i = 0; i < Names.Length; i++)
        {
            Kind kind = (Kind)i;
            if (CommanderUiTheme.PressTab(new Rect(FirstTab + (i * TabWidth), 2f, TabWidth, 24f), Names[i], kind == current) && kind != current)
            {
                Open?.Invoke(kind);
            }
        }
    }
}
