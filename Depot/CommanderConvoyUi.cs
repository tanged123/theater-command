using System.Collections.Generic;
using NuclearOption.MissionEditorScripts;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// The group presets window, opened from the vehicle depot: saved presets on the left, the builder on
/// the right. The builder is a top-down board, front up, of where each vehicle stands at its
/// destination. Pick a vehicle from the strip under it, click the board to place it, drag to move
/// it, right-click to remove.
/// </summary>
internal sealed class CommanderConvoyUi
{
    private const int WindowId = 0x434F4E56;
    private const string NameField = "ConvoyNameField";

    /// <summary>The board shows this many metres either side of the convoy's centre.</summary>
    private const float BoardMeters = 100f;
    private const float SnapMeters = 5f;
    private const float FineSnapMeters = 1f;
    private const float GridMeters = 5f;
    private const float MajorGridMeters = 25f;
    private const float ArrangeSpacingMeters = 20f;
    private const float ListWidth = 250f;
    private const float ColumnGap = 20f;
    private const float Inside = CommanderUiTheme.Inside;
    private const float PaletteHeight = 74f;

    private static readonly Vector2 MinSize = new(700f, 520f);

    private readonly CommanderSpawnService spawnService;
    private readonly List<VehicleDefinition> catalog = new();
    private CommanderConvoyService.ConvoyPreset editing = new();
    private int editingIndex = -1;
    private VehicleDefinition? brush;
    private int dragIndex = -1;
    private Rect windowRect;
    private bool positionInitialized;
    private Vector2 listScroll;
    private Vector2 paletteScroll;
    private bool helpVisible;
    private bool typing;
    private string status = string.Empty;

    internal CommanderConvoyUi(CommanderSpawnService spawnService)
    {
        this.spawnService = spawnService;
    }

    internal bool Visible { get; private set; }

    internal void Toggle()
    {
        if (Visible)
        {
            Hide();
        }
        else
        {
            Visible = true;
        }
    }

    internal void Hide()
    {
        Visible = false;
        dragIndex = -1;
        if (typing)
        {
            typing = false;
            CommanderShortcutInput.ModTextFieldOpen = false;
            InputFieldChecker.InsideInputField = false;
        }
    }

    internal bool ContainsScreenPoint(Vector2 screenPoint)
    {
        return Visible && CommanderWindowScale.Visual(WindowId, windowRect).Contains(CommanderUiScale.ScreenToGui(screenPoint));
    }

    internal void Draw()
    {
        if (!Visible)
        {
            return;
        }

        Vector2 size = CommanderWindowScale.Size(
            WindowId,
            new Vector2(Mathf.Min(860f, CommanderUiScale.Width - 24f), Mathf.Min(660f, CommanderPanelLayout.Height)),
            MinSize);
        if (!positionInitialized)
        {
            windowRect = new Rect(OpeningX(size.x), CommanderPanelLayout.Top, size.x, size.y);
            positionInitialized = true;
        }
        else
        {
            windowRect.size = size;
        }

        catalog.Clear();
        catalog.AddRange(spawnService.GetFilteredVehicleDefinitions("All"));
        windowRect = CommanderWindowScale.Window(WindowId, windowRect, DrawWindow, "Group presets");
        windowRect = CommanderWindowScale.Clamp(WindowId, windowRect);
    }

    /// <summary>Beside the map, or where that would cover the depot's window, as near to it as the screen allows.</summary>
    private static float OpeningX(float width)
    {
        float besideMap = CommanderUiScale.Width - CommanderPanelLayout.Edge - CommanderPanelLayout.RightColumnWidth - CommanderPanelLayout.Margin - width;
        float besideDepot = CommanderPanelLayout.Edge + CommanderBuyTabs.PanelWidth + CommanderPanelLayout.Margin;
        return Mathf.Max(CommanderPanelLayout.Edge, Mathf.Min(Mathf.Max(besideMap, besideDepot), CommanderUiScale.Width - CommanderPanelLayout.Edge - width));
    }

    /// <summary>5 m steps; with Shift held, 1 m.</summary>
    private static Vector2 Snap(Vector2 meters)
    {
        float step = Event.current != null && Event.current.shift ? FineSnapMeters : SnapMeters;
        return new Vector2(
            Mathf.Clamp(Mathf.Round(meters.x / step) * step, -BoardMeters, BoardMeters),
            Mathf.Clamp(Mathf.Round(meters.y / step) * step, -BoardMeters, BoardMeters));
    }

