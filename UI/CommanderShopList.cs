using System;
using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// The list at the top of every buying panel: units in groups that fold, a search field, and one line
/// per unit with its price or the reason it cannot be bought.
/// </summary>
/// <remarks>
/// The panel that owns the list fills it when <see cref="NeedsRows"/> says so, a few times a second and
/// only in the layout event, so the prices, the reserves and what a side already has are not looked up
/// for a hundred units several times a frame.
/// </remarks>
internal sealed class CommanderShopList
{
    private const float SearchHeight = 26f;
    private const float SearchGap = 6f;
    private const float FilterWidth = 84f;
    private const float RowHeight = 28f;
    private const float HeaderHeight = 26f;
    private const float RefreshSeconds = 0.5f;
    private const float DoubleClickSeconds = 0.35f;

    private static GUIStyle? priceStyle;
    private static GUIStyle? reasonStyle;
    private static GUIStyle? noteStyle;
    private static GUIStyle? nameStyle;
    private static GUIStyle? countStyle;

    private readonly string searchField;
    private readonly List<Row> rows = new();
    private readonly List<string> groups = new();
    private readonly Dictionary<string, int> groupCounts = new();
    private readonly HashSet<string> openGroups = new();

    private Vector2 scroll;
    private string search = string.Empty;
    private bool onlyBuyable;
    private bool typing;
    private bool dropFocus;
    private bool stale = true;
    private float nextRefresh;
    private object? lastClicked;
    private object? revealed;
    private float lastClickedAt;

    /// <summary>Initializes a new instance of the <see cref="CommanderShopList"/> class.</summary>
    /// <param name="name">Unique among the lists; it names the search field for the keyboard focus.</param>
    internal CommanderShopList(string name)
    {
        searchField = "gc.shop." + name;
    }

    /// <summary>True when the owner should <see cref="Clear"/> the rows and add them again.</summary>
    internal bool NeedsRows => Event.current.type == EventType.Layout && (stale || Time.unscaledTime >= nextRefresh);

    /// <summary>The unit that was clicked twice in a row in the last <see cref="Draw"/>, which buys it.</summary>
    internal bool DoubleClicked { get; private set; }

    /// <summary>How tall the search row and everything unfolded are, for a panel that is as tall as its content.</summary>
    internal float WantedHeight
    {
        get
        {
            float rowsHeight = ContentHeight();
            return SearchHeight + SearchGap + (rowsHeight > 0f ? rowsHeight : 48f);
        }
    }

    private static GUIStyle NameStyle => nameStyle ??= new GUIStyle(CommanderUiTheme.Figure) { fontSize = CommanderUiTheme.Figure.fontSize - 2, alignment = TextAnchor.MiddleLeft, wordWrap = false, clipping = TextClipping.Clip };

    private static GUIStyle PriceStyle => priceStyle ??= new GUIStyle(NameStyle) { alignment = TextAnchor.MiddleRight };

    private static GUIStyle ReasonStyle => reasonStyle ??= new GUIStyle(CommanderUiTheme.WarningLabel) { alignment = TextAnchor.MiddleRight, wordWrap = false, clipping = TextClipping.Clip };

    private static GUIStyle NoteStyle => noteStyle ??= new GUIStyle(CommanderUiTheme.MutedLabel) { alignment = TextAnchor.MiddleRight, wordWrap = false, clipping = TextClipping.Clip };

    private static GUIStyle CountStyle => countStyle ??= new GUIStyle(CommanderUiTheme.Caption) { alignment = TextAnchor.MiddleRight };

    /// <summary>Has the rows filled again at the next chance: another base, another mission.</summary>
    internal void Refresh()
    {
        stale = true;
    }

    internal void Clear()
    {
        rows.Clear();
        groups.Clear();
        groupCounts.Clear();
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
        if (Matches(row))
        {
            groupCounts[row.Group]++;
        }
    }

