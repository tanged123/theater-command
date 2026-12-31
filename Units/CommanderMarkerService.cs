using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace GroundControlRts;

internal sealed class CommanderMarkerService : ICommanderActivate, ICommanderDeactivate, ICommanderTickActive
{
    private const float RefreshIntervalSeconds = 1f;
    private const float GroupingSeconds = 0.2f;
    private const float SightingLogSeconds = 120f;

    /// <summary>While units come into view the groups are worked out more often, but not in every frame.</summary>
    private const float SoonestGroupingSeconds = 0.08f;

    /// <summary>A mark's width in pixels while there is none to measure.</summary>
    private const float UsualWidth = 40f;

    private readonly CommanderSelectionService selectionService;
    private readonly Dictionary<Unit, CommanderMarkerView> markerViews = new();
    private readonly HashSet<Unit> currentUnits = new();
    private readonly List<Unit> unitsToRemove = new();
    private readonly CommanderMarkLayout layout = new();
    private readonly List<CommanderMarkLayout.Mark> marks = new();
    private readonly Dictionary<CommanderMarkLayout.Mark, CommanderMarkerView> viewsByMark = new();
    private float markWidth = UsualWidth;
    private float nextGrouping;
    private float soonestGrouping;
    private float nextSightingLog;
    private int foundAgain;
    private FactionHQ? boundHq;
    private Transform? markerRoot;
    private float nextRefreshTime;

    internal CommanderMarkerService(CommanderSelectionService selectionService)
    {
        this.selectionService = selectionService;
        Instance = this;
    }

    internal static CommanderMarkerService? Instance { get; private set; }

    public void Activate()
    {
        nextRefreshTime = CommanderScheduler.StaggerRealtime("markers.bindings", RefreshIntervalSeconds, 0.35f);
        EnsureMarkerRoot();
        RefreshBindings();
        SyncExistingUnits();
    }

    public void Deactivate()
    {
        CommanderRadarExposure.Reset();
        UnbindHq();
        ClearViews();
        DestroyMarkerRoot();
    }

    public void TickActive()
    {
        EnsureMarkerRoot();

        if (CommanderScheduler.IsDueRealtime(ref nextRefreshTime, RefreshIntervalSeconds))
        {
            RefreshBindings();
            SyncExistingUnits();
        }
    }

    /// <summary>Every unit whose world marker currently sits inside a screen-space rectangle.</summary>
    internal void CollectUnitsInScreenRect(Rect screenRect, List<Unit> units)
    {
        foreach (KeyValuePair<Unit, CommanderMarkerView> pair in markerViews)
        {
            if (!pair.Value.TryGetScreenPosition(out Vector2 screenPosition)
                || !screenRect.Contains(screenPosition))
            {
                continue;
            }

            Unit unit = CommanderSamSiteCoreRegistry.ResolveSelection(pair.Key) ?? pair.Key;
            if (!units.Contains(unit))
            {
                units.Add(unit);
            }
        }
    }

    /// <summary>Every friendly aircraft with a marker, on screen or not.</summary>
    internal void CopyFriendlyAircraft(List<Aircraft> aircraftList)
    {
        aircraftList.Clear();
        foreach (KeyValuePair<Unit, CommanderMarkerView> pair in markerViews)
        {
            if (pair.Value.IsFriendlyMarker() && pair.Key is Aircraft aircraft && aircraft != null)
            {
                aircraftList.Add(aircraft);
            }
        }
    }

    internal bool TryGetMarkerUnitAt(Vector2 screenPosition, out Unit unit)
    {
        bool hit = TryGetMarkerAt(screenPosition, out KeyValuePair<Unit, CommanderMarkerView> marker);
        unit = hit ? CommanderSamSiteCoreRegistry.ResolveSelection(marker.Key) ?? marker.Key : null!;
        return hit;
    }

    /// <summary>Every unit that the mark at a place stands for; empty when there is no mark.</summary>
    internal void CollectUnitsAt(Vector2 screenPosition, List<Unit> units)
    {
        units.Clear();
        if (!TryGetMarkerAt(screenPosition, out KeyValuePair<Unit, CommanderMarkerView> marker))
        {
            return;
        }

        foreach (KeyValuePair<Unit, CommanderMarkerView> pair in markerViews)
        {
            bool inside = ReferenceEquals(pair.Value, marker.Value)
                || (marker.Value.Mark != null && pair.Value.Mark?.Lead == marker.Value.Mark && pair.Value.OnScreen);
            Unit unit = inside ? CommanderSamSiteCoreRegistry.ResolveSelection(pair.Key) ?? pair.Key : pair.Key;
            if (inside && !units.Contains(unit))
            {
                units.Add(unit);
            }
        }
    }

