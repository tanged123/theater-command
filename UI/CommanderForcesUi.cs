using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// The FORCES panel: what you have and what it is doing, what each base has left, the control groups and
/// the log of the battle. It takes the place of the unit list, the air missions and the base supply windows.
/// </summary>
internal sealed partial class CommanderForcesUi
{
    private const int WindowId = 0x434F4D4C;
    private const float PanelWidth = 580f;
    private const float Inset = 12f;
    private const float RefreshSeconds = 1f;
    private const float DoubleClickSeconds = 0.35f;
    private const float BaseRowHeight = 86f;
    private const float GroupRowHeight = 32f;
    private const float LogRowHeight = 24f;

    private static readonly Vector2 MinSize = new(480f, 200f);
    private static readonly string[] PageNames = { "UNITS", "BASES", "GROUPS", "LOG" };

    private static GUIStyle? nameStyle;
    private static GUIStyle? rightStyle;
    private static GUIStyle? rightCaption;
    private static GUIStyle? rightMuted;

    private readonly CommanderSelectionService selectionService;
    private readonly CommanderGroupService groupService;
    private readonly CommanderAirCommandService airService;
    private readonly List<CommanderSupplyStoreService.BaseSupply> bases = new();
    private readonly List<Unit> scratch = new();

    private Page page = Page.Units;
    private Rect windowRect;
    private Vector2 scroll;
    private bool positionInitialized;
    private bool helpVisible;
    private float nextRefresh;

    /// <summary>How tall the window has to be to show all of the open page.</summary>
    private float wantedHeight = CommanderPanelLayout.MostSideHeight;
    private object? lastClicked;
    private float lastClickedAt;

    /// <summary>Initializes a new instance of the <see cref="CommanderForcesUi"/> class.</summary>
    /// <param name="selectionService">What a click on a line selects with.</param>
    /// <param name="groupService">Holds the control groups 1 to 9.</param>
    /// <param name="airService">Gives aircraft their tasks.</param>
    internal CommanderForcesUi(
        CommanderSelectionService selectionService,
        CommanderGroupService groupService,
        CommanderAirCommandService airService)
    {
        this.selectionService = selectionService;
        this.groupService = groupService;
        this.airService = airService;
    }

    private enum Page
    {
        Units,
        Bases,
        Groups,
        Log,
    }

    internal bool Visible { get; private set; }

    internal Rect Area => CommanderWindowScale.Visual(WindowId, windowRect);

    private static GUIStyle NameStyle => nameStyle ??= new GUIStyle(CommanderUiTheme.Figure) { fontSize = CommanderUiTheme.Figure.fontSize - 2, alignment = TextAnchor.MiddleLeft, wordWrap = false, clipping = TextClipping.Clip };

    private static GUIStyle RightStyle => rightStyle ??= new GUIStyle(CommanderUiTheme.Label) { alignment = TextAnchor.MiddleRight, wordWrap = false, clipping = TextClipping.Clip };

    private static GUIStyle RightCaption => rightCaption ??= new GUIStyle(CommanderUiTheme.Caption) { alignment = TextAnchor.MiddleRight };

    private static GUIStyle RightMuted => rightMuted ??= new GUIStyle(CommanderUiTheme.MutedLabel) { alignment = TextAnchor.MiddleRight };

    internal void Toggle()
    {
        Visible = !Visible;
        nextRefresh = 0f;
    }

    internal void Hide()
    {
        Visible = false;
    }

    /// <summary>Opens the window on the bases and their stores.</summary>
    internal void ShowBases()
    {
        page = Page.Bases;
        nextRefresh = 0f;
        Visible = true;
    }

    internal void ResetPosition()
    {
        positionInitialized = false;
    }

    internal bool ContainsScreenPoint(Vector2 screenPoint)
    {
        return Visible && Area.Contains(CommanderUiScale.ScreenToGui(screenPoint));
    }

    internal void Tick()
    {
        if (!Visible)
        {
            return;
        }

        Vector2 size = CommanderWindowScale.Size(WindowId, CommanderPanelLayout.SideSize(PanelWidth, wantedHeight), MinSize);
        if (!positionInitialized)
        {
            windowRect = CommanderPanelLayout.Left(size);
            positionInitialized = true;
        }
        else
        {
            windowRect.size = size;
        }

        windowRect = CommanderWindowScale.Clamp(WindowId, windowRect);
        if (!CommanderScheduler.IsDueRealtime(ref nextRefresh, RefreshSeconds))
        {
            return;
        }

        switch (page)
        {
            case Page.Units:
                RefreshUnits();
                break;
            case Page.Bases:
                CommanderSupplyStoreService.Instance?.CollectBaseSupply(bases);
                break;
            default:
                break;
        }
    }

