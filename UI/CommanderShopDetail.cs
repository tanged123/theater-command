using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// What the buying panels say about one unit: its name, what it is good against, its weapons,
/// how many the side has, and why it cannot be bought.
/// </summary>
internal static class CommanderShopDetail
{
    /// <summary>The room <see cref="DrawHowMany"/> takes.</summary>
    internal const float HowManyWidth = 88f;

    /// <summary>How tall the row with the number, the price and the button is.</summary>
    internal const float BuyRowHeight = 32f;

    /// <summary>A role figure from here on counts as something the unit is good at.</summary>
    private const float GoodFrom = 0.3f;

    private const int MostWeapons = 4;
    private const string NoSupply = "no supply";
    private const float CountRefreshSeconds = 0.5f;

    private static readonly Dictionary<UnitDefinition, int> Owned = new();
    private static readonly Dictionary<UnitDefinition, string> Weapons = new();
    private static readonly Dictionary<UnitDefinition, string> Needs = new();
    private static readonly List<string> Words = new();

    private static GUIStyle? roleStyle;
    private static GUIStyle? valueStyle;
    private static GUIStyle? countStyle;
    private static float nextCount;

    /// <summary>
    /// The unit's name and role on one line, with <paramref name="about"/> under the mouse. Returns the y under them.
    /// The list above shows its symbol already.
    /// </summary>
    internal static float DrawHead(Rect rect, string name, string role, string? about)
    {
        roleStyle ??= new GUIStyle(CommanderUiTheme.Caption) { alignment = TextAnchor.MiddleRight, wordWrap = false };
        float nameWidth = CommanderUiTheme.Figure.CalcSize(new GUIContent(name)).x;
        float roleWidth = Mathf.Min(roleStyle.CalcSize(new GUIContent(role)).x + 2f, rect.width * 0.5f);
        if (nameWidth + roleWidth + 10f > rect.width)
        {
            // The list's heading already says the kind, so a long name goes without it.
            role = string.Empty;
            roleWidth = 0f;
        }

        CommanderUiTheme.DrawRule(new Rect(rect.x, rect.y, rect.width, 1f));
        Color previous = GUI.contentColor;
        GUI.contentColor = CommanderUiTheme.Ink(CommanderUiTheme.Accent);
        CommanderUiTheme.FitLineLabel(new Rect(rect.x, rect.y + 3f, rect.width - roleWidth - 10f, 24f), name, CommanderUiTheme.Figure);
        GUI.contentColor = previous;
        CommanderUiTheme.FitLineLabel(new Rect(rect.xMax - roleWidth, rect.y + 3f, roleWidth, 24f), role, roleStyle);
        if (!string.IsNullOrWhiteSpace(about))
        {
            GUI.Label(new Rect(rect.x, rect.y, rect.width, 28f), new GUIContent(string.Empty, about));
        }

        return rect.y + 29f;
    }

    /// <summary>One line, what it is on the left and the answer on the right. An empty answer draws nothing.</summary>
    internal static float DrawFact(Rect rect, float y, string label, string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return y;
        }

