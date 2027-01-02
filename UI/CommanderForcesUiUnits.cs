using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace GroundControlRts;

/// <summary>The UNITS page: one line per kind of unit, with how whole it is, its ammunition and what it is doing.</summary>
internal sealed partial class CommanderForcesUi
{
    private const float RowHeight = 32f;
    private const float HeaderHeight = 30f;
    private const float FoldWidth = 26f;
    private const float GaugeWidth = 42f;
    private const float UsualDoingWidth = 146f;
    private const float WideDoingWidth = 210f;
    private const float DamagedBelow = 0.7f;
    private const float LowAmmoBelow = 0.3f;

    /// <summary>An aircraft slower than this, in metres per second, and this close to the ground is parked.</summary>
    private const float ParkedSpeed = 1f;
    private const float ParkedHeight = 5f;

    private static readonly string[] Kinds = { "Ground", "Air", "Sea", "Buildings" };

    private readonly List<State> states = new();
    private readonly List<Line>[] lines = { new(), new(), new(), new() };
    private readonly Dictionary<(int Kind, UnitDefinition Definition), Line> lineOf = new();
    private readonly HashSet<UnitDefinition> unfolded = new();
    private readonly bool[] kindOpen = { true, true, true, false };
    private readonly int[] filterCounts = new int[5];
    private readonly Dictionary<string, int> groupCounts = new();
    private readonly List<string> parts = new();
    private readonly List<Aircraft> flights = new();
    private readonly List<Aircraft> untasked = new();

    private Filter filter = Filter.All;

    private enum Filter
    {
        All,
        Idle,
        Damaged,
        LowAmmo,
        Enemy,
    }

    private static float DoingWidth => CommanderPanelLayout.Wider(UsualDoingWidth, WideDoingWidth);

    /// <summary>How many of the player's units wait for an order, and how many are low on ammunition.</summary>
    internal static void CountOwn(out int idle, out int lowAmmo)
    {
        idle = 0;
        lowAmmo = 0;
        FactionHQ? hq = CommanderGameAccess.GetLocalHq();
        if (hq?.factionUnits == null)
        {
            return;
        }

        foreach (PersistentID id in hq.factionUnits)
        {
            if (id.TryGetUnit(out Unit unit) && KindOf(unit) is >= 0 and < 3 && CommanderGameAccess.ShouldAllowCommanderSelection(unit, hq))
            {
                _ = Describe(unit, out bool waits);
                float ammo = CommanderGameAccess.GetUnitAmmo(unit);
                idle += waits ? 1 : 0;
                lowAmmo += ammo is >= 0f and < LowAmmoBelow ? 1 : 0;
            }
        }
    }

    /// <summary>Opens the window with only the units that wait for an order, or for ammunition.</summary>
    internal void ShowWaiting(bool lowOnAmmo)
    {
        page = Page.Units;
        filter = lowOnAmmo ? Filter.LowAmmo : Filter.Idle;
        scroll = Vector2.zero;
        nextRefresh = 0f;
        Visible = true;
    }

    /// <summary>
    /// What the unit is busy with, and whether it only waits for an order. Air defence and radars do their
    /// work by standing where they are, so they are never idle.
    /// </summary>
    private static string Describe(Unit unit, out bool idle)
    {
        idle = false;
        if (CommanderMissionUnits.IsLocked(unit))
        {
            return unit is Aircraft ? "Flies for its carrier" : "Follows its own route";
        }

        // The mod that moves the squads leaves an old destination in them, so "Move" would be wrong here.
        if (CommanderRiders.IsRiding(unit, out Unit? carrier))
        {
            return carrier != null ? $"Riding, {carrier.definition.unitName}" : "Riding";
        }

        if (CommanderUnitReport.TryDescribe(unit, out string order, out string work, out _) && order.Length > 0)
        {
            return work.Length > 0 ? $"{order} {work}" : order;
        }

        switch (unit)
        {
            case Aircraft aircraft:
                if (aircraft.Player != null)
                {
                    return "Flown by a player";
                }

                idle = aircraft.speed < ParkedSpeed && aircraft.radarAlt < ParkedHeight;
                return idle ? "Idle at base" : "Free hand";
            case GroundVehicle vehicle:
                idle = !IsGuard(vehicle.definition as VehicleDefinition);
                return idle ? "Idle" : "On guard";
            case Ship:
                idle = true;
                return "Idle";
            default:
                return string.Empty;
        }
    }

