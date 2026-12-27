using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace GroundControlRts;

/// <summary>
/// Keeps the marks on the command view's map apart: units of one kind at one place are one mark with a number, beside the other kinds. Only
/// ground units, ships and parked aircraft; a flying aircraft's mark shows its heading and stays by itself.
/// </summary>
internal static class CommanderMapStacks
{
    /// <summary>The command view's map draws unit marks this much larger than the game does.</summary>
    internal const float MarkScale = 1.4f;

    private const string BadgeName = "Stack Count";
    private const float SecondsBetweenLooks = 0.25f;
    private const float GameIconPixels = 15f;
    private const float ParkedBelowMeters = 5f;

    private static readonly CommanderMapStackLayout Layout = new();
    private static readonly List<CommanderMapStackLayout.Mark> Marks = new();
    private static readonly List<UnitMapIcon> Icons = new();
    private static readonly Dictionary<UnitMapIcon, CommanderMapStackLayout.Mark> Placed = new();
    private static readonly Dictionary<UnitMapIcon, object?> LastFirsts = new();
    private static readonly Color BadgeBack = new(0.086f, 0.094f, 0.106f);
    private static readonly Color BadgeText = new(0.95f, 0.95f, 0.95f);

    private static float nextLook;
    private static float width = 1f;

    /// <summary>Works out the stacks a few times a second.</summary>
    internal static void Tick(DynamicMap map)
    {
        if (Time.unscaledTime < nextLook || map.mapImage == null)
        {
            return;
        }

        nextLook = Time.unscaledTime + SecondsBetweenLooks;
        Marks.Clear();
        Icons.Clear();
        Placed.Clear();
        width = MarkWidth(map);
        for (int i = 0; i < map.mapIcons.Count; i++)
        {
            if (map.mapIcons[i] is UnitMapIcon icon && icon != null && icon.iconImage != null && CanStack(icon))
            {
                // The game's own place, not the drawn one: a mark moved into a row must not count as standing there.
                Vector3 place = TruePlace(icon, map);
                LastFirsts.TryGetValue(icon, out object? lastFirst);
                CommanderMapStackLayout.Mark mark = new()
                {
                    Owner = icon,
                    Side = icon.unit.NetworkHQ,
                    Kind = (icon.iconImage.sprite, CommanderSelectionService.Instance?.IsSelected(icon.unit) == true),
                    LastFirst = lastFirst,
                    Position = new Vector2(place.x, place.y) / width,
                };
                Marks.Add(mark);
                Icons.Add(icon);
                Placed[icon] = mark;
            }
        }

        Layout.Arrange(Marks);
        LastFirsts.Clear();
        for (int i = 0; i < Marks.Count; i++)
        {
            LastFirsts[Icons[i]] = Marks[i].First;
        }
    }

    /// <summary>The map closed: every mark goes back to its own place at its next update.</summary>
    internal static void Clear()
    {
        Marks.Clear();
        Icons.Clear();
        Placed.Clear();
        LastFirsts.Clear();
        nextLook = 0f;
    }

    /// <summary>Another mark stands for this one, so it is neither drawn nor clicked.</summary>
    internal static bool IsFolded(MapIcon icon)
    {
        return icon is UnitMapIcon unitIcon && Placed.TryGetValue(unitIcon, out CommanderMapStackLayout.Mark mark) && Icons[mark.Lead] != unitIcon;
    }

    /// <summary>Collects the units a mark stands for, itself included.</summary>
    internal static void CollectUnits(UnitMapIcon icon, List<Unit> units)
    {
        units.Clear();
        if (!Placed.TryGetValue(icon, out CommanderMapStackLayout.Mark wanted))
        {
            units.Add(icon.unit);
            return;
        }

        for (int i = 0; i < Marks.Count; i++)
        {
            if (Marks[i].Lead == wanted.Lead && Icons[i] != null && Icons[i].unit != null)
            {
                units.Add(Icons[i].unit);
            }
        }
    }

