using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// The Theater Command Draft screen: a roster on the left, the army being drafted on the right,
/// the points budget and the opponent's state across the top, and Ready at the bottom. Opens by
/// itself when RTS mode is entered during the draft; outside RTS mode a banner on the map offers it.
/// </summary>
/// <remarks>
/// A view only: every rule (budget, shelf caps, what is on the roster, who is ready) is
/// <see cref="CommanderDraftService"/>'s, and every click goes through it, so a guest's screen and
/// the host's agree on what a pick costs.
/// </remarks>
internal sealed class CommanderDraftUi
{
    private const int WindowId = 0x44524654;
    private const float HeaderHeight = 74f;
    private const float FooterHeight = 58f;
    private const float SummaryWidth = 320f;
    private const float Inside = CommanderUiTheme.Inside;
    private const float ColumnGap = 28f;
    private const int ShiftAddCount = 5;
    private const float SummaryRefreshSeconds = 0.25f;

    private const string HelpText =
        "Spend the points on everything your side will have: there is no money and no production once the battle starts. "
        + "Ground units roll out of your depots when it begins; aircraft wait in stock and launch from Air command. "
        + "Your base's bunker never runs out of fuel or ammunition; units away from it rearm from supply trucks. "
        + "Repair vehicles, supply trucks and Recovery helicopters (a rescued pilot returns his airframe to stock) are the only ways to keep the army going. "
        + "The side that runs out of fighting units loses. Click a unit to draft one, Shift-click for five; the - beside it in your army takes one back. Auto-fill spends what is left the way the enemy drafts.";

    private static readonly DraftGroup[] Groups = (DraftGroup[])Enum.GetValues(typeof(DraftGroup));

    private readonly CommanderShopList list = new("draft", roster: true);
    private readonly List<(DraftEntry Entry, int Count)> picked = new();
    private readonly List<string> warnings = new();

    private Rect windowRect;
    private Rect pillRect;
    private Vector2 pickedScroll;
    private bool positioned;
    private bool userHidden;
    private bool helpVisible;
    private bool clearArmed;
    private float clearArmedUntil;
    private float nextSummaryAt;
    private int groundUnits;
    private int airUnits;
    private float spent;

    internal bool Visible { get; private set; }

    internal static string Points(float points)
    {
        return Mathf.RoundToInt(points).ToString("N0", CultureInfo.CurrentCulture);
    }

    internal void Show()
    {
        Visible = true;
        userHidden = false;
    }

    internal void Hide()
    {
        Visible = false;
        userHidden = true;
        list.ReleaseKeyboard();
    }

    /// <summary>Opens itself for the draft and closes itself once the battle starts.</summary>
    internal void Tick()
    {
        // Outside a draft (another mission, or the battle has started) it is closed, and the next
        // draft opens it again whatever the player did with this one.
        if (!CommanderDraftService.IsDrafting)
        {
            Visible = false;
            userHidden = false;
            clearArmed = false;
            list.ReleaseKeyboard();
            return;
        }

        if (!Visible && !userHidden)
        {
            Visible = true;
        }

        Vector2 size = CommanderWindowScale.Size(
            WindowId,
            new Vector2(Mathf.Min(CommanderPanelLayout.Wider(1140f, 1440f), CommanderUiScale.Width - 32f), Mathf.Min(740f, CommanderUiScale.Height - 32f)),
            new Vector2(600f, 400f));
        float width = size.x;
        float height = size.y;
        if (!positioned)
        {
            windowRect = new Rect((CommanderUiScale.Width - width) * 0.5f, (CommanderUiScale.Height - height) * 0.5f, width, height);
            positioned = true;
        }
        else
        {
            windowRect.width = width;
            windowRect.height = height;
        }

        windowRect = CommanderWindowScale.Clamp(WindowId, windowRect);
    }

    internal bool ContainsScreenPoint(Vector2 screenPoint)
    {
        if (!CommanderDraftService.IsDrafting)
        {
            return false;
        }

        Vector2 guiPoint = CommanderUiScale.ScreenToGui(screenPoint);
        return Visible
            ? CommanderWindowScale.Visual(WindowId, windowRect).Contains(guiPoint)
            : pillRect.Contains(guiPoint);
    }