    private static bool IsGuard(VehicleDefinition? definition)
    {
        return definition != null
            && (CommanderGameAccess.IsTrailerVehicleDefinition(definition)
                || definition.vehicleType is VehicleType.AAA or VehicleType.IR_SAM or VehicleType.R_SAM or VehicleType.RDR);
    }

    private static int KindOf(Unit unit)
    {
        return unit switch
        {
            GroundVehicle => 0,
            Aircraft => 1,
            Ship => 2,
            Building => 3,
            _ => -1,
        };
    }

    /// <summary>One answer for a whole line: the common order, or how many wait for one.</summary>
    private static string Summarize(List<State> units)
    {
        int idle = 0;
        string common = units[0].Doing;
        bool same = true;
        for (int i = 0; i < units.Count; i++)
        {
            idle += units[i].Idle ? 1 : 0;
            if (same && units[i].Doing != common)
            {
                // "Move, 6.2 km" and "Move, 5.9 km" are the same order.
                int comma = common.IndexOf(',');
                string start = comma > 0 ? common.Substring(0, comma) : common;
                same = start.Length > 0 && units[i].Doing.StartsWith(start, StringComparison.Ordinal);
                common = start;
            }
        }

        return same ? common : idle > 0 ? $"{idle} idle" : "Different orders";
    }

    private static void DrawState(Rect rect, float condition, float ammo, string doing, bool idle)
    {
        float right = rect.xMax - 8f;
        CommanderUiTheme.FitClipLabel(new Rect(right - DoingWidth, rect.y, DoingWidth, rect.height), doing, idle ? RightMuted : RightStyle, 14);
        right -= DoingWidth + 12f;
        if (ammo >= 0f)
        {
            DrawGauge(new Rect(right - GaugeWidth, rect.center.y - 2f, GaugeWidth, 4f), ammo);
        }

        right -= GaugeWidth + 12f;
        DrawGauge(new Rect(right - GaugeWidth, rect.center.y - 2f, GaugeWidth, 4f), condition);
    }

    /// <summary>The aces of both sides have their own list, behind ACES in the top strip, so they are left out here.</summary>
    private static bool IsAce(Unit unit)
    {
        return unit is Aircraft aircraft && CommanderAces.IsAce(aircraft);
    }

    private void RefreshUnits()
    {
        states.Clear();
        lineOf.Clear();
        Array.Clear(filterCounts, 0, filterCounts.Length);
        for (int i = 0; i < lines.Length; i++)
        {
            lines[i].Clear();
        }

        FactionHQ? hq = CommanderGameAccess.GetLocalHq();
        if (hq == null)
        {
            return;
        }

        foreach (KeyValuePair<PersistentID, TrackingInfo> seen in hq.trackingDatabase)
        {
            if (seen.Key.TryGetUnit(out Unit unit)
                && KindOf(unit) >= 0
                && !CommanderGameAccess.IsFriendlyUnit(unit, hq)
                && !IsAce(unit)
                && !CommanderRiders.IsRiding(unit, out _)
                && CommanderGameAccess.ShouldAllowCommanderSelection(unit, hq))
            {
                filterCounts[(int)Filter.Enemy]++;
                if (filter == Filter.Enemy)
                {
                    Add(new State(unit, 0f, -1f, string.Empty, false));
                }
            }
        }

        if (hq.factionUnits != null)
        {
            foreach (PersistentID id in hq.factionUnits)
            {
                if (id.TryGetUnit(out Unit unit) && KindOf(unit) >= 0 && !IsAce(unit) && CommanderGameAccess.ShouldAllowCommanderSelection(unit, hq))
                {
                    AddOwn(unit);
                }
            }
        }

        for (int i = 0; i < lines.Length; i++)
        {
            lines[i].Sort(static (left, right) => string.Compare(left.Name, right.Name, StringComparison.OrdinalIgnoreCase));
        }
    }