    /// <summary>Puts every mark on its unit. Runs once a frame, after the camera has moved.</summary>
    internal void PlaceMarkers()
    {
        Camera? camera = SceneSingleton<CameraStateManager>.i?.mainCamera;
        if (camera == null || markerRoot == null)
        {
            return;
        }

        bool newcomers = false;
        CommanderMarkCamera view = new(camera, markWidth);
        unitsToRemove.Clear();
        foreach (KeyValuePair<Unit, CommanderMarkerView> pair in markerViews)
        {
            if (!CommanderGameAccess.ShouldRetainCommanderMarker(pair.Key, boundHq))
            {
                unitsToRemove.Add(pair.Key);
                continue;
            }

            Unit selectedUnit = CommanderSamSiteCoreRegistry.ResolveSelection(pair.Key) ?? pair.Key;
            bool selected = selectionService.IsSelected(selectedUnit);
            CommanderMarkerView marker = pair.Value;
            if (marker.Mark == null)
            {
                marker.Update(in view, selected);
                foundAgain += marker.TakeFoundAgain() ? 1 : 0;
                continue;
            }

            marker.Locate(in view, selected);
            foundAgain += marker.TakeFoundAgain() ? 1 : 0;
            int kind = CommanderMapStacks.ClassOf(pair.Key, selected);
            newcomers |= marker.OnScreen && (marker.Mark.Lead == null || marker.Mark.Class != kind);
            marker.Mark.Class = kind;
        }

        for (int i = 0; i < unitsToRemove.Count; i++)
        {
            RemoveMarker(unitsToRemove[i]);
        }

        float now = Time.unscaledTime;
        if (now >= nextGrouping || (now >= soonestGrouping && newcomers) || LostLead())
        {
            GroupMarks();
            nextGrouping = now + CommanderScheduler.LookInterval(GroupingSeconds);
            soonestGrouping = now + SoonestGroupingSeconds;
        }

        DrawShared();
        LogSightings(now);
    }

    private bool TryGetMarkerAt(Vector2 screenPosition, out KeyValuePair<Unit, CommanderMarkerView> marker)
    {
        marker = default;
        float nearestDistance = float.MaxValue;

        foreach (KeyValuePair<Unit, CommanderMarkerView> pair in markerViews)
        {
            if (!pair.Value.TryHit(screenPosition, out float hitDistance))
            {
                continue;
            }

            if (hitDistance < nearestDistance)
            {
                nearestDistance = hitDistance;
                marker = pair;
            }
        }

        return nearestDistance < float.MaxValue;
    }

    /// <summary>Says how often enemies were lost and found again, which used to make their marks blink.</summary>
    private void LogSightings(float now)
    {
        if (now < nextSightingLog)
        {
            return;
        }

        if (foundAgain > 0)
        {
            CommanderPlugin.Log.LogInfo($"Unit marks: {foundAgain} times an enemy was lost and found again in the last two minutes or so, {markerViews.Count} marks now.");
        }

        foundAgain = 0;
        nextSightingLog = now + SightingLogSeconds;
    }

