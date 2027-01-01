using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace GroundControlRts;

/// <summary>
/// Draws the groups of ground units on the large maps, as <see cref="CommanderBlockRow"/> lays them out. They
/// stand in one layer above the buildings and below aircraft and ships. Shapes and numbers are plain: nothing dark lies
/// behind or around them, and the area of a group is not to be seen.
/// </summary>
internal static class CommanderMapBlocks
{
    /// <summary>The size of every number on the maps, in the map's pixels.</summary>
    internal const int NumberSize = 13;

    private const int PictureCell = 128;

    /// <summary>How far the number stands below the middle of its shape, and how much it reaches into the shape's place.</summary>
    private const float NumberDrop = 5f;
    private const float NumberInset = 1f;

    private static readonly Color Digits = new(0.92f, 0.94f, 0.96f);

    private static readonly Dictionary<UnitMapIcon, Row> Rows = new();
    private static readonly List<UnitMapIcon> Finished = new();
    private static readonly HashSet<UnitMapIcon> Hidden = new();
    private static readonly Stack<Row> Spare = new();
    private static readonly HashSet<UnitMapIcon> BuildingsBelow = new();
    private static readonly Sprite?[] Pictures = new Sprite?[CommanderBlockRow.Shapes];

    private static readonly List<Rect> Areas = new();
    private static readonly Vector3[] Corners = new Vector3[4];

    private static RectTransform? layer;
    private static Transform? grounds;
    private static Transform? shapes;
    private static int look;

    /// <summary>A new look at the map begins. Every group that is still there is shown again before it ends.</summary>
    internal static void BeginLook(DynamicMap map)
    {
        look++;
        if (layer == null)
        {
            Forget();
            layer = MakeLayer("Unit Blocks", map.iconLayer.transform);
            layer.SetAsFirstSibling();
            grounds = MakeLayer("Grounds", layer);
            shapes = MakeLayer("Shapes", layer);
        }

        layer.gameObject.SetActive(true);
    }

    /// <summary>Puts a building's mark below the groups, once.</summary>
    internal static void PutBelow(UnitMapIcon building)
    {
        if (BuildingsBelow.Add(building))
        {
            building.transform.SetAsFirstSibling();
        }
    }

    /// <summary>Shows a group in place of the mark that stands for it.</summary>
    /// <param name="icon">The mark, whose own picture is hidden.</param>
    /// <param name="counts">The number of units of each shape.</param>
    /// <param name="place">The middle of the group, where the mark itself would be.</param>
    /// <param name="mapScale">How far the map is zoomed in.</param>
    /// <param name="clickable">Whether the whole row answers to the mouse as the mark does. The command view asks for the area itself.</param>
    internal static void Show(UnitMapIcon icon, int[] counts, Vector3 place, float mapScale, bool clickable)
    {
        if (!Rows.TryGetValue(icon, out Row row))
        {
            row = Spare.Count > 0 ? Spare.Pop() : new Row(grounds!, shapes!);
            Rows[icon] = row;
        }

        row.Look = look;
        row.Answer(clickable ? icon : null);
        row.Write(counts);
        Follow(icon, place, mapScale);
    }

    /// <summary>Moves a group that is shown along with its mark. False when the mark has no group.</summary>
    internal static bool Follow(UnitMapIcon icon, Vector3 place, float mapScale)
    {
        if (!Rows.TryGetValue(icon, out Row row))
        {
            return false;
        }

        HidePicture(icon);
        MapOptions? options = SceneSingleton<MapOptions>.i;
        row.Put(icon.iconImage.transform.parent.TransformPoint(place), (options != null ? options.iconSize : 1f) / mapScale, icon.iconImage.color);
        return true;
    }

    /// <summary>Keeps the groups at their size on the screen when the map is zoomed.</summary>
    /// <param name="factor">The map's scale before the zoom, divided by the one after it.</param>
    internal static void Rescale(float factor)
    {
        foreach (Row row in Rows.Values)
        {
            row.Rescale(factor);
        }
    }

