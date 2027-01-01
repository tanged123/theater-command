using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using UnityEngine;

namespace GroundControlRts;

internal sealed class CommanderSelectionService : ICommanderActivate, ICommanderDeactivate, ICommanderTickActive, ICommanderResetSession
{
    private readonly List<Unit> selectedUnits = new();

    // Mirrors selectedUnits for IsSelected, which every world marker asks every frame: a list scan
    // there is markers x selection per frame once a large group is selected.
    private readonly HashSet<Unit> selectedSet = new();
    private readonly List<Unit> typeMatches = new();
    private readonly List<Unit> screenScratch = new();
    private readonly List<Unit> idleScratch = new();
    private DynamicMap? boundMap;
    private Unit? commanderDetailUnit;
    private Unit? lastIdleUnit;

    internal CommanderSelectionService()
    {
        Instance = this;
        CommanderNetwork.OnHost("delete", (hq, args) =>
        {
            foreach (string id in CommanderNetwork.Arg(args, 1).Split(' '))
            {
                if (CommanderNetwork.TryUnit(id, out Unit unit) && !unit.disabled && CanScrap(unit) && ReferenceEquals(unit.NetworkHQ, hq))
                {
                    unit.DisableUnit();
                }
            }
        });
    }

    internal static CommanderSelectionService? Instance { get; private set; }

    internal IReadOnlyList<Unit> SelectedUnits => selectedUnits;

    internal Unit? PrimarySelection => selectedUnits.Count > 0 ? selectedUnits[0] : null;

    /// <summary>Bumped whenever the selected set changes, so other services can react once per change.</summary>
    internal int SelectionRevision { get; private set; }

    internal Unit? FocusedSelection => GetDetailTargetUnit();

    internal bool CanDeleteSelection
    {
        get
        {
            FactionHQ? localHq = CommanderGameAccess.GetLocalHq();
            if (selectedUnits.Count == 0 || localHq == null)
            {
                return false;
            }

            for (int i = 0; i < selectedUnits.Count; i++)
            {
                if (!CommanderGameAccess.IsFriendlyUnit(selectedUnits[i], localHq) || !CanScrap(selectedUnits[i]))
                {
                    return false;
                }
            }

            return true;
        }
    }

    public void Activate()
    {
        commanderDetailUnit = null;
        BindMap();
        DeselectAll();
    }

    public void Deactivate()
    {
        DeselectAll();
        ClearCommanderDetailUnit();
        CommanderGameAccess.RaiseFollowingUnitSet(null);
        UnbindMap();
    }

    public void TickActive()
    {
        BindMap();
        PruneDisabledUnits();
        SyncDetailUi();
    }

    public void ResetSession()
    {
        DeselectAll();
        lastIdleUnit = null;
        UnbindMap();
    }

    /// <summary>Groups units by what they are rather than which one they are.</summary>
    internal static string GetTypeKey(Unit? unit)
    {
        if (unit == null)
        {
            return string.Empty;
        }

        return !string.IsNullOrWhiteSpace(unit.unitName) ? unit.unitName : unit.name;
    }

    /// <summary>Not an aircraft a human is flying, which would kill that player, and not a convoy the mission needs.</summary>
    internal static bool CanScrap(Unit unit)
    {
        return !(unit is Aircraft aircraft && aircraft.Player != null) && !CommanderMissionUnits.IsLocked(unit);
    }

    /// <summary>Drops a single unit out of the selection, leaving the rest alone.</summary>
    internal static void DeselectUnit(Unit unit)
    {
        unit = ResolveClicked(unit) ?? unit;
        SceneSingleton<DynamicMap>.i?.DeselectIcon(unit);
    }