    /// <summary>The window, or while it is hidden a pill at the top of the screen that brings it back.</summary>
    internal void Draw()
    {
        CommanderDraftService? service = CommanderDraftService.Instance;
        if (service == null || !CommanderDraftService.IsDrafting)
        {
            return;
        }

        CommanderUiTheme.Ensure();
        if (!Visible)
        {
            DrawPill(service);
            return;
        }

        windowRect = CommanderWindowScale.Window(WindowId, windowRect, id => DrawWindow(service), "Army draft");
        windowRect = CommanderWindowScale.Clamp(WindowId, windowRect);
    }

    /// <summary>Outside RTS mode, on the map: the draft has to be findable before anyone knows the key.</summary>
    internal void DrawInactiveBanner(Action openDraft)
    {
        CommanderDraftService? service = CommanderDraftService.Instance;
        if (service == null || !CommanderDraftService.IsDrafting)
        {
            return;
        }

        CommanderUiTheme.Ensure();
        float width = Mathf.Min(560f, CommanderUiScale.Width - 32f);
        Rect plate = new((CommanderUiScale.Width - width) * 0.5f, 14f, width, 70f);
        GUI.Box(plate, string.Empty, CommanderUiTheme.Panel);
        GUI.Label(new Rect(plate.x + 14f, plate.y + 10f, width - 180f, 24f), "Army draft", CommanderUiTheme.Header);
        GUI.Label(
            new Rect(plate.x + 14f, plate.y + 36f, width - 180f, 22f),
            service.Mine.Ready ? "Your army is locked in. Waiting for the other side." : "Pick your army before the battle starts.",
            CommanderUiTheme.MutedLabel);
        EventType activation = Event.current.type;
        if (CommanderUiTheme.Press(new Rect(plate.xMax - 158f, plate.y + 14f, 144f, 42f), "Open draft", CommanderUiTheme.PrimaryButton)
            && activation == EventType.MouseUp)
        {
            GUI.FocusControl(null);
            openDraft();
            Show();
        }
    }

    private static string GetGroupLabel(DraftGroup group)
    {
        return group switch
        {
            DraftGroup.Armor => "Armor",
            DraftGroup.Light => "Light",
            DraftGroup.Artillery => "Artillery",
            DraftGroup.AirDefence => "Air defence",
            DraftGroup.Support => "Support",
            _ => "Aircraft",
        };
    }

    private static string FormatClock(float seconds)
    {
        int whole = Mathf.CeilToInt(seconds);
        return $"{whole / 60}:{whole % 60:00}";
    }

    private void DrawPill(CommanderDraftService service)
    {
        float width = 360f;
        pillRect = new Rect((CommanderUiScale.Width - width) * 0.5f, CommanderPanelLayout.Top + 2f, width, 34f);
        string clock = service.SecondsLeft >= 0f ? $", {FormatClock(service.SecondsLeft)}" : string.Empty;
        string text = $"Army draft {Points(service.GetSpent())} / {Points(service.Budget)} pts{clock}, open";
        if (CommanderUiTheme.Press(pillRect, text, service.Mine.Ready ? CommanderUiTheme.SelectedButton : CommanderUiTheme.PrimaryButton))
        {
            Show();
        }
    }

    private void DrawWindow(CommanderDraftService service)
    {
        IReadOnlyList<DraftEntry> roster = service.GetLocalRoster();
        RefreshSummary(service, roster);

        float width = windowRect.width;
        float height = windowRect.height;
        float y = CommanderUiTheme.TitleHeight;
        if (CommanderUiTheme.DrawHelpButton(width, ref helpVisible))
        {
            y += CommanderUiTheme.DrawHelpOverlay(
                new Rect(Inside, y, width - (Inside * 2f), 90f),
                HelpText) + 8f;
        }

        if (CommanderUiTheme.CloseButton(width, "Hide the draft. It stays open: bring it back from the Draft tab on the command bar."))
        {
            Hide();
            return;
        }

        DrawHeader(service, y, width);
        y += HeaderHeight;

        float bodyHeight = Mathf.Max(120f, height - y - FooterHeight - 8f);
        float rosterWidth = Mathf.Max(260f, width - SummaryWidth - ColumnGap - (Inside * 2f));
        DrawRoster(service, roster, new Rect(Inside, y, rosterWidth, bodyHeight));
        float summaryX = Inside + rosterWidth + ColumnGap;
        DrawSummary(service, new Rect(summaryX, y, width - Inside - summaryX, bodyHeight));

        DrawFooter(service, height - FooterHeight + 6f, width);

        CommanderUiTheme.DrawTooltip(new Rect(0f, 0f, width, height));
        GUI.DragWindow(new Rect(0f, 0f, width - 128f, CommanderUiTheme.TitleHeight));
    }