    private static CommanderConvoyService.ConvoyPreset Copy(CommanderConvoyService.ConvoyPreset source)
    {
        CommanderConvoyService.ConvoyPreset copy = new()
        {
            Name = source.Name,
            WaitForAll = source.WaitForAll,
        };
        copy.Slots.AddRange(source.Slots);
        return copy;
    }

    private static Vector2 ToBoard(Rect board, float pixelsPerMeter, Vector2 offset)
    {
        return new Vector2(board.center.x + (offset.x * pixelsPerMeter), board.center.y - (offset.y * pixelsPerMeter));
    }

    private static Rect MarkerRect(Rect board, float pixelsPerMeter, Vector2 offset, Vector2 size)
    {
        return new Rect(ToBoard(board, pixelsPerMeter, offset) - (size * 0.5f), size);
    }

    private static void DrawCircle(Vector2 centre, float radius, Color color, Rect clip)
    {
        const int segments = 64;
        Vector2 last = centre + new Vector2(radius, 0f);
        for (int i = 1; i <= segments; i++)
        {
            float angle = i * Mathf.PI * 2f / segments;
            Vector2 next = centre + new Vector2(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius);
            if ((i & 1) == 0 && clip.Contains(last) && clip.Contains(next))
            {
                CommanderUiTheme.DrawLine(last, next, color, 1f);
            }

            last = next;
        }
    }

    private static bool SideButton(Rect rect, ref float y, string label, string tip)
    {
        bool clicked = CommanderUiTheme.Press(new Rect(rect.x, y, rect.width, 26f), new GUIContent(label, tip), CommanderUiTheme.Button);
        y += 30f;
        return clicked;
    }

    private void DrawWindow(int windowId)
    {
        float y = CommanderUiTheme.TitleHeight;
        if (CommanderUiTheme.DrawHelpButton(windowRect.width, ref helpVisible))
        {
            const string help = "Build a group once, spawn it from any depot with one click. Pick a vehicle in the strip under the board, click the board to place it (front is up), drag to move (Shift for 1 m steps), right-click to remove. The board is where each vehicle stands when the group arrives. Order two or more of the group's vehicles with the Preset formation and they end on these spots again; pick another formation to move them like any group. Each vehicle drives to the rally point as soon as it is built.";
            y += CommanderUiTheme.DrawHelpOverlay(new Rect(Inside, y, windowRect.width - (Inside * 2f), 92f), help) + 10f;
        }

        if (CommanderUiTheme.CloseButton(windowRect.width))
        {
            Hide();
            return;
        }

        float bottom = windowRect.height - 38f;
        DrawSavedList(new Rect(Inside, y, ListWidth, bottom - y));
        float editorX = Inside + ListWidth + ColumnGap;
        DrawEditor(new Rect(editorX, y, windowRect.width - Inside - editorX, bottom - y));

        string footer = status.Length > 0 ? status : spawnService.SelectedDepot == null ? "Select a depot to spawn from." : $"Spawning from {spawnService.GetSelectedDepotLabel()}. Rally: {spawnService.GetRallyLabel()}";
        CommanderUiTheme.FitLineLabel(new Rect(Inside, bottom + 8f, windowRect.width - (Inside * 2f), 22f), footer, CommanderUiTheme.MutedLabel);

        // Keeps the game's keys and the mod's hotkeys out of the name field while it has focus.
        // Only on a change, so another window's text field keeps the flag it set.
        bool focused = GUI.GetNameOfFocusedControl() == NameField;
        if (focused != typing)
        {
            typing = focused;
            CommanderShortcutInput.ModTextFieldOpen = focused;
            InputFieldChecker.InsideInputField = focused;
        }

        CommanderUiTheme.DrawTooltip(new Rect(0f, 0f, windowRect.width, windowRect.height));
        GUI.DragWindow(new Rect(0f, 0f, windowRect.width - 128f, CommanderUiTheme.TitleHeight));
    }

