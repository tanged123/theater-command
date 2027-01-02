using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace GroundControlRts;

/// <summary>
/// Keeps the marks on the command view's map and on the game's full map apart: units of one side that would touch are one mark.
/// Ground units show one shape per type of vehicle, each with its number. Ships and parked aircraft keep the game's mark of their most common
/// kind, with one number. A flying aircraft's mark shows its heading and stays by itself. On the game's map a vehicle by itself keeps the
/// game's mark too, and so do targets and the player's own aircraft, whatever stands beside them.
/// </summary>
internal static class CommanderMapStacks
{
    /// <summary>The command view's map draws unit marks this much larger than the game does.</summary>
    internal const float MarkScale = 1.4f;

    /// <summary>The width of the game's own mark for a vehicle, where a group's shape takes <see cref="CommanderBlockRow.PicturePixels"/>.</summary>
    private const float GameMarkPixels = 15f;

    private const float SecondsBetweenLooks = 0.25f;
    private const float ZoomStep = 0.03f;
    private const float ParkedBelowMeters = 5f;

    /// <summary>Units with a shape and those without never share a group.</summary>
    private const int ClassWithoutShape = 6;

    /// <summary>Nor do units that the target filters of the game's map leave out with those that can be picked.</summary>
    private const int ClassFilteredOut = 12;

    private static readonly CommanderMarkLayout Layout = new();
    private static readonly List<CommanderMarkLayout.Mark> Marks = new();
    private static readonly Dictionary<UnitMapIcon, Text> Badges = new();
    private static readonly HashSet<MapIcon> Picked = new();

    /// <summary>Marks inside a group on the game's map, where they must not be picked in place of the group's own mark.</summary>
    private static readonly HashSet<UnitMapIcon> Muted = new();
    private static readonly Dictionary<(Sprite Symbol, bool Vehicle), int> ShapeBySymbol = new();

    private static Dictionary<UnitMapIcon, CommanderMarkLayout.Mark> placed = new();
    private static Dictionary<UnitMapIcon, CommanderMarkLayout.Mark> placedBefore = new();
    private static float nextLook;
    private static float width = 1f;
    private static int pickedCount;
    private static bool forCommandView;

    /// <summary>Works out the groups a few times a second, and at once when the map is zoomed or a unit is picked on it.</summary>
    /// <param name="map">The map, which is open.</param>
    /// <param name="commandView">Whether it is the command view's map and not the game's own.</param>
    internal static void Tick(DynamicMap map, bool commandView)
    {
        if (map.mapImage == null)
        {
            return;
        }

        if (commandView != forCommandView)
        {
            Clear();
            forCommandView = commandView;
        }

        float mapScale = map.mapImage.transform.localScale.x;
        float widthNow = CommanderBlockRow.PicturePixels * SceneSingleton<MapOptions>.i.iconSize / mapScale;
        if (Time.unscaledTime < nextLook
            && Mathf.Abs(widthNow - width) < width * ZoomStep
            && map.selectedIcons.Count == pickedCount)
        {
            return;
        }

        // The command view has its own selection. On the game's map a picked unit is a target.
        Unit? own = SceneSingleton<CombatHUD>.i?.aircraft;
        TargetListSelector? filters = commandView ? null : SceneSingleton<TargetListSelector>.i;
        pickedCount = map.selectedIcons.Count;
        Picked.Clear();
        Picked.UnionWith(map.selectedIcons);

        nextLook = Time.unscaledTime + CommanderScheduler.LookInterval(SecondsBetweenLooks);
        Marks.Clear();
        (placed, placedBefore) = (placedBefore, placed);
        placed.Clear();
        width = widthNow;
        CommanderMapBlocks.BeginLook(map);
        for (int i = 0; i < map.mapIcons.Count; i++)
        {
            if (map.mapIcons[i] is not UnitMapIcon icon || icon == null || icon.iconImage == null)
            {
                continue;
            }

            if (icon.unit is Building)
            {
                CommanderMapBlocks.PutBelow(icon);
            }
            else if (CanStack(icon))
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
                mark.Shape = ShapeOf(icon.unit);
                mark.Class += mark.Shape == CommanderBlockRow.NoShape ? ClassWithoutShape : 0;
                mark.Class += filters != null && filters.CheckExclusions(icon.unit) ? ClassFilteredOut : 0;
                mark.Kind = icon.unit.definition.mapIcon;
                mark.Position = new Vector2(place.x, place.y) / width;
                Marks.Add(mark);
                placed[icon] = mark;
            }
            else
            {
                Mute(icon, muted: false);
            }
        }

        // The game's marks may stand side by side; shapes and their numbers need the gap that a layout leaves by itself.
        Layout.SingleVehicle = commandView ? 1f : GameMarkPixels / (CommanderBlockRow.PicturePixels * CommanderMarkLayout.JoinDistance);
        Layout.Arrange(Marks);

