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
    private const float MostTreeHeight = 780f;
    private const float PageTabsLeft = 124f;
    private const float ProgrammeHeight = 36f;
    private const float ProgrammeRowStep = 40f;
    private const float AreaGap = 14f;
    private const float TierHeadHeight = 28f;
    private const float TreePad = 0f;
    private const float ProgrammeGap = 14f;

    /// <summary>One size for every name in the tree. The longest ones take two lines.</summary>
    private const int ProgrammeTextSize = 14;

    private static readonly string[] TierNumerals = { string.Empty, "I", "II", "III", "IV", "V" };

    private static int[]? areaRows;

    private static GUIStyle? programmeName;

    /// <summary>The page with the tech tree is open, not the one with the upgrades.</summary>
    private bool treePage = true;
    private CommanderProgramme selectedProgramme = CommanderProgramme.BattleTanks;
    private float lastProgrammeClickAt = -1f;

    /// <summary>Rows of each area, without those that only hold programmes of a mod that isn't there.</summary>
    private static int[] AreaRows => areaRows ??= CountAreaRows();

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
            if (CommanderEconomyService.IsProgrammeOffered((CommanderProgramme)i))
            {
                rows[info.Area] = Mathf.Max(rows[info.Area], info.Row + 1);
            }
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
        string text = $"{info.Name}\n{info.Opens}";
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

                Color color = open ? OpenLink : LockedLink;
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
        float x = PageTabsLeft;
        if (CommanderUiTheme.PressTabAt(ref x, 10f, 26f, new GUIContent("Tech tree", "Which units you may buy."), treePage))
        {
            treePage = true;
        }

        if (CommanderUiTheme.PressTabAt(ref x, 10f, 26f, new GUIContent("Upgrades", "Makes what you have better, and holds your abilities."), !treePage))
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
        float x = rect.x;
        GUI.Label(new Rect(x, rect.y, 60f, 20f), "Labs", CommanderUiTheme.Caption);
        GUI.Label(new Rect(x, rect.y + 19f, 60f, 26f), $"{labs}", CommanderUiTheme.Figure);
        x += 58f;
        Rect speed = new(x, rect.y, 80f, 44f);
        GUI.Label(new Rect(x, speed.y, 80f, 20f), "Speed", CommanderUiTheme.Caption);
        GUI.Label(new Rect(x, rect.y + 19f, 80f, 26f), $"x{CommanderEconomyService.GetProgrammeSpeed(hq):0.##}", CommanderUiTheme.Figure);
        GUI.Label(speed, new GUIContent(string.Empty, "Half speed without a lab, x1 with one, x1.25 with two, x1.38 with three, and never more than x1.5."), GUIStyle.none);
        x += 98f;

        const float buttonWidth = 160f;
        Rect button = new(rect.xMax - buttonWidth, rect.y + 6f, buttonWidth, 34f);
        float room = button.x - x - 20f;
        IReadOnlyList<CommanderProgramme> queue = CommanderEconomyService.GetProgrammeQueue(hq);
        if (queue.Count == 0)
        {
            GUI.Label(new Rect(x, rect.y + 6f, room, rect.height - 12f), "Nothing in research. Pick a programme below.", CommanderUiTheme.WarningLabel);
        }
        else
        {
            CommanderProgramme now = queue[0];
            string left = CommanderBuildTimes.Format(CommanderEconomyService.GetSecondsUntil(hq, now));
            string more = queue.Count > 1 ? $", +{queue.Count - 1} queued" : string.Empty;
            GUI.Label(new Rect(x, rect.y, room, 20f), $"{left} left{more}", CommanderUiTheme.Caption);
            CommanderUiTheme.FitLineLabel(new Rect(x, rect.y + 19f, room, 22f), CommanderProgrammes.Of(now).Name, CommanderUiTheme.Label);
            CommanderUiTheme.DrawBar(new Rect(x, rect.yMax - 6f, room, 3f), CommanderEconomyService.GetProgrammeProgress(hq, now), new Color(1f, 1f, 1f, 0.9f));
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
            new GUIContent(pending ? "Placing lab..." : $"Build lab {CommanderEconomyService.FundsLabel(CommanderEconomyService.ResearchLabBuildCost)}", "Arms a research lab blueprint to site in the world."),
            pending ? CommanderUiTheme.SelectedButton : CommanderUiTheme.Button))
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
        Rect content = new(0f, 0f, rect.width - (ProgrammesHeight > rect.height + 1f ? 16f : 0f), Mathf.Max(ProgrammesHeight, rect.height));
        treeScroll = GUI.BeginScrollView(rect, treeScroll, content);
        float pitch = (content.width - (TreePad * 2f) + ProgrammeGap) / CommanderProgrammes.TopTier;
        rightCaption ??= new GUIStyle(CommanderUiTheme.Caption) { alignment = TextAnchor.MiddleRight };
        for (int tier = 1; tier <= CommanderProgrammes.TopTier; tier++)
        {
            float x = TreePad + ((tier - 1) * pitch);
            float minutes = CommanderProgrammes.MinutesOfTier(tier);
            GUI.Label(new Rect(x, TreePad, pitch - ProgrammeGap, 20f), $"Tier {TierNumerals[tier]}", CommanderUiTheme.Caption);
            GUI.Label(new Rect(x, TreePad, pitch - ProgrammeGap, 20f), minutes > 0f ? $"{minutes:0} min" : "Free", rightCaption);
            GUI.Label(new Rect(x, TreePad, pitch - ProgrammeGap, 20f), new GUIContent(string.Empty, minutes > 0f ? $"Each takes one lab {minutes:0} minutes." : "Yours from the start."), GUIStyle.none);
        }

        for (int area = 0; area < AreaRows.Length; area++)
        {
            float top = AreaTop(area);

            // The first tier has one programme at most, and never in an area's top row.
            GUI.Label(new Rect(TreePad, top + 5f, pitch - ProgrammeGap, 26f), CommanderProgrammes.AreaNames[area], CommanderUiTheme.Header);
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
        CommanderUiTheme.DrawPatch(rect, picked ? 0.2f : ready ? 0.08f : 0.03f);
        Color previous = GUI.color;
        Color content = GUI.contentColor;
        if (CommanderSymbols.Programme(CommanderProgrammes.Of(programme).Symbol) is Texture2D symbol)
        {
            GUI.color = done ? CommanderUiTheme.Done : new Color(1f, 1f, 1f, ready ? 0.95f : 0.4f);
            GUI.DrawTexture(new Rect(rect.x + 5f, rect.y + 8f, 20f, 20f), symbol);
            GUI.color = previous;
        }

        GUI.contentColor = CommanderUiTheme.Ink(new Color(1f, 1f, 1f, ready ? 1f : 0.55f));
        programmeName ??= new GUIStyle(CommanderUiTheme.Label) { fontSize = ProgrammeTextSize, alignment = TextAnchor.MiddleLeft, wordWrap = true };
        CommanderUiTheme.FitLabel(new Rect(rect.x + 30f, rect.y, rect.width - 32f - (place > 0 ? 14f : 0f), rect.height), CommanderProgrammes.Of(programme).Name, programmeName);
        GUI.contentColor = content;
        if (place > 0)
        {
            GUI.Label(new Rect(rect.xMax - 20f, rect.y + 8f, 14f, 20f), $"{place}", rightCaption!);
        }

        float progress = CommanderEconomyService.GetProgrammeProgress(hq, programme);
        if (!done && progress > 0f)
        {
            Fill(new Rect(rect.x, rect.yMax - 3f, rect.width * progress, 3f), new Color(1f, 1f, 1f, 0.9f));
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
        CommanderProgramme programme = selectedProgramme;
        CommanderProgrammes.Info info = CommanderProgrammes.Of(programme);
        bool done = CommanderEconomyService.HasProgramme(hq, programme);
        bool queued = CommanderEconomyService.GetProgrammeQueue(hq).Contains(programme);

        const float buttonWidth = 160f;
        Rect button = new(rect.xMax - buttonWidth, rect.y + ((rect.height - 40f) * 0.5f), buttonWidth, 40f);
        float x = rect.x;
        float width = button.x - x - 16f;
        GUI.Label(new Rect(x, rect.y + 4f, width, 20f), $"{CommanderProgrammes.AreaNames[info.Area]}, tier {TierNumerals[info.Tier]}", CommanderUiTheme.Caption);
        CommanderUiTheme.FitLineLabel(new Rect(x, rect.y + 23f, width, 28f), info.Name, CommanderUiTheme.Figure);
        string units = CommanderResearchUnlocks.Describe(programme);
        CommanderUiTheme.FitLabel(new Rect(x, rect.y + 50f, width, 32f), units.Length > 0 ? units : info.Opens, CommanderUiTheme.Label);
        GUI.Label(new Rect(x, rect.y + 50f, width, 32f), new GUIContent(string.Empty, ProgrammeHover(hq, programme)), GUIStyle.none);

        List<CommanderProgramme> path = CommanderEconomyService.GetProgrammePath(hq, programme);
        string needs = ProgrammeNeeds(programme);
        string facts = done ? info.Tier <= 1 ? "Yours from the start" : "You can buy and build these now"
            : $"Ready in {CommanderBuildTimes.Format(CommanderEconomyService.GetSecondsUntil(hq, programme))}"
                + (path.Count > 1 ? $", needs {needs}" : string.Empty);
        CommanderUiTheme.ClipLineLabel(new Rect(x, rect.y + 82f, width, 20f), facts, CommanderUiTheme.Caption);

        if (done)
        {
            GUI.Label(button, "Researched", CommanderUiTheme.Header);
        }
        else if (queued)
        {
            if (CommanderUiTheme.Press(button, new GUIContent("Cancel", "Takes it off the queue, with those that wait for it. What is done of it stays done."), CommanderUiTheme.Button))
            {
                service.CancelProgramme(programme);
            }
        }
        else
        {
            string label = path.Count > 1 ? $"Queue all {path.Count}" : CommanderEconomyService.GetProgrammeQueue(hq).Count > 0 ? "Queue" : "Research";
            string tip = path.Count > 1 ? $"In this order: {string.Join(", ", path.Select(static step => CommanderProgrammes.Of(step).Name))}." : "Costs no money, only lab time.";
            if (CommanderUiTheme.Press(button, new GUIContent(label, tip), CommanderUiTheme.PrimaryButton))
            {
                service.StartProgramme(programme);
            }
        }
    }
}
