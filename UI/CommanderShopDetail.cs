using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// What the buying panels say about one unit: its icon and name, what it is good against, its weapons,
/// how many the side has, and why it cannot be bought.
/// </summary>
internal static class CommanderShopDetail
{
    /// <summary>A role figure from here on counts as something the unit is good at.</summary>
    private const float GoodFrom = 0.3f;

    private const int MostWeapons = 4;
    private const float CountRefreshSeconds = 0.5f;

    private static readonly Dictionary<UnitDefinition, int> Owned = new();
    private static readonly Dictionary<UnitDefinition, string> Weapons = new();
    private static readonly Dictionary<UnitDefinition, string> Needs = new();
    private static readonly List<string> Words = new();

    private static GUIStyle? roleStyle;
    private static GUIStyle? valueStyle;
    private static float nextCount;

    /// <summary>The unit's name, role and icon across the top. Returns the y under them.</summary>
    internal static float DrawHead(Rect rect, UnitDefinition definition, string name, string role, float iconHeight)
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

        Color previous = GUI.contentColor;
        GUI.contentColor = CommanderUiTheme.Ink(CommanderUiTheme.Accent);
        CommanderUiTheme.FitLineLabel(new Rect(rect.x, rect.y, rect.width - roleWidth - 10f, 26f), name, CommanderUiTheme.Figure);
        GUI.contentColor = previous;
        CommanderUiTheme.FitLineLabel(new Rect(rect.xMax - roleWidth, rect.y, roleWidth, 26f), role, roleStyle);
        if (iconHeight <= 0f)
        {
            return rect.y + 32f;
        }

        Rect picture = new(rect.x, rect.y + 30f, rect.width, iconHeight);
        GUI.Box(picture, string.Empty, CommanderUiTheme.Inset);
        CommanderUnitGlyph.Draw(picture, definition);
        return picture.yMax + 8f;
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
        float height = Mathf.Max(24f, valueStyle.CalcHeight(new GUIContent(value), width) + 4f);
        GUI.Label(new Rect(rect.x, y, labelWidth, 22f), label, CommanderUiTheme.MutedLabel);
        GUI.Label(new Rect(rect.x + labelWidth, y, width, height), value, valueStyle);
        return y + height;
    }

    /// <summary>"How many", with a minus and a plus. Returns the new number.</summary>
    internal static int DrawHowMany(Rect rect, float y, int count, int most)
    {
        GUI.Label(new Rect(rect.x, y + 4f, 120f, 22f), "How many", CommanderUiTheme.MutedLabel);
        roleStyle ??= new GUIStyle(CommanderUiTheme.Caption) { alignment = TextAnchor.MiddleRight, wordWrap = false };
        bool oldEnabled = GUI.enabled;
        GUI.enabled = oldEnabled && count > 1;
        if (CommanderUiTheme.Press(new Rect(rect.xMax - 104f, y, 30f, 28f), "-", CommanderUiTheme.Button))
        {
            count--;
        }

        GUI.enabled = oldEnabled && count < most;
        if (CommanderUiTheme.Press(new Rect(rect.xMax - 30f, y, 30f, 28f), "+", CommanderUiTheme.Button))
        {
            count++;
        }

        GUI.enabled = oldEnabled;
        TextAnchor anchor = CommanderUiTheme.Figure.alignment;
        CommanderUiTheme.Figure.alignment = TextAnchor.MiddleCenter;
        GUI.Label(new Rect(rect.xMax - 74f, y, 44f, 28f), count.ToString(System.Globalization.CultureInfo.InvariantCulture), CommanderUiTheme.Figure);
        CommanderUiTheme.Figure.alignment = anchor;
        return Mathf.Clamp(count, 1, most);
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

    /// <summary>"needs $10.5m more" when <paramref name="price"/> is over what the side has, else null.</summary>
    internal static string? Shortfall(FactionHQ? hq, float price)
    {
        return hq != null && price > hq.factionFunds
            ? $"needs {CommanderEconomyService.FundsLabel(price - hq.factionFunds)} more"
            : null;
    }
}