    private void AddOwn(Unit unit)
    {
        string doing = Describe(unit, out bool idle);
        State state = new(unit, CommanderGameAccess.GetUnitCondition(unit), CommanderGameAccess.GetUnitAmmo(unit), doing, idle);
        bool damaged = state.Condition < DamagedBelow;
        bool low = state.Ammo >= 0f && state.Ammo < LowAmmoBelow;
        filterCounts[(int)Filter.All]++;
        filterCounts[(int)Filter.Idle] += idle ? 1 : 0;
        filterCounts[(int)Filter.Damaged] += damaged ? 1 : 0;
        filterCounts[(int)Filter.LowAmmo] += low ? 1 : 0;
        if (filter == Filter.All
            || (filter == Filter.Idle && idle)
            || (filter == Filter.Damaged && damaged)
            || (filter == Filter.LowAmmo && low))
        {
            Add(state);
        }
    }

    private void Add(State state)
    {
        int kind = KindOf(state.Unit);
        (int Kind, UnitDefinition Definition) key = (kind, state.Unit.definition);
        if (!lineOf.TryGetValue(key, out Line? line))
        {
            line = new Line(state.Unit.definition, state.Unit.definition.unitName);
            lineOf[key] = line;
            lines[kind].Add(line);
        }

        line.States.Add(state);
        line.Units.Add(state.Unit);
        states.Add(state);
    }

    private void DrawUnits(Rect rect)
    {
        DrawFilters(new Rect(rect.x, rect.y, rect.width, 26f));
        float y = rect.y + 32f;
        if (filter != Filter.Enemy)
        {
            // Rows are narrower while the list has a scrollbar, and the words stand over their columns.
            float doing = rect.x + rowWidth - 8f - DoingWidth;
            float right = doing - 12f - GaugeWidth;

            // The words are about as wide as the gauges under them, so they may run into the gap but never onto a second line.
            headingStyle ??= new GUIStyle(CommanderUiTheme.MutedLabel) { wordWrap = false, clipping = TextClipping.Overflow };
            GUI.Label(new Rect(right, y, GaugeWidth, 20f), "Ammo", headingStyle);
            GUI.Label(new Rect(right - 12f - GaugeWidth, y, GaugeWidth, 20f), "Health", headingStyle);
            GUI.Label(new Rect(doing, y, DoingWidth, 20f), "Doing", RightMuted);
            y += 21f;
        }

        CollectFlights();
        float footer = 34f + (flights.Count > 0 ? FlightHeight() : 0f) + 4f;
        DrawLines(new Rect(rect.x, y, rect.width, rect.yMax - y - footer));
        float bottom = rect.yMax - 30f;
        if (flights.Count > 0)
        {
            DrawFlights(new Rect(rect.x, rect.yMax - footer + 6f, rect.width, FlightHeight() - 6f));
        }

        bool oldEnabled = GUI.enabled;
        GUI.enabled = oldEnabled && states.Count > 0;
        string all = filter switch
        {
            Filter.Idle => "Select all idle",
            Filter.Damaged => "Select all damaged",
            Filter.LowAmmo => "Select all low",
            _ => "Select all",
        };
        if (CommanderUiTheme.Press(new Rect(rect.xMax - 180f, bottom, 180f, 30f), all, CommanderUiTheme.Button))
        {
            SelectAll();
        }

        GUI.enabled = oldEnabled;
        GUI.Label(new Rect(rect.x, bottom + 2f, rect.width - 190f, 22f), "Click selects, a double click goes there.", CommanderUiTheme.MutedLabel);
    }

    /// <summary>Buildings are left out unless they are what is listed: an order to all is meant for what moves.</summary>
    private void SelectAll()
    {
        scratch.Clear();
        for (int i = 0; i < states.Count; i++)
        {
            Unit unit = states[i].Unit;
            if (unit != null && !unit.disabled && (unit is not Building || filter is Filter.Damaged or Filter.LowAmmo))
            {
                scratch.Add(unit);
            }
        }

        selectionService.SelectUnits(scratch, CommanderShortcutInput.IsPressed(CommanderSettings.AddModifier));
    }

