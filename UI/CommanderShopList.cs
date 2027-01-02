using System;
using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// The list at the top of every buying panel: a search field, the groups as plain words of which one is
/// open, and under them one row per unit or building with its symbol, its name and its price or the reason
/// it cannot be bought. The versions of one vehicle share a row, which a click opens and closes.
/// </summary>
/// <remarks>
/// The panel that owns the list fills it when <see cref="NeedsRows"/> says so, a few times a second and
/// only in the layout event, so the prices, the reserves and what a side already has are not looked up
/// for a hundred units several times a frame.
/// </remarks>
internal sealed class CommanderShopList
{
    private const float SearchHeight = 36f;
    private const float SearchGap = 8f;
    private const float FilterWidth = 92f;
    private const float RowHeight = 34f;
    private const float WordHeight = 28f;
    private const float WordGap = 20f;
    private const float GroupsGap = 8f;
    private const float CaptionHeight = 28f;

    /// <summary>A roster gets another column for every this much width.</summary>
    private const float LeastColumn = 300f;
    private const float ColumnGap = 16f;

    /// <summary>The versions under a family's row are set in by this much.</summary>
    private const float VersionIndent = 22f;
    private const float ArrowSize = 12f;

    private const int SmallestName = 14;
    private const string AllWord = "All";
    private const float RefreshSeconds = 0.5f;
    private const float DoubleClickSeconds = 0.35f;

    private static GUIStyle? priceStyle;
    private static GUIStyle? reasonStyle;
    private static GUIStyle? noteStyle;
    private static GUIStyle? nameStyle;
    private static GUIStyle? wordStyle;
    private static GUIStyle? countStyle;
    private static Texture2D? arrowRight;
    private static Texture2D? arrowDown;

    private readonly string searchField;
    private readonly bool opensWithAll;
    private readonly bool roster;
    private readonly List<Row> rows = new();
    private readonly List<string> groups = new();
    private readonly Dictionary<string, int> groupCounts = new();

    private List<CommanderShopPlan.Line>? lines;
    private int linesColumns;
    private float linesHeight;
    private string? openFamily;
    private string? openGroup;
    private float lastWidth = 420f;
    private Vector2 scroll;
    private string search = string.Empty;
    private bool onlyBuyable;
    private bool onlyUnlocked;
    private bool anyLocked;
    private bool typing;
    private bool dropFocus;
    private bool stale = true;
    private float nextRefresh;
    private object? lastClicked;
    private object? revealed;
    private float lastClickedAt;

    /// <summary>Initializes a new instance of the <see cref="CommanderShopList"/> class.</summary>
    /// <param name="name">Unique among the lists; it names the search field for the keyboard focus.</param>
    /// <param name="opensWithAll">Lists every group under its name until the player clicks one of them.</param>
    /// <param name="roster">For choosing among everything there is instead of buying: opens with all, stands in as
    /// many columns as there is room for, and has no filters for what is unlocked and what can be bought.</param>
    internal CommanderShopList(string name, bool opensWithAll = false, bool roster = false)
    {
        this.opensWithAll = opensWithAll || roster;
        this.roster = roster;
        searchField = "gc.shop." + name;
    }

    /// <summary>True when the owner should <see cref="Clear"/> the rows and add them again.</summary>
    internal bool NeedsRows => Event.current.type == EventType.Layout && (stale || Time.unscaledTime >= nextRefresh);

    /// <summary>The unit that was clicked twice in a row in the last <see cref="Draw"/>, which buys it.</summary>
    internal bool DoubleClicked { get; private set; }

    /// <summary>How tall the search row, the groups and the open one are, for a panel that is as tall as its content.</summary>
    internal float WantedHeight
    {
        get
        {
            float rowsHeight = ContentHeight(ColumnsIn(lastWidth));
            return SearchHeight + SearchGap + GroupsHeight(lastWidth) + (rowsHeight > 0f ? rowsHeight : 48f);
        }
    }

    private static GUIStyle NameStyle => nameStyle ??= new GUIStyle(CommanderUiTheme.Label) { fontSize = CommanderUiTheme.Label.fontSize + 1, wordWrap = false, clipping = TextClipping.Clip };