    private void DrawSavedList(Rect rect)
    {
        float y = CommanderUiTheme.DrawSection(new Rect(rect.x, rect.y, rect.width, 18f), "Saved presets");
        if (CommanderUiTheme.Press(new Rect(rect.x, y, rect.width, 30f), new GUIContent("New preset", "Clears the builder for a new group."), CommanderUiTheme.Button))
        {
            editing = new CommanderConvoyService.ConvoyPreset();
            editingIndex = -1;
            status = string.Empty;
        }

        y += 38f;
        List<CommanderConvoyService.ConvoyPreset> presets = CommanderConvoyService.Presets;
        const float rowHeight = 50f;
        Rect view = new(rect.x, y, rect.width, rect.yMax - y);
        float contentHeight = presets.Count * (rowHeight + 4f);
        Rect inner = new(0f, 0f, view.width - (contentHeight > view.height ? 14f : 0f), Mathf.Max(view.height, contentHeight));
        listScroll = GUI.BeginScrollView(view, listScroll, inner);
        if (presets.Count == 0)
        {
            GUI.Label(new Rect(0f, 4f, inner.width, 60f), "Nothing saved yet. Build a group on the right and press Save.", CommanderUiTheme.MutedLabel);
        }

        for (int i = 0; i < presets.Count; i++)
        {
            CommanderConvoyService.ConvoyPreset preset = presets[i];
            Rect row = new(0f, i * (rowHeight + 4f), inner.width, rowHeight);
            bool locked = CommanderConvoyService.IsLocked(spawnService, preset, catalog, out string needs);
            GUI.enabled = spawnService.SelectedDepot != null && preset.Slots.Count > 0 && !locked;
            GUIContent spawn = locked
                ? new GUIContent("Locked", $"Needs research: {needs}.")
                : new GUIContent("Spawn", "Buys and queues this group at the selected depot.");
            if (CommanderUiTheme.Press(new Rect(row.xMax - 76f, row.y + 11f, 68f, 28f), spawn, CommanderUiTheme.Button))
            {
                Spawn(preset);
            }

            // Drawn after the button on it, because the control drawn first gets the click.
            GUI.enabled = true;
            CommanderUiTheme.DrawListRow(row, i == editingIndex, row.Contains(Event.current.mousePosition));
            float textWidth = row.width - 92f;
            CommanderUiTheme.ClipLineLabel(new Rect(row.x + 8f, row.y + 3f, textWidth, 24f), preset.Name, CommanderUiTheme.Label);
            string detail = $"{preset.Slots.Count} vehicles, {CommanderEconomyService.FundsLabel(Cost(preset, out _))}";
            CommanderUiTheme.ClipLineLabel(new Rect(row.x + 8f, row.y + 24f, textWidth, 22f), detail, CommanderUiTheme.Caption);
            if (GUI.Button(row, new GUIContent(string.Empty, $"{preset.Name}. Click to open it in the builder."), GUIStyle.none))
            {
                editing = Copy(preset);
                editingIndex = i;
                status = string.Empty;
            }
        }

        GUI.EndScrollView();
    }

    private void DrawEditor(Rect rect)
    {
        float x = rect.x;
        float y = rect.y;

        GUI.Label(new Rect(x, y + 4f, 46f, 22f), "Name", CommanderUiTheme.Caption);
        GUI.SetNextControlName(NameField);
        editing.Name = GUI.TextField(new Rect(x + 48f, y, rect.width - 48f, 28f), editing.Name, 32);

        y += 36f;
        float boardHeight = rect.yMax - y - PaletteHeight - 8f - 38f;
        float side = Mathf.Min(boardHeight, rect.width - 130f);
        Rect board = new(x, y, side, side);
        DrawBoard(board);
        DrawBoardSide(new Rect(board.xMax + 8f, y, rect.xMax - board.xMax - 8f, side));

        y = rect.yMax - PaletteHeight - 38f;
        DrawPalette(new Rect(x, y, rect.width, PaletteHeight));

        y += PaletteHeight + 8f;
        bool saved = editingIndex >= 0 && editingIndex < CommanderConvoyService.Presets.Count;
        float deleteWidth = saved ? 90f : 0f;
        float half = (rect.width - 8f - (saved ? deleteWidth + 8f : 0f)) / 2f;
        if (CommanderUiTheme.Press(new Rect(x, y, half, 30f), new GUIContent(saved ? "Save changes" : "Save as new", "Keeps this group in your saved list, across matches."), CommanderUiTheme.PrimaryButton))
        {
            Save();
        }

        bool locked = CommanderConvoyService.IsLocked(spawnService, editing, catalog, out string needs);
        GUI.enabled = spawnService.SelectedDepot != null && editing.Slots.Count > 0 && !locked;
        GUIContent spawn = locked
            ? new GUIContent("Needs research", $"Some of these vehicles need research: {needs}.")
            : new GUIContent("Spawn this", "Buys and queues the group on the board at the selected depot, saved or not.");
        if (CommanderUiTheme.Press(new Rect(x + half + 8f, y, half, 30f), spawn, CommanderUiTheme.Button))
        {
            Spawn(editing);
        }

        GUI.enabled = true;
        if (saved && CommanderUiTheme.Press(new Rect(rect.xMax - deleteWidth, y, deleteWidth, 30f), new GUIContent("Delete", "Deletes this saved preset. The group stays on the board."), CommanderUiTheme.DangerButton))
        {
            DeleteOpen();
        }
    }