    internal void DeleteSelectedUnits()
    {
        if (selectedUnits.Count == 0)
        {
            return;
        }

        List<Unit> unitsToDelete = new(selectedUnits);
        DeselectAll();

        // Scrapping a unit is a server call, so a guest's list goes to the host in one request.
        List<string>? forwarded = CommanderNetwork.IsGuest ? new List<string>() : null;
        for (int i = 0; i < unitsToDelete.Count; i++)
        {
            Unit unit = unitsToDelete[i];
            if (!CommanderGameAccess.IsFriendlyUnit(unit, CommanderGameAccess.GetLocalHq()) || !CanScrap(unit))
            {
                continue;
            }

            if (forwarded != null)
            {
                forwarded.Add(CommanderNetwork.Id(unit));
                continue;
            }

            unit.DisableUnit();
        }

        if (forwarded != null && forwarded.Count > 0)
        {
            CommanderNetwork.Forward("delete", string.Join(" ", forwarded.ToArray()));
        }
    }

    internal bool IsSelected(Unit unit)
    {
        return selectedSet.Contains(unit);
    }

    internal void SelectUnit(Unit unit, bool additive)
    {
        unit = ResolveClicked(unit) ?? unit;
        FactionHQ? localHq = CommanderGameAccess.GetLocalHq();
        if (!CommanderGameAccess.ShouldAllowCommanderSelection(unit, localHq))
        {
            return;
        }

        DynamicMap? dynamicMap = SceneSingleton<DynamicMap>.i;
        if (dynamicMap == null)
        {
            return;
        }

        if (!additive)
        {
            selectedUnits.Clear();
            selectedSet.Clear();
            dynamicMap.DeselectAllIcons();
        }

        dynamicMap.SelectIcon(unit);
    }

    /// <summary>Selects a batch of units in one pass (box select, unit list, control groups).</summary>
    internal void SelectUnits(IReadOnlyList<Unit> units, bool additive)
    {
        DynamicMap? dynamicMap = SceneSingleton<DynamicMap>.i;
        if (dynamicMap == null)
        {
            return;
        }

        if (!additive)
        {
            selectedUnits.Clear();
            selectedSet.Clear();
            dynamicMap.DeselectAllIcons();
        }

        FactionHQ? localHq = CommanderGameAccess.GetLocalHq();
        for (int i = 0; i < units.Count; i++)
        {
            Unit unit = ResolveClicked(units[i]) ?? units[i];
            if (CommanderGameAccess.ShouldAllowCommanderSelection(unit, localHq) && !selectedSet.Contains(unit))
            {
                dynamicMap.SelectIcon(unit);
            }
        }
    }

    /// <summary>
    /// Clears the selection, on the map and here. The map half is best effort: callers include
    /// <see cref="Deactivate"/> and <see cref="ResetSession"/>, which run from
    /// <c>OnActiveSceneChanged</c> while the old scene's <c>MapIcon</c> objects are half torn down, and
    /// <c>DeselectAllIcons</c> can throw there. The exception is logged and skipped so the rest of
    /// <c>Deactivate</c> still runs.
    /// </summary>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Base-game map icons throw whatever they like while the scene is being torn down; the rest of the shutdown must still run.")]
    internal void DeselectAll()
    {
        DynamicMap? dynamicMap = SceneSingleton<DynamicMap>.i;
        if (dynamicMap != null)
        {
            try
            {
                dynamicMap.DeselectAllIcons();
            }
            catch (Exception)
            {
                // Map icons were already gone when the selection was cleared.
            }
        }

        selectedUnits.Clear();
        selectedSet.Clear();
        SelectionRevision++;
        NotifyCoverageSelectionChanged();
        SyncDetailUi();
    }