    private static GUIStyle PriceStyle => priceStyle ??= new GUIStyle(NameStyle) { alignment = TextAnchor.MiddleRight };

    private static GUIStyle ReasonStyle => reasonStyle ??= new GUIStyle(CommanderUiTheme.WarningLabel) { alignment = TextAnchor.MiddleRight, wordWrap = false, clipping = TextClipping.Clip };

    private static GUIStyle NoteStyle => noteStyle ??= new GUIStyle(CommanderUiTheme.MutedLabel) { alignment = TextAnchor.MiddleRight, wordWrap = false, clipping = TextClipping.Clip };

    private static GUIStyle WordStyle => wordStyle ??= new GUIStyle(CommanderUiTheme.Label) { fontSize = CommanderUiTheme.Label.fontSize + 1, wordWrap = false };

    private static GUIStyle CountStyle => countStyle ??= new GUIStyle(CommanderUiTheme.MutedLabel) { alignment = TextAnchor.MiddleLeft, wordWrap = false, clipping = TextClipping.Clip };

    /// <summary>Has the rows filled again at the next chance: another base, another mission.</summary>
    internal void Refresh()
    {
        stale = true;
    }

    internal void Clear()
    {
        rows.Clear();
        lines = null;
        groups.Clear();
        groupCounts.Clear();
        anyLocked = false;
        stale = false;
        nextRefresh = Time.unscaledTime + RefreshSeconds;
    }

    /// <summary>Puts a group's heading in the list; groups show in the order they are declared.</summary>
    internal void AddGroup(string title)
    {
        groups.Add(title);
        groupCounts[title] = 0;
    }

    internal void Add(Row row)
    {
        if (!groupCounts.ContainsKey(row.Group))
        {
            AddGroup(row.Group);
        }

        rows.Add(row);
        lines = null;
        anyLocked |= row.Locked;
        if (Matches(row))
        {
            groupCounts[row.Group]++;
        }
    }

    /// <summary>
    /// Opens the group of the row with this key (its unit, unless it was given one), so that what is picked can be
    /// seen. A list that shows every group keeps doing so.
    /// </summary>
    internal void Reveal(object? key)
    {
        if (ShowsAll())
        {
            return;
        }

        for (int i = 0; i < rows.Count; i++)
        {
            if (ReferenceEquals(rows[i].Key, key))
            {
                openGroup = rows[i].Group;
                lines = null;
                scroll = Vector2.zero;
                return;
            }
        }
    }

    /// <summary><see cref="Reveal"/>, but only the first time for a key: a list that is filled again every
    /// half second must not take the player back from another group.</summary>
    internal void RevealOnce(object? key)
    {
        if (!ReferenceEquals(key, revealed))
        {
            revealed = key;
            Reveal(key);
        }
    }

    /// <summary>Gives the keyboard back to the game. Safe outside OnGUI, so a closing panel can call it.</summary>
    internal void ReleaseKeyboard()
    {
        if (typing)
        {
            SetTyping(false);
            dropFocus = true;
        }
    }

