using System;
using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// The unit bans screen: the roster of ground units, aircraft and ships, your votes and
/// your side's tally on the right, the clock and who is ready across the top, and Ready (Continue in
/// singleplayer) at the bottom. Opens by itself when RTS mode is entered during the vote; outside RTS
/// mode a banner offers it.
/// </summary>
/// <remarks>
/// A view only, laid out like the army draft: every rule is
/// <see cref="CommanderUnitBanService"/>'s and every click goes through it.
/// </remarks>
internal sealed class CommanderUnitBanUi
{
    private const int WindowId = 0x42414E53;
    private const float HeaderHeight = 74f;
    private const float FooterHeight = 58f;
    private const float SummaryWidth = 300f;
    private const float Inside = CommanderUiTheme.Inside;
    private const float ColumnGap = 28f;

    private const string HelpText =
        "Vote for the units you want banned: ground, air or naval, up to the number the host set. Each side's most voted units are banned, "
        + "and a banned unit is gone for both sides for the whole match: no depot, hangar or AI will field it. "
        + "Bans are blind: you see the other side's only when the vote locks. "
        + "Nothing spawns from a depot or hangar until it does. Click a unit to vote, click it again to take the vote back.";

    /// <summary>In the order of <see cref="CommanderUnitBanService.KindOf"/>.</summary>
    private static readonly string[] Groups = { "Ground", "Aircraft", "Naval" };

    private readonly CommanderShopList list = new("bans", roster: true);

    private Rect windowRect;
    private Rect pillRect;
    private bool positioned;
    private bool userHidden;
    private bool helpVisible;

    internal bool Visible { get; private set; }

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

