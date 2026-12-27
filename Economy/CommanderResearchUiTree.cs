using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// The TECH TREE page of the RESEARCH window: every programme at once, a column per tier and a band per area. Click
/// one to read what it opens; the button below queues it with whatever it needs. Double-click does the same.
/// </summary>
internal sealed partial class CommanderResearchUi
{
    /// <summary>Room for the whole tree, so that it never scrolls on an ordinary screen.</summary>
    private const float MostTreeHeight = 640f;
    private const float PageTabWidth = 112f;
    private const float PageTabsLeft = 116f;
    private const float ProgrammeHeight = 30f;
    private const float ProgrammeRowStep = 34f;
    private const float AreaGap = 8f;
    private const float TierHeadHeight = 20f;
    private const float TreePad = 6f;
    private const float ProgrammeGap = 14f;

    /// <summary>One size for every name in the tree. The longest ones take two lines.</summary>
    private const int ProgrammeTextSize = 12;

    private static readonly string[] TierNumerals = { string.Empty, "I", "II", "III", "IV", "V" };

    private static readonly int[] AreaRows = CountAreaRows();

    private static GUIStyle? programmeName;

    /// <summary>The page with the tech tree is open, not the one with the upgrades.</summary>
    private bool treePage = true;
    private CommanderProgramme selectedProgramme = CommanderProgramme.BattleTanks;
    private float lastProgrammeClickAt = -1f;

    private static float ProgrammesHeight => (TreePad * 2f) + TierHeadHeight + (AreaRows.Sum() * ProgrammeRowStep) + ((AreaRows.Length - 1) * AreaGap);

    /// <summary>Opens the tech tree with <paramref name="programme"/> picked.</summary>
    internal void Show(CommanderProgramme programme)
    {
        treePage = true;
        selectedProgramme = programme;
    }

    private static int[] CountAreaRows()
    {
        int[] rows = new int[CommanderProgrammes.AreaNames.Length];
        for (int i = 0; i < CommanderProgrammes.Count; i++)
        {
            CommanderProgrammes.Info info = CommanderProgrammes.Of((CommanderProgramme)i);
            rows[info.Area] = Mathf.Max(rows[info.Area], info.Row + 1);
        }

        return rows;
    }

    /// <summary>What is being worked on, else the first that could be, else the first of all.</summary>
    private static CommanderProgramme DefaultProgramme(FactionHQ? hq)
    {
        IReadOnlyList<CommanderProgramme> queue = CommanderEconomyService.GetProgrammeQueue(hq);
        if (queue.Count > 0)
        {
            return queue[0];
        }

        return Enumerable.Range(0, CommanderProgrammes.Count)
            .Select(static i => (CommanderProgramme)i)
            .FirstOrDefault(programme => !CommanderEconomyService.HasProgramme(hq, programme)
                && CommanderEconomyService.IsProgrammeOffered(programme)
                && CommanderEconomyService.GetProgrammePath(hq, programme).Count == 1);
    }

    /// <summary>"Air Dominance or Heavy Bombers", or empty for one that needs nothing.</summary>
    private static string ProgrammeNeeds(CommanderProgramme programme)
    {
        return string.Join(" or ", CommanderProgrammes.Of(programme).Needs.Select(static need => CommanderProgrammes.Of(need).Name));
    }

    private static string ProgrammeHover(FactionHQ? hq, CommanderProgramme programme)
    {
        CommanderProgrammes.Info info = CommanderProgrammes.Of(programme);
        string text = $"{info.Name.ToUpperInvariant()}\n{info.Opens}";
        string units = CommanderResearchUnlocks.All(programme);
        if (units.Length > 0)
        {
            text += $"\n\n{units}";
        }

        if (CommanderEconomyService.HasProgramme(hq, programme))
        {
            return text;
        }

        text += $"\n\nReady in {CommanderBuildTimes.Format(CommanderEconomyService.GetSecondsUntil(hq, programme))} if you queue it now.";
        return CommanderEconomyService.IsCatchingUp(hq, programme) ? $"{text}\nThe enemy has it, so it takes you 30% less time." : text;
    }

