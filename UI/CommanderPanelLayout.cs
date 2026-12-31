using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// Where the panels of the command view stand until the player drags them: what you buy and build at
/// the top left, each only as tall as its content, the map with the alerts under it on the right, the selection between them at the
/// bottom, a dark strip along the top edge and the key hints in the bottom left corner. The middle stays free for the battlefield.
/// </summary>
internal static class CommanderPanelLayout
{
    /// <summary>The gap between a panel and a strip or another panel.</summary>
    internal const float Margin = 16f;

    /// <summary>One row of the strip along the top edge.</summary>
    internal const float TopStripRow = 44f;

    internal const float BottomStripHeight = 36f;

    /// <summary>A side panel grows with its content up to here, and its list scrolls from there on.</summary>
    internal const float MostSideHeight = 760f;

    /// <summary>From this width on (at a height of 1080) a screen counts as ultrawide.</summary>
    private const float WideScreen = 2200f;

    /// <summary>A window whose middle is this near the screen's counts as standing in the middle.</summary>
    private const float MiddleReach = 24f;

    /// <summary>The strip along the top edge: two rows where one is too narrow for everything on it.</summary>
    internal static float TopStripHeight => CommanderOverlayUi.TopBarInTwoRows ? TopStripRow * 2f : TopStripRow;

    /// <summary>The first row a panel may use, under the top strip.</summary>
    internal static float Top => TopStripHeight + Margin;

    /// <summary>The gap between a panel and the left or right edge of the screen, the same as in NOWT's menus on an ultrawide one.</summary>
    internal static float Edge => EdgeOn(CommanderUiScale.Width);

    /// <summary>How wide the map and the alerts under it are: more on an ultrawide screen.</summary>
    internal static float RightColumnWidth => RightColumnWidthOn(CommanderUiScale.Width);

    /// <summary>The last row a panel may use, above the bottom strip.</summary>
    internal static float Bottom => CommanderUiScale.Height - BottomStripHeight - Margin;

    internal static float Height => Bottom - Top;

    internal static float EdgeOn(float screenWidth)
    {
        return screenWidth >= WideScreen ? 24f : Margin;
    }

    internal static float RightColumnWidthOn(float screenWidth)
    {
        return screenWidth >= WideScreen ? 400f : 310f;
    }

    /// <summary>
    /// <paramref name="wide"/> on an ultrawide screen, else <paramref name="usual"/>. For panels that cut
    /// something off at their usual width; the others keep it, and the room goes to the battlefield.
    /// </summary>
    internal static float Wider(float usual, float wide)
    {
        return CommanderUiScale.Width >= WideScreen ? wide : usual;
    }

    /// <summary>
    /// Where a window belongs after the screen's width went from <paramref name="before"/> to its present
    /// one, as when the game starts at 1920 x 1080 and switches to 3440 x 1440: one in the middle stays in
    /// the middle, any other keeps its distance to the edge it is nearer to.
    /// </summary>
    internal static float FollowScreen(float x, float width, float before)
    {
        float grown = CommanderUiScale.Width - before;
        float fromMiddle = x + (width * 0.5f) - (before * 0.5f);
        if (Mathf.Approximately(x, EdgeOn(before)))
        {
            return Edge;
        }

        return Mathf.Abs(fromMiddle) <= MiddleReach ? x + (grown * 0.5f)
            : fromMiddle > 0f ? x + grown
            : x;
    }

    /// <summary>
    /// A side panel's size: <paramref name="width"/> as far as the screen allows, and no taller than
    /// <paramref name="content"/> needs, so that what it doesn't use stays battlefield.
    /// </summary>
    internal static Vector2 SideSize(float width, float content, float most = MostSideHeight)
    {
        return new Vector2(Mathf.Min(width, CommanderUiScale.Width - (Edge * 2f)), Mathf.Clamp(content, 120f, Mathf.Min(most, Height)));
    }

    /// <summary>Where a side panel of <paramref name="size"/> opens.</summary>
    internal static Rect Left(Vector2 size)
    {
        return new Rect(Edge, Top, size.x, size.y);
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