    internal void Draw()
    {
        if (Visible)
        {
            windowRect = CommanderWindowScale.Window(WindowId, windowRect, DrawWindow, "FORCES");
        }
    }

    /// <summary>A thin gauge, green while there is enough, gold when it runs low and red when it is nearly gone.</summary>
    private static void DrawGauge(Rect rect, float fraction)
    {
        CommanderUiTheme.DrawBar(rect, fraction, CommanderUiTheme.StatusColor(fraction));
    }

    /// <summary>One of a base's two stores: how full it is, what it holds, and the button that fills it.</summary>
    /// <returns>True when the button was pressed.</returns>
    private static bool DrawStore(Rect rect, string label, float held, float most, float price, bool canBuy)
    {
        const float buttonWidth = 104f;
        float fraction = most > 0f ? held / most : 0f;
        GUI.Label(new Rect(rect.x, rect.y, 52f, rect.height), label, CommanderUiTheme.MutedLabel);
        float right = rect.xMax - buttonWidth;
        GUI.Label(new Rect(right - 176f, rect.y, 166f, rect.height), $"{held:0} of {most:0} kg   {fraction * 100f:0}%", RightStyle);
        DrawGauge(new Rect(rect.x + 56f, rect.center.y - 2f, Mathf.Max(20f, right - 184f - rect.x - 56f), 4f), fraction);
        if (!canBuy)
        {
            return false;
        }

        bool oldEnabled = GUI.enabled;
        GUI.enabled = oldEnabled && price > 0f;
        bool pressed = CommanderUiTheme.FitWordButton(
            new Rect(right, rect.y, buttonWidth, rect.height),
            new GUIContent(
                price > 0f ? $"BUY  {CommanderEconomyService.FundsLabel(price)}" : "FULL",
                "Delivers at once, and shares it out so that every depot of this base is equally full."),
            CommanderUiTheme.Button);
        GUI.enabled = oldEnabled;
        return pressed;
    }

    private void DrawWindow(int windowId)
    {
        CommanderUiTheme.DrawHelpButton(windowRect.width, ref helpVisible);
        if (CommanderUiTheme.Press(new Rect(windowRect.width - 34f, 3f, 26f, 22f), "X", CommanderUiTheme.ChromeButton))
        {
            Hide();
            return;
        }

        float y = 34f;
        if (helpVisible)
        {
            y += CommanderUiTheme.DrawHelpOverlay(
                new Rect(Inset, y, windowRect.width - (Inset * 2f), 66f),
                "Click a line to select those units, click it twice to go there. The mark before a name shows each unit on its own. With aircraft selected, their task is at the bottom. Hold the add key to add to what is selected.") + 10f;
        }

        Rect tabs = new(Inset, y, windowRect.width - (Inset * 2f), 26f);
        for (int i = 0; i < PageNames.Length; i++)
        {
            if (CommanderUiTheme.PressTab(new Rect(tabs.x + (i * 104f), tabs.y, 96f, tabs.height), PageNames[i], (int)page == i) && (int)page != i)
            {
                page = (Page)i;
                scroll = Vector2.zero;
                nextRefresh = 0f;
            }
        }

        y = tabs.yMax + 8f;
        Rect body = new(Inset, y, windowRect.width - (Inset * 2f), windowRect.height - y - Inset);
        switch (page)
        {
            case Page.Units:
                DrawUnits(body);
                break;
            case Page.Bases:
                DrawBases(body);
                break;
            case Page.Groups:
                DrawGroups(body);
                break;
            default:
                DrawLog(body);
                break;
        }

        CommanderUiTheme.DrawTooltip(new Rect(0f, 0f, windowRect.width, windowRect.height));
        GUI.DragWindow(new Rect(0f, 0f, windowRect.width - 72f, 28f));
    }

    /// <summary>Makes the window as tall as it has to be for <paramref name="rect"/> to hold <paramref name="contentHeight"/>.</summary>
    private void WantRoom(Rect rect, float contentHeight)
    {
        wantedHeight = windowRect.height - rect.height + contentHeight;
    }

    /// <summary>Starts a scrolling list of <paramref name="contentHeight"/> and gives the width its lines may use.</summary>
    private float BeginList(Rect rect, float contentHeight)
    {
        WantRoom(rect, contentHeight);
        float width = rect.width - (contentHeight > rect.height + 0.5f ? 16f : 0f);
        scroll = GUI.BeginScrollView(rect, scroll, new Rect(0f, 0f, width, Mathf.Max(contentHeight, rect.height)));
        return width;
    }