    /// <summary>
    /// The RTS "select every one of these" gesture. <paramref name="onScreenOnly"/> limits it to
    /// units whose world marker is currently visible, which is what double-click does; the
    /// modifier click takes every one the faction owns.
    /// </summary>
    internal void SelectAllOfType(Unit template, bool additive, bool onScreenOnly)
    {
        if (template == null || template.disabled)
        {
            return;
        }

        FactionHQ? localHq = CommanderGameAccess.GetLocalHq();
        if (localHq?.factionUnits == null || !CommanderGameAccess.IsFriendlyUnit(template, localHq))
        {
            // Selecting every hostile of a type would leak units the faction has not spotted.
            SelectUnit(template, additive);
            return;
        }

        string typeKey = GetTypeKey(template);
        typeMatches.Clear();
        if (onScreenOnly)
        {
            screenScratch.Clear();
            CommanderMarkerService.Instance?.CollectUnitsInScreenRect(
                new Rect(0f, 0f, Screen.width, Screen.height), screenScratch);
            for (int i = 0; i < screenScratch.Count; i++)
            {
                Unit unit = screenScratch[i];
                if (CommanderGameAccess.IsFriendlyUnit(unit, localHq)
                    && GetTypeKey(unit) == typeKey
                    && CommanderGameAccess.ShouldAllowCommanderSelection(unit, localHq))
                {
                    typeMatches.Add(unit);
                }
            }
        }
        else
        {
            foreach (PersistentID unitId in localHq.factionUnits)
            {
                if (unitId.TryGetUnit(out Unit unit)
                    && GetTypeKey(unit) == typeKey
                    && CommanderGameAccess.ShouldAllowCommanderSelection(unit, localHq))
                {
                    typeMatches.Add(unit);
                }
            }
        }

        if (typeMatches.Count == 0)
        {
            SelectUnit(template, additive);
            return;
        }

        SelectUnits(typeMatches, additive);
    }

    /// <summary>Narrows the current selection to one unit type (selection-bar chip click).</summary>
    internal void KeepOnlyType(string typeKey)
    {
        typeMatches.Clear();
        for (int i = 0; i < selectedUnits.Count; i++)
        {
            if (GetTypeKey(selectedUnits[i]) == typeKey)
            {
                typeMatches.Add(selectedUnits[i]);
            }
        }

        if (typeMatches.Count > 0)
        {
            SelectUnits(typeMatches, false);
        }
    }

    /// <summary>Removes one unit type from the current selection (selection-bar chip, add key held).</summary>
    internal void RemoveType(string typeKey)
    {
        typeMatches.Clear();
        for (int i = 0; i < selectedUnits.Count; i++)
        {
            if (GetTypeKey(selectedUnits[i]) == typeKey)
            {
                typeMatches.Add(selectedUnits[i]);
            }
        }

        for (int i = 0; i < typeMatches.Count; i++)
        {
            DeselectUnit(typeMatches[i]);
        }
    }

    /// <summary>
    /// Selects the next friendly ground/naval unit that holds no RTS order, so units
    /// left behind at a depot or at the end of a route can be found without hunting the map.
    /// Returns false when everything is busy.
    /// </summary>
    internal bool SelectNextIdleUnit()
    {
        FactionHQ? localHq = CommanderGameAccess.GetLocalHq();
        if (localHq?.factionUnits == null)
        {
            return false;
        }

        idleScratch.Clear();
        CommanderMoveService? moveService = CommanderMoveService.Instance;
        foreach (PersistentID unitId in localHq.factionUnits)
        {
            if (!unitId.TryGetUnit(out Unit unit)
                || !CommanderGameAccess.ShouldAllowCommanderMove(unit)
                || CommanderRiders.IsRiding(unit, out _)
                || !CommanderGameAccess.ShouldAllowCommanderSelection(unit, localHq))
            {
                continue;
            }

            if (moveService != null
                && (moveService.TryGetOrder(unit, out _, out _, out _) || moveService.IsStopped(unit)))
            {
                continue;
            }

            idleScratch.Add(unit);
        }

        if (idleScratch.Count == 0)
        {
            return false;
        }

        // Instance ids are stable for the session, so the cycle order does not jump around
        // as units gain and lose orders.
        idleScratch.Sort(static (left, right) => left.GetInstanceID().CompareTo(right.GetInstanceID()));

        int next = 0;
        if (lastIdleUnit != null)
        {
            int current = idleScratch.IndexOf(lastIdleUnit);
            if (current >= 0)
            {
                next = (current + 1) % idleScratch.Count;
            }
        }

        lastIdleUnit = idleScratch[next];
        SelectUnit(lastIdleUnit, false);
        return true;
    }

