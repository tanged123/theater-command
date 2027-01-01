using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace GroundControlRts;

/// <summary>
/// Keeps the map's grid labels at the edges of the commander's map, at one size. The game puts them
/// where the edges of its own square map are, which is somewhere in the middle of a wider one, and
/// they shrink with a small one.
/// </summary>
[HarmonyPatch(typeof(GridLabels))]
internal static class CommanderMapGridLabelsPatches
{
    /// <summary>Everything here is in GUI units, measured from the map's edge to a label's middle.</summary>
    private const float EdgeInset = 14f;

    /// <summary>From the row (or column) of the large squares to that of the small ones.</summary>
    private const float MinorRow = 17f;
    private const float MinorColumn = 21f;
    private const float LabelSize = 15f;
    private const float CursorSize = 17f;

    /// <summary>The corner where the row and the column meet belongs to the letters, so they can't overlap.</summary>
    private const float Corner = EdgeInset + 14f;

    /// <summary>Less room than this, and labels run into each other.</summary>
    private const float MajorRoom = 20f;
    private const float MinorRoom = 26f;

    /// <summary>The font size the game gives the labels.</summary>
    private const float GameLabelSize = 24f;

    private static readonly AccessTools.FieldRef<GridLabels, float> PreviousScale =
        AccessTools.FieldRefAccess<GridLabels, float>("previousMapInverseScale");

    private static bool applied;
    private static Vector3 cursorPlace;
    private static Vector3 cursorScale;
    private static Vector3 aircraftPlace;
    private static Vector3 aircraftScale;

    /// <summary>How far down the row of numbers reaches, so that the map's buttons can start below it.</summary>
    internal static float RowHeight => EdgeInset * 2f;

    [HarmonyPatch(nameof(GridLabels.GridLabels_OnMapChanged))]
    [HarmonyPrefix]
    private static void BeforeLabels(
        GridLabels __instance,
        Text[] ___listHorizontal,
        Text[] ___listVertical,
        Text[] ___listHorizontalMinor,
        Text[] ___listVerticalMinor,
        Text ___gridToolTip,
        Text ___gridAircraft)
    {
        if (CommanderTacticalMapService.Instance?.IsOpen != true)
        {
            Restore(__instance, ___listHorizontal, ___listVertical, ___listHorizontalMinor, ___listVerticalMinor, ___gridToolTip, ___gridAircraft);
        }
    }

    /// <summary>The game opens or closes the map, and then places the words in the corner itself.</summary>
    [HarmonyPatch(nameof(GridLabels.Maximize))]
    [HarmonyPrefix]
    private static void BeforeMaximize(
        GridLabels __instance,
        Text[] ___listHorizontal,
        Text[] ___listVertical,
        Text[] ___listHorizontalMinor,
        Text[] ___listVerticalMinor,
        Text ___gridToolTip,
        Text ___gridAircraft)
    {
        Restore(__instance, ___listHorizontal, ___listVertical, ___listHorizontalMinor, ___listVerticalMinor, ___gridToolTip, ___gridAircraft);
    }

