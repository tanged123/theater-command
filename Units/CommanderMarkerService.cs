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

    /// <summary>The game's own value of "Unit icon size", at which a symbol has its normal size.</summary>
    private const float DefaultIconSetting = 30f;
    private const float SmallestUserScale = 0.5f;
    private const float LargestUserScale = 2f;

    private readonly CommanderSelectionService selectionService;
    private readonly Dictionary<Unit, CommanderMarkerView> markerViews = new();
    private readonly HashSet<Unit> currentUnits = new();
    private readonly List<Unit> unitsToRemove = new();
    private readonly CommanderMarkLayout layout = new();
    private readonly List<CommanderMarkLayout.Mark> marks = new();
    private readonly Dictionary<CommanderMarkLayout.Mark, CommanderMarkerView> viewsByMark = new();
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

    internal static void SelfCheck()
    {
        if (!Mathf.Approximately(SymbolWidth(DefaultIconSetting, 1080f), CommanderMarkerView.SymbolPixels)
            || SymbolWidth(60f, 1440f) > 1440f * 0.1f)
        {
            CommanderPlugin.Log.LogError("Self-check: the units' symbols over the world have the wrong size.");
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
            CommanderMarkerView view = pair.Value;
            if (view.Mark == null)
            {
                view.Update(camera, selected);
                foundAgain += view.TakeFoundAgain() ? 1 : 0;
                continue;
            }

            view.Locate(camera, selected);
            foundAgain += view.TakeFoundAgain() ? 1 : 0;
            int kind = CommanderMapStacks.ClassOf(pair.Key, selected);
            newcomers |= view.OnScreen && (view.Mark.Lead == null || view.Mark.Class != kind);
            view.Mark.Class = kind;
        }

        for (int i = 0; i < unitsToRemove.Count; i++)
        {
            RemoveMarker(unitsToRemove[i]);
        }

        float now = Time.unscaledTime;
        if (now >= nextGrouping || (now >= soonestGrouping && newcomers) || LostLead())
        {
            GroupMarks();
            nextGrouping = now + GroupingSeconds;
            soonestGrouping = now + SoonestGroupingSeconds;
        }

        DrawSymbols();
        LogSightings(now);
    }

    /// <summary>How wide a symbol is on a screen, in that screen's pixels.</summary>
    /// <param name="iconSetting">The game's "Unit icon size": the width of its own marks in pixels, not a factor.</param>
    /// <param name="screenHeight">The screen's height in pixels.</param>
    private static float SymbolWidth(float iconSetting, float screenHeight)
    {
        float userScale = iconSetting > 0f ? Mathf.Clamp(iconSetting / DefaultIconSetting, SmallestUserScale, LargestUserScale) : 1f;
        return CommanderMarkerView.SymbolPixels * userScale * screenHeight / 1080f;
    }

    private static float SymbolWidth()
    {
        return SymbolWidth(PlayerSettings.hmdIconSize, Screen.height);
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
            if (view.OnScreen && view.Mark?.Lead is CommanderMarkLayout.Mark lead && lead != view.Mark
                && (!viewsByMark.TryGetValue(lead, out CommanderMarkerView standing) || !standing.OnScreen))
            {
                return true;
            }
        }

        return false;
    }

    private void GroupMarks()
    {
        float width = SymbolWidth();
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

            mark.Alone = CommanderMapStacks.FliesAlone(pair.Key);
            mark.Position = pair.Value.Place / width;
            marks.Add(mark);
        }

        layout.Arrange(marks);
    }

    private void DrawSymbols()
    {
        foreach (CommanderMarkerView view in markerViews.Values)
        {
            if (view.OnScreen && view.Mark != null)
            {
                LeadOf(view).Add(view);
            }
        }

        float scale = SymbolWidth() / CommanderMarkerView.SymbolPixels / markerRoot!.lossyScale.x;
        foreach (CommanderMarkerView view in markerViews.Values)
        {
            if (view.Mark != null)
            {
                view.Draw(LeadOf(view), scale);
            }
        }
    }

    /// <summary>A unit that came into view since the last look stands for itself.</summary>
    private CommanderMarkerView LeadOf(CommanderMarkerView view)
    {
        return view.Mark!.Lead is CommanderMarkLayout.Mark lead && viewsByMark.TryGetValue(lead, out CommanderMarkerView standing)
            ? standing
            : view;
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
        if (markerRoot == null || !CommanderGameAccess.ShouldTrackUnit(unit, boundHq) || unit == null)
        {
            return false;
        }

        if (markerViews.ContainsKey(unit))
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
        if (view.Mark != null)
        {
            viewsByMark.Remove(view.Mark);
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