    private static float AreaTop(int area)
    {
        return TreePad + TierHeadHeight + (area * AreaGap) + (AreaRows.Take(area).Sum() * ProgrammeRowStep);
    }

    private static Rect ProgrammeRect(CommanderProgramme programme, float pitch)
    {
        CommanderProgrammes.Info info = CommanderProgrammes.Of(programme);
        return new Rect(TreePad + ((info.Tier - 1) * pitch), AreaTop(info.Area) + (info.Row * ProgrammeRowStep), pitch - ProgrammeGap, ProgrammeHeight);
    }

    /// <summary>Out of the programme before, up or down in the gap in front of the next one, and into it.</summary>
    private static void DrawProgrammeLinks(FactionHQ? hq, float pitch, bool open)
    {
        for (int i = 0; i < CommanderProgrammes.Count; i++)
        {
            CommanderProgramme programme = (CommanderProgramme)i;
            if (!CommanderEconomyService.IsProgrammeOffered(programme))
            {
                continue;
            }

            foreach (CommanderProgramme need in CommanderProgrammes.Of(programme).Needs)
            {
                if (CommanderEconomyService.HasProgramme(hq, need) != open)
                {
                    continue;
                }

                Color color = open ? CommanderUiTheme.Accent : LockedLink;
                Rect from = ProgrammeRect(need, pitch);
                Rect to = ProgrammeRect(programme, pitch);
                float bend = to.x - (ProgrammeGap * 0.5f);
                Fill(new Rect(from.xMax, from.center.y - 1f, bend - from.xMax, 2f), color);
                Fill(new Rect(bend - 1f, Mathf.Min(from.center.y, to.center.y) - 1f, 2f, Mathf.Abs(from.center.y - to.center.y) + 2f), color);
                Fill(new Rect(bend, to.center.y - 1f, to.x - bend, 2f), color);
            }
        }
    }

    /// <summary>TECH TREE and UPGRADES, in the title bar.</summary>
    private void DrawPageTabs()
    {
        if (CommanderUiTheme.PressTab(new Rect(PageTabsLeft, 2f, PageTabWidth, 24f), new GUIContent("TECH TREE", "Which units you may buy."), treePage))
        {
            treePage = true;
        }

        if (CommanderUiTheme.PressTab(new Rect(PageTabsLeft + PageTabWidth, 2f, PageTabWidth, 24f), new GUIContent("UPGRADES", "Makes what you have better, and holds your abilities."), !treePage))
        {
            treePage = false;
        }
    }

    private void DrawProgrammePage(float y, float width, FactionHQ? hq, float funds, int labs)
    {
        DrawProgrammeStrip(new Rect(Margin, y, width, StripHeight), hq, funds, labs);
        y += StripHeight + 8f;
        float detailY = windowRect.height - DetailHeight - Margin;
        Rect tree = new(Margin, y, width, detailY - y - 8f);
        wantedHeight = windowRect.height - tree.height + ProgrammesHeight;
        DrawProgrammes(tree, hq);
        DrawProgrammeDetail(new Rect(Margin, detailY, width, DetailHeight), hq);
    }

