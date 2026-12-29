using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// FIRE BY HAND: a target the whole selection shares and a volley FIRE per missile, rocket and bomb type
/// across every unit carrying it. Opened from the selection box's MORE panel; it stays open across
/// selection changes until X or MORE closes it, or a selection with nothing to fire hides it.
/// </summary>
internal sealed partial class CommanderOverlayUi
{
    private const int GroupWindowId = 0x434F4743;
    private const float GroupRowHeight = 30f;
    private const int GroupMaxWeaponRows = 8;

    /// <summary>Everything in the window but the weapon list, which takes whatever height is left.</summary>
    private const float GroupFixedHeight = 216f;
    private static readonly Vector2 GroupMinSize = new(400f, GroupFixedHeight + (2f * GroupRowHeight));

    private readonly List<GroupWeapon> groupWeapons = new();
    private readonly StringBuilder groupSummary = new();
    private readonly Dictionary<string, int> groupTypeCounts = new();
    private readonly List<KeyValuePair<string, int>> groupTypeOrder = new();
    private readonly List<string> groupSeenWeapons = new();
    private readonly List<string> groupReadyWeapons = new();

    /// <summary>Set by FIRE BY HAND, cleared by X, FIRE BY HAND or a selection without fighters; never set by selecting.</summary>
    private bool groupWindowOpen;
    private int groupArmedRevision = -1;
    private bool groupArmed;
    private Rect groupWindowRect = new(0f, 0f, 460f, 520f);
    private bool groupWindowPlaced;
    private float nextGroupRefreshAt;
    private string groupSummaryText = string.Empty;
    private Vector2 groupWeaponScroll;
    private float groupFireHeldUntil;
    private float groupNextHeldFireAt;

    /// <summary>
    /// FIRE BY HAND is for units that fight: a selection of only buildings or unarmed vehicles (a Jackknife
    /// truck, say) gets neither the window nor the selection bar's button. Worked out once per selection.
    /// </summary>
    private bool GroupControlAvailable
    {
        get
        {
            if (groupArmedRevision != selectionService.SelectionRevision)
            {
                groupArmedRevision = selectionService.SelectionRevision;
                groupArmed = false;
                IReadOnlyList<Unit> selection = selectionService.SelectedUnits;
                for (int i = 0; i < selection.Count && !groupArmed; i++)
                {
                    groupArmed = IsGroupFighter(selection[i]);
                }
            }

            return groupArmed;
        }
    }

    private bool GroupWindowShown
    {
        get
        {
            if (!GroupControlAvailable)
            {
                groupWindowOpen = false;
            }

            return groupWindowOpen;
        }
    }

    private static bool IsGroupFighter(Unit? unit)
    {
        if (unit == null || unit.disabled || unit is Building || unit.weaponStations == null)
        {
            return false;
        }

        for (int i = 0; i < unit.weaponStations.Count; i++)
        {
            WeaponStation? station = unit.weaponStations[i];
            WeaponInfo? info = station?.WeaponInfo;
            if (station != null && info != null && !info.hideInDisplay && station.FullAmmo > 0)
            {
                return true;
            }
        }

        return false;
    }

    private static float GroupDistanceKm(IReadOnlyList<Unit> selection, Unit target)
    {
        float nearest = float.MaxValue;
        for (int i = 0; i < selection.Count; i++)
        {
            if (selection[i] != null)
            {
                nearest = Mathf.Min(nearest, Vector3.Distance(selection[i].transform.position, target.transform.position));
            }
        }

        return nearest == float.MaxValue ? 0f : nearest / 1000f;
    }

    /// <summary>FIRE BY HAND and X: open or close the window; it stays that way across selection changes.</summary>
    private void SetGroupWindowShown(bool shown)
    {
        groupWindowOpen = shown;
        if (!shown)
        {
            CommanderGroupControl.Cancel();
        }
    }