    /// <summary>Selects <paramref name="units"/>; the second click on the same line in a row goes there too.</summary>
    private void Pick(IReadOnlyList<Unit> units, object line)
    {
        scratch.Clear();
        for (int i = 0; i < units.Count; i++)
        {
            if (units[i] != null && !units[i].disabled)
            {
                scratch.Add(units[i]);
            }
        }

        selectionService.SelectUnits(scratch, CommanderShortcutInput.IsPressed(CommanderSettings.AddModifier));
        bool again = ReferenceEquals(line, lastClicked) && Time.unscaledTime - lastClickedAt <= DoubleClickSeconds;
        lastClicked = again ? null : line;
        lastClickedAt = Time.unscaledTime;
        if (again)
        {
            CommanderCameraFollowService.Instance?.FocusSelection();
            CommanderTacticalMapService.Instance?.Shrink();
        }
    }

    private void DrawBases(Rect rect)
    {
        CommanderSupplyStoreService? stores = CommanderSupplyStoreService.Instance;
        if (stores == null || bases.Count == 0)
        {
            WantRoom(rect, 44f);
            GUI.Label(new Rect(rect.x, rect.y, rect.width, 44f), "You hold no airfield with a supply depot. Until you do, fuel and ammunition are free.", CommanderUiTheme.MutedLabel);
            return;
        }

        // One amount for every BUY button, because the prices on them follow it.
        GUI.Label(new Rect(rect.x, rect.y, 200f, 26f), $"One delivery: {CommanderSupplyStoreService.PurchaseSizeLabel} of a store", CommanderUiTheme.MutedLabel);
        float picked = GUI.HorizontalSlider(new Rect(rect.x + 210f, rect.y + 8f, 220f, 12f), CommanderSupplyStoreService.PurchasePercent, 1f, 100f);
        if (!Mathf.Approximately(picked, CommanderSupplyStoreService.PurchasePercent))
        {
            CommanderSupplyStoreService.PurchasePercent = picked;
        }

        Rect view = new(rect.x, rect.y + 30f, rect.width, rect.height - 30f);
        float width = BeginList(view, bases.Count * BaseRowHeight);
        for (int i = 0; i < bases.Count; i++)
        {
            CommanderSupplyStoreService.BaseSupply row = bases[i];
            Rect line = new(0f, i * BaseRowHeight, width, BaseRowHeight);
            CommanderUiTheme.DrawListRow(line, picked: false, hovered: false);
            string where = row.DistanceKm >= float.MaxValue * 0.5f ? string.Empty : $"{row.DistanceKm:0.0} km away, ";
            GUI.Label(new Rect(line.x + 4f, line.y + 4f, width * 0.6f, 24f), row.Units == null ? "Depots in the field" : row.Name, NameStyle);
            GUI.Label(new Rect(line.xMax - 260f, line.y + 4f, 256f, 24f), $"{where}{row.Stores} depot{(row.Stores == 1 ? string.Empty : "s")}", RightStyle);

            // Depots in the field are scattered over the map, so filling them as one would move supplies between fronts.
            bool fuel = DrawStore(new Rect(line.x + 4f, line.y + 30f, width - 8f, 24f), "Fuel", row.FuelKg, row.FuelMaxKg, row.FuelPrice, row.Units != null);
            bool ammo = DrawStore(new Rect(line.x + 4f, line.y + 57f, width - 8f, 24f), "Ammo", row.AmmoKg, row.AmmoMaxKg, row.AmmoPrice, row.Units != null);
            if (row.Units != null && (fuel || ammo))
            {
                string message;
                if (fuel)
                {
                    stores.TryBuyBaseFuel(row.Name, row.Units, out message);
                }
                else
                {
                    stores.TryBuyBaseAmmo(row.Name, row.Units, out message);
                }

                // A guest's order is answered by the host later, so it is empty here.
                if (message.Length > 0)
                {
                    CommanderAlertService.Instance?.NotifySupply(message, row.Units.Count > 0 ? row.Units[0] : null);
                }

                nextRefresh = 0f;
            }
        }

        GUI.EndScrollView();
    }