    /// <summary>The labs, how fast they work, what they work on and the button for another one.</summary>
    private void DrawProgrammeStrip(Rect rect, FactionHQ? hq, float funds, int labs)
    {
        GUI.Box(rect, string.Empty, CommanderUiTheme.Inset);
        float x = rect.x + 12f;
        GUI.Label(new Rect(x, rect.y + 4f, 60f, 18f), "LABS", CommanderUiTheme.Caption);
        GUI.Label(new Rect(x, rect.y + 20f, 60f, 24f), $"{labs}", CommanderUiTheme.Figure);
        x += 58f;
        Rect speed = new(x, rect.y + 4f, 80f, 40f);
        GUI.Label(new Rect(x, speed.y, 80f, 18f), "SPEED", CommanderUiTheme.Caption);
        GUI.Label(new Rect(x, rect.y + 20f, 80f, 24f), $"x{CommanderEconomyService.GetProgrammeSpeed(hq):0.##}", CommanderUiTheme.Figure);
        GUI.Label(speed, new GUIContent(string.Empty, "Half speed without a lab, x1 with one, x1.25 with two, x1.38 with three, and never more than x1.5."), GUIStyle.none);
        x += 84f;
        Fill(new Rect(x, rect.y + 10f, 1f, rect.height - 20f), LockedLink);
        x += 14f;

        const float buttonWidth = 160f;
        Rect button = new(rect.xMax - buttonWidth - 9f, rect.y + 9f, buttonWidth, 30f);
        float room = button.x - x - 14f;
        IReadOnlyList<CommanderProgramme> queue = CommanderEconomyService.GetProgrammeQueue(hq);
        if (queue.Count == 0)
        {
            GUI.Label(new Rect(x, rect.y + 6f, room, rect.height - 12f), "Nothing in research. Pick a programme below.", CommanderUiTheme.WarningLabel);
        }
        else
        {
            CommanderProgramme now = queue[0];
            string left = CommanderBuildTimes.Format(CommanderEconomyService.GetSecondsUntil(hq, now));
            string more = queue.Count > 1 ? $"   +{queue.Count - 1} QUEUED" : string.Empty;
            GUI.Label(new Rect(x, rect.y + 4f, room, 18f), $"{left} LEFT{more}", CommanderUiTheme.Caption);
            CommanderUiTheme.FitLineLabel(new Rect(x, rect.y + 19f, room, 20f), CommanderProgrammes.Of(now).Name, CommanderUiTheme.Label);
            CommanderUiTheme.DrawBar(new Rect(x, rect.yMax - 8f, room, 4f), CommanderEconomyService.GetProgrammeProgress(hq, now), CommanderUiTheme.Accent);
            if (CommanderUiTheme.Press(new Rect(x, rect.y, room, rect.height), new GUIContent(string.Empty, "Next: " + (queue.Count > 1 ? string.Join(", ", queue.Skip(1).Select(static step => CommanderProgrammes.Of(step).Name)) : "nothing queued") + "."), GUIStyle.none))
            {
                selectedProgramme = now;
            }
        }

        DrawLabButton(button, funds);
    }

    /// <summary>Arms the blueprint of another research lab, or puts it away again.</summary>
    private void DrawLabButton(Rect button, float funds)
    {
        bool pending = service.PendingBuild == CommanderBuildKind.ResearchLab;
        bool oldEnabled = GUI.enabled;
        GUI.enabled = oldEnabled && (pending || funds >= CommanderEconomyService.ResearchLabBuildCost);
        if (CommanderUiTheme.Press(
            button,
            new GUIContent(pending ? "PLACING LAB..." : $"BUILD LAB {CommanderEconomyService.FundsLabel(CommanderEconomyService.ResearchLabBuildCost)}", "Arms a research lab blueprint to site in the world."),
            pending ? CommanderUiTheme.SelectedButton : CommanderUiTheme.PrimaryButton))
        {
            if (pending)
            {
                service.CancelBuild();
            }
            else
            {
                service.BeginBuild(CommanderBuildKind.ResearchLab);
            }
        }

        GUI.enabled = oldEnabled;
    }