    /// <summary>Draws the search row and the list. Returns the row that was clicked, or null.</summary>
    /// <param name="rect">Where the list goes, in the panel's own coordinates.</param>
    /// <param name="selected">The key of the row whose details the panel shows.</param>
    /// <param name="emptyText">What to say when there is nothing to list at all.</param>
    internal Row? Draw(Rect rect, object? selected, string emptyText)
    {
        DoubleClicked = false;
        DrawSearch(new Rect(rect.x, rect.y, rect.width, SearchHeight));

        lastWidth = rect.width;
        float top = SearchHeight + SearchGap;
        if (rows.Count > 0)
        {
            DrawGroups(new Rect(rect.x, rect.y + top, rect.width, 0f));
            top += GroupsHeight(rect.width);
        }

        Rect view = new(rect.x, rect.y + top, rect.width, rect.height - top);
        if (rows.Count == 0)
        {
            GUI.Label(new Rect(view.x + 4f, view.y + 4f, view.width - 8f, 44f), emptyText, CommanderUiTheme.MutedLabel);
            return null;
        }

        int columns = ColumnsIn(view.width);
        float contentHeight = ContentHeight(columns);
        if (contentHeight <= 0f)
        {
            GUI.Label(
                new Rect(view.x + 4f, view.y + 4f, view.width - 8f, 44f),
                onlyBuyable ? "Nothing here that you can buy now." : onlyUnlocked ? "Nothing here that you have unlocked." : "Nothing by that name.",
                CommanderUiTheme.MutedLabel);
            return null;
        }

        bool scrolls = contentHeight > view.height + 0.5f;
        float width = view.width - (scrolls ? 12f : 0f);
        float columnWidth = (width - ((columns - 1) * ColumnGap)) / columns;
        scroll = GUI.BeginScrollView(view, scroll, new Rect(0f, 0f, width, Mathf.Max(contentHeight, view.height)));
        Row? clicked = null;
        CommanderShopPlan.Line? family = null;
        foreach (CommanderShopPlan.Line line in Plan(columns))
        {
            if (line.Caption != null)
            {
                GUI.Label(new Rect(0f, line.Y, width, CaptionHeight), line.Caption, CommanderUiTheme.Caption);
                continue;
            }

            Rect spot = new(line.Column * (columnWidth + ColumnGap), line.Y, columnWidth, RowHeight);
            if (spot.yMax < scroll.y || spot.y > scroll.y + view.height)
            {
                continue;
            }

            if (line.Versions != null)
            {
                // An open family has its lit row among the versions.
                if (DrawFamily(spot, line, !line.Open && line.Versions.Exists(row => IsPicked(row, selected))))
                {
                    family = line;
                }
            }
            else if (DrawRow(spot, line.Row!, line.IsVersion, IsPicked(line.Row!, selected)))
            {
                clicked = line.Row;
            }
        }

        GUI.EndScrollView();
        if (family != null)
        {
            Turn(family, columns, view.height);
            lastClicked = null;
        }

        if (clicked != null)
        {
            DoubleClicked = ReferenceEquals(clicked.Key, lastClicked) && Time.unscaledTime - lastClickedAt <= DoubleClickSeconds;
            lastClicked = DoubleClicked ? null : clicked.Key;
            lastClickedAt = Time.unscaledTime;
        }

        return clicked;
    }

    private static void SetTyping(bool value)
    {
        CommanderShortcutInput.ModTextFieldOpen = value;
        NuclearOption.MissionEditorScripts.InputFieldChecker.InsideInputField = value;
    }

    private static bool IsPicked(Row row, object? selected)
    {
        return row.Picked || ReferenceEquals(row.Key, selected);
    }

    /// <summary>A family: its name, how many versions are listed, what they cost, and why none of them can be bought.</summary>
    private static bool DrawFamily(Rect rect, CommanderShopPlan.Line line, bool selected)
    {
        List<Row> versions = line.Versions!;
        Row lead = versions[0];
        bool pressed = GUI.Button(rect, new GUIContent(string.Empty, line.Open ? "Closes the versions." : "Lists the versions."), GUIStyle.none);
        if (Event.current.type != EventType.Repaint)
        {
            return pressed;
        }

        bool buyable = versions.Exists(static row => row.Reason == null);
        CommanderUiTheme.DrawListRow(rect, selected, rect.Contains(Event.current.mousePosition));
        Color previous = GUI.color;
        Color dimmed = new(previous.r, previous.g, previous.b, previous.a * (buyable ? 1f : 0.5f));
        GUI.color = dimmed;
        DrawSymbol(rect, 0f, lead);

        string price = PriceOf(versions);
        float priceWidth = PriceStyle.CalcSize(new GUIContent(price)).x + 2f;
        float right = rect.xMax - 10f - priceWidth;
        string count = $"{versions.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)} versions";
        float countWidth = CountStyle.CalcSize(new GUIContent(count)).x + 2f;
        float nameX = rect.x + 44f;
        float nameWidth = Mathf.Min(NameStyle.CalcSize(new GUIContent(lead.Family!.Name)).x + 2f, right - nameX - countWidth - ArrowSize - 26f);
        float arrowX = nameX + nameWidth + 10f + countWidth + 4f;
        GUI.Label(new Rect(right, rect.y, priceWidth, rect.height), price, PriceStyle);
        CommanderUiTheme.FitClipLabel(new Rect(nameX, rect.y, nameWidth, rect.height), lead.Family.Name, NameStyle, SmallestName);
        GUI.Label(new Rect(nameX + nameWidth + 10f, rect.y, countWidth, rect.height), count, CountStyle);
        GUI.color = new Color(dimmed.r, dimmed.g, dimmed.b, dimmed.a * 0.7f);
        GUI.DrawTexture(new Rect(arrowX, rect.y + ((rect.height - ArrowSize) / 2f), ArrowSize, ArrowSize), Arrow(line.Open));
        GUI.color = previous;

        // One reason for all of them, or how many are waiting, where there is room for it.
        bool sameReason = !buyable && versions.TrueForAll(row => row.Reason == versions[0].Reason);
        string extra = sameReason ? lead.Reason! : lead.Cost != null ? HeldOf(versions) : string.Empty;
        GUIStyle style = sameReason ? ReasonStyle : NoteStyle;
        float extraWidth = extra.Length > 0 ? style.CalcSize(new GUIContent(extra)).x + 2f : 0f;
        if (extraWidth > 0f && arrowX + ArrowSize + 8f + extraWidth + 10f <= right)
        {
            GUI.Label(new Rect(right - extraWidth - 10f, rect.y, extraWidth, rect.height), extra, style);
        }

        return pressed;
    }

