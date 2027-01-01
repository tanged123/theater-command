using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace GroundControlRts;

/// <summary>
/// The number at the lower right of a mark that stands for several units, on the maps and over the world. White without a
/// box. Over the world it has a dark edge, because the ground there can be bright; on the maps it has none.
/// </summary>
internal static class CommanderMarkBadge
{
    private const string ObjectName = "Stack Count";

    /// <summary>The number is laid out for a mark this many pixels wide, and scaled with it.</summary>
    private const float LaidOutFor = 32f;
    private const float Corner = 0.36f;

    private static readonly Color Edge = new(0.02f, 0.02f, 0.02f);
    private static readonly Color Digits = new(0.95f, 0.95f, 0.95f);

    /// <summary>The mark's number, made if it has none yet.</summary>
    /// <param name="mark">The mark's picture.</param>
    /// <param name="width">The mark's width in its own units.</param>
    /// <param name="onMap">Whether it is a mark on a map, whose numbers are plain and all of one size.</param>
    internal static Text For(Transform mark, float width, bool onMap = false)
    {
        // One from an earlier look at the map is still there, switched off.
        Transform? earlier = mark.Find(ObjectName);
        if (earlier != null)
        {
            return earlier.GetComponent<Text>();
        }

        GameObject label = new(ObjectName, typeof(RectTransform), typeof(Text));
        RectTransform rect = (RectTransform)label.transform;
        rect.SetParent(mark, false);
        rect.localScale = Vector3.one * (width / LaidOutFor);
        rect.sizeDelta = new Vector2(32f, 20f);
        if (!onMap)
        {
            Outline edge = label.AddComponent<Outline>();
            edge.effectColor = Edge;
            edge.effectDistance = new Vector2(1.5f, 1.5f);
        }

        Text text = label.GetComponent<Text>();
        text.font = CommanderUiTheme.TextFont;
        text.fontSize = onMap ? CommanderMapBlocks.NumberSize : 18;
        text.color = Digits;
        text.alignment = TextAnchor.MiddleCenter;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.raycastTarget = false;
        return text;
    }

    /// <summary>Writes the number, upright at the same corner also on a mark that is turned.</summary>
    internal static void Show(Text badge, Transform mark, float width, int count)
    {
        badge.gameObject.SetActive(true);
        Transform place = badge.transform;
        place.rotation = Quaternion.identity;
        place.localPosition = Quaternion.Inverse(mark.localRotation) * new Vector3(Corner * width, -Corner * width, 0f);
        string wanted = count > 99 ? "99+" : count.ToString(CultureInfo.InvariantCulture);
        if (badge.text != wanted)
        {
            badge.text = wanted;
        }
    }
}