    /// <summary>Unfolds the group of the row with this key (its unit, unless it was given one), so that what is picked can be seen.</summary>
    internal void Reveal(object? key)
    {
        for (int i = 0; i < rows.Count; i++)
        {
            if (ReferenceEquals(rows[i].Key, key))
            {
                Unfold(rows[i].Group);
                return;
            }
        }
    }

    /// <summary><see cref="Reveal"/>, but only the first time for a key: a list that is filled again every
    /// half second must not unfold what the player has folded.</summary>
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

        Rect view = new(rect.x, rect.y + SearchHeight + SearchGap, rect.width, rect.height - SearchHeight - SearchGap);
        if (rows.Count == 0)
        {
            GUI.Label(new Rect(view.x + 4f, view.y + 4f, view.width - 8f, 44f), emptyText, CommanderUiTheme.MutedLabel);
            return null;
        }

        float contentHeight = ContentHeight();
        if (contentHeight <= 0f)
        {
            GUI.Label(
                new Rect(view.x + 4f, view.y + 4f, view.width - 8f, 44f),
                onlyBuyable ? "Nothing here that you can buy now." : "Nothing by that name.",
                CommanderUiTheme.MutedLabel);
            return null;
        }

        bool scrolls = contentHeight > view.height;
        float width = view.width - (scrolls ? 16f : 0f);
        scroll = GUI.BeginScrollView(view, scroll, new Rect(0f, 0f, width, Mathf.Max(contentHeight, view.height)));
        Row? clicked = null;
        float y = 0f;
        for (int g = 0; g < groups.Count; g++)
        {
            string group = groups[g];
            if (groupCounts[group] == 0)
            {
                continue;
            }

            bool open = IsOpen(group);
            DrawGroup(new Rect(0f, y, width, HeaderHeight), group, open);
            y += HeaderHeight;
            for (int i = 0; open && i < rows.Count; i++)
            {
                if (rows[i].Group != group || !Matches(rows[i]))
                {
                    continue;
                }

                Rect line = new(0f, y, width, RowHeight);
                y += RowHeight;
                if (line.yMax < scroll.y || line.y > scroll.y + view.height)
                {
                    continue;
                }

                if (DrawRow(line, rows[i], ReferenceEquals(rows[i].Key, selected)))
                {
                    clicked = rows[i];
                }
            }
        }

        GUI.EndScrollView();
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

    private static bool DrawRow(Rect rect, Row row, bool selected)
    {
        bool buyable = row.Reason == null;
        string tooltip = row.Tooltip;
        bool pressed = GUI.Button(rect, new GUIContent(string.Empty, tooltip), GUIStyle.none);
        if (Event.current.type != EventType.Repaint)
        {
            return pressed;
        }

        CommanderUiTheme.DrawListRow(rect, selected, rect.Contains(Event.current.mousePosition));
        Color previous = GUI.color;
        GUI.color = new Color(previous.r, previous.g, previous.b, previous.a * (buyable ? 1f : 0.5f));
        Rect icon = new(rect.x + 4f, rect.y, 34f, rect.height);
        if (row.Symbol != null)
        {
            CommanderUnitGlyph.Draw(icon, row.Symbol);
        }
        else
        {
            CommanderUnitGlyph.Draw(icon, row.Definition);
        }

        Color text = GUI.contentColor;
        GUI.contentColor = selected ? CommanderUiTheme.Ink(CommanderUiTheme.Accent) : text;
        float priceWidth = PriceStyle.CalcSize(new GUIContent(row.Price)).x + 2f;
        float right = rect.xMax - 10f - priceWidth;
        float nameX = rect.x + 44f;
        float nameWidth = NameStyle.CalcSize(new GUIContent(row.Name)).x + 10f;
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
        GUI.contentColor = text;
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
        GUI.contentColor = selected ? CommanderUiTheme.Ink(CommanderUiTheme.Accent) : text;
        CommanderUiTheme.FitLineLabel(new Rect(nameX, rect.y, right - nameX - 8f, rect.height), row.Name, NameStyle);
        GUI.contentColor = text;
        GUI.color = previous;
        return pressed;
    }