    /// <summary>A mark that stands for others left the screen, so they need another one now.</summary>
    private bool LostLead()
    {
        foreach (CommanderMarkerView view in markerViews.Values)
        {
            if (view.OnScreen && view.Standing is CommanderMarkerView standing && !standing.OnScreen)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The usual width of the shared marks in pixels. It follows the game's "Unit icon size" and the screen.</summary>
    private float MeasureWidth()
    {
        float sum = 0f;
        foreach (CommanderMarkerView view in viewsByMark.Values)
        {
            sum += view.Width;
        }

        float width = viewsByMark.Count > 0 ? sum / viewsByMark.Count * markerRoot!.lossyScale.x : 0f;
        return width > 1f ? width : UsualWidth;
    }

    private void GroupMarks()
    {
        markWidth = MeasureWidth();
        marks.Clear();
        foreach (KeyValuePair<Unit, CommanderMarkerView> pair in markerViews)
        {
            if (pair.Value.Mark is not CommanderMarkLayout.Mark mark)
            {
                continue;
            }

            if (!pair.Value.OnScreen)
            {
                mark.Lead = null;
                continue;
            }

            mark.Alone = CommanderMapStacks.FliesAlone(pair.Key) || pair.Value.Near;
            mark.Position = pair.Value.Place / markWidth;
            marks.Add(mark);
        }

        layout.Arrange(marks);
        foreach (CommanderMarkerView view in viewsByMark.Values)
        {
            view.Standing = view.Mark!.Lead is CommanderMarkLayout.Mark lead && lead != view.Mark
                && viewsByMark.TryGetValue(lead, out CommanderMarkerView standing)
                    ? standing
                    : null;
        }
    }

    private void DrawShared()
    {
        foreach (CommanderMarkerView view in markerViews.Values)
        {
            if (view.OnScreen && view.Mark != null)
            {
                (view.Standing ?? view).Add(view);
            }
        }

        foreach (CommanderMarkerView view in markerViews.Values)
        {
            if (view.Mark != null)
            {
                view.Draw(view.Standing ?? view);
            }
        }
    }

    private void RefreshBindings()
    {
        FactionHQ? localHq = CommanderGameAccess.GetLocalHq();
        if (ReferenceEquals(localHq, boundHq) && boundHq != null)
        {
            return;
        }

        UnbindHq();
        ClearViews();
        boundHq = localHq;
        if (boundHq == null)
        {
            return;
        }

        boundHq.onRegisterUnit += OnRegisterUnit;
        boundHq.onRemoveUnit += OnRemoveUnit;
        boundHq.onDiscoverUnit += OnDiscoverUnit;
        boundHq.onForgetUnit += OnForgetUnit;
    }

    private void UnbindHq()
    {
        if (boundHq == null)
        {
            return;
        }

        boundHq.onRegisterUnit -= OnRegisterUnit;
        boundHq.onRemoveUnit -= OnRemoveUnit;
        boundHq.onDiscoverUnit -= OnDiscoverUnit;
        boundHq.onForgetUnit -= OnForgetUnit;
        boundHq = null;
    }

    private void SyncExistingUnits()
    {
        if (boundHq?.factionUnits == null)
        {
            return;
        }

        currentUnits.Clear();
        foreach (PersistentID unitId in boundHq.factionUnits)
        {
            if (!unitId.TryGetUnit(out Unit unit))
            {
                continue;
            }

            currentUnits.Add(unit);
            TryCreateMarker(unit);
        }

        foreach (KeyValuePair<PersistentID, TrackingInfo> entry in boundHq.trackingDatabase)
        {
            if (!entry.Key.TryGetUnit(out Unit unit))
            {
                continue;
            }

            currentUnits.Add(unit);
            TryCreateMarker(unit);
        }

        unitsToRemove.Clear();
        foreach (KeyValuePair<Unit, CommanderMarkerView> pair in markerViews)
        {
            if (!currentUnits.Contains(pair.Key) || !CommanderGameAccess.ShouldTrackUnit(pair.Key, boundHq))
            {
                unitsToRemove.Add(pair.Key);
            }
        }

        for (int i = 0; i < unitsToRemove.Count; i++)
        {
            RemoveMarker(unitsToRemove[i]);
        }
    }

    private void OnRegisterUnit(Unit unit)
    {
        TryCreateMarker(unit);
    }

    private void OnRemoveUnit(Unit unit)
    {
        RemoveMarker(unit);
    }

    private void OnDiscoverUnit(PersistentID unitId)
    {
        if (unitId.TryGetUnit(out Unit unit))
        {
            TryCreateMarker(unit);
        }
    }

    private void OnForgetUnit(PersistentID unitId)
    {
        if (unitId.TryGetUnit(out Unit unit))
        {
            RemoveMarker(unit);
        }
    }

    private bool TryCreateMarker(Unit? unit)
    {
        // The cheap question first: this is asked about every unit once a second, and nearly all have their mark.
        if (markerRoot == null || unit == null || markerViews.ContainsKey(unit) || !CommanderGameAccess.ShouldTrackUnit(unit, boundHq))
        {
            return false;
        }

        Image? image = CommanderGameAccess.CreateMarkerImage(markerRoot);
        if (image == null)
        {
            return false;
        }

        CommanderMarkerView view = new(unit, image, boundHq!);
        markerViews[unit] = view;
        if (view.Mark != null)
        {
            viewsByMark[view.Mark] = view;
        }

        return true;
    }

    private void RemoveMarker(Unit unit)
    {
        if (!markerViews.TryGetValue(unit, out CommanderMarkerView view))
        {
            return;
        }

        view.Dispose();
        markerViews.Remove(unit);
        if (view.Mark == null)
        {
            return;
        }

        // Those it stood for stand for themselves until the groups are worked out again, which is in the next frame.
        viewsByMark.Remove(view.Mark);
        foreach (CommanderMarkerView other in viewsByMark.Values)
        {
            if (ReferenceEquals(other.Standing, view))
            {
                other.Standing = null;
                nextGrouping = 0f;
            }
        }
    }

    private void EnsureMarkerRoot()
    {
        if (markerRoot != null)
        {
            return;
        }

        Transform? parent = CommanderGameAccess.GetMarkerParent();
        if (parent == null)
        {
            return;
        }

        GameObject rootObject = new("CommanderMarkerRoot", typeof(RectTransform));
        RectTransform rectTransform = rootObject.GetComponent<RectTransform>();
        rectTransform.SetParent(parent, false);
        rectTransform.anchorMin = Vector2.zero;
        rectTransform.anchorMax = Vector2.one;
        rectTransform.offsetMin = Vector2.zero;
        rectTransform.offsetMax = Vector2.zero;
        rectTransform.pivot = new Vector2(0.5f, 0.5f);
        markerRoot = rectTransform;
    }

    private void DestroyMarkerRoot()
    {
        if (markerRoot == null)
        {
            return;
        }

        Object.Destroy(markerRoot.gameObject);
        markerRoot = null;
    }

    private void ClearViews()
    {
        foreach (CommanderMarkerView view in markerViews.Values)
        {
            view.Dispose();
        }

        markerViews.Clear();
        viewsByMark.Clear();
    }
}
