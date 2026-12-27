using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// The selection for another mod to draw. NOWT shows a followed unit in a band of its own and puts the
/// orders of the command view on it, so a unit looks the same whether it is watched or commanded.
/// </summary>
/// <remarks>
/// Found by reflection: the names, the parameters and the layout of a row stay as they are. Only .NET,
/// Unity and game types cross over. Without a caller this mod's own selection panel shows.
/// </remarks>
internal static class CommanderUnitBar
{
    /// <summary>
    /// Fills in the selected units, the leading one first, and a row for everything that can be done with them:
    /// kind, place, key, label, enabled, on, tip, value, min, max, text and, for a slider, where the unit is now
    /// on the slider's scale (NaN when that is unknown).
    /// </summary>
    /// <param name="units">Cleared, then filled with the selection.</param>
    /// <param name="rows">Cleared, then filled with the rows.</param>
    /// <param name="room">The part of the screen that is free for the bar, in pixels, y from the top.</param>
    /// <returns>False outside the command view and with nothing selected.</returns>
    internal static bool Read(List<Unit> units, List<object[]> rows, out Rect room)
    {
        units.Clear();
        rows.Clear();
        room = default;
        CommanderOverlayUi? overlay = CommanderOverlayUi.Instance;
        return overlay != null && overlay.ReadBar(units, rows, out room);
    }

    /// <summary>
    /// The part of the screen between the open window and the map, or under the large map, in pixels, y from the top:
    /// where radio captions and the like can stand. Empty while the command view shows nothing.
    /// </summary>
    internal static Rect FreeRoom()
    {
        return CommanderOverlayUi.Instance?.FreeRoom() ?? default;
    }

    /// <summary>A button was clicked. With <paramref name="add"/> a type card leaves its type out instead of picking it.</summary>
    internal static void Press(string key, bool add)
    {
        CommanderOverlayUi.Instance?.PressBar(key, add);
    }

    /// <summary>The FIRE button of a weapon is down: called every frame until it is let go.</summary>
    internal static void Hold(string key)
    {
        CommanderOverlayUi.Instance?.HoldBar(key);
    }

    /// <summary>A slider was dragged to <paramref name="value"/>.</summary>
    internal static void Set(string key, float value)
    {
        CommanderOverlayUi.Instance?.SetBar(key, value);
    }

    /// <summary>
    /// Whether the other mod draws the bar, and the part of the screen it covers, in pixels, y from the top. While it
    /// does, this mod's own panel stays away and a click on that part is no order.
    /// </summary>
    internal static void Drawn(bool drawn, Rect screen)
    {
        CommanderOverlayUi.Instance?.NoteBarDrawn(drawn, screen);
    }
}