    private void DrawFilters(Rect rect)
    {
        float x = rect.x;
        DrawFilter(ref x, rect, "All", Filter.All, "Everything you have.");
        DrawFilter(ref x, rect, "Idle", Filter.Idle, "Waits for an order.");
        DrawFilter(ref x, rect, "Damaged", Filter.Damaged, "Less than 70% whole.");
        DrawFilter(ref x, rect, "Low ammo", Filter.LowAmmo, "Less than 30% of its ammunition left.");
        DrawFilter(ref x, rect, "Enemy", Filter.Enemy, "What your side sees of the enemy now.");
    }

    private void DrawFilter(ref float x, Rect row, string label, Filter value, string tooltip)
    {
        string text = $"{label} {filterCounts[(int)value].ToString(CultureInfo.InvariantCulture)}";
        float width = Mathf.Max(64f, CommanderUiTheme.Button.CalcSize(new GUIContent(text)).x + 12f);
        if (CommanderUiTheme.Press(new Rect(x, row.y, width, row.height), new GUIContent(text, tooltip), filter == value ? CommanderUiTheme.SelectedButton : CommanderUiTheme.Button))
        {
            filter = value;
            scroll = Vector2.zero;
            nextRefresh = 0f;
        }

        x += width + 8f;
    }

    private void DrawLines(Rect rect)
    {
        float height = 0f;
        for (int kind = 0; kind < lines.Length; kind++)
        {
            height += lines[kind].Count == 0 ? 0f : HeaderHeight;
            for (int i = 0; IsKindOpen(kind) && i < lines[kind].Count; i++)
            {
                height += RowHeight * (1 + (IsUnfolded(lines[kind][i]) ? lines[kind][i].States.Count : 0));
            }
        }

        if (height <= 0f)
        {
            rowWidth = rect.width;
            WantRoom(rect, 26f);
            GUI.Label(new Rect(rect.x, rect.y, rect.width, 26f), filter == Filter.Enemy ? "Your side sees no enemy now." : "No unit to list here.", CommanderUiTheme.MutedLabel);
            return;
        }

        float width = BeginList(rect, height);
        rowWidth = width;
        float y = 0f;
        for (int kind = 0; kind < lines.Length; kind++)
        {
            if (lines[kind].Count == 0)
            {
                continue;
            }

            DrawKind(new Rect(0f, y, width, HeaderHeight), kind);
            y += HeaderHeight;
            for (int i = 0; IsKindOpen(kind) && i < lines[kind].Count; i++)
            {
                Line line = lines[kind][i];
                Rect row = new(0f, y, width, RowHeight);
                y += RowHeight;
                if (IsInView(row, rect.height))
                {
                    DrawLine(row, line);
                }

                for (int n = 0; IsUnfolded(line) && n < line.States.Count; n++)
                {
                    row = new Rect(0f, y, width, RowHeight);
                    y += RowHeight;
                    if (IsInView(row, rect.height))
                    {
                        DrawUnit(row, line, line.States[n], n);
                    }
                }
            }
        }

        GUI.EndScrollView();
    }

    private bool IsInView(Rect row, float viewHeight)
    {
        return row.yMax >= scroll.y && row.y <= scroll.y + viewHeight;
    }

    /// <summary>A filter other than ALL shows what it found, whatever is folded.</summary>
    private bool IsKindOpen(int kind)
    {
        return kindOpen[kind] || filter is Filter.Damaged or Filter.LowAmmo;
    }

    private bool IsUnfolded(Line line)
    {
        return line.States.Count > 1 && unfolded.Contains(line.Definition);
    }

    private void DrawKind(Rect rect, int kind)
    {
        if (GUI.Button(rect, GUIContent.none, GUIStyle.none))
        {
            kindOpen[kind] = !kindOpen[kind];
        }

        int count = 0;
        for (int i = 0; i < lines[kind].Count; i++)
        {
            count += lines[kind][i].States.Count;
        }

        CommanderUiTheme.DrawListRow(rect, picked: false, rect.Contains(Event.current.mousePosition));
        CommanderUiTheme.DrawFoldMark(new Rect(rect.x + 8f, rect.y, 10f, rect.height), IsKindOpen(kind));
        GUI.Label(new Rect(rect.x + FoldWidth, rect.y, 200f, rect.height), Kinds[kind], CommanderUiTheme.Caption);
        GUI.Label(new Rect(rect.xMax - 68f, rect.y, 60f, rect.height), count.ToString(CultureInfo.InvariantCulture), RightCaption);
    }

