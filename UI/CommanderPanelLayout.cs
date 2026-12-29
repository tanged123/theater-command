using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// Where the panels of the command view stand until the player drags them: what you buy and build at
/// the top left, each only as tall as its content, the map with the alerts under it on the right, the selection between them at the
/// bottom, a black strip along the top edge and the key hints in the bottom left corner. The middle stays free for the battlefield.
/// </summary>
internal static class CommanderPanelLayout
{
    /// <summary>The gap between a panel and the screen's edge, a strip or another panel.</summary>
    internal const float Margin = 12f;

    /// <summary>One row of the strip along the top edge.</summary>
    internal const float TopStripRow = 34f;

    internal const float BottomStripHeight = 32f;

    /// <summary>A side panel grows with its content up to here, and its list scrolls from there on.</summary>
    internal const float MostSideHeight = 560f;


    /// <summary>The strip along the top edge: two rows where one is too narrow for everything on it.</summary>
    internal static float TopStripHeight => CommanderOverlayUi.TopBarInTwoRows ? TopStripRow * 2f : TopStripRow;

    /// <summary>The first row a panel may use, under the top strip.</summary>
    internal static float Top => TopStripHeight + Margin;

    /// <summary>From this width on (at a height of 1080) a screen counts as ultrawide.</summary>
    private const float WideScreen = 2200f;

    /// <summary>How wide the map and the alerts under it are: less where the screen isn't an ultrawide one.</summary>
    internal static float RightColumnWidth => CommanderUiScale.Width >= WideScreen ? 320f : 288f;

    /// <summary>The last row a panel may use, above the bottom strip.</summary>
    internal static float Bottom => CommanderUiScale.Height - BottomStripHeight - Margin;

    internal static float Height => Bottom - Top;

    /// <summary>
    /// A side panel's size: <paramref name="width"/> as far as the screen allows, and no taller than
    /// <paramref name="content"/> needs, so that what it doesn't use stays battlefield.
    /// </summary>
    internal static Vector2 SideSize(float width, float content, float most = MostSideHeight)
    {
        return new Vector2(Mathf.Min(width, CommanderUiScale.Width - (Margin * 2f)), Mathf.Clamp(content, 120f, Mathf.Min(most, Height)));
    }

    /// <summary>Where a side panel of <paramref name="size"/> opens.</summary>
    internal static Rect Left(Vector2 size)
    {
        return new Rect(Margin, Top, size.x, size.y);
    }

    /// <summary>
    /// The span of the selection panel: centred on the screen, moved aside and then narrowed as far as
    /// the panel on the left (<paramref name="left"/>, its right edge) and the map (<paramref name="right"/>,
    /// its left edge) make it, but never under <paramref name="minimum"/>.
    /// </summary>
    internal static (float X, float Width) Between(float left, float right, float wanted, float minimum)
    {
        float from = left + Margin;
        float to = right - Margin;
        float width = Mathf.Clamp(to - from, minimum, Mathf.Max(minimum, wanted));
        float x = Mathf.Clamp((CommanderUiScale.Width - width) * 0.5f, from, Mathf.Max(from, to - width));
        return (Mathf.Clamp(x, Margin, Mathf.Max(Margin, CommanderUiScale.Width - width - Margin)), width);
    }
}
