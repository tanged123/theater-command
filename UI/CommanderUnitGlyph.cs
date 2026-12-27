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

    /// <summary>Draws the icon of <paramref name="definition"/> in the middle of <paramref name="rect"/>, in its own proportions.</summary>
    internal static void Draw(Rect rect, UnitDefinition? definition, bool hostile = false)
    {
        if (definition == null || Event.current.type != EventType.Repaint)
        {
            return;
        }

        // Vehicles share one blob on the map; the sign over them in the world tells a tank from a launcher.
        Sprite? sign = hostile ? definition.hostileIcon : definition.friendlyIcon;
        Sprite? icon = (definition is VehicleDefinition && sign != null) || definition.mapIcon == null ? sign : definition.mapIcon;
        if (icon == null || icon.texture == null)
        {
            return;
        }

        Rect target = Fit(rect, icon.rect.size);
        Vector4 uv = DataUtility.GetOuterUV(icon);
        Color previous = GUI.color;
        Color side = hostile ? CommanderUiTheme.Danger : CommanderUiTheme.Friendly;
        GUI.color = new Color(side.r, side.g, side.b, side.a * previous.a);
        GUI.DrawTextureWithTexCoords(target, icon.texture, Rect.MinMaxRect(uv.x, uv.y, uv.z, uv.w), alphaBlend: true);
        GUI.color = previous;
    }

    /// <summary>The largest rect of <paramref name="size"/>'s proportions centred in the room an icon may take.</summary>
    internal static Rect Fit(Rect room, Vector2 size)
    {
        float side = Mathf.Min(MaxSize, Mathf.Min(room.width, room.height) * RoomShare);
        float longest = Mathf.Max(1f, Mathf.Max(size.x, size.y));
        float width = side * size.x / longest;
        float height = side * size.y / longest;
        return new Rect(room.center.x - (width * 0.5f), room.center.y - (height * 0.5f), width, height);
    }
}