    private void DrawGroupWindowIfVisible()
    {
        bool shown = GroupWindowShown;
        CommanderGroupControl.Bind(
            shown ? groupService.GetGroupOf(selectionService.FocusedSelection) : 0,
            shown ? selectionService.SelectionRevision : -1);
        if (!shown)
        {
            return;
        }

        RefreshGroupData();

        // Sized like AIR COMMAND: edges and the grip set width and height, the weapon list fills the rest.
        int rows = Mathf.Clamp(groupWeapons.Count, 1, GroupMaxWeaponRows);
        Vector2 size = CommanderWindowScale.Size(
            GroupWindowId,
            new Vector2(460f, Mathf.Min(GroupFixedHeight + (rows * GroupRowHeight), (CommanderUiScale.Height - 60f) / CommanderWindowScale.Get(GroupWindowId))),
            GroupMinSize);
        if (!groupWindowPlaced)
        {
            // Beside the map, which it would hide otherwise.
            float right = CommanderTacticalMapService.Instance?.TryGetOpenMapRect(out Rect map) == true && map.center.x > CommanderUiScale.Width * 0.5f
                ? map.x
                : CommanderUiScale.Width - 12f;
            groupWindowRect = new Rect(Mathf.Max(12f, right - size.x - 12f), CommanderPanelLayout.Top, size.x, size.y);
            groupWindowPlaced = true;
        }

        groupWindowRect.size = size;
        groupWindowRect = CommanderWindowScale.Clamp(GroupWindowId, groupWindowRect);
        groupWindowRect = CommanderWindowScale.Window(GroupWindowId, groupWindowRect, DrawGroupWindow, "Fire by hand");
    }

    private void DrawGroupWindow(int windowId)
    {
        IReadOnlyList<Unit> selection = selectionService.SelectedUnits;
        float width = groupWindowRect.width;
        float x = CommanderUiTheme.Inside;
        float inner = width - (CommanderUiTheme.Inside * 2f);
        float y = CommanderUiTheme.TitleHeight;
        bool oldEnabled = GUI.enabled;

        if (CommanderUiTheme.CloseButton(width, "Closes the window. More opens it again."))
        {
            SetGroupWindowShown(false);
        }

        CommanderUiTheme.ClipLineLabel(new Rect(x, y, inner, 24f), groupSummaryText, CommanderUiTheme.MutedLabel);
        y += 34f;

        // TARGET: one hostile the whole group shoots at.
        GUI.Label(new Rect(x, y, inner, 22f), "Target", CommanderUiTheme.Caption);
        y += 22f;
        Unit? target = CommanderGroupControl.Target;
        int targetCount = CommanderGroupControl.Targets.Count;
        string targetText = target == null
            ? "None. Fire goes at what each unit is already on."
            : $"{CommanderGameAccess.GetUnitLabel(target)}   {GroupDistanceKm(selection, target):0.0} km"
                + (targetCount > 1 ? $"   +{targetCount - 1} more" : string.Empty);
        CommanderUiTheme.FitLineLabel(new Rect(x, y, inner, 26f), targetText, target == null ? CommanderUiTheme.MutedLabel : CommanderUiTheme.Header);
        y += 30f;
        float third = (inner - 12f) / 3f;
        bool picking = CommanderGroupControl.AwaitingTarget;
        if (CommanderUiTheme.Press(
            new Rect(x, y, third, 32f),
            new GUIContent(picking ? "Click enemy" : "Pick target", "Click, then click an enemy in the world, or near one on the map. Shift-click adds more targets and keeps picking; the volley is shared out over them. Right-click cancels."),
            picking ? CommanderUiTheme.SelectedButton : CommanderUiTheme.Button))
        {
            if (picking)
            {
                CommanderGroupControl.Cancel();
            }
            else
            {
                CommanderGroupControl.Arm();
            }
        }

        GUI.enabled = oldEnabled && target != null;
        if (CommanderUiTheme.Press(
            new Rect(x + third + 6f, y, third, 32f),
            new GUIContent("Attack", "Every selected unit gets an attack order on the target: they close in and every gun and turret focuses it."),
            CommanderUiTheme.PrimaryButton))
        {
            // A copy: each attack order feeds back into the live target list.
            List<Unit> targets = new(CommanderGroupControl.Targets);
            for (int i = 0; i < targets.Count; i++)
            {
                moveService.IssueOrderAt(targets[i].GlobalPosition(), targets[i], append: i > 0);
            }
        }

        if (CommanderUiTheme.Press(new Rect(x + ((third + 6f) * 2f), y, third, 32f), "Clear", CommanderUiTheme.Button))
        {
            CommanderGroupControl.ClearTarget();
        }

        GUI.enabled = oldEnabled;
        y += 42f;

        // WEAPONS: one row per weapon type across the group.
        GUI.Label(new Rect(x, y, inner, 22f), "Weapons", CommanderUiTheme.Caption);
        GUI.enabled = oldEnabled && groupWeapons.Count > 0 && target != null;
        if (GUI.RepeatButton(
            new Rect(x + inner - 110f, y - 4f, 110f, 28f),
            new GUIContent("Fire all", "Every missile, rocket and bomb type in the group fires one volley at the target. Needs a target. Hold to keep firing until the magazines are empty."),
            CommanderUiTheme.DangerButton)
            && TryGroupHeldFire(out bool quietAll))
        {
            for (int i = 0; i < groupWeapons.Count; i++)
            {
                CommanderGroupControl.Volley(selection, groupWeapons[i].Key, quiet: quietAll || i > 0);
            }
        }

        GUI.enabled = oldEnabled;
        y += 30f;
        float listHeight = Mathf.Max(GroupRowHeight, groupWindowRect.height - GroupFixedHeight);
        Rect view = new(x, y, inner, listHeight);
        if (groupWeapons.Count == 0)
        {
            GUI.Label(new Rect(x, y, inner, GroupRowHeight), "No missiles, rockets or bombs. Guns fire on Attack.", CommanderUiTheme.MutedLabel);
        }
        else
        {
            float contentHeight = groupWeapons.Count * GroupRowHeight;
            Rect content = new(0f, 0f, inner - (contentHeight > listHeight ? 18f : 0f), contentHeight);
            groupWeaponScroll = GUI.BeginScrollView(view, groupWeaponScroll, content);
            for (int i = 0; i < groupWeapons.Count; i++)
            {
                DrawGroupWeaponRow(selection, groupWeapons[i], i * GroupRowHeight, content.width, target != null);
            }

            GUI.EndScrollView();
        }

        CommanderUiTheme.DrawTooltip(new Rect(0f, 0f, groupWindowRect.width, groupWindowRect.height));
        GUI.DragWindow(new Rect(0f, 0f, groupWindowRect.width - 44f, CommanderUiTheme.TitleHeight));
    }