    private float ContentHeight()
    {
        float height = 0f;
        for (int g = 0; g < groups.Count; g++)
        {
            int count = groupCounts[groups[g]];
            height += count == 0 ? 0f : HeaderHeight + (IsOpen(groups[g]) ? count * RowHeight : 0f);
        }

        return height;
    }

    private bool Matches(Row row)
    {
        return (!onlyBuyable || row.Reason == null)
            && (search.Length == 0
                || row.Name.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0
                || row.Group.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0);
    }

    /// <summary>A search shows what it found, whatever is folded.</summary>
    private bool IsOpen(string group)
    {
        return search.Length > 0 || openGroups.Contains(group);
    }

    /// <summary>One group at a time, so that the list stays short and the panel leaves the battlefield free.</summary>
    private void Unfold(string group)
    {
        openGroups.Clear();
        openGroups.Add(group);

        // Everything above it is folded now, so its heading goes to the top of the list.
        scroll = Vector2.zero;
        for (int g = 0; g < groups.Count && groups[g] != group; g++)
        {
            scroll.y += groupCounts[groups[g]] > 0 ? HeaderHeight : 0f;
        }
    }

    private void DrawGroup(Rect rect, string group, bool open)
    {
        if (GUI.Button(rect, GUIContent.none, GUIStyle.none) && search.Length == 0)
        {
            if (!openGroups.Remove(group))
            {
                Unfold(group);
            }
        }

        if (Event.current.type != EventType.Repaint)
        {
            return;
        }

        CommanderUiTheme.DrawListRow(rect, picked: false, rect.Contains(Event.current.mousePosition));
        CommanderUiTheme.DrawFoldMark(new Rect(rect.x + 10f, rect.y, 10f, rect.height), open);
        GUI.Label(new Rect(rect.x + 28f, rect.y, rect.width - 80f, rect.height), group, CommanderUiTheme.Caption);
        GUI.Label(new Rect(rect.xMax - 60f, rect.y, 50f, rect.height), groupCounts[group].ToString(System.Globalization.CultureInfo.InvariantCulture), CountStyle);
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

        Rect field = new(rect.x, rect.y, rect.width - FilterWidth - 8f, rect.height);
        GUI.SetNextControlName(searchField);
        string typed = GUI.TextField(field, search, 32);
        bool focused = GUI.GetNameOfFocusedControl() == searchField;
        if (typed.Length == 0 && !focused)
        {
            GUI.Label(new Rect(field.x + 10f, field.y, field.width - 16f, field.height), "Search by name or role", CommanderUiTheme.MutedLabel);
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

        if (CommanderUiTheme.Press(
            new Rect(rect.xMax - FilterWidth, rect.y, FilterWidth, rect.height),
            new GUIContent("CAN BUY", "Lists only what you can pay for and have unlocked."),
            onlyBuyable ? CommanderUiTheme.SelectedButton : CommanderUiTheme.Button))
        {
            onlyBuyable = !onlyBuyable;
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
        internal Row(UnitDefinition definition, string group, string name, string price, string? reason, string tooltip = "", string note = "", object? key = null, Texture2D? symbol = null)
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
        }

        internal UnitDefinition Definition { get; }

        internal string Group { get; }

        internal string Name { get; }

        internal string Price { get; }

        /// <summary>Why it cannot be bought now, in a few words, or null when it can.</summary>
        internal string? Reason { get; }

        internal string Tooltip { get; }

        /// <summary>A few quiet words beside the price, shown while there is no <see cref="Reason"/>.</summary>
        internal string Note { get; }

        /// <summary>What tells this row from the others: its unit, unless two rows can share one.</summary>
        internal object Key { get; }

        /// <summary>Shown instead of the unit's own icon, or null.</summary>
        internal Texture2D? Symbol { get; }
    }
}