    private void DrawProgrammes(Rect rect, FactionHQ? hq)
    {
        GUI.Box(rect, string.Empty, CommanderUiTheme.Inset);
        Rect content = new(0f, 0f, rect.width - (ProgrammesHeight > rect.height + 1f ? 16f : 0f), Mathf.Max(ProgrammesHeight, rect.height));
        treeScroll = GUI.BeginScrollView(rect, treeScroll, content);
        float pitch = (content.width - (TreePad * 2f) + ProgrammeGap) / CommanderProgrammes.TopTier;
        rightCaption ??= new GUIStyle(CommanderUiTheme.Caption) { alignment = TextAnchor.MiddleRight };
        for (int tier = 1; tier <= CommanderProgrammes.TopTier; tier++)
        {
            float x = TreePad + ((tier - 1) * pitch);
            float minutes = CommanderProgrammes.MinutesOfTier(tier);
            GUI.Label(new Rect(x, TreePad, pitch - ProgrammeGap, 16f), $"TIER {TierNumerals[tier]}", CommanderUiTheme.Caption);
            GUI.Label(new Rect(x, TreePad, pitch - ProgrammeGap, 16f), minutes > 0f ? $"{minutes:0} MIN" : "FREE", rightCaption);
            GUI.Label(new Rect(x, TreePad, pitch - ProgrammeGap, 16f), new GUIContent(string.Empty, minutes > 0f ? $"Each takes one lab {minutes:0} minutes." : "Yours from the start."), GUIStyle.none);
        }

        for (int area = 0; area < AreaRows.Length; area++)
        {
            float top = AreaTop(area);
            if (area > 0)
            {
                Fill(new Rect(TreePad, top - (AreaGap * 0.5f) - 2f, content.width - (TreePad * 2f), 1f), LockedLink);
            }

            // The first tier has one programme at most, and never in an area's top row.
            GUI.Label(new Rect(TreePad, top + 6f, pitch - ProgrammeGap, 18f), CommanderProgrammes.AreaNames[area], CommanderUiTheme.Header);
        }

        // Links first, so that they lie under the boxes: the grey ones, then those that are open.
        DrawProgrammeLinks(hq, pitch, open: false);
        DrawProgrammeLinks(hq, pitch, open: true);
        IReadOnlyList<CommanderProgramme> queue = CommanderEconomyService.GetProgrammeQueue(hq);
        for (int i = 0; i < CommanderProgrammes.Count; i++)
        {
            CommanderProgramme programme = (CommanderProgramme)i;
            if (CommanderEconomyService.IsProgrammeOffered(programme))
            {
                int place = 0;
                for (int q = 0; q < queue.Count; q++)
                {
                    place = queue[q] == programme ? q + 1 : place;
                }

                DrawProgramme(ProgrammeRect(programme, pitch), programme, place, hq);
            }
        }

        GUI.EndScrollView();
    }

    /// <summary>One box of the tree. <paramref name="place"/> is its place in the queue, from 1, or 0 when it isn't queued.</summary>
    private void DrawProgramme(Rect rect, CommanderProgramme programme, int place, FactionHQ? hq)
    {
        bool done = CommanderEconomyService.HasProgramme(hq, programme);
        bool ready = done || place > 0 || CommanderEconomyService.GetProgrammePath(hq, programme).Count == 1;
        bool picked = selectedProgramme == programme;
        Color accent = CommanderUiTheme.Accent;
        Color finished = CommanderUiTheme.StatusColor(1f);
        GUI.Box(rect, string.Empty, picked ? CommanderUiTheme.SelectedButton : CommanderUiTheme.Inset);
        if (done)
        {
            Fill(rect, new Color(finished.r, finished.g, finished.b, 0.1f));
        }

        Outline(rect, done ? new Color(finished.r, finished.g, finished.b, 0.7f) : place > 0 ? accent : new Color(1f, 1f, 1f, ready ? 0.45f : 0.12f), 1f);
        Color previous = GUI.color;
        Color content = GUI.contentColor;
        if (CommanderSymbols.Programme(CommanderProgrammes.Of(programme).Symbol) is Texture2D symbol)
        {
            GUI.color = done ? finished : place > 0 ? accent : new Color(1f, 1f, 1f, ready ? 0.85f : 0.4f);
            GUI.DrawTexture(new Rect(rect.x + 4f, rect.y + 5f, 20f, 20f), symbol);
            GUI.color = previous;
        }

        GUI.contentColor = CommanderUiTheme.Ink(new Color(1f, 1f, 1f, ready ? 1f : 0.55f));
        programmeName ??= new GUIStyle(CommanderUiTheme.Label) { fontSize = ProgrammeTextSize, alignment = TextAnchor.MiddleLeft, wordWrap = true };
        CommanderUiTheme.FitLabel(new Rect(rect.x + 28f, rect.y, rect.width - 30f - (place > 0 ? 10f : 0f), rect.height), CommanderProgrammes.Of(programme).Name, programmeName);
        GUI.contentColor = content;
        if (place > 0)
        {
            GUI.contentColor = CommanderUiTheme.Ink(accent);
            GUI.Label(new Rect(rect.xMax - 20f, rect.y + 2f, 16f, 14f), $"{place}", rightCaption!);
            GUI.contentColor = content;
        }

        float progress = CommanderEconomyService.GetProgrammeProgress(hq, programme);
        if (!done && progress > 0f)
        {
            Fill(new Rect(rect.x + 1f, rect.yMax - 4f, (rect.width - 2f) * progress, 3f), accent);
        }

        if (CommanderUiTheme.Press(rect, new GUIContent(string.Empty, ProgrammeHover(hq, programme)), GUIStyle.none))
        {
            bool doubleClick = picked && Time.unscaledTime - lastProgrammeClickAt < 0.35f;
            selectedProgramme = programme;
            lastProgrammeClickAt = doubleClick ? -1f : Time.unscaledTime;
            if (doubleClick && !done && place == 0)
            {
                service.StartProgramme(programme);
            }
        }
    }