        valueStyle ??= new GUIStyle(CommanderUiTheme.Label) { alignment = TextAnchor.UpperRight, wordWrap = true };
        const float labelWidth = 96f;
        float width = rect.width - labelWidth;
        float height = Mathf.Max(21f, valueStyle.CalcHeight(new GUIContent(value), width) + 2f);
        GUI.Label(new Rect(rect.x, y, labelWidth, 20f), label, CommanderUiTheme.MutedLabel);
        GUI.Label(new Rect(rect.x + labelWidth, y, width, height), value, valueStyle);
        return y + height;
    }

    /// <summary>A minus, the number and a plus, <see cref="HowManyWidth"/> wide. Returns the new number.</summary>
    internal static int DrawHowMany(float x, float y, float height, int count, int most)
    {
        countStyle ??= new GUIStyle(CommanderUiTheme.Figure) { alignment = TextAnchor.MiddleCenter };
        bool oldEnabled = GUI.enabled;
        GUI.enabled = oldEnabled && count > 1;
        if (CommanderUiTheme.Press(new Rect(x, y, 26f, height), new GUIContent("-", "One less."), CommanderUiTheme.Button))
        {
            count--;
        }

        GUI.enabled = oldEnabled && count < most;
        if (CommanderUiTheme.Press(new Rect(x + HowManyWidth - 26f, y, 26f, height), new GUIContent("+", "One more."), CommanderUiTheme.Button))
        {
            count++;
        }

        GUI.enabled = oldEnabled;
        GUI.Label(new Rect(x + 26f, y, HowManyWidth - 52f, height), count.ToString(System.Globalization.CultureInfo.InvariantCulture), countStyle);
        return Mathf.Clamp(count, 1, most);
    }

    /// <summary>The line under the facts: why it can't be bought, or what the panel has to say. Returns the y under it.</summary>
    internal static float DrawNote(Rect rect, float y, string text, bool warning)
    {
        if (text.Length == 0)
        {
            return y;
        }

        GUIStyle style = warning ? CommanderUiTheme.WarningLabel : CommanderUiTheme.MutedLabel;
        float height = Mathf.Max(20f, style.CalcHeight(new GUIContent(text), rect.width));
        GUI.Label(new Rect(rect.x, y, rect.width, height), text, style);
        return y + height + 2f;
    }

    /// <summary>A reason from the list as a sentence of its own.</summary>
    internal static string Sentence(string reason)
    {
        return char.ToUpperInvariant(reason[0]) + reason.Substring(1) + ".";
    }

    /// <summary>Where new units gather: a button that sets the place, and an X beside it while one is set.</summary>
    internal static void DrawRally(Rect rect, string place, bool isSet, bool choosing, System.Action set, System.Action clear)
    {
        float clearWidth = isSet ? 24f : 0f;
        if (CommanderUiTheme.FitWordButton(
            new Rect(rect.x, rect.y, rect.width - clearWidth, rect.height),
            new GUIContent(choosing ? "CLICK THE SPOT" : "SET RALLY", $"New units gather: {place}. Click this, then the spot where they should go instead. A right click with only this building selected does the same."),
            choosing || isSet ? CommanderUiTheme.SelectedButton : CommanderUiTheme.Button))
        {
            set();
        }

        if (isSet && CommanderUiTheme.Press(new Rect(rect.xMax - clearWidth + 2f, rect.y, clearWidth - 2f, rect.height), new GUIContent("X", "New units wait beside the building again."), CommanderUiTheme.Button))
        {
            clear();
        }
    }

    /// <summary>What the game's own role figures say this unit is for, in words; empty for one that fights nothing.</summary>
    internal static string GoodAgainst(UnitDefinition definition)
    {
        Words.Clear();
        RoleIdentity role = definition.roleIdentity;
        if (role.antiSurface >= GoodFrom)
        {
            Words.Add("ground and ships");
        }

        if (role.antiAir >= GoodFrom)
        {
            Words.Add("aircraft");
        }

        if (role.antiMissile >= GoodFrom)
        {
            Words.Add("missiles");
        }

        if (role.antiRadar >= GoodFrom)
        {
            Words.Add("radars");
        }

        return string.Join(", ", Words);
    }

    /// <summary>What a vehicle can't fight without: a radar-guided launcher never fires alone. Empty for the rest.</summary>
    internal static string NeedsOf(VehicleDefinition definition)
    {
        if (!Needs.TryGetValue(definition, out string needs))
        {
            needs = CommanderRadarService.IsRadarGuidedLauncherDefinition(definition)
                ? "a fire control truck and a radar within 300 m"
                : string.Empty;
            Needs[definition] = needs;
        }

        return needs;
    }

    /// <summary>The weapons built into a unit's prefab, each named once.</summary>
    internal static string WeaponsOf(UnitDefinition definition)
    {
        if (Weapons.TryGetValue(definition, out string known))
        {
            return known;
        }

        Words.Clear();
        int more = 0;
        if (definition.unitPrefab != null)
        {
            foreach (Weapon weapon in definition.unitPrefab.GetComponentsInChildren<Weapon>(true))
            {
                string? name = weapon.info != null ? weapon.info.weaponName : null;
                if (string.IsNullOrWhiteSpace(name) || Words.Contains(name!))
                {
                    continue;
                }

                if (Words.Count < MostWeapons)
                {
                    Words.Add(name!);
                }
                else
                {
                    more++;
                }
            }
        }

        string text = string.Join(", ", Words) + (more > 0 ? $" and {more} more" : string.Empty);
        Weapons[definition] = text;
        return text;
    }

    /// <summary>How many units of this type the player's side has on the map.</summary>
    internal static int CountOwned(UnitDefinition definition)
    {
        if (CommanderScheduler.IsDueRealtime(ref nextCount, CountRefreshSeconds))
        {
            Owned.Clear();
            FactionHQ? hq = CommanderGameAccess.GetLocalHq();
            if (hq?.factionUnits != null)
            {
                foreach (PersistentID id in hq.factionUnits)
                {
                    if (id.TryGetUnit(out Unit unit) && unit.definition != null && !unit.disabled)
                    {
                        Owned.TryGetValue(unit.definition, out int count);
                        Owned[unit.definition] = count + 1;
                    }
                }
            }
        }

        return Owned.TryGetValue(definition, out int owned) ? owned : 0;
    }

    /// <summary>"room for 28 more, 2 each": how many of this unit the side can still support. Empty where nothing limits it.</summary>
    internal static string RoomFor(FactionHQ? hq, UnitDefinition? definition)
    {
        int room = CommanderSupply.RoomFor(hq, definition);
        return room < 0 ? string.Empty
            : room == 0 ? $"full, needs {CommanderSupply.PointsOf(definition!)}, {CommanderSupply.Free(hq, CommanderSupply.KindOf(definition))} free"
            : $"room for {room} more, {CommanderSupply.PointsOf(definition!)} each";
    }

    /// <summary>The Supply line, on a green band, or a red one when the unit doesn't fit. Nothing where no supply limits it.</summary>
    internal static float DrawSupply(Rect rect, float y, FactionHQ? hq, UnitDefinition? definition)
    {
        string room = RoomFor(hq, definition);
        if (room.Length == 0)
        {
            return y;
        }

        Color band = NoRoom(hq, definition) == null ? CommanderUiTheme.Done : CommanderUiTheme.Danger;
        Color previous = GUI.color;
        GUI.color = new Color(band.r, band.g, band.b, 0.12f);
        GUI.DrawTexture(new Rect(rect.x - 6f, y, rect.width + 12f, 21f), Texture2D.whiteTexture);
        GUI.color = previous;
        return DrawFact(rect, y, "Supply", room);
    }

    /// <summary>The note for a unit that can't be bought: what raises the supply when that is what is missing.</summary>
    internal static string Explain(FactionHQ? hq, UnitDefinition? definition, string reason)
    {
        return hq != null && definition != null && reason == NoSupply ? CommanderSupplyRaise.Advice(hq, definition) : Sentence(reason);
    }

    /// <summary>"no supply" when the side can't support one more of the unit, else null.</summary>
    internal static string? NoRoom(FactionHQ? hq, UnitDefinition? definition)
    {
        return CommanderSupply.RoomFor(hq, definition) == 0 ? NoSupply : null;
    }

    /// <summary>"needs $10.5m more" when <paramref name="price"/> is over what the side has, else null.</summary>
    internal static string? Shortfall(FactionHQ? hq, float price)
    {
        return hq != null && price > hq.factionFunds
            ? $"needs {CommanderEconomyService.FundsLabel(price - hq.factionFunds)} more"
            : null;
    }
}
