using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace GroundControlRts;

/// <summary>
/// Keeps the marks on the command view's map and on the game's full map apart: units of one side that would touch are one mark,
/// with the symbol of the most common kind and a number. Only ground units, ships and parked aircraft; a flying aircraft's mark shows its heading and stays by itself.
/// </summary>
internal static class CommanderMapStacks
{
    /// <summary>The command view's map draws unit marks this much larger than the game does.</summary>
    internal const float MarkScale = 1.4f;

    private const float SecondsBetweenLooks = 0.25f;
    private const float ZoomStep = 0.03f;
    private const float GameIconPixels = 15f;
    private const float ParkedBelowMeters = 5f;

    private static readonly CommanderMarkLayout Layout = new();
    private static readonly List<CommanderMarkLayout.Mark> Marks = new();
    private static readonly Dictionary<UnitMapIcon, Text> Badges = new();
    private static readonly HashSet<MapIcon> Picked = new();

    private static Dictionary<UnitMapIcon, CommanderMarkLayout.Mark> placed = new();
    private static Dictionary<UnitMapIcon, CommanderMarkLayout.Mark> placedBefore = new();
    private static float nextLook;
    private static float width = 1f;
    private static int pickedCount;

    /// <summary>
    /// How wide a vehicle's mark is on the screen. Measured, because other plugins draw the marks larger than the game does, and groups
    /// worked out for smaller marks would cover each other.
    /// </summary>
    private static float markPixels = GameIconPixels * MarkScale;
    private static float widestSeen;

    /// <summary>Works out the groups a few times a second, and at once when the map is zoomed or a unit is picked on it.</summary>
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
        (placed, placedBefore) = (placedBefore, placed);
        placed.Clear();
        width = widthNow;
        for (int i = 0; i < map.mapIcons.Count; i++)
        {
            if (map.mapIcons[i] is UnitMapIcon icon && icon != null && icon.iconImage != null && CanStack(icon))
            {
                // The game's own place, not the drawn one: a mark moved to its group's middle must not count as standing there.
                Vector3 place = TruePlace(icon, map);
                if (!placedBefore.TryGetValue(icon, out CommanderMarkLayout.Mark mark))
                {
                    mark = new CommanderMarkLayout.Mark();
                }

                mark.Side = icon.unit.NetworkHQ;
                mark.Class = ClassOf(icon.unit, commandView && CommanderSelectionService.Instance?.IsSelected(icon.unit) == true);
                mark.Alone = !commandView && (Picked.Contains(icon) || ReferenceEquals(icon.unit, own));
                mark.Kind = icon.iconImage.sprite;
                mark.Position = new Vector2(place.x, place.y) / width;
                Marks.Add(mark);
                placed[icon] = mark;
            }
        }

        Layout.Arrange(Marks);
    }

    /// <summary>The map closed: every mark goes back to its own place at its next update.</summary>
    internal static void Clear()
    {
        Marks.Clear();
        placed.Clear();
        placedBefore.Clear();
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
        return icon is UnitMapIcon unitIcon && placed.TryGetValue(unitIcon, out CommanderMarkLayout.Mark mark) && mark.Lead != mark;
    }

    /// <summary>Collects the units a mark stands for, itself included.</summary>
    internal static void CollectUnits(UnitMapIcon icon, List<Unit> units)
    {
        units.Clear();
        if (!placed.TryGetValue(icon, out CommanderMarkLayout.Mark wanted))
        {
            units.Add(icon.unit);
            return;
        }

        foreach (KeyValuePair<UnitMapIcon, CommanderMarkLayout.Mark> pair in placed)
        {
            if (pair.Value.Lead == wanted.Lead && pair.Key != null && pair.Key.unit != null)
            {
                units.Add(pair.Key.unit);
            }
        }
    }

    /// <summary>Draws one mark the way the groups want it, after the game has placed it.</summary>
    internal static void Apply(UnitMapIcon icon, float mapScale)
    {
        Transform transform = icon.iconImage.transform;
        if (icon.unit is GroundVehicle)
        {
            widestSeen = Mathf.Max(widestSeen, transform.localScale.x * mapScale);
        }

        if (!placed.TryGetValue(icon, out CommanderMarkLayout.Mark mark))
        {
            ShowBadge(icon, 1);
            return;
        }

        if (mark.Lead != mark)
        {
            transform.localScale = Vector3.zero;
            return;
        }

        if (mark.Count > 1)
        {
            // In the width of the last look: a zoom since then has not moved the places yet.
            transform.localPosition = new Vector3(mark.Middle.x * width, mark.Middle.y * width, 0f);
        }

        ShowBadge(icon, mark.Count);
    }

    /// <summary>Which units may share a mark: not a parked aircraft with a tank, a ship with a truck or a selected unit with others.</summary>
    internal static int ClassOf(Unit unit, bool selected)
    {
        return (unit is Aircraft ? 1 : unit is Ship ? 2 : 0) + (selected ? 3 : 0);
    }

    /// <summary>An aircraft in the air has a mark of its own, and so has an ace.</summary>
    internal static bool FliesAlone(Unit unit)
    {
        return unit is Aircraft aircraft && (aircraft.radarAlt >= ParkedBelowMeters || CommanderAces.IsAce(aircraft));
    }

    private static bool CanStack(UnitMapIcon icon)
    {
        Unit? unit = icon.unit;
        if (unit == null || !icon.gameObject.activeInHierarchy || unit is Building || unit is Missile)
        {
            return false;
        }

        return !FliesAlone(unit);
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
            text = CommanderMarkBadge.For(mark, 1f);
            Badges[icon] = text;
        }

        CommanderMarkBadge.Show(text, mark, 1f, count);
    }
}