    /// <summary>"$5.20m to $15.7m", or what is waiting where nothing is for sale.</summary>
    private static string PriceOf(List<Row> versions)
    {
        float least = float.MaxValue;
        float most = float.MinValue;
        foreach (Row row in versions)
        {
            if (row.Cost is float cost)
            {
                least = Mathf.Min(least, cost);
                most = Mathf.Max(most, cost);
            }
        }

        if (most < least)
        {
            return HeldOf(versions);
        }

        string from = CommanderEconomyService.FundsLabel(least);
        string to = CommanderEconomyService.FundsLabel(most);
        return from == to ? from : $"{from} to {to}";
    }

    private static string HeldOf(List<Row> versions)
    {
        int held = 0;
        foreach (Row row in versions)
        {
            held += row.Held;
        }

        return held > 0 ? $"{held.ToString(System.Globalization.CultureInfo.InvariantCulture)} {versions[0].HeldWord}" : string.Empty;
    }

    /// <summary>A thin arrow: to the right, or down for an open family.</summary>
    private static Texture2D Arrow(bool open)
    {
        ref Texture2D? arrow = ref open ? ref arrowDown : ref arrowRight;
        if (arrow != null)
        {
            return arrow;
        }

        const int Pixels = 24;
        arrow = new Texture2D(Pixels, Pixels, TextureFormat.RGBA32, false) { name = "Family Arrow", wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < Pixels; y++)
        {
            for (int x = 0; x < Pixels; x++)
            {
                // How far along the way it points, and how far beside its middle line.
                float along = (open ? Pixels - 1 - y : x) - 7.5f;
                float beside = Mathf.Abs((open ? x : y) - 11.5f);
                float off = Mathf.Abs(along + beside - 8f) * 0.707f;
                float past = Mathf.Max(0f, beside - 8f);
                arrow.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(2f - off) * Mathf.Clamp01(1f - past)));
            }
        }

        arrow.Apply(false, true);
        return arrow;
    }

    private static void DrawSymbol(Rect rect, float indent, Row row)
    {
        Rect icon = new(rect.x + 6f + indent, rect.y, 30f, rect.height);
        if (row.Symbol != null)
        {
            CommanderUnitGlyph.Draw(icon, row.Symbol, plain: true);
        }
        else
        {
            CommanderUnitGlyph.Draw(icon, row.Definition, plain: true);
        }
    }

    private static bool DrawRow(Rect rect, Row row, bool version, bool selected)
    {
        bool buyable = row.Reason == null;
        string tooltip = row.Tooltip;
        bool pressed = GUI.Button(rect, new GUIContent(string.Empty, tooltip), GUIStyle.none);
        if (Event.current.type != EventType.Repaint)
        {
            return pressed;
        }

        string name = version ? row.Family!.Version : row.Name;
        float indent = version ? VersionIndent : 0f;
        CommanderUiTheme.DrawListRow(rect, selected, rect.Contains(Event.current.mousePosition));
        Color previous = GUI.color;
        GUI.color = new Color(previous.r, previous.g, previous.b, previous.a * (buyable ? 1f : 0.5f));
        DrawSymbol(rect, indent, row);

        float priceWidth = PriceStyle.CalcSize(new GUIContent(row.Price)).x + 2f;
        float right = rect.xMax - 10f - priceWidth;
        float nameX = rect.x + 44f + indent;
        float nameWidth = NameStyle.CalcSize(new GUIContent(name)).x + 10f;
        float reasonWidth = row.Reason != null ? ReasonStyle.CalcSize(new GUIContent(row.Reason)).x + 2f : 0f;
        if (row.Reason != null && nameX + nameWidth + reasonWidth + 10f > right)
        {
            // No room for all three. The price of what can't be bought is under the list too.
            right = rect.xMax;
        }
        else
        {
            GUI.Label(new Rect(right, rect.y, priceWidth, rect.height), row.Price, PriceStyle);
        }

        GUI.color = previous;
        if (row.Reason != null)
        {
            reasonWidth = Mathf.Min(reasonWidth, (right - nameX) * 0.6f);
            right -= reasonWidth + 10f;
            GUI.Label(new Rect(right, rect.y, reasonWidth, rect.height), row.Reason, ReasonStyle);
        }
        else if (row.Note.Length > 0)
        {
            float noteWidth = Mathf.Min(NoteStyle.CalcSize(new GUIContent(row.Note)).x + 2f, (right - nameX) * 0.6f);
            right -= noteWidth + 10f;
            GUI.Label(new Rect(right, rect.y, noteWidth, rect.height), row.Note, NoteStyle);
        }

        GUI.color = new Color(previous.r, previous.g, previous.b, previous.a * (buyable ? 1f : 0.5f));
        CommanderUiTheme.FitClipLabel(new Rect(nameX, rect.y, right - nameX - 8f, rect.height), name, NameStyle, SmallestName);
        GUI.color = previous;
        return pressed;
    }

    private int ColumnsIn(float width)
    {
        return roster ? Mathf.Max(1, Mathf.FloorToInt((width + ColumnGap) / (LeastColumn + ColumnGap))) : 1;
    }

    private float ContentHeight(int columns)
    {
        Plan(columns);
        return linesHeight;
    }

    /// <summary>What is listed now and where each line stands, worked out again only after a change.</summary>
    private List<CommanderShopPlan.Line> Plan(int columns)
    {
        if (lines != null && linesColumns == columns)
        {
            return lines;
        }

        lines = CommanderShopPlan.Lines(rows, groups.FindAll(IsOpen), Matches, HasCaptions(), openFamily, allOpen: search.Length > 0);
        linesColumns = columns;
        linesHeight = 0f;
        int place = 0;
        foreach (CommanderShopPlan.Line line in lines)
        {
            if (line.Caption != null)
            {
                line.Y = linesHeight;
                linesHeight += CaptionHeight;
                place = 0;
                continue;
            }

            line.Column = place++ % columns;
            line.Y = line.Column == 0 ? linesHeight : linesHeight - RowHeight;
            linesHeight += line.Column == 0 ? RowHeight : 0f;
        }

        return lines;
    }

    /// <summary>Opens or closes a family. Its row stays under the mouse, although another one over it may close.</summary>
    private void Turn(CommanderShopPlan.Line family, int columns, float shown)
    {
        if (search.Length > 0)
        {
            return; // what a search finds stands open
        }

        string name = family.Row!.Family!.Name;
        openFamily = family.Open ? null : name;
        lines = null;
        CommanderShopPlan.Line? now = Plan(columns).Find(line => line.Versions != null && line.Row!.Family!.Name == name);
        float moved = now != null ? now.Y - family.Y : 0f;
        scroll.y = Mathf.Clamp(scroll.y + moved, 0f, Mathf.Max(0f, linesHeight - shown));
    }

    /// <summary>How tall the words of the groups are in <paramref name="width"/>, with the gap under them.</summary>
    private float GroupsHeight(float width)
    {
        return LayGroups(new Rect(0f, 0f, width, 0f), draw: false) + GroupsGap;
    }

    private bool HasCaptions()
    {
        return search.Length > 0 || ShowsAll();
    }

    /// <summary>More than one group has something to show, so there is a word for all of them.</summary>
    private bool OffersAll()
    {
        int filled = 0;
        for (int g = 0; g < groups.Count; g++)
        {
            filled += groupCounts[groups[g]] > 0 ? 1 : 0;
        }

        return opensWithAll && filled > 1;
    }

    /// <summary>Nothing narrows the list to one group.</summary>
    private bool ShowsAll()
    {
        return OffersAll() && !(openGroup != null && groupCounts.TryGetValue(openGroup, out int count) && count > 0);
    }

    private bool Matches(Row row)
    {
        return (!onlyBuyable || row.Reason == null)
            && (!onlyUnlocked || !row.Locked)
            && (search.Length == 0
                || row.Name.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0
                || row.Group.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0
                || (row.Family != null && row.Family.Name.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0));
    }

    /// <summary>
    /// A search shows what it found in every group. Without one, the open group shows; with none open, all of them
    /// or, in a list that doesn't open with all, the first that has anything.
    /// </summary>
    private bool IsOpen(string group)
    {
        if (search.Length > 0 || ShowsAll())
        {
            return true;
        }

        if (openGroup != null && groupCounts.TryGetValue(openGroup, out int count) && count > 0)
        {
            return group == openGroup;
        }

        for (int g = 0; g < groups.Count; g++)
        {
            if (groupCounts[groups[g]] > 0)
            {
                return group == groups[g];
            }
        }

        return false;
    }

    private void DrawGroups(Rect rect)
    {
        LayGroups(rect, draw: true);
    }

    /// <summary>The groups as words, on as many lines as they take. Returns how tall that is.</summary>
    private float LayGroups(Rect rect, bool draw)
    {
        float x = 0f;
        float y = 0f;
        for (int g = OffersAll() ? -1 : 0; g < groups.Count; g++)
        {
            string? group = g < 0 ? null : groups[g];
            if (group != null && groupCounts[group] == 0)
            {
                continue;
            }

            float wide = WordStyle.CalcSize(new GUIContent(group ?? AllWord)).x;
            if (x > 0f && x + wide > rect.width)
            {
                x = 0f;
                y += WordHeight;
            }

            if (draw)
            {
                DrawGroup(new Rect(rect.x + x, rect.y + y, wide, WordHeight), group);
            }

            x += wide + WordGap;
        }

        return x > 0f ? y + WordHeight : 0f;
    }

    /// <summary>A group's word, or the one for all of them when <paramref name="group"/> is null.</summary>
    private void DrawGroup(Rect rect, string? group)
    {
        int count = group != null ? groupCounts[group] : rows.Count;
        if (GUI.Button(rect, new GUIContent(string.Empty, count == 1 ? "1 to choose from." : $"{count.ToString(System.Globalization.CultureInfo.InvariantCulture)} to choose from."), GUIStyle.none))
        {
            SetSearch(string.Empty);
            openGroup = group;
            lines = null;
        }

        bool lit = search.Length == 0 && (group == null ? ShowsAll() : !ShowsAll() && IsOpen(group));
        Color previous = GUI.contentColor;
        GUI.contentColor = new Color(previous.r, previous.g, previous.b, previous.a * (lit ? 1f : rect.Contains(Event.current.mousePosition) ? 0.85f : 0.55f));
        GUI.Label(rect, group ?? AllWord, WordStyle);
        GUI.contentColor = previous;
    }

    private void DrawSearch(Rect rect)
    {
        Event current = Event.current;
        if (typing && current.type == EventType.KeyDown
            && current.keyCode is KeyCode.Return or KeyCode.KeypadEnter or KeyCode.Escape)
        {
            if (current.keyCode == KeyCode.Escape)
            {
                SetSearch(string.Empty);
            }

            dropFocus = true;
            current.Use();
        }

        if (dropFocus)
        {
            dropFocus = false;
            GUI.FocusControl(null);
        }

        // Without research, or with all of it done, there is nothing that the filter could leave out.
        bool offersUnlocked = !roster && (anyLocked || onlyUnlocked);
        Rect field = new(rect.x, rect.y, rect.width - ((FilterWidth + 8f) * (roster ? 0 : offersUnlocked ? 2 : 1)), rect.height);
        GUI.SetNextControlName(searchField);
        string typed = GUI.TextField(field, search, 32);
        bool focused = GUI.GetNameOfFocusedControl() == searchField;
        if (typed.Length == 0 && !focused)
        {
            GUI.Label(new Rect(field.x + 12f, field.y, field.width - 16f, field.height), "Search by name or role", CommanderUiTheme.Caption);
        }

        if (typed != search)
        {
            SetSearch(typed);
        }

        if (focused != typing)
        {
            typing = focused;
            SetTyping(focused);
        }

        if (offersUnlocked && CommanderUiTheme.Press(
            new Rect(rect.xMax - (FilterWidth * 2f) - 8f, rect.y, FilterWidth, rect.height),
            new GUIContent("Unlocked", "Lists only what needs no more research, also what you can't pay for yet."),
            onlyUnlocked ? CommanderUiTheme.SelectedButton : CommanderUiTheme.Button))
        {
            onlyUnlocked = !onlyUnlocked;
            scroll = Vector2.zero;
            Recount();
        }

        if (!roster && CommanderUiTheme.Press(
            new Rect(rect.xMax - FilterWidth, rect.y, FilterWidth, rect.height),
            new GUIContent("Can buy", "Lists only what you can pay for and have unlocked."),
            onlyBuyable ? CommanderUiTheme.SelectedButton : CommanderUiTheme.Button))
        {
            onlyBuyable = !onlyBuyable;
            scroll = Vector2.zero;
            Recount();
        }
    }

    private void SetSearch(string value)
    {
        search = value;
        scroll = Vector2.zero;
        Recount();
    }

    private void Recount()
    {
        lines = null;
        for (int g = 0; g < groups.Count; g++)
        {
            groupCounts[groups[g]] = 0;
        }

        for (int i = 0; i < rows.Count; i++)
        {
            if (Matches(rows[i]))
            {
                groupCounts[rows[i].Group]++;
            }
        }
    }

    /// <summary>One unit on the list.</summary>
    internal sealed class Row
    {
        internal Row(UnitDefinition definition, string group, string name, string price, string? reason, string tooltip = "", string note = "", object? key = null, Texture2D? symbol = null, bool locked = false)
        {
            Definition = definition;
            Group = group;
            Name = name;
            Price = price;
            Reason = reason;
            Tooltip = tooltip;
            Note = note;
            Key = key ?? definition;
            Symbol = symbol;
            Locked = locked;
        }

        internal UnitDefinition Definition { get; }

        internal string Group { get; }

        internal string Name { get; }

        internal string Price { get; }

        /// <summary>The vehicle this is a version of, or null. Lists without families leave it out.</summary>
        internal CommanderUnitFamily? Family { get; set; }

        /// <summary>What one costs in numbers, for the range of a family, or null where nothing is for sale.</summary>
        internal float? Cost { get; set; }

        /// <summary>How many the side has waiting, and the word after that number.</summary>
        internal int Held { get; set; }

        internal string HeldWord { get; set; } = string.Empty;

        /// <summary>Why it cannot be bought now, in a few words, or null when it can.</summary>
        internal string? Reason { get; }

        /// <summary>Research still keeps the side from it.</summary>
        internal bool Locked { get; }

        internal string Tooltip { get; }

        /// <summary>A few quiet words after the price, shown while there is no <see cref="Reason"/>.</summary>
        internal string Note { get; }

        /// <summary>What tells this row from the others: its unit, unless two rows can share one.</summary>
        internal object Key { get; }

        /// <summary>Lit, whatever the list was told is selected: a roster can have several.</summary>
        internal bool Picked { get; set; }

        /// <summary>Shown instead of the unit's own icon, or null.</summary>
        internal Texture2D? Symbol { get; }
    }
}