    private void DrawBoard(Rect board)
    {
        GUI.Box(board, string.Empty, CommanderUiTheme.Inset);
        float pixelsPerMeter = board.width / (BoardMeters * 2f);
        Vector2 centre = board.center;
        Color accent = CommanderUiTheme.Accent;
        Color minor = new(accent.r, accent.g, accent.b, 0.05f);
        Color major = new(accent.r, accent.g, accent.b, 0.16f);
        Color axis = new(accent.r, accent.g, accent.b, 0.35f);

        for (float m = -BoardMeters; m <= BoardMeters + 0.01f; m += GridMeters)
        {
            float p = (m + BoardMeters) * pixelsPerMeter;
            Color color = Mathf.Approximately(m, 0f) ? axis : Mathf.Approximately(m % MajorGridMeters, 0f) ? major : minor;
            CommanderUiTheme.DrawLine(new Vector2(board.x + p, board.y), new Vector2(board.x + p, board.yMax), color, 1f);
            CommanderUiTheme.DrawLine(new Vector2(board.x, board.y + p), new Vector2(board.xMax, board.y + p), color, 1f);
        }

        GUIStyle tick = new(CommanderUiTheme.Caption) { fontSize = Mathf.Max(9, CommanderUiTheme.Caption.fontSize - 2) };
        for (float m = -BoardMeters + MajorGridMeters; m < BoardMeters; m += MajorGridMeters)
        {
            if (Mathf.Approximately(m, 0f))
            {
                continue;
            }

            float p = m * pixelsPerMeter;
            GUI.Label(new Rect(centre.x + p + 2f, centre.y + 1f, 40f, 14f), $"{m:0}", tick);
            GUI.Label(new Rect(centre.x + 2f, centre.y - p - 14f, 40f, 14f), $"{m:0}", tick);
        }

        Color ring = new(accent.r, accent.g, accent.b, 0.22f);
        for (float r = MajorGridMeters * 2f; r <= BoardMeters; r += MajorGridMeters * 2f)
        {
            DrawCircle(centre, r * pixelsPerMeter, ring, board);
        }

        GUI.Label(new Rect(board.x, board.y + 4f, board.width, 20f), "Front", new GUIStyle(CommanderUiTheme.Caption) { alignment = TextAnchor.MiddleCenter });
        GUI.Label(new Rect(board.x + 6f, board.yMax - 20f, 200f, 20f), $"Grid {GridMeters:0} m / {MajorGridMeters:0} m", CommanderUiTheme.Caption);

        Event current = Event.current;
        Vector2 mouseMeters = new((current.mousePosition.x - centre.x) / pixelsPerMeter, (centre.y - current.mousePosition.y) / pixelsPerMeter);
        bool inBoard = board.Contains(current.mousePosition);
        int hit = -1;
        Vector2 marker = new(44f, 30f);
        for (int i = 0; i < editing.Slots.Count; i++)
        {
            Rect r = MarkerRect(board, pixelsPerMeter, editing.Slots[i].Deploy, marker);
            if (r.Contains(current.mousePosition))
            {
                hit = i;
            }
        }

        if (inBoard && current.type == EventType.MouseDown)
        {
            if (current.button == 1 && hit >= 0)
            {
                editing.Slots.RemoveAt(hit);
                current.Use();
            }
            else if (current.button == 0 && hit >= 0)
            {
                dragIndex = hit;
                current.Use();
            }
            else if (current.button == 0 && brush != null)
            {
                editing.Slots.Add(new CommanderConvoyService.ConvoySlot(brush.jsonKey, Snap(mouseMeters)));
                current.Use();
            }
            else if (current.button == 0)
            {
                status = "Pick a vehicle in the strip below first.";
            }
        }
        else if (dragIndex >= 0 && dragIndex < editing.Slots.Count && current.type == EventType.MouseDrag)
        {
            editing.Slots[dragIndex] = new CommanderConvoyService.ConvoySlot(editing.Slots[dragIndex].Key, Snap(mouseMeters));
            current.Use();
        }
        else if (dragIndex >= 0 && (current.type == EventType.MouseUp || current.rawType == EventType.MouseUp))
        {
            dragIndex = -1;
        }

        for (int i = 0; i < editing.Slots.Count; i++)
        {
            CommanderConvoyService.ConvoySlot slot = editing.Slots[i];
            Rect r = MarkerRect(board, pixelsPerMeter, slot.Deploy, marker);
            VehicleDefinition? definition = CommanderConvoyService.Find(catalog, slot.Key);
            CommanderUiTheme.DrawListRow(r, i == dragIndex, i == hit);
            if (definition != null)
            {
                CommanderUnitGlyph.Draw(new Rect(r.x + 1f, r.y + 1f, r.width - 2f, r.height - 2f), definition);
            }
            else
            {
                GUI.Label(r, "?", new GUIStyle(CommanderUiTheme.WarningLabel) { alignment = TextAnchor.MiddleCenter });
            }

            GUI.Label(new Rect(r.x - 2f, r.y - 2f, 20f, 20f), (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), CommanderUiTheme.Caption);
            string tip = definition != null ? CommanderGameAccess.GetVehicleLabel(definition) : $"{slot.Key} (not available here)";
            GUI.Label(r, new GUIContent(string.Empty, $"{tip}\n#{i + 1} in roll-out order. Drag to move, right-click to remove."));
        }

        if (inBoard && brush != null && hit < 0 && dragIndex < 0)
        {
            Rect ghost = MarkerRect(board, pixelsPerMeter, Snap(mouseMeters), marker);
            Color previous = GUI.color;
            GUI.color = new Color(previous.r, previous.g, previous.b, 0.35f);
            CommanderUnitGlyph.Draw(ghost, brush);
            GUI.color = previous;
            CommanderUiTheme.DrawPatch(ghost, 0.12f);
        }

        if (inBoard)
        {
            Vector2 snapped = Snap(mouseMeters);
            string readout = $"X {snapped.x:+0;-0;0} m   Y {snapped.y:+0;-0;0} m";
            GUI.Label(new Rect(board.xMax - 186f, board.yMax - 20f, 180f, 20f), readout, new GUIStyle(CommanderUiTheme.Caption) { alignment = TextAnchor.MiddleRight });
        }
    }