    /// <summary>The look is over: groups that were not shown in it are gone.</summary>
    internal static void EndLook()
    {
        Finished.Clear();
        foreach (KeyValuePair<UnitMapIcon, Row> pair in Rows)
        {
            if (pair.Value.Look != look)
            {
                Finished.Add(pair.Key);
            }
        }

        for (int i = 0; i < Finished.Count; i++)
        {
            Row row = Rows[Finished[i]];
            row.Hide();
            ShowPicture(Finished[i]);
            Spare.Push(row);
            Rows.Remove(Finished[i]);
        }
    }

    /// <summary>The map closed, so the marks show their own pictures again.</summary>
    internal static void Clear()
    {
        if (layer == null)
        {
            Forget();
            return;
        }

        look++;
        EndLook();
        layer.gameObject.SetActive(false);
    }

    /// <summary>The area in which a click means the whole group, or null for a mark without one.</summary>
    internal static RectTransform? AreaOf(MapIcon icon)
    {
        return icon is UnitMapIcon unitIcon && Rows.TryGetValue(unitIcon, out Row row) ? row.Area : null;
    }

    /// <summary>
    /// Where the groups stand now, in pixels of the screen from its lower left corner; empty while no map shows any. The
    /// list is filled anew by each call. NOWT reads it by this name, to keep the names of objectives clear of the groups.
    /// </summary>
    internal static List<Rect> ScreenAreas()
    {
        Areas.Clear();
        foreach (Row row in Rows.Values)
        {
            // The map's canvas lies on the screen itself, so its corners are pixels.
            row.Area.GetWorldCorners(Corners);
            Areas.Add(Rect.MinMaxRect(Corners[0].x, Corners[0].y, Corners[2].x, Corners[2].y));
        }

        return Areas;
    }

    /// <summary>The map of the last mission is gone, and its marks and rows with it.</summary>
    private static void Forget()
    {
        Rows.Clear();
        Spare.Clear();
        Hidden.Clear();
        BuildingsBelow.Clear();
    }

    private static void ShowPicture(UnitMapIcon icon)
    {
        if (Hidden.Remove(icon) && icon != null && icon.iconImage != null)
        {
            icon.iconImage.canvasRenderer.SetAlpha(1f);
        }
    }

    /// <summary>Hides a mark's own picture while its group is shown. The mark still answers to the mouse.</summary>
    private static void HidePicture(UnitMapIcon icon)
    {
        if (Hidden.Add(icon))
        {
            icon.iconImage.canvasRenderer.SetAlpha(0f);
        }
    }

    private static RectTransform MakeLayer(string name, Transform parent)
    {
        RectTransform made = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        made.SetParent(parent, false);
        made.sizeDelta = Vector2.zero;
        return made;
    }