    private void DrawHeader(CommanderDraftService service, float y, float width)
    {
        float budget = Mathf.Max(1f, service.Budget);
        float left = service.Budget - spent;

        // Points: the one number the whole screen is about.
        GUI.Label(new Rect(Inside, y, 200f, 20f), "Points spent", CommanderUiTheme.Caption);
        GUI.Label(new Rect(Inside, y + 16f, 300f, 28f), $"{Points(spent)}  /  {Points(service.Budget)}", CommanderUiTheme.Figure);
        GUI.Label(new Rect(208f, y + 18f, 170f, 24f), $"{Points(left)} left", left <= 0f ? CommanderUiTheme.WarningLabel : CommanderUiTheme.Label);
        CommanderUiTheme.DrawBar(new Rect(Inside, y + 48f, 360f, 8f), spent / budget, CommanderUiTheme.Accent);

        // What the rest of the match is waiting on.
        float midX = 408f;
        float midWidth = Mathf.Max(120f, width - midX - 230f);
        string clock = service.SecondsLeft >= 0f
            ? $"Locks in {FormatClock(service.SecondsLeft)}"
            : CommanderDraftService.IsSolo ? "Singleplayer" : "Hosted";
        GUI.Label(new Rect(midX, y, midWidth, 20f), clock, CommanderUiTheme.Caption);
        GUI.Label(new Rect(midX, y + 18f, midWidth, 24f), service.OpponentStatus, service.OpponentReady ? CommanderUiTheme.Label : CommanderUiTheme.MutedLabel);
        GUI.Label(
            new Rect(midX, y + 40f, midWidth, 20f),
            service.Mine.Ready ? "You: ready" : "You: drafting",
            service.Mine.Ready ? CommanderUiTheme.Label : CommanderUiTheme.MutedLabel);

        // The budget is the host's to set, and changing it unreadies everyone.
        Rect budgetRect = new(width - Inside - 210f, y + 6f, 210f, 40f);
        if (service.CanChangeBudget)
        {
            if (CommanderUiTheme.Press(
                budgetRect,
                new GUIContent($"Budget {Points(service.Budget)}", "Cycle the points each side gets. Every side is fitted to the new budget and has to ready up again."),
                CommanderUiTheme.Button))
            {
                service.CycleBudget();
            }
        }
        else
        {
            GUI.Label(budgetRect, $"Budget {Points(service.Budget)}\nSet by the host", CommanderUiTheme.MutedLabel);
        }
    }

    private void DrawRoster(CommanderDraftService service, IReadOnlyList<DraftEntry> roster, Rect view)
    {
        if (list.NeedsRows)
        {
            FillRoster(service, roster);
        }

        if (list.Draw(view, null, "Waiting for the mission to finish loading your side.") is { Reason: null, Key: DraftEntry entry })
        {
            service.Add(entry, Event.current.shift ? ShiftAddCount : 1);
            list.Refresh();
        }
    }

    private void FillRoster(CommanderDraftService service, IReadOnlyList<DraftEntry> roster)
    {
        list.Clear();
        for (int i = 0; i < Groups.Length; i++)
        {
            list.AddGroup(GetGroupLabel(Groups[i]));
        }

        for (int i = 0; i < roster.Count; i++)
        {
            DraftEntry entry = roster[i];
            if (entry.Definition == null)
            {
                continue;
            }

            int count = service.GetCount(entry.Key);
            list.Add(new CommanderShopList.Row(
                entry.Definition,
                GetGroupLabel(entry.Group),
                entry.Label,
                $"{Points(entry.Cost)} pts",
                service.GetRoomFor(entry) > 0 ? null : count > 0 ? $"x{count}, no points for more" : "No points",
                $"{entry.Label}: {entry.Detail}. Shift-click adds {ShiftAddCount}.",
                count > 0 ? $"x{count}" : string.Empty,
                entry)
            {
                Picked = count > 0,
            });
        }
    }