    /// <summary>Opens itself for the vote and closes itself once it locks.</summary>
    internal void Tick()
    {
        if (!CommanderUnitBanService.IsVoting)
        {
            Visible = false;
            userHidden = false;
            list.ReleaseKeyboard();
            return;
        }

        if (!Visible && !userHidden)
        {
            Visible = true;
        }

        Vector2 size = CommanderWindowScale.Size(
            WindowId,
            new Vector2(Mathf.Min(CommanderPanelLayout.Wider(1100f, 1400f), CommanderUiScale.Width - 32f), Mathf.Min(720f, CommanderUiScale.Height - 32f)),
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
        if (!CommanderUnitBanService.IsVoting)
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
        CommanderUnitBanService? service = CommanderUnitBanService.Instance;
        if (service == null || !CommanderUnitBanService.IsVoting)
        {
            return;
        }

        CommanderUiTheme.Ensure();
        if (!Visible)
        {
            DrawPill(service);
            return;
        }

        windowRect = CommanderWindowScale.Window(WindowId, windowRect, id => DrawWindow(service), "Unit bans");
        windowRect = CommanderWindowScale.Clamp(WindowId, windowRect);
    }

    /// <summary>Outside RTS mode, on the map or the aircraft menu: nothing spawns until the vote locks, so it has to be found.</summary>
    internal void DrawInactiveBanner(Action openCommander)
    {
        CommanderUnitBanService? service = CommanderUnitBanService.Instance;
        if (service == null || !CommanderUnitBanService.IsVoting)
        {
            return;
        }

        CommanderUiTheme.Ensure();
        float width = Mathf.Min(560f, CommanderUiScale.Width - 32f);
        Rect plate = new((CommanderUiScale.Width - width) * 0.5f, 14f, width, 70f);
        GUI.Box(plate, string.Empty, CommanderUiTheme.Panel);
        string clock = service.SecondsLeft >= 0f ? $"   {FormatClock(service.SecondsLeft)}" : string.Empty;
        GUI.Label(new Rect(plate.x + 14f, plate.y + 10f, width - 180f, 24f), "Unit bans" + clock, CommanderUiTheme.Header);
        GUI.Label(
            new Rect(plate.x + 14f, plate.y + 36f, width - 180f, 22f),
            service.Mine.Ready ? "Your bans are locked in. Waiting for the others." : "Vote your bans. Nothing spawns until they lock.",
            CommanderUiTheme.MutedLabel);
        EventType activation = Event.current.type;
        if (CommanderUiTheme.Press(new Rect(plate.xMax - 158f, plate.y + 14f, 144f, 42f), "Open bans", CommanderUiTheme.PrimaryButton)
            && activation == EventType.MouseUp)
        {
            GUI.FocusControl(null);
            openCommander();
            Show();
        }
    }

    private static string FormatClock(float seconds)
    {
        int whole = Mathf.CeilToInt(seconds);
        return $"{whole / 60}:{whole % 60:00}";
    }

    private static string ReadyText(int ready, int total)
    {
        return total == 0 ? "No players" : ready >= total ? "Ready" : total == 1 ? "Voting" : $"Ready {ready}/{total}";
    }

    private static string VotesText(int votes)
    {
        return votes == 1 ? "1 vote" : $"{votes} votes";
    }

    private static void DrawHeader(CommanderUnitBanService service, float y, float width)
    {
        List<string> mine = service.Mine.Keys;
        int max = service.MaxBans;
        GUI.Label(new Rect(Inside, y, 220f, 20f), "Your votes", CommanderUiTheme.Caption);
        GUI.Label(new Rect(Inside, y + 16f, 360f, 28f), $"{mine.Count} / {max} bans per side", CommanderUiTheme.Figure);
        CommanderUiTheme.DrawBar(new Rect(Inside, y + 48f, 360f, 8f), max == 0 ? 1f : (float)mine.Count / max, CommanderUiTheme.Accent);

        float midX = 408f;
        float midWidth = Mathf.Max(120f, width - midX - Inside);
        string clock = service.SecondsLeft >= 0f
            ? $"Locks in {FormatClock(service.SecondsLeft)}"
            : CommanderUnitBanService.IsSolo ? "Singleplayer" : "Hosted";
        GUI.Label(new Rect(midX, y, midWidth, 20f), clock, CommanderUiTheme.Caption);
        if (CommanderUnitBanService.IsSolo)
        {
            GUI.Label(new Rect(midX, y + 18f, midWidth, 44f), "Your picks are the bans. Continue starts the match.", CommanderUiTheme.MutedLabel);
            return;
        }

        bool othersReady = service.OthersTotal > 0 && service.OthersReady >= service.OthersTotal;
        GUI.Label(new Rect(midX, y + 18f, midWidth, 24f), "Opponent: " + ReadyText(service.OthersReady, service.OthersTotal), othersReady ? CommanderUiTheme.Label : CommanderUiTheme.MutedLabel);
        GUI.Label(
            new Rect(midX, y + 40f, midWidth, 20f),
            "Your side: " + ReadyText(service.TeamReady, service.TeamTotal),
            service.Mine.Ready ? CommanderUiTheme.Label : CommanderUiTheme.MutedLabel);
    }

    private static void DrawSummary(CommanderUnitBanService service, Rect view)
    {
        float x = view.x;
        float width = view.width;
        float y = CommanderUiTheme.DrawSection(new Rect(x, view.y, width, 18f), "Your votes");
        List<string> mine = service.Mine.Keys;
        if (mine.Count == 0)
        {
            GUI.Label(new Rect(x, y, width, 40f), "No votes yet. Click a unit to vote to ban it, or Continue to ban nothing.", CommanderUiTheme.MutedLabel);
            y += 44f;
        }

        for (int i = 0; i < mine.Count; i++)
        {
            UnitDefinition? definition = CommanderNetwork.Definition<UnitDefinition>(mine[i]);
            if (definition == null)
            {
                continue;
            }

            CommanderUiTheme.FitLabel(new Rect(x, y + 2f, width - 36f, 22f), CommanderUnitBanService.GetLabel(definition), CommanderUiTheme.Label);
            if (CommanderUiTheme.Press(new Rect(x + width - 28f, y + 1f, 26f, 24f), new GUIContent("-", "Take this vote back."), CommanderUiTheme.Button))
            {
                service.Toggle(definition);
            }

            y += 28f;
        }

        if (CommanderUnitBanService.IsSolo)
        {
            return;
        }

        // What the side would ban if the vote locked now: the most voted units.
        y = CommanderUiTheme.DrawSection(new Rect(x, y + 10f, width, 18f), "Your side's votes");
        if (service.TeamTally.Count == 0)
        {
            GUI.Label(new Rect(x, y, width, 40f), "Nobody on your side has voted yet.", CommanderUiTheme.MutedLabel);
            y += 44f;
        }

        foreach (KeyValuePair<string, int> vote in service.TeamTally)
        {
            UnitDefinition? definition = CommanderNetwork.Definition<UnitDefinition>(vote.Key);
            if (definition == null || y > view.yMax - 60f)
            {
                continue;
            }

            CommanderUiTheme.FitLabel(new Rect(x, y + 2f, width - 68f, 22f), CommanderUnitBanService.GetLabel(definition), CommanderUiTheme.Label);
            GUI.Label(new Rect(x + width - 60f, y + 2f, 60f, 22f), VotesText(vote.Value), CommanderUiTheme.MutedLabel);
            y += 26f;
        }

        GUI.Label(new Rect(x, view.yMax - 50f, width, 44f), "The other side's bans stay hidden until the vote locks.", CommanderUiTheme.MutedLabel);
    }

    private static void DrawFooter(CommanderUnitBanService service, float y, float width)
    {
        bool enabled = GUI.enabled;
        bool ready = service.Mine.Ready;
        GUI.enabled = enabled && service.Mine.Keys.Count > 0;
        if (CommanderUiTheme.Press(new Rect(Inside, y, 130f, 40f), new GUIContent("Clear", "Take back every vote."), CommanderUiTheme.DangerButton))
        {
            service.Clear();
        }

        GUI.enabled = enabled;
        bool solo = CommanderUnitBanService.IsSolo;
        string label = solo ? "Continue" : ready ? "Ready (click to edit)" : "Ready";
        string tip = solo
            ? "Lock in these bans and start the match."
            : ready
                ? "Unlock your votes to change them."
                : "Lock in your votes. The bans lock when every player is ready, or when the clock runs out.";
        if (CommanderUiTheme.Press(new Rect(width - Inside - 220f, y, 220f, 40f), new GUIContent(label, tip), ready ? CommanderUiTheme.SelectedButton : CommanderUiTheme.PrimaryButton))
        {
            service.ToggleReady();
        }
    }

    private void DrawPill(CommanderUnitBanService service)
    {
        float width = 360f;
        pillRect = new Rect((CommanderUiScale.Width - width) * 0.5f, CommanderPanelLayout.Top + 2f, width, 34f);
        string clock = service.SecondsLeft >= 0f ? $", {FormatClock(service.SecondsLeft)}" : string.Empty;
        if (CommanderUiTheme.Press(pillRect, $"Unit bans {service.Mine.Keys.Count} / {service.MaxBans}{clock}, open", service.Mine.Ready ? CommanderUiTheme.SelectedButton : CommanderUiTheme.PrimaryButton))
        {
            Show();
        }
    }

    private void DrawWindow(CommanderUnitBanService service)
    {
        float width = windowRect.width;
        float height = windowRect.height;
        float y = CommanderUiTheme.TitleHeight;
        if (CommanderUiTheme.DrawHelpButton(width, ref helpVisible))
        {
            y += CommanderUiTheme.DrawHelpOverlay(new Rect(Inside, y, width - (Inside * 2f), 90f), HelpText) + 8f;
        }

        if (CommanderUiTheme.CloseButton(width, "Hide the vote. It stays open: bring it back from the pill at the top of the screen."))
        {
            Hide();
            return;
        }

        DrawHeader(service, y, width);
        y += HeaderHeight;

        float bodyHeight = Mathf.Max(120f, height - y - FooterHeight - 8f);
        float rosterWidth = Mathf.Max(260f, width - SummaryWidth - ColumnGap - (Inside * 2f));
        DrawRoster(service, new Rect(Inside, y, rosterWidth, bodyHeight));
        float summaryX = Inside + rosterWidth + ColumnGap;
        DrawSummary(service, new Rect(summaryX, y, width - Inside - summaryX, bodyHeight));
        DrawFooter(service, height - FooterHeight + 6f, width);

        CommanderUiTheme.DrawTooltip(new Rect(0f, 0f, width, height));
        GUI.DragWindow(new Rect(0f, 0f, width - 128f, CommanderUiTheme.TitleHeight));
    }

    private void DrawRoster(CommanderUnitBanService service, Rect view)
    {
        if (list.NeedsRows)
        {
            FillRoster(service);
        }

        if (list.Draw(view, null, "Waiting for the mission to finish loading.") is CommanderShopList.Row clicked)
        {
            service.Toggle(clicked.Definition);
            list.Refresh();
        }
    }

    private void FillRoster(CommanderUnitBanService service)
    {
        list.Clear();
        for (int i = 0; i < Groups.Length; i++)
        {
            list.AddGroup(Groups[i]);
        }

        List<string> mine = service.Mine.Keys;
        bool full = mine.Count >= service.MaxBans;
        IReadOnlyList<UnitDefinition> roster = service.Roster;
        for (int i = 0; i < roster.Count; i++)
        {
            UnitDefinition definition = roster[i];
            bool voted = mine.Contains(definition.jsonKey);
            string label = CommanderUnitBanService.GetLabel(definition);
            string what = definition is VehicleDefinition vehicle ? $"{CommanderGameAccess.GetVehicleCategoryLabel(vehicle)}. " : string.Empty;
            string votes = !CommanderUnitBanService.IsSolo && service.TeamTally.TryGetValue(definition.jsonKey, out int count) && count > 0
                ? VotesText(count)
                : string.Empty;
            list.Add(new CommanderShopList.Row(
                definition,
                Groups[CommanderUnitBanService.KindOf(definition)],
                label,
                CommanderEconomyService.FundsLabel(definition.value),
                full && !voted ? "All votes used" : null,
                what + (voted ? $"Take back your vote to ban the {label}." : $"Vote to ban the {label}."),
                votes)
            {
                Picked = voted,
            });
        }
    }
}