    private void DrawBoardSide(Rect rect)
    {
        float y = CommanderUiTheme.DrawSection(new Rect(rect.x, rect.y, rect.width, 18f), "Arrange");
        const float spacing = ArrangeSpacingMeters;
        if (SideButton(rect, ref y, "Column", "One behind the other, in roll-out order."))
        {
            Arrange(i => new Vector2(0f, (((editing.Slots.Count - 1) * 0.5f) - i) * spacing));
        }

        if (SideButton(rect, ref y, "Staggered", "Two files, each vehicle offset from the one ahead."))
        {
            const float lane = SnapMeters;
            Arrange(i => new Vector2((i & 1) == 0 ? -lane : lane, (((editing.Slots.Count - 1) * 0.5f) - i) * spacing * 0.6f));
        }

        if (SideButton(rect, ref y, "Line", "Side by side, facing the front."))
        {
            Arrange(i => new Vector2((i - ((editing.Slots.Count - 1) * 0.5f)) * spacing, 0f));
        }

        if (SideButton(rect, ref y, "Wedge", "The first vehicle leads, the rest fan out behind it."))
        {
            Arrange(i =>
            {
                int rank = (i + 1) / 2;
                float sideSign = (i & 1) == 1 ? -1f : 1f;
                return new Vector2(sideSign * rank * spacing, (editing.Slots.Count / 4f * spacing) - (rank * spacing));
            });
        }

        GUI.enabled = editing.Slots.Count > 0;
        if (CommanderUiTheme.Press(new Rect(rect.x, y, rect.width, 26f), new GUIContent("Clear", "Takes every vehicle off the board."), CommanderUiTheme.DangerButton))
        {
            editing.Slots.Clear();
        }

        GUI.enabled = true;
        y += 34f;
        y = CommanderUiTheme.DrawSection(new Rect(rect.x, y, rect.width, 18f), "Total");
        float cost = Cost(editing, out int missing);
        GUI.Label(new Rect(rect.x, y, rect.width, 22f), $"{editing.Slots.Count} vehicles", CommanderUiTheme.Label);
        y += 22f;
        GUI.Label(new Rect(rect.x, y, rect.width, 22f), CommanderEconomyService.FundsLabel(cost), CommanderUiTheme.Label);
        y += 26f;
        if (missing > 0)
        {
            GUI.Label(new Rect(rect.x, y, rect.width, 60f), $"{missing} not available to this faction; skipped on spawn.", CommanderUiTheme.WarningLabel);
        }
    }