    /// <summary>What was drafted, each with a button to take it back, and what the army lacks.</summary>
    private void DrawSummary(CommanderDraftService service, Rect view)
    {
        float x = view.x;
        float width = view.width;
        float y = CommanderUiTheme.DrawSection(new Rect(x, view.y, width, 18f), "Your army");

        GUI.Label(new Rect(x, y, width * 0.5f, 20f), $"Ground {groundUnits}", CommanderUiTheme.Label);
        GUI.Label(new Rect(x + (width * 0.5f), y, width * 0.5f, 20f), $"Air {airUnits}", CommanderUiTheme.Label);
        y += 20f;
        GUI.Label(new Rect(x, y, width, 20f), "Your bunker never runs out of fuel or ammo", CommanderUiTheme.MutedLabel);
        y += 26f;

        // Warnings take the bottom of the column; the picked list gets what is left.
        float warningHeight = 0f;
        for (int i = 0; i < warnings.Count; i++)
        {
            warningHeight += CommanderUiTheme.WarningLabel.CalcHeight(new GUIContent(warnings[i]), width) + 4f;
        }

        float listHeight = Mathf.Max(40f, view.yMax - y - warningHeight - 12f);
        Rect listView = new(x - 4f, y, width + 8f, listHeight);
        Rect inner = new(0f, 0f, listView.width - 20f, Mathf.Max(listHeight, (picked.Count * 28f) + 4f));
        pickedScroll = GUI.BeginScrollView(listView, pickedScroll, inner);
        if (picked.Count == 0)
        {
            GUI.Label(new Rect(4f, 4f, inner.width - 8f, 40f), "Nothing drafted yet. Pick from the roster, or press Auto-fill.", CommanderUiTheme.MutedLabel);
        }

        for (int i = 0; i < picked.Count; i++)
        {
            (DraftEntry entry, int count) = picked[i];
            float rowY = 2f + (i * 28f);
            CommanderUiTheme.FitLabel(new Rect(4f, rowY + 2f, inner.width - 110f, 22f), $"{count} x {entry.Label}", CommanderUiTheme.Label);
            GUI.Label(new Rect(inner.width - 104f, rowY + 2f, 70f, 22f), Points(entry.Cost * count), CommanderUiTheme.MutedLabel);
            if (CommanderUiTheme.Press(new Rect(inner.width - 30f, rowY + 1f, 26f, 24f), "-", CommanderUiTheme.Button))
            {
                service.Remove(entry, Event.current.shift ? ShiftAddCount : 1);
            }
        }

        GUI.EndScrollView();

        float warnY = view.yMax - warningHeight - 6f;
        for (int i = 0; i < warnings.Count; i++)
        {
            float lineHeight = CommanderUiTheme.WarningLabel.CalcHeight(new GUIContent(warnings[i]), width);
            GUI.Label(new Rect(x, warnY, width, lineHeight), warnings[i], CommanderUiTheme.WarningLabel);
            warnY += lineHeight + 4f;
        }
    }

