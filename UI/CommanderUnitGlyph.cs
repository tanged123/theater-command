using UnityEngine;
using UnityEngine.Sprites;

namespace GroundControlRts;

/// <summary>
/// How every list, card and panel shows a unit type: the game's own map icon in the friendly HUD
/// colour, the same sign the unit has on the map and in NOWT's lists. The icon ships with the game
/// or with the mod that adds the unit, so nothing has to be rendered for it.
/// </summary>
internal static class CommanderUnitGlyph
{
    private const float MaxSize = 56f;
    private const float RoomShare = 0.72f;

    /// <summary>Draws one of the mod's own symbols like a unit's icon.</summary>
    internal static void Draw(Rect rect, Texture2D symbol, bool hostile = false, bool plain = false)
    {
        if (Event.current.type == EventType.Repaint)
        {
            DrawTinted(Fit(rect, new Vector2(symbol.width, symbol.height), plain ? 1f : RoomShare), symbol, new Rect(0f, 0f, 1f, 1f), hostile, plain);
        }
    }

    /// <summary>Draws the icon of <paramref name="definition"/> in the middle of <paramref name="rect"/>, in its own proportions.</summary>
    /// <param name="rect">The room for it.</param>
    /// <param name="definition">The unit type, or nothing to draw.</param>
    /// <param name="hostile">In the enemy's colour.</param>
    /// <param name="plain">In light grey and as large as the room, for what is only for sale and on no side yet.</param>
    internal static void Draw(Rect rect, UnitDefinition? definition, bool hostile = false, bool plain = false)
    {
        if (definition == null || Event.current.type != EventType.Repaint)
        {
            return;
        }

        // Emplaced guns are buildings with a map symbol; the other buildings have none.
        if (definition.mapIcon == null && definition is BuildingDefinition building && CommanderSymbols.Building(building) is Texture2D symbol)
        {
            Draw(rect, symbol, hostile, plain);
            return;
        }

        // The map symbol first: with the pack's Vanilla Markers it is one shape per type of unit.
        Sprite? icon = definition.mapIcon != null ? definition.mapIcon
            : hostile ? definition.hostileIcon : definition.friendlyIcon;
        if (icon == null || icon.texture == null)
        {
            return;
        }

        Rect target = Fit(rect, icon.rect.size, plain ? 0.95f : RoomShare);
        Vector4 uv = DataUtility.GetOuterUV(icon);
        DrawTinted(target, icon.texture, Rect.MinMaxRect(uv.x, uv.y, uv.z, uv.w), hostile, plain);
    }

    /// <summary>The largest rect of <paramref name="size"/>'s proportions centred in the room an icon may take.</summary>
    internal static Rect Fit(Rect room, Vector2 size, float share = RoomShare)
    {
        float side = Mathf.Min(MaxSize, Mathf.Min(room.width, room.height) * share);
        float longest = Mathf.Max(1f, Mathf.Max(size.x, size.y));
        float width = side * size.x / longest;
        float height = side * size.y / longest;
        return new Rect(room.center.x - (width * 0.5f), room.center.y - (height * 0.5f), width, height);
    }

    private static void DrawTinted(Rect target, Texture texture, Rect part, bool hostile, bool plain)
    {
        Color previous = GUI.color;
        Color side = plain ? Color.white : hostile ? CommanderUiTheme.Danger : CommanderUiTheme.Friendly;
        GUI.color = new Color(side.r, side.g, side.b, side.a * previous.a);
        GUI.DrawTextureWithTexCoords(target, texture, part, alphaBlend: true);
        GUI.color = previous;
    }
}
