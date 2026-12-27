using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace GroundControlRts;

/// <summary>
/// Keeps the marks on the command view's map and on the game's full map apart: units of one kind at one place are one mark with a number,
/// beside the other kinds. Only ground units, ships and parked aircraft; a flying aircraft's mark shows its heading and stays by itself.
/// </summary>
internal static class CommanderMapStacks
{
    /// <summary>The command view's map draws unit marks this much larger than the game does.</summary>
    internal const float MarkScale = 1.4f;

    private const string BadgeName = "Stack Count";
    private const float SecondsBetweenLooks = 0.25f;
    private const float ZoomStep = 0.03f;
    private const float GameIconPixels = 15f;
    private const float ParkedBelowMeters = 5f;

    private static readonly CommanderMapStackLayout Layout = new();
    private static readonly List<CommanderMapStackLayout.Mark> Marks = new();
    private static readonly List<UnitMapIcon> Icons = new();
    private static readonly Dictionary<UnitMapIcon, CommanderMapStackLayout.Mark> Placed = new();
    private static readonly Dictionary<UnitMapIcon, object?> LastFirsts = new();
    private static readonly Dictionary<UnitMapIcon, Text> Badges = new();
    private static readonly HashSet<MapIcon> Picked = new();
    private static readonly Color BadgeEdge = new(0.02f, 0.02f, 0.02f);
    private static readonly Color BadgeText = new(0.95f, 0.95f, 0.95f);

    private static float nextLook;
    private static float width = 1f;
    private static int pickedCount;

    /// <summary>
    /// How wide a vehicle's mark is on the screen. Measured, because other plugins draw the marks larger than the game does, and stacks
    /// worked out for smaller marks would cover each other.
    /// </summary>
    private static float markPixels = GameIconPixels * MarkScale;
    private static float widestSeen;

    /// <summary>Works out the stacks a few times a second, and at once when the map is zoomed or a unit is picked on it.</summary>
    internal static void Tick(DynamicMap map)
    {
        if (map.mapImage == null)
        {
            return;
        }

        float widthNow = markPixels / map.mapImage.transform.localScale.x;
        if (Time.unscaledTime < nextLook
            && Mathf.Abs(widthNow - width) < width * ZoomStep
            && map.selectedIcons.Count == pickedCount)
        {
            return;
        }

        if (widestSeen > 0f)
        {
            markPixels = widestSeen;
            widestSeen = 0f;
            widthNow = markPixels / map.mapImage.transform.localScale.x;
        }

        // The command view has its own selection, whose marks keep their number. On the game's map a picked unit is a target.
        bool commandView = CommanderPlugin.Instance?.IsCommanderModeActive == true;
        Unit? own = SceneSingleton<CombatHUD>.i?.aircraft;
        pickedCount = map.selectedIcons.Count;
        Picked.Clear();
        Picked.UnionWith(map.selectedIcons);

        nextLook = Time.unscaledTime + SecondsBetweenLooks;
        Marks.Clear();
        Icons.Clear();
        Placed.Clear();
        width = widthNow;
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
                    Kind = commandView ? (icon.iconImage.sprite, CommanderSelectionService.Instance?.IsSelected(icon.unit) == true)
                        : Picked.Contains(icon) || ReferenceEquals(icon.unit, own) ? icon
                        : icon.iconImage.sprite,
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
        Picked.Clear();
        nextLook = 0f;
        foreach (Text badge in Badges.Values)
        {
            if (badge != null)
            {
                badge.gameObject.SetActive(false);
            }
        }

        Badges.Clear();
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
    internal static void Apply(UnitMapIcon icon, float mapScale)
    {
        Transform transform = icon.iconImage.transform;
        if (icon.unit is GroundVehicle)
        {
            widestSeen = Mathf.Max(widestSeen, transform.localScale.x * mapScale);
        }

        if (!Placed.TryGetValue(icon, out CommanderMapStackLayout.Mark mark))
        {
            ShowBadge(icon, 1);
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

        ShowBadge(icon, mark.Count);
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

    /// <summary>Where the game puts the mark: an enemy where it was last seen, not where it is.</summary>
    private static Vector3 TruePlace(UnitMapIcon icon, DynamicMap map)
    {
        TrackingInfo? seen = map.HQ != null ? map.HQ.GetTrackingData(icon.unit.persistentID) : null;
        Vector3 place = (seen != null ? seen.GetPosition() : icon.unit.GlobalPosition()).AsVector3() * map.mapDisplayFactor;
        return new Vector3(place.x, place.z, 0f);
    }

    private static void ShowBadge(UnitMapIcon icon, int count)
    {
        bool known = Badges.TryGetValue(icon, out Text text);
        if (count < 2)
        {
            if (known)
            {
                text.gameObject.SetActive(false);
            }

            return;
        }

        Transform mark = icon.iconImage.transform;
        if (!known)
        {
            // One from an earlier look at the map is still there, switched off.
            Transform? earlier = mark.Find(BadgeName);
            text = earlier != null ? earlier.GetComponent<Text>() : MakeBadge(mark);
            Badges[icon] = text;
        }

        Transform badge = text.transform;
        text.gameObject.SetActive(true);

        // Upright at the same corner, also on a mark that is turned.
        badge.rotation = Quaternion.identity;
        Vector3 corner = Quaternion.Inverse(mark.localRotation) * new Vector3(0.36f, -0.36f, 0f);
        badge.localPosition = corner;
        string wanted = count > 99 ? "99+" : count.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (text.text != wanted)
        {
            text.text = wanted;
        }
    }

    private static Text MakeBadge(Transform mark)
    {
        // The mark is one unit wide, so the badge is laid out in pixels of a 32 pixel wide mark and scaled down.
        // No box behind it, only a dark edge, so that it goes with marks that are outlines themselves.
        GameObject label = new(BadgeName, typeof(RectTransform), typeof(Text), typeof(Outline));
        RectTransform rect = (RectTransform)label.transform;
        rect.SetParent(mark, false);
        rect.localScale = Vector3.one / 32f;
        rect.sizeDelta = new Vector2(32f, 20f);
        Outline edge = label.GetComponent<Outline>();
        edge.effectColor = BadgeEdge;
        edge.effectDistance = new Vector2(1.5f, 1.5f);
        Text text = label.GetComponent<Text>();
        text.font = CommanderUiTheme.TextFont;
        text.fontSize = 18;
        text.color = BadgeText;
        text.alignment = TextAnchor.MiddleCenter;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.raycastTarget = false;
        return text;
    }
}