    /// <summary>
    /// For a held FIRE button: true on the press, then every 0.25 s after a 0.4 s pause.
    /// <paramref name="quiet"/> is true on the repeats, so only the first volley reports.
    /// </summary>
    private bool TryGroupHeldFire(out bool quiet)
    {
        float now = Time.realtimeSinceStartup;
        quiet = now < groupFireHeldUntil;
        groupFireHeldUntil = now + 0.2f;
        if (!quiet)
        {
            groupNextHeldFireAt = now + 0.4f;
            return true;
        }

        if (now < groupNextHeldFireAt)
        {
            return false;
        }

        groupNextHeldFireAt = now + 0.25f;
        return true;
    }

    private void DrawGroupWeaponRow(IReadOnlyList<Unit> selection, GroupWeapon weapon, float rowY, float width, bool hasTarget)
    {
        const float fireWidth = 64f;
        string reach = hasTarget ? $"in reach {weapon.InReach}/{weapon.Carriers}" : $"ready {weapon.Ready}/{weapon.Carriers}";
        CommanderUiTheme.FitLineLabel(
            new Rect(0f, rowY + 2f, width - fireWidth - 6f, GroupRowHeight - 4f),
            $"{weapon.Name}   x{weapon.Carriers}   {weapon.Ammo}/{weapon.FullAmmo}   {reach}",
            weapon.Ammo > 0 ? CommanderUiTheme.Label : CommanderUiTheme.MutedLabel);
        bool oldEnabled = GUI.enabled;
        GUI.enabled = oldEnabled && weapon.Ammo > 0;

        // Held down it keeps firing volleys, the same as the single-unit FIRE button.
        if (GUI.RepeatButton(
            new Rect(width - fireWidth, rowY + 1f, fireWidth, GroupRowHeight - 2f),
            new GUIContent("Fire", "Every selected unit carrying this weapon fires it at the group's target, or with no target at what it is already on. Hold to keep firing."),
            CommanderUiTheme.Button)
            && TryGroupHeldFire(out bool quiet))
        {
            CommanderGroupControl.Volley(selection, weapon.Key, quiet);
        }

        GUI.enabled = oldEnabled;
    }