    private void DrawLine(Rect rect, Line line)
    {
        bool several = line.States.Count > 1;
        if (several && GUI.Button(new Rect(rect.x, rect.y, FoldWidth, rect.height), new GUIContent(string.Empty, "Shows each unit on its own."), GUIStyle.none)
            && !unfolded.Remove(line.Definition))
        {
            unfolded.Add(line.Definition);
        }

        if (GUI.Button(new Rect(rect.x + FoldWidth, rect.y, rect.width - FoldWidth, rect.height), GUIContent.none, GUIStyle.none))
        {
            Pick(line.Units, line.Definition);
        }

        if (Event.current.type != EventType.Repaint)
        {
            return;
        }

        bool picked = true;
        float condition = 0f;
        float ammo = 0f;
        int armed = 0;
        int idle = 0;
        for (int i = 0; i < line.States.Count; i++)
        {
            State state = line.States[i];
            picked = picked && state.Target != null && selectionService.IsSelected(state.Target);
            condition += state.Condition;
            idle += state.Idle ? 1 : 0;
            if (state.Ammo >= 0f)
            {
                ammo += state.Ammo;
                armed++;
            }
        }

        CommanderUiTheme.DrawListRow(rect, picked, rect.Contains(Event.current.mousePosition));
        if (several)
        {
            CommanderUiTheme.DrawFoldMark(new Rect(rect.x + 8f, rect.y, 10f, rect.height), IsUnfolded(line));
        }

        CommanderUnitGlyph.Draw(new Rect(rect.x + FoldWidth, rect.y, 34f, rect.height), line.Definition, hostile: filter == Filter.Enemy);
        DrawName(rect, FoldWidth + 42f, several ? $"{line.Name}  x{line.States.Count}" : line.Name);
        if (filter != Filter.Enemy)
        {
            DrawState(rect, condition / line.States.Count, armed > 0 ? ammo / armed : -1f, line.Doing, idle > 0);
        }
    }

    private void DrawUnit(Rect rect, Line line, State state, int index)
    {
        if (state.Unit == null || state.Unit.disabled)
        {
            return;
        }

        if (GUI.Button(rect, GUIContent.none, GUIStyle.none))
        {
            line.Single.Clear();
            line.Single.Add(state.Unit);
            Pick(line.Single, state.Unit);
        }

        if (Event.current.type != EventType.Repaint)
        {
            return;
        }

        bool picked = state.Target != null && selectionService.IsSelected(state.Target);
        CommanderUiTheme.DrawListRow(rect, picked, rect.Contains(Event.current.mousePosition));
        int group = groupService.GetGroupOf(state.Unit);
        string name = group > 0 ? $"{line.Name}  {index + 1}, group {group}" : $"{line.Name}  {index + 1}";
        DrawName(rect, FoldWidth + 60f, name);
        if (filter != Filter.Enemy)
        {
            DrawState(rect, state.Condition, state.Ammo, state.Doing, state.Idle);
        }
    }

    private void DrawName(Rect rect, float left, string name)
    {
        float right = filter == Filter.Enemy ? 8f : DoingWidth + (GaugeWidth * 2f) + 44f;
        CommanderUiTheme.FitClipLabel(new Rect(rect.x + left, rect.y, rect.width - left - right, rect.height), name, NameStyle, 14);
    }

    /// <summary>The selected aircraft that take a task from here.</summary>
    private void CollectFlights()
    {
        if (Event.current.type != EventType.Layout)
        {
            return;
        }

        flights.Clear();
        for (int i = 0; i < selectionService.SelectedUnits.Count; i++)
        {
            if (selectionService.SelectedUnits[i] is Aircraft aircraft && CommanderAirCommandService.IsTaskableAircraft(aircraft))
            {
                flights.Add(aircraft);
            }
        }
    }

    private float FlightHeight()
    {
        return HasArea() ? 134f : 104f;
    }