    private void DrawGroups(Rect rect)
    {
        string keys = CommanderSettings.GroupHotkeys
            ? $"{CommanderKeys.Name(CommanderSettings.GroupModifier.MainKey)} and a number makes a group of what is selected. The number alone selects it again."
            : "SET makes a group of what is selected.";
        GUI.Label(new Rect(rect.x, rect.y, rect.width, 26f), keys, CommanderUiTheme.MutedLabel);
        Rect view = new(rect.x, rect.y + 28f, rect.width, rect.height - 28f);
        float width = BeginList(view, CommanderGroupService.GroupCount * GroupRowHeight);
        bool oldEnabled = GUI.enabled;
        for (int id = 1; id <= CommanderGroupService.GroupCount; id++)
        {
            IReadOnlyList<Unit> units = groupService.GetGroup(id);
            Rect line = new(0f, (id - 1) * GroupRowHeight, width, GroupRowHeight);
            Rect text = new(line.x, line.y, width - 150f, line.height);
            GUI.enabled = oldEnabled && units.Count > 0;
            if (GUI.Button(text, GUIContent.none, GUIStyle.none))
            {
                Pick(units, units);
            }

            GUI.enabled = oldEnabled;
            CommanderUiTheme.DrawListRow(line, picked: false, units.Count > 0 && text.Contains(Event.current.mousePosition));
            GUI.Label(new Rect(line.x + 10f, line.y, 30f, line.height), id.ToString(CultureInfo.InvariantCulture), CommanderUiTheme.Caption);
            if (units.Count == 0)
            {
                GUI.Label(new Rect(line.x + 44f, line.y, text.width - 48f, line.height), "Empty", CommanderUiTheme.MutedLabel);
            }
            else
            {
                CommanderUiTheme.FitLineLabel(new Rect(line.x + 44f, line.y, text.width - 48f, line.height), DescribeGroup(units), NameStyle);
            }

            GUI.enabled = oldEnabled && selectionService.SelectedUnits.Count > 0;
            if (CommanderUiTheme.Press(new Rect(line.xMax - 142f, line.y + 3f, 64f, 26f), new GUIContent("SET", "Makes this group out of the units selected now."), CommanderUiTheme.Button))
            {
                groupService.AssignSelection(id);
            }

            GUI.enabled = oldEnabled && units.Count > 0;
            if (CommanderUiTheme.Press(new Rect(line.xMax - 74f, line.y + 3f, 70f, 26f), new GUIContent("CLEAR", "Empties the group. The units stay where they are."), CommanderUiTheme.Button))
            {
                groupService.ClearGroup(id);
            }

            GUI.enabled = oldEnabled;
        }

        GUI.EndScrollView();
    }

    /// <summary>What a group is made of, such as "4 Type-12 MBT, 2 AFV8 IFV".</summary>
    private string DescribeGroup(IReadOnlyList<Unit> units)
    {
        groupCounts.Clear();
        for (int i = 0; i < units.Count; i++)
        {
            if (units[i] != null && !units[i].disabled)
            {
                string name = units[i].definition != null ? units[i].definition.unitName : units[i].unitName;
                groupCounts.TryGetValue(name, out int count);
                groupCounts[name] = count + 1;
            }
        }

        parts.Clear();
        foreach (KeyValuePair<string, int> kind in groupCounts)
        {
            parts.Add($"{kind.Value} {kind.Key}");
        }

        return string.Join(", ", parts);
    }

    /// <summary>Kills, losses and arrivals, newest first.</summary>
    private void DrawLog(Rect rect)
    {
        IReadOnlyList<CommanderAlertService.LogEntry> log = CommanderAlertService.Instance?.Log
            ?? Array.Empty<CommanderAlertService.LogEntry>();
        if (log.Count == 0)
        {
            WantRoom(rect, 26f);
            GUI.Label(new Rect(rect.x, rect.y, rect.width, 26f), "Nothing has happened yet.", CommanderUiTheme.MutedLabel);
            return;
        }

        float width = BeginList(rect, log.Count * LogRowHeight);
        for (int i = 0; i < log.Count; i++)
        {
            Rect line = new(0f, i * LogRowHeight, width, LogRowHeight);
            if (line.yMax < scroll.y || line.y > scroll.y + rect.height)
            {
                continue;
            }

            CommanderAlertService.LogEntry entry = log[i];
            bool canShow = entry.Unit != null && !entry.Unit.disabled;
            if (canShow && GUI.Button(line, GUIContent.none, GUIStyle.none))
            {
                scratch.Clear();
                scratch.Add(entry.Unit!);
                selectionService.SelectUnits(scratch, false);
                CommanderCameraFollowService.Instance?.FocusSelection();
            }

            CommanderUiTheme.DrawListRow(line, picked: false, canShow && line.Contains(Event.current.mousePosition));
            GUI.Label(new Rect(line.x + 4f, line.y, 56f, line.height), entry.Timestamp, CommanderUiTheme.MutedLabel);
            Color previous = GUI.contentColor;
            GUI.contentColor = CommanderUiTheme.Ink(CommanderUiTheme.EventColor(entry.Kind));
            CommanderUiTheme.FitLineLabel(new Rect(line.x + 64f, line.y, width - 134f, line.height), entry.Text, NameStyle);
            GUI.contentColor = previous;
            if (canShow)
            {
                GUI.Label(new Rect(line.xMax - 64f, line.y, 58f, line.height), "SHOW", RightCaption);
            }
        }

        GUI.EndScrollView();
    }
}