        // At once and not with the marks' own updates, which take several frames to get round.
        foreach (KeyValuePair<UnitMapIcon, CommanderMarkLayout.Mark> pair in placed)
        {
            CommanderMarkLayout.Mark mark = pair.Value;
            if (mark.Shape != CommanderBlockRow.NoShape && mark.Lead == mark && (commandView || mark.Count > 1))
            {
                CommanderMapBlocks.Show(pair.Key, mark.Shapes!, PlaceOf(mark), mapScale, clickable: !commandView);
            }
        }

        CommanderMapBlocks.EndLook();
        foreach (KeyValuePair<UnitMapIcon, CommanderMarkLayout.Mark> pair in placed)
        {
            CommanderMarkLayout.Mark mark = pair.Value;
            int drawnFor = mark.Lead == mark ? mark.Count : 0;
            if (mark.DrawnFor != drawnFor)
            {
                mark.DrawnFor = drawnFor;
                Mute(pair.Key, drawnFor == 0 && !commandView);
                pair.Key.UpdateIcon(map.mapDisplayFactor, 1f / mapScale, map.mapImage.transform, mapMaximized: true);
            }
        }
    }

    /// <summary>The map closed: every mark goes back to its own place at its next update.</summary>
    internal static void Clear()
    {
        Marks.Clear();
        placed.Clear();
        placedBefore.Clear();
        nextLook = 0f;
        Picked.Clear();
        foreach (UnitMapIcon icon in Muted)
        {
            if (icon != null && icon.iconImage != null)
            {
                icon.iconImage.raycastTarget = true;
            }
        }

        Muted.Clear();
        CommanderMapBlocks.Clear();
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
        if (!placed.TryGetValue(icon, out CommanderMarkLayout.Mark mark))
        {
            ShowBadge(icon, 1, mapScale);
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
            transform.localPosition = PlaceOf(mark);
        }

        if (mark.Shape != CommanderBlockRow.NoShape)
        {
            CommanderMapBlocks.Follow(icon, transform.localPosition, mapScale);
            return;
        }

        ShowBadge(icon, mark.Count, mapScale);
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

    /// <summary>Takes a mark out of the game's reach, or gives it back. A target's mark is out of reach by the game's own doing.</summary>
    private static void Mute(UnitMapIcon icon, bool muted)
    {
        if (muted ? Muted.Add(icon) : Muted.Remove(icon))
        {
            icon.iconImage.raycastTarget = !muted && !Picked.Contains(icon);
        }
    }

    private static bool CanStack(UnitMapIcon icon)
    {
        Unit? unit = icon.unit;
        if (unit == null || !icon.gameObject.activeInHierarchy || unit is Building || unit is Missile)
        {
            return false;
        }

        // NO Infantry only makes the mark of a squad on the road clear, so it still looks like one that is there.
        return !CommanderRiders.IsRiding(unit, out _) && !FliesAlone(unit);
    }

    /// <summary>Where the game puts the mark: an enemy where it was last seen, not where it is.</summary>
    private static Vector3 TruePlace(UnitMapIcon icon, DynamicMap map)
    {
        TrackingInfo? seen = map.HQ != null ? map.HQ.GetTrackingData(icon.unit.persistentID) : null;
        Vector3 place = (seen != null ? seen.GetPosition() : icon.unit.GlobalPosition()).AsVector3() * map.mapDisplayFactor;
        return new Vector3(place.x, place.z, 0f);
    }

    /// <summary>Where the group of a mark stands on the map.</summary>
    private static Vector3 PlaceOf(CommanderMarkLayout.Mark mark)
    {
        return new Vector3(mark.Middle.x * width, mark.Middle.y * width, 0f);
    }

    private static int ShapeOf(Unit unit)
    {
        Sprite? symbol = unit.definition.mapIcon;
        return unit is Aircraft or Ship ? CommanderBlockRow.NoShape : ShapeOf(symbol, unit is GroundVehicle);
    }

    /// <summary>Remembered for each picture, because reading a picture's name makes a new text every time.</summary>
    private static int ShapeOf(Sprite? symbol, bool vehicle)
    {
        if (symbol == null)
        {
            return CommanderBlockRow.ShapeOf(null, vehicle);
        }

        if (!ShapeBySymbol.TryGetValue((symbol, vehicle), out int shape))
        {
            shape = CommanderBlockRow.ShapeOf(symbol.name, vehicle);
            ShapeBySymbol[(symbol, vehicle)] = shape;
        }

        return shape;
    }

    private static void ShowBadge(UnitMapIcon icon, int count, float mapScale)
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
            text = CommanderMarkBadge.For(mark, 1f, onMap: true);
            Badges[icon] = text;
        }

        CommanderMarkBadge.Show(text, mark, 1f, count);

        // A ship's mark is larger than a vehicle's, but its number is not: every number is as large as those in the rows.
        MapOptions? options = SceneSingleton<MapOptions>.i;
        float wanted = icon.transform.parent.lossyScale.x * (options != null ? options.iconSize : 1f) / mapScale;
        text.transform.localScale = Vector3.one * (wanted / Mathf.Max(mark.lossyScale.x, 0.0001f));
    }
}