    /// <summary>Draws one mark the way the stacks want it, after the game has placed it.</summary>
    internal static void Apply(UnitMapIcon icon, bool commandMap)
    {
        Transform transform = icon.iconImage.transform;
        if (!commandMap || !Placed.TryGetValue(icon, out CommanderMapStackLayout.Mark mark))
        {
            ShowBadge(transform, 1);
            return;
        }

        CommanderMapStackLayout.Mark lead = Marks[mark.Lead];
        if (lead.Moved)
        {
            // In the width of the last look: a zoom since then has not moved the places yet.
            transform.localPosition = new Vector3(lead.Drawn.x * width, lead.Drawn.y * width, 0f);
        }

        if (Icons[mark.Lead] != icon)
        {
            transform.localScale = Vector3.zero;
            return;
        }

        ShowBadge(transform, mark.Count);
    }

    private static bool CanStack(UnitMapIcon icon)
    {
        Unit? unit = icon.unit;
        if (unit == null || !icon.gameObject.activeInHierarchy || unit is Building || unit is Missile)
        {
            return false;
        }

        return unit is not Aircraft aircraft || (aircraft.radarAlt < ParkedBelowMeters && !CommanderAces.IsAce(aircraft));
    }

    private static float MarkWidth(DynamicMap map)
    {
        return GameIconPixels * MarkScale * SceneSingleton<MapOptions>.i.iconSize / map.mapImage.transform.localScale.x;
    }

    /// <summary>Where the game puts the mark: an enemy where it was last seen, not where it is.</summary>
    private static Vector3 TruePlace(UnitMapIcon icon, DynamicMap map)
    {
        TrackingInfo? seen = map.HQ != null ? map.HQ.GetTrackingData(icon.unit.persistentID) : null;
        Vector3 place = (seen != null ? seen.GetPosition() : icon.unit.GlobalPosition()).AsVector3() * map.mapDisplayFactor;
        return new Vector3(place.x, place.z, 0f);
    }

    private static void ShowBadge(Transform mark, int count)
    {
        Transform? badge = mark.Find(BadgeName);
        if (count < 2)
        {
            if (badge != null && badge.gameObject.activeSelf)
            {
                badge.gameObject.SetActive(false);
            }

            return;
        }

        if (badge == null)
        {
            badge = MakeBadge(mark);
        }

        if (!badge.gameObject.activeSelf)
        {
            badge.gameObject.SetActive(true);
        }

        // Upright at the same corner, also on a mark that is turned.
        badge.rotation = Quaternion.identity;
        Vector3 corner = Quaternion.Inverse(mark.localRotation) * new Vector3(0.36f, -0.36f, 0f);
        badge.localPosition = corner;
        Text text = badge.GetComponentInChildren<Text>(true);
        string wanted = count > 99 ? "99+" : count.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (text.text != wanted)
        {
            text.text = wanted;
            ((RectTransform)badge).sizeDelta = new Vector2(6f + (9f * wanted.Length), 18f);
        }
    }

    private static Transform MakeBadge(Transform mark)
    {
        // The mark is one unit wide, so the badge is laid out in pixels of a 32 pixel wide mark and scaled down.
        GameObject back = new(BadgeName, typeof(RectTransform), typeof(Image));
        RectTransform rect = (RectTransform)back.transform;
        rect.SetParent(mark, false);
        rect.localScale = Vector3.one / 32f;
        Image image = back.GetComponent<Image>();
        image.color = BadgeBack;
        image.raycastTarget = false;

        GameObject label = new("Number", typeof(RectTransform), typeof(Text));
        RectTransform area = (RectTransform)label.transform;
        area.SetParent(rect, false);
        area.anchorMin = Vector2.zero;
        area.anchorMax = Vector2.one;
        area.offsetMin = Vector2.zero;
        area.offsetMax = Vector2.zero;
        Text text = label.GetComponent<Text>();
        text.font = CommanderUiTheme.TextFont;
        text.fontSize = 18;
        text.color = BadgeText;
        text.alignment = TextAnchor.MiddleCenter;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.raycastTarget = false;
        return rect;
    }
}