    private static Sprite? PictureOf(int shape)
    {
        if (Pictures[shape] == null && CommanderSymbols.Blocks is Texture2D sheet)
        {
            Pictures[shape] = Sprite.Create(
                sheet, new Rect(shape * PictureCell, 0f, PictureCell, PictureCell), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
        }

        return Pictures[shape];
    }

    /// <summary>One group: its area, and as many shapes and numbers as it has needed so far.</summary>
    private sealed class Row
    {
        private readonly RectTransform content;
        private readonly Image ground;
        private readonly CommanderBlockClick click;
        private readonly List<Image> images = new();
        private readonly List<Text> numbers = new();
        private readonly int[] written = new int[CommanderBlockRow.Shapes];
        private Color color;

        internal Row(Transform groundLayer, Transform shapeLayer)
        {
            ground = MakeImage(groundLayer, "Ground");
            ground.color = Color.clear;

            // Unseen but not left out by the canvas, because it takes the clicks.
            ground.canvasRenderer.cullTransparentMesh = false;
            click = ground.gameObject.AddComponent<CommanderBlockClick>();
            Area = ground.rectTransform;
            content = MakeLayer("Group", shapeLayer);
        }

        internal RectTransform Area { get; }

        /// <summary>The last look in which the group was there.</summary>
        internal int Look { get; set; }

        internal void Answer(UnitMapIcon? icon)
        {
            click.Answer(icon);
            ground.raycastTarget = icon != null;
        }

        internal void Hide()
        {
            Answer(null);
            Area.gameObject.SetActive(false);
            content.gameObject.SetActive(false);
        }

        internal void Put(Vector3 place, float scale, Color wanted)
        {
            PutOne(Area, place, scale);
            PutOne(content, place, scale);
            if (wanted != color)
            {
                color = wanted;
                for (int i = 0; i < images.Count; i++)
                {
                    images[i].color = wanted;
                }
            }
        }

        internal void Rescale(float factor)
        {
            Area.localScale *= factor;
            content.localScale *= factor;
        }

        /// <summary>Lays out the shapes, only when a number has changed.</summary>
        internal void Write(int[] counts)
        {
            Area.gameObject.SetActive(true);
            content.gameObject.SetActive(true);
            bool same = true;
            for (int i = 0; i < counts.Length; i++)
            {
                same &= written[i] == counts[i];
                written[i] = counts[i];
            }

            if (same)
            {
                return;
            }

            CommanderBlockRow.Measure(counts, out float width, out float height);
            Area.sizeDelta = new Vector2(width, height);
            int shown = 0;
            for (int shape = 0; shape < counts.Length; shape++)
            {
                if (counts[shape] > 0)
                {
                    WriteShape(shown, shape, counts);
                    shown++;
                }
            }

            for (int i = 0; i < images.Count; i++)
            {
                images[i].gameObject.SetActive(i < shown);
                numbers[i].gameObject.SetActive(i < shown && numbers[i].text.Length > 0);
            }
        }

        private static void PutOne(RectTransform part, Vector3 place, float scale)
        {
            part.position = place;
            part.rotation = Quaternion.identity;
            part.localScale = new Vector3(scale, scale, 1f);
        }

        /// <summary>A plain image. It has the usual material: the map's own only adds light, so nothing dark would show.</summary>
        private static Image MakeImage(Transform parent, string name)
        {
            GameObject made = new(name, typeof(RectTransform), typeof(Image));
            made.transform.SetParent(parent, false);
            Image image = made.GetComponent<Image>();
            image.raycastTarget = false;
            return image;
        }

        private static Text MakeNumber(Transform parent)
        {
            GameObject made = new("Number", typeof(RectTransform), typeof(Text));
            made.transform.SetParent(parent, false);
            Text text = made.GetComponent<Text>();
            text.rectTransform.pivot = new Vector2(0f, 0.5f);
            text.rectTransform.sizeDelta = new Vector2(20f, 14f);
            text.font = CommanderUiTheme.TextFont;
            text.fontSize = NumberSize;
            text.color = Digits;
            text.alignment = TextAnchor.MiddleLeft;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            return text;
        }

        private void WriteShape(int index, int shape, int[] counts)
        {
            if (index == images.Count)
            {
                Image added = MakeImage(content, "Shape");
                added.rectTransform.sizeDelta = new Vector2(CommanderBlockRow.PicturePixels, CommanderBlockRow.PicturePixels);
                added.color = color;
                images.Add(added);
                numbers.Add(MakeNumber(content));
            }

            CommanderBlockRow.Place(counts, index, out float left, out float middle);
            images[index].sprite = PictureOf(shape);
            images[index].rectTransform.anchoredPosition = new Vector2(left + (CommanderBlockRow.ShapePixels * 0.5f), middle);
            numbers[index].text = counts[shape] > 1 ? counts[shape].ToString(CultureInfo.InvariantCulture) : string.Empty;
            numbers[index].rectTransform.anchoredPosition = new Vector2(left + CommanderBlockRow.ShapePixels - NumberInset, middle - NumberDrop);
        }
    }
}