    private void DrawPalette(Rect rect)
    {
        const float tileWidth = 116f;
        float tileHeight = rect.height - 18f;
        Rect view = rect;
        Rect inner = new(0f, 0f, Mathf.Max(view.width, catalog.Count * (tileWidth + 4f)), view.height - 16f);
        paletteScroll = GUI.BeginScrollView(view, paletteScroll, inner);
        for (int i = 0; i < catalog.Count; i++)
        {
            VehicleDefinition definition = catalog[i];
            Rect tile = new(i * (tileWidth + 4f), 0f, tileWidth, tileHeight);
            CommanderUiTheme.DrawListRow(tile, ReferenceEquals(definition, brush), tile.Contains(Event.current.mousePosition));
            CommanderUnitGlyph.Draw(new Rect(tile.x + 1f, tile.y + 1f, tile.width - 2f, tile.height - 18f), definition);
            CommanderUiTheme.ClipLineLabel(new Rect(tile.x + 3f, tile.yMax - 19f, tile.width - 6f, 20f), CommanderGameAccess.GetVehicleLabel(definition), CommanderUiTheme.Caption);
            string tip = $"{CommanderGameAccess.GetVehicleLabel(definition)}  {CommanderEconomyService.FundsLabel(CommanderFactionVehicleService.GetPurchaseCost(definition))}\nClick, then click the board to place it.";
            if (GUI.Button(tile, new GUIContent(string.Empty, tip), GUIStyle.none))
            {
                brush = ReferenceEquals(definition, brush) ? null : definition;
            }
        }

        GUI.EndScrollView();
    }

    private void Arrange(System.Func<int, Vector2> place)
    {
        for (int i = 0; i < editing.Slots.Count; i++)
        {
            editing.Slots[i] = new CommanderConvoyService.ConvoySlot(editing.Slots[i].Key, Snap(place(i)));
        }
    }

    private float Cost(CommanderConvoyService.ConvoyPreset preset, out int missing)
    {
        float total = 0f;
        missing = 0;
        for (int i = 0; i < preset.Slots.Count; i++)
        {
            VehicleDefinition? definition = CommanderConvoyService.Find(catalog, preset.Slots[i].Key);
            if (definition == null)
            {
                missing++;
            }
            else
            {
                total += CommanderFactionVehicleService.GetPurchaseCost(definition);
            }
        }

        return total;
    }

    private void DeleteOpen()
    {
        List<CommanderConvoyService.ConvoyPreset> presets = CommanderConvoyService.Presets;
        status = $"Deleted {presets[editingIndex].Name}.";
        presets.RemoveAt(editingIndex);
        CommanderConvoyService.SavePresets();
        editingIndex = -1;
    }

    private void Save()
    {
        if (editing.Slots.Count == 0)
        {
            status = "Place at least one vehicle before saving.";
            return;
        }

        List<CommanderConvoyService.ConvoyPreset> presets = CommanderConvoyService.Presets;
        int moved = CommanderConvoyService.Separate(editing.Slots);
        editing.Name = CommanderConvoyService.CleanName(editing.Name);
        if (editing.Name.Length == 0)
        {
            editing.Name = $"Preset {presets.Count + 1}";
        }

        if (editingIndex >= 0 && editingIndex < presets.Count)
        {
            presets[editingIndex] = Copy(editing);
        }
        else
        {
            presets.Add(Copy(editing));
            editingIndex = presets.Count - 1;
        }

        CommanderConvoyService.SavePresets();
        status = moved > 0 ? $"Saved {editing.Name}. Moved {moved} spots that sat on another vehicle's." : $"Saved {editing.Name}.";
    }

    private void Spawn(CommanderConvoyService.ConvoyPreset preset)
    {
        int queued = CommanderConvoyService.Spawn(spawnService, preset, catalog);
        status = queued == 0
            ? $"Could not queue {preset.Name}: {spawnService.StatusText}"
            : queued < preset.Slots.Count
                ? $"Queued {queued} of {preset.Slots.Count} for {preset.Name}. {spawnService.StatusText}"
                : $"{preset.Name} queued: {queued} vehicles, sent as built.";
    }
}