    /// <summary>
    /// What a click on a unit selects: a site for one of its parts, a carrier for one of its drones, and the vehicle
    /// a squad rides in.
    /// </summary>
    internal static Unit? ResolveClicked(Unit? unit)
    {
        return CommanderDroneCarriers.ResolveSelection(CommanderRiders.ResolveSelection(CommanderSamSiteCoreRegistry.ResolveSelection(unit)));
    }

    private void BindMap()
    {
        DynamicMap? dynamicMap = SceneSingleton<DynamicMap>.i;
        if (dynamicMap == boundMap || dynamicMap == null)
        {
            return;
        }

        UnbindMap();
        boundMap = dynamicMap;
        boundMap.onUnitSelected += OnUnitSelected;
        boundMap.onUnitDeselected += OnUnitDeselected;
        boundMap.onAllDeselected += OnAllDeselected;
    }

    private void UnbindMap()
    {
        if (boundMap == null)
        {
            return;
        }

        boundMap.onUnitSelected -= OnUnitSelected;
        boundMap.onUnitDeselected -= OnUnitDeselected;
        boundMap.onAllDeselected -= OnAllDeselected;
        boundMap = null;
        selectedUnits.Clear();
        selectedSet.Clear();
    }

    private void OnUnitSelected(Unit unit)
    {
        Unit resolvedUnit = ResolveClicked(unit) ?? unit;
        if (!ReferenceEquals(resolvedUnit, unit))
        {
            boundMap?.DeselectIcon(unit);
            boundMap?.SelectIcon(resolvedUnit);
            return;
        }

        FactionHQ? localHq = CommanderGameAccess.GetLocalHq();
        if (!CommanderGameAccess.ShouldAllowCommanderSelection(unit, localHq))
        {
            return;
        }

        if (selectedSet.Add(unit))
        {
            selectedUnits.Add(unit);
            SelectionRevision++;
        }

        NotifyCoverageSelectionChanged();
        SyncDetailUi();
    }

    private void OnUnitDeselected(Unit unit)
    {
        selectedSet.Remove(unit);
        if (selectedUnits.Remove(unit))
        {
            SelectionRevision++;
        }

        NotifyCoverageSelectionChanged();
        SyncDetailUi();
    }

    private void OnAllDeselected()
    {
        selectedUnits.Clear();
        selectedSet.Clear();
        SelectionRevision++;
        NotifyCoverageSelectionChanged();
        SyncDetailUi();
    }

    private void NotifyCoverageSelectionChanged()
    {
        CommanderSamSiteAnalyzerService.Instance?.RetainCoverageForSelection(selectedUnits);
    }

    private void PruneDisabledUnits()
    {
        bool selectionChanged = false;
        for (int i = selectedUnits.Count - 1; i >= 0; i--)
        {
            Unit unit = selectedUnits[i];
            if (unit == null || unit.disabled)
            {
                selectedUnits.RemoveAt(i);
                selectedSet.Remove(unit!);
                selectionChanged = true;
            }
        }

        if (selectionChanged)
        {
            NotifyCoverageSelectionChanged();
        }
    }

    private void SyncDetailUi()
    {
        Unit? targetUnit = GetDetailTargetUnit();
        if (ReferenceEquals(targetUnit, commanderDetailUnit))
        {
            return;
        }

        ClearCommanderDetailUnit();
        commanderDetailUnit = targetUnit;

        if (commanderDetailUnit == null)
        {
            CommanderGameAccess.RaiseFollowingUnitSet(null);
            return;
        }

        CommanderGameAccess.RaiseFollowingUnitSet(commanderDetailUnit);
    }

    private Unit? GetDetailTargetUnit()
    {
        for (int i = selectedUnits.Count - 1; i >= 0; i--)
        {
            Unit unit = selectedUnits[i];
            if (unit != null && !unit.disabled)
            {
                return unit;
            }
        }

        return null;
    }

    private void ClearCommanderDetailUnit()
    {
        if (commanderDetailUnit == null)
        {
            return;
        }

        commanderDetailUnit = null;
    }
}