    /// <summary>The picked programme: the units it opens, how long until it is ready, and its button.</summary>
    private void DrawProgrammeDetail(Rect rect, FactionHQ? hq)
    {
        GUI.Box(rect, string.Empty, CommanderUiTheme.Inset);
        CommanderProgramme programme = selectedProgramme;
        CommanderProgrammes.Info info = CommanderProgrammes.Of(programme);
        bool done = CommanderEconomyService.HasProgramme(hq, programme);
        bool queued = CommanderEconomyService.GetProgrammeQueue(hq).Contains(programme);

        const float buttonWidth = 160f;
        Rect button = new(rect.xMax - buttonWidth - 9f, rect.y + ((rect.height - 40f) * 0.5f), buttonWidth, 40f);
        float x = rect.x + 12f;
        float width = button.x - x - 14f;
        GUI.Label(new Rect(x, rect.y + 6f, width, 18f), $"{CommanderProgrammes.AreaNames[info.Area]}   TIER {TierNumerals[info.Tier]}", CommanderUiTheme.Caption);
        CommanderUiTheme.FitLineLabel(new Rect(x, rect.y + 21f, width, 22f), info.Name.ToUpperInvariant(), CommanderUiTheme.Figure);
        string units = CommanderResearchUnlocks.Describe(programme);
        CommanderUiTheme.FitLabel(new Rect(x, rect.y + 43f, width, 30f), units.Length > 0 ? units : info.Opens, CommanderUiTheme.Label);
        GUI.Label(new Rect(x, rect.y + 43f, width, 30f), new GUIContent(string.Empty, ProgrammeHover(hq, programme)), GUIStyle.none);

        List<CommanderProgramme> path = CommanderEconomyService.GetProgrammePath(hq, programme);
        string needs = ProgrammeNeeds(programme);
        string facts = done ? info.Tier <= 1 ? "YOURS FROM THE START" : "YOU CAN BUY AND BUILD THESE NOW"
            : $"READY IN {CommanderBuildTimes.Format(CommanderEconomyService.GetSecondsUntil(hq, programme))}"
                + (path.Count > 1 ? $"   NEEDS {needs.ToUpperInvariant()}" : string.Empty);
        CommanderUiTheme.ClipLineLabel(new Rect(x, rect.y + 73f, width, 16f), facts, CommanderUiTheme.Caption);

        if (done)
        {
            GUI.Label(button, "RESEARCHED", CommanderUiTheme.Header);
        }
        else if (queued)
        {
            if (CommanderUiTheme.Press(button, new GUIContent("CANCEL", "Takes it off the queue, with those that wait for it. What is done of it stays done."), CommanderUiTheme.Button))
            {
                service.CancelProgramme(programme);
            }
        }
        else
        {
            string label = path.Count > 1 ? $"QUEUE ALL {path.Count}" : CommanderEconomyService.GetProgrammeQueue(hq).Count > 0 ? "QUEUE" : "RESEARCH";
            string tip = path.Count > 1 ? $"In this order: {string.Join(", ", path.Select(static step => CommanderProgrammes.Of(step).Name))}." : "Costs no money, only lab time.";
            if (CommanderUiTheme.Press(button, new GUIContent(label, tip), CommanderUiTheme.PrimaryButton))
            {
                service.StartProgramme(programme);
            }
        }
    }
}