    private bool HasArea()
    {
        for (int i = 0; i < flights.Count; i++)
        {
            CommanderAirCommandService.AirCommandMode? mode = airService.GetMissionMode(flights[i]);
            if (mode == null || !CommanderAirCommandService.RequiresMissionArea(mode.Value))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>What the selected aircraft are for. Height, landing and the area's place are in the selection box.</summary>
    private void DrawFlights(Rect rect)
    {
        CommanderAirCommandService.AirCommandMode? common = airService.GetMissionMode(flights[0]);
        for (int i = 1; i < flights.Count; i++)
        {
            common = airService.GetMissionMode(flights[i]) == common ? common : null;
        }

        GUI.Label(new Rect(rect.x, rect.y, rect.width, 22f), flights.Count == 1 ? "Task" : $"Task for {flights.Count} aircraft", CommanderUiTheme.Caption);
        const int perRow = 4;
        float width = (rect.width - (6f * (perRow - 1))) / perRow;
        bool oldEnabled = GUI.enabled;
        GUI.enabled = oldEnabled && !airService.AwaitingAreaSelection;
        for (int i = 0; i < CommanderAirTasks.All.Length; i++)
        {
            CommanderAirTasks.Task task = CommanderAirTasks.All[i];
            if (CommanderUiTheme.Press(
                new Rect(rect.x + ((i % perRow) * (width + 6f)), rect.y + 24f + (i / perRow * 34f), width, 30f),
                new GUIContent(task.Label, task.Tooltip),
                task.Mode == common ? CommanderUiTheme.SelectedButton : CommanderUiTheme.Button))
            {
                GiveTask(task.Mode);
            }
        }

        GUI.enabled = oldEnabled;
        if (!HasArea())
        {
            return;
        }

        float radius = airService.GetMissionRadiusKm(flights[0]);
        GUI.Label(new Rect(rect.x, rect.y + 94f, 90f, 24f), "Area", CommanderUiTheme.MutedLabel);
        float change = CommanderAirCommandUi.RadiusSlider(new Rect(rect.x + 90f, rect.y + 102f, rect.width - 170f, 12f), radius);
        GUI.Label(new Rect(rect.xMax - 74f, rect.y + 94f, 74f, 24f), $"{radius:0} km", RightStyle);
        for (int i = 0; change != 0f && i < flights.Count; i++)
        {
            airService.StepMissionRadius(flights[i], change);
        }
    }

    /// <summary>An aircraft that has an area keeps it. Those without one share the area you pick next.</summary>
    private void GiveTask(CommanderAirCommandService.AirCommandMode mode)
    {
        untasked.Clear();
        for (int i = 0; i < flights.Count; i++)
        {
            if (!CommanderAirCommandService.RequiresMissionArea(mode) || airService.IsCommandedAircraft(flights[i]))
            {
                airService.ChangeMissionMode(flights[i], mode);
            }
            else
            {
                untasked.Add(flights[i]);
            }
        }

        if (untasked.Count > 0)
        {
            airService.SelectMode(mode);
            airService.BeginAdoption(untasked);
        }

        nextRefresh = 0f;
    }

    /// <summary>One unit as it was at the last refresh.</summary>
    private readonly struct State
    {
        internal State(Unit unit, float condition, float ammo, string doing, bool idle)
        {
            Unit = unit;
            Target = CommanderSelectionService.ResolveClicked(unit) ?? unit;
            Condition = condition;
            Ammo = ammo;
            Doing = doing;
            Idle = idle;
        }

        internal Unit Unit { get; }

        /// <summary>Gets what a click on it selects, which is the vehicle when it rides in one.</summary>
        internal Unit Target { get; }

        internal float Condition { get; }

        /// <summary>Gets the ammunition left, 0 to 1, or -1 for a unit without weapons.</summary>
        internal float Ammo { get; }

        internal string Doing { get; }

        internal bool Idle { get; }
    }

    /// <summary>All units of one kind.</summary>
    private sealed class Line
    {
        private string? doing;

        internal Line(UnitDefinition definition, string name)
        {
            Definition = definition;
            Name = name;
        }

        internal UnitDefinition Definition { get; }

        internal string Name { get; }

        internal List<State> States { get; } = new();

        internal List<Unit> Units { get; } = new();

        internal List<Unit> Single { get; } = new();

        /// <summary>Gets what they do, worked out once: a line is made anew at every refresh.</summary>
        internal string Doing => doing ??= Summarize(States);
    }
}