    private void DrawFooter(CommanderDraftService service, float y, float width)
    {
        FactionDraft mine = service.Mine;
        bool enabled = GUI.enabled;
        bool editable = !mine.Ready;
        if (clearArmed && Time.unscaledTime > clearArmedUntil)
        {
            clearArmed = false;
        }

        GUI.enabled = enabled && editable && mine.Picks.Count > 0;
        if (CommanderUiTheme.Press(
            new Rect(Inside, y, 130f, 40f),
            new GUIContent(clearArmed ? "Clear? confirm" : "Clear", "Empty the whole draft. Click twice."),
            CommanderUiTheme.DangerButton))
        {
            if (clearArmed)
            {
                service.Clear();
                clearArmed = false;
            }
            else
            {
                clearArmed = true;
                clearArmedUntil = Time.unscaledTime + 3f;
            }
        }

        GUI.enabled = enabled && editable && CommanderDraftService.HasLastDraft;
        if (CommanderUiTheme.Press(
            new Rect(Inside + 138f, y, 130f, 40f),
            new GUIContent("Load last", "The army you took into your last draft battle, fitted to this budget."),
            CommanderUiTheme.Button))
        {
            service.LoadLast();
        }

        GUI.enabled = enabled && editable && service.Budget - spent > 0f;
        if (CommanderUiTheme.Press(
            new Rect(Inside + 276f, y, 150f, 40f),
            new GUIContent("Auto-fill", "Spend the points you have left the way the enemy commander drafts, keeping what you picked."),
            CommanderUiTheme.Button))
        {
            service.AutoFill();
        }

        GUI.enabled = enabled;
        string readyLabel = mine.Ready
            ? (CommanderDraftService.IsSolo ? "Starting..." : "Ready (click to edit)")
            : CommanderDraftService.IsSolo ? "Start battle" : "Ready";
        string readyTip = mine.Ready
            ? "Unlock the draft to change it."
            : CommanderDraftService.IsSolo
                ? "Lock in this army and start the battle."
                : "Lock in this army. The battle starts when every side is ready, or when the clock runs out.";
        if (CommanderUiTheme.Press(
            new Rect(width - Inside - 220f, y, 220f, 40f),
            new GUIContent(readyLabel, readyTip),
            mine.Ready ? CommanderUiTheme.SelectedButton : CommanderUiTheme.PrimaryButton))
        {
            service.ToggleReady();
        }

        GUI.enabled = enabled;
    }

    /// <summary>The right-hand column's numbers, rebuilt a few times a second rather than every OnGUI event.</summary>
    private void RefreshSummary(CommanderDraftService service, IReadOnlyList<DraftEntry> roster)
    {
        if (!CommanderScheduler.IsDueRealtime(ref nextSummaryAt, SummaryRefreshSeconds) && Event.current.type != EventType.MouseUp)
        {
            return;
        }

        picked.Clear();
        warnings.Clear();
        groundUnits = 0;
        airUnits = 0;
        spent = 0f;
        bool repair = false;
        bool capture = false;
        bool airDefence = false;
        bool radarSam = false;
        bool fireControl = false;
        bool radar = false;
        bool supplyTruck = false;
        int combat = 0;
        Dictionary<string, int> picks = service.Mine.Picks;
        for (int i = 0; i < roster.Count; i++)
        {
            DraftEntry entry = roster[i];
            if (!picks.TryGetValue(entry.Key, out int count) || count <= 0)
            {
                continue;
            }

            picked.Add((entry, count));
            spent += entry.Cost * count;

            if (entry.Definition is AircraftDefinition)
            {
                airUnits += count;
                continue;
            }

            if (entry.Definition is not VehicleDefinition vehicle)
            {
                continue;
            }

            groundUnits += count;
            GameObject? prefab = vehicle.unitPrefab;
            repair |= prefab != null && prefab.GetComponentInChildren<Repairer>(true) != null;
            supplyTruck |= prefab != null && prefab.GetComponentInChildren<Rearmer>(true) != null;
            capture |= vehicle.captureStrength > 0f;
            bool ad = vehicle.vehicleType is VehicleType.AAA or VehicleType.IR_SAM or VehicleType.R_SAM;
            airDefence |= ad;
            bool guided = ad && CommanderRadarService.IsRadarGuidedLauncherDefinition(vehicle);
            radarSam |= guided;
            fireControl |= prefab != null
                && prefab.GetComponentInChildren<FireControl>(true) != null
                && prefab.GetComponentInChildren<MissileLauncher>(true) == null;
            radar |= vehicle.vehicleType == VehicleType.RDR;
            combat += vehicle.vehicleType is VehicleType.MBT or VehicleType.AFV or VehicleType.LCV or VehicleType.ART ? count : 0;
        }

        if (picked.Count == 0)
        {
            return;
        }

        if (!capture)
        {
            warnings.Add("Nothing here can capture a base.");
        }

        if (!airDefence && airUnits == 0)
        {
            warnings.Add("No air defence and no aircraft: the enemy's air wing will be unopposed.");
        }

        if (!repair)
        {
            warnings.Add("No repair vehicle: nothing can fix a damaged depot or bunker.");
        }

        if (!supplyTruck && combat >= 6)
        {
            warnings.Add("No munitions truck: units away from the base cannot rearm.");
        }

        if (radarSam && (!fireControl || !radar))
        {
            warnings.Add("A radar SAM will not fire without a fire-control truck and a radar within 300 m.");
        }
    }
}