    [HarmonyPatch(nameof(GridLabels.GridLabels_OnMapChanged))]
    [HarmonyPostfix]
    private static void AfterLabels(
        Text[] ___listHorizontal,
        Text[] ___listVertical,
        Text[] ___listHorizontalMinor,
        Text[] ___listVerticalMinor,
        GameObject ___minorParent,
        Text ___gridToolTip,
        Text ___gridAircraft)
    {
        DynamicMap? map = SceneSingleton<DynamicMap>.i;
        if (map == null
            || map.mapImage == null
            || SceneSingleton<MapOptions>.i?.showGridLabels != true
            || CommanderTacticalMapService.Instance is not CommanderTacticalMapService service
            || !service.TryGetOpenMapRect(out Rect window))
        {
            return;
        }

        Vector2 half = ((RectTransform)map.transform).rect.size * 0.5f;
        Transform image = map.mapImage.transform;
        float zoom = image.localScale.x;
        if (window.width <= 0f || half.x <= 0f || zoom <= 0f)
        {
            return;
        }

        if (!applied)
        {
            applied = true;
            cursorPlace = ___gridToolTip.transform.localPosition;
            cursorScale = ___gridToolTip.transform.localScale;
            aircraftPlace = ___gridAircraft.transform.localPosition;
            aircraftScale = ___gridAircraft.transform.localScale;
        }

        // The map's own units in one GUI unit.
        float unit = half.x * 2f / window.width;
        Vector2 middle = image.localPosition;
        float room = 10000f * map.mapDisplayFactor * zoom / unit;
        bool minors = ___minorParent.activeSelf && room / 10f >= MinorRoom;
        int step = Mathf.Max(1, Mathf.CeilToInt(MajorRoom / Mathf.Max(room, 1f)));

        float cornerX = Corner + (minors ? MinorColumn + 6f : 0f);
        float right = window.width - 8f;
        float height = half.y * 2f / unit;
        float scale = LabelSize / GameLabelSize * unit / zoom;

        float top = (half.y - (EdgeInset * unit) - middle.y) / zoom;
        float left = ((EdgeInset * unit) - half.x - middle.x) / zoom;
        for (int i = 0; i < ___listHorizontal.Length; i++)
        {
            float x = FromLeft(___listHorizontal[i]);
            Place(___listHorizontal[i], null, top, scale, i % step == 0 && x > cornerX && x < right);
        }

        for (int i = 0; i < ___listVertical.Length; i++)
        {
            float y = FromTop(___listVertical[i]);
            Place(___listVertical[i], left, null, scale, i % step == 0 && y > 8f && y < height - 8f);
        }

        // The small squares' numbers share their row with the map's buttons.
        float free = service.ToolsLeft - window.x - 12f;
        top -= MinorRow * unit / zoom;
        left += MinorColumn * unit / zoom;
        for (int i = 0; i < ___listHorizontalMinor.Length; i++)
        {
            float x = FromLeft(___listHorizontalMinor[i]);
            float y = FromTop(___listVerticalMinor[i]);
            Place(___listHorizontalMinor[i], null, top, scale, minors && x > cornerX && x < free);
            Place(___listVerticalMinor[i], left, null, scale, minors && y > 8f && y < height - 8f);
        }

        // The square under the cursor, in the corner, over the one the player's own aircraft is in.
        float corner = half.x - (10f * unit);
        float line = (14f * unit) - half.y;
        PlaceCorner(___gridAircraft, corner, line, unit);
        PlaceCorner(___gridToolTip, corner, ___gridAircraft.enabled ? line + (20f * unit) : line, unit);

        float FromLeft(Text label)
        {
            return ((label.transform.localPosition.x * zoom) + middle.x + half.x) / unit;
        }

        float FromTop(Text label)
        {
            return (half.y - middle.y - (label.transform.localPosition.y * zoom)) / unit;
        }
    }

    private static void Place(Text label, float? x, float? y, float scale, bool shown)
    {
        if (label.enabled != shown)
        {
            label.enabled = shown;
        }

        if (!shown)
        {
            return;
        }

        Transform transform = label.transform;
        Vector3 place = transform.localPosition;
        Move(transform, new Vector3(x ?? place.x, y ?? place.y, place.z), scale);
    }

    private static void PlaceCorner(Text label, float x, float y, float unit)
    {
        Move(label.transform, new Vector3(x, y, 0f), CursorSize / Mathf.Max(label.fontSize, 1) * unit);
    }

    /// <summary>Only when it changes, because every move makes the game lay the label out again.</summary>
    private static void Move(Transform transform, Vector3 place, float scale)
    {
        if (transform.localPosition != place)
        {
            transform.localPosition = place;
        }

        if (!Mathf.Approximately(transform.localScale.x, scale))
        {
            transform.localScale = Vector3.one * scale;
        }
    }

    /// <summary>Leaves the labels to the game again, for its own map.</summary>
    private static void Restore(
        GridLabels labels,
        Text[] horizontal,
        Text[] vertical,
        Text[] horizontalMinor,
        Text[] verticalMinor,
        Text cursor,
        Text aircraft)
    {
        if (!applied)
        {
            return;
        }

        applied = false;
        Show(horizontal);
        Show(vertical);
        Show(horizontalMinor);
        Show(verticalMinor);
        cursor.transform.localPosition = cursorPlace;
        cursor.transform.localScale = cursorScale;
        aircraft.transform.localPosition = aircraftPlace;
        aircraft.transform.localScale = aircraftScale;

        // The game places its labels only after a change, so this makes one.
        PreviousScale(labels) = float.MinValue;
    }

    private static void Show(Text[] labels)
    {
        for (int i = 0; i < labels.Length; i++)
        {
            if (labels[i] != null)
            {
                labels[i].enabled = true;
            }
        }
    }
}