    /// <summary>
    /// The per-weapon totals and the type breakdown. A few times a second:
    /// OnGUI runs more than once per frame and this walks every station of every selected unit.
    /// </summary>
    private void RefreshGroupData()
    {
        if (!CommanderScheduler.IsDueRealtime(ref nextGroupRefreshAt, 0.25f))
        {
            return;
        }

        IReadOnlyList<Unit> selection = selectionService.SelectedUnits;
        Unit? target = CommanderGroupControl.Target;
        groupWeapons.Clear();
        groupTypeCounts.Clear();
        for (int i = 0; i < selection.Count; i++)
        {
            Unit unit = selection[i];
            if (unit == null || unit.disabled)
            {
                continue;
            }

            string type = unit.definition != null ? unit.definition.unitName : "Unit";
            groupTypeCounts[type] = groupTypeCounts.TryGetValue(type, out int count) ? count + 1 : 1;
            AddUnitWeapons(unit, target);
        }

        groupWeapons.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
        groupSummary.Clear();
        groupSummary.Append(selection.Count).Append(selection.Count == 1 ? " unit" : " units");
        int group = groupService.GetGroupOf(selectionService.FocusedSelection);
        if (group > 0)
        {
            groupSummary.Append(", group ").Append(group);
        }

        groupSummary.Append(": ");

        // Most numerous type first, so a long list loses the stragglers off the end, not the main force.
        groupTypeOrder.Clear();
        groupTypeOrder.AddRange(groupTypeCounts);
        groupTypeOrder.Sort((a, b) => a.Value != b.Value ? b.Value.CompareTo(a.Value) : string.CompareOrdinal(a.Key, b.Key));
        foreach (KeyValuePair<string, int> entry in groupTypeOrder)
        {
            groupSummary.Append(entry.Value).Append(' ').Append(entry.Key).Append(", ");
        }

        groupSummary.Length -= 2;
        groupSummaryText = groupSummary.ToString();
    }

    private void AddUnitWeapons(Unit unit, Unit? target)
    {
        List<WeaponStation> stations = unit.weaponStations;
        if (stations == null)
        {
            return;
        }

        // A unit counts once per weapon type however many stations carry it.
        groupSeenWeapons.Clear();
        groupReadyWeapons.Clear();
        for (int s = 0; s < stations.Count; s++)
        {
            WeaponStation? station = stations[s];
            WeaponInfo? info = station?.WeaponInfo;

            // Guns get no row: a gun only hits what its turret is on, and ATTACK puts it there.
            if (station == null || info == null || info.hideInDisplay || info.gun || station.FullAmmo <= 0)
            {
                continue;
            }

            GroupWeapon? row = null;
            for (int r = 0; r < groupWeapons.Count; r++)
            {
                if (groupWeapons[r].Key == info.name)
                {
                    row = groupWeapons[r];
                    break;
                }
            }

            if (row == null)
            {
                row = new GroupWeapon(info.name, GetWeaponName(info));
                groupWeapons.Add(row);
            }

            row.Ammo += Mathf.Min(station.Ammo, station.FullAmmo);
            row.FullAmmo += station.FullAmmo;
            if (!groupSeenWeapons.Contains(info.name))
            {
                groupSeenWeapons.Add(info.name);
                row.Carriers++;
            }

            // Ready and in reach also count a unit once, on the first of its stations that has rounds.
            if (station.Ammo > 0 && !groupReadyWeapons.Contains(info.name))
            {
                groupReadyWeapons.Add(info.name);
                row.Ready++;
                if (target != null && CommanderFireNow.CanReach(unit, station, target))
                {
                    row.InReach++;
                }
            }
        }
    }

    private sealed class GroupWeapon
    {
        internal GroupWeapon(string key, string name)
        {
            Key = key;
            Name = name;
        }

        internal string Key { get; }

        internal string Name { get; }

        internal int Carriers { get; set; }

        internal int Ready { get; set; }

        internal int InReach { get; set; }

        internal int Ammo { get; set; }

        internal int FullAmmo { get; set; }
    }
}
