using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// The RESEARCH window. Its first page is the tech tree, which opens units (CommanderResearchUiTree.cs). This file is
/// the frame and the second page, the upgrades: a strip on top for the points and the labs, a tab per branch, the picked branch as a tree of icons (hover one for all of it) beside the research
/// queue, and the picked tech at the bottom with its RESEARCH button. Clicking a tech picks it; the
/// button under it queues it, so a stray click never queues anything. The last tab lists the
/// abilities, each with its USE button.
/// </summary>
internal sealed partial class CommanderResearchUi
{
    private const int WindowId = 0x434F5245;
    private const float PanelWidth = 680f;
    private const float Margin = 12f;
    private const float StripHeight = 48f;
    private const float DetailHeight = 92f;
    private const float TabHeight = 26f;
    private const float NodeWidth = 172f;
    private const float NodeHeight = 44f;
    private const float NodeColumnGap = 28f;
    private const float NodeRowGap = 8f;
    private const float GridStep = 32f;
    private const float ColumnGap = 8f;
    private const float QueueCardWidth = 213f;
    private const float QueueCardHeight = 52f;
    private const float AbilityRowHeight = 58f;
    private const float MinTreeHeight = 220f;

    private static readonly string[] TierNames = { "STARTER", "TIER I", "TIER II", "TIER III", "TIER IV", "CAPSTONE" };

    /// <summary>The tab after the branches: the abilities.</summary>
    private static readonly int AbilitiesTab = CommanderEconomyService.ResearchBranchNames.Length;

    private static readonly Vector2 MinSize = new(600f, 380f);

    private static readonly Color LockedLink = new(1f, 1f, 1f, 0.14f);

    /// <summary>Gold, for the stripe and tag that mark a doctrine card.</summary>
    private static readonly Color DoctrineGold = new(1f, 0.78f, 0.25f, 1f);

    private static GUIStyle? rightCaption;

    private readonly CommanderEconomyService service;
    private bool helpVisible;
    private bool positionInitialized;
    private Rect windowRect;
    private CommanderTech selected;
    private float lastNodeClickAt = -1f;
    private int branch;
    private Vector2 treeScroll;
    private float treeZoom = 1f;
    private Vector2 queueScroll;

    /// <summary>How tall the window has to be to show the whole branch.</summary>
    private float wantedHeight = 560f;

    internal CommanderResearchUi(CommanderEconomyService service)
    {
        this.service = service;
    }

    private enum NodeState
    {
        Done,
        Active,
        Queued,
        Open,
        Locked,

        /// <summary>Comes with a programme of the tech tree.</summary>
        InTree,

        /// <summary>Another doctrine holds what it stands on, or no doctrine slot is left.</summary>
        Barred,
    }

    internal bool Visible { get; private set; }

    internal Rect Area => CommanderWindowScale.Visual(WindowId, windowRect);

    private Vector2 DefaultSize => treePage
        ? CommanderPanelLayout.SideSize(PanelWidth, wantedHeight, MostTreeHeight)
        : CommanderPanelLayout.SideSize(PanelWidth, wantedHeight);

    internal void Toggle()
    {
        if (Visible)
        {
            Hide();
            return;
        }

        Visible = true;
        helpVisible = false;
        selected = DefaultSelection(CommanderGameAccess.GetLocalHq());
        branch = CommanderEconomyService.GetTechBranch(selected);
        treePage = true;
        selectedProgramme = DefaultProgramme(CommanderGameAccess.GetLocalHq());
        EnsurePosition();
    }

    internal void Hide()
    {
        Visible = false;
        helpVisible = false;
    }

    internal void Draw()
    {
        if (!Visible)
        {
            return;
        }

        if (!CommanderEconomyService.ResearchEnabled)
        {
            Hide();
            return;
        }

        EnsurePosition();
        windowRect.size = CommanderWindowScale.Size(WindowId, DefaultSize, MinSize);
        windowRect = CommanderWindowScale.Clamp(WindowId, windowRect);
        windowRect = CommanderWindowScale.Window(WindowId, windowRect, DrawWindow, "RESEARCH");
    }

    internal bool ContainsScreenPoint(Vector2 screenPoint)
    {
        return Visible && CommanderWindowScale.Visual(WindowId, windowRect).Contains(CommanderUiScale.ScreenToGui(screenPoint));
    }

    internal void ResetPosition()
    {
        positionInitialized = false;
        EnsurePosition();
    }

    /// <summary>The first queued tech, else the first that could take points now, else the first not done.</summary>
    private static CommanderTech DefaultSelection(FactionHQ? hq)
    {
        List<CommanderTech> queue = CommanderEconomyService.GetResearchQueue(hq);
        if (queue.Count > 0)
        {
            return queue[0];
        }

        int firstOpen = -1;
        for (int i = 0; i < CommanderEconomyService.TechCount; i++)
        {
            CommanderTech tech = (CommanderTech)i;
            if (!CommanderEconomyService.HasTech(hq, tech))
            {
                if (CommanderEconomyService.IsTechUnlocked(hq, tech) && CommanderEconomyService.GetMissingGrant(hq, tech) == null)
                {
                    return tech;
                }

                firstOpen = firstOpen < 0 ? i : firstOpen;
            }
        }

        return (CommanderTech)Mathf.Max(0, firstOpen);
    }

    private static NodeState StateOf(FactionHQ? hq, CommanderTech tech, out float progress)
    {
        progress = 0f;
        if (CommanderEconomyService.IsTechMaxed(hq, tech))
        {
            return NodeState.Done;
        }

        if (CommanderEconomyService.GetMissingGrant(hq, tech) != null)
        {
            return NodeState.InTree;
        }

        bool unlocked = CommanderEconomyService.IsTechUnlocked(hq, tech);
        if (CommanderEconomyService.TryGetResearchProject(hq, tech, out progress, out _, out _))
        {
            return unlocked ? NodeState.Active : NodeState.Queued;
        }

        return CommanderEconomyService.GetDoctrineBlock(hq, tech).Length > 0 ? NodeState.Barred
            : unlocked ? NodeState.Open
            : NodeState.Locked;
    }

    /// <summary>STARTER, TIER I to IV, CAPSTONE, or what kind of tech it is.</summary>
    private static string TierLabel(CommanderTech tech)
    {
        return CommanderEconomyService.GetTechKind(tech) switch
        {
            TechKind.Doctrine => "DOCTRINE",
            TechKind.Ability => "ABILITY",
            _ => TierNames[CommanderEconomyService.GetTechTier(tech)],
        };
    }

    /// <summary>A starter while the founding pick is open: taken at once, free.</summary>
    private static bool IsFree(FactionHQ? hq, CommanderTech tech)
    {
        return CommanderEconomyService.GetTechKind(tech) == TechKind.Starter
            && CommanderEconomyService.IsFoundingPickOpen(hq)
            && !CommanderEconomyService.HasTech(hq, tech);
    }

    /// <summary>"Needs X and Y; 4 ARMY levels (2 now)", what it waits on, or empty for a root.</summary>
    private static string NeedsText(FactionHQ? hq, CommanderTech tech)
    {
        List<string> needs = new();
        foreach (int need in new[] { CommanderEconomyService.GetTechParent(tech), CommanderEconomyService.GetTechAlso(tech) })
        {
            if (need >= 0)
            {
                needs.Add(CommanderEconomyService.GetTechName((CommanderTech)need));
            }
        }

        string text = needs.Count > 0 ? $"Needs {string.Join(" and ", needs)}" : string.Empty;
        int depth = CommanderEconomyService.GetDepthRequired(tech);
        if (depth > 0)
        {
            int b = CommanderEconomyService.GetTechBranch(tech);
            text += $"{(text.Length > 0 ? "; " : "Needs ")}{depth} {CommanderEconomyService.ResearchBranchNames[b]} levels ({CommanderEconomyService.GetBranchLevels(hq, b)} now)";
        }

        return text;
    }

    /// <summary>"1:20 LEFT" at the rate it took last, or why it is not moving.</summary>
    private static string TimeLeftLabel(FactionHQ? hq, CommanderTech tech, float progress, float rate)
    {
        if (!CommanderEconomyService.IsTechUnlocked(hq, tech))
        {
            int parent = CommanderEconomyService.GetTechParent(tech);
            int also = CommanderEconomyService.GetTechAlso(tech);
            foreach (int need in new[] { parent, also })
            {
                if (need >= 0 && !CommanderEconomyService.HasTech(hq, (CommanderTech)need))
                {
                    return $"WAITS ON {CommanderEconomyService.GetTechName((CommanderTech)need).ToUpperInvariant()}";
                }
            }

            int b = CommanderEconomyService.GetTechBranch(tech);
            return $"NEEDS {CommanderEconomyService.GetDepthRequired(tech)} {CommanderEconomyService.ResearchBranchNames[b]} LEVELS ({CommanderEconomyService.GetBranchLevels(hq, b)} NOW)";
        }

        return rate > 0.01f
            ? $"{CommanderBuildTimes.Format((1f - progress) * CommanderEconomyService.GetTechCost(hq, tech) / rate)} LEFT"
            : "NO POINTS";
    }

    private static void DrawSymbol(Rect rect, CommanderTech tech)
    {
        Texture2D? symbol = CommanderSymbols.Research(tech);
        if (symbol != null)
        {
            GUI.DrawTexture(rect, symbol);
        }
    }

    private static void Outline(Rect rect, Color color, float thickness)
    {
        Color previous = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width, thickness), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(rect.x, rect.yMax - thickness, rect.width, thickness), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(rect.x, rect.y, thickness, rect.height), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(rect.xMax - thickness, rect.y, thickness, rect.height), Texture2D.whiteTexture);
        GUI.color = previous;
    }

    private static void Fill(Rect rect, Color color)
    {
        Color previous = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = previous;
    }

    /// <summary>The first tech of the branch not yet done, else its first.</summary>
    private static CommanderTech FirstOpenInBranch(FactionHQ? hq, int b)
    {
        int first = -1;
        for (int i = 0; i < CommanderEconomyService.TechCount; i++)
        {
            CommanderTech tech = (CommanderTech)i;
            if (CommanderEconomyService.GetTechBranch(tech) != b || !CommanderEconomyService.IsTechOffered(tech))
            {
                continue;
            }

            if (!CommanderEconomyService.HasTech(hq, tech))
            {
                return tech;
            }

            first = first < 0 ? i : first;
        }

        return (CommanderTech)Mathf.Max(0, first);
    }

    /// <summary>"ARMY Grand Battery, AIR DEFENCE Point Defence", or how to get one.</summary>
    private static string DoctrineSummary(FactionHQ? hq)
    {
        List<string> chosen = new();
        for (int b = 0; b < CommanderEconomyService.ResearchBranchNames.Length; b++)
        {
            if (CommanderEconomyService.GetBranchDoctrine(hq, b) is CommanderTech doctrine)
            {
                chosen.Add($"{CommanderEconomyService.ResearchBranchNames[b]} {CommanderEconomyService.GetTechName(doctrine)}");
            }
        }

        return chosen.Count > 0
            ? string.Join(",  ", chosen)
            : "None chosen yet.";
    }

    /// <summary>Everything about the tech, for the hover card.</summary>
    private static string HoverText(FactionHQ? hq, CommanderTech tech, NodeState state)
    {
        string text = $"{CommanderEconomyService.GetTechName(tech).ToUpperInvariant()}{CommanderEconomyService.LevelSuffix(tech, CommanderEconomyService.GetTechLevel(hq, tech))}\n"
            + $"{CommanderEconomyService.ResearchBranchNames[CommanderEconomyService.GetTechBranch(tech)]}   {TierLabel(tech)}\n\n"
            + $"{CommanderEconomyService.GetTechEffect(tech)}\n\n"
            + (IsFree(hq, tech) ? "Free: your founding pick" : $"Cost {CommanderEconomyService.PointsLabel(CommanderEconomyService.GetTechCost(hq, tech))}");
        string needs = NeedsText(hq, tech);
        if (needs.Length > 0)
        {
            text += $"\n{needs}";
        }

        if (CommanderEconomyService.GetTechKind(tech) == TechKind.Doctrine)
        {
            text += "\nA doctrine: one per branch, in two branches.";
        }

        string status = state switch
        {
            NodeState.Done => "Researched.",
            NodeState.Active => "Researching now.",
            NodeState.Queued => "Queued: starts once what it needs is done.",
            NodeState.Open => IsFree(hq, tech) ? "Ready: click, then TAKE FREE." : "Ready: click, then RESEARCH.",
            NodeState.InTree => CommanderEconomyService.GetResearchBlock(hq, tech),
            NodeState.Barred => $"Barred: {CommanderEconomyService.GetDoctrineBlock(hq, tech)}",
            _ => "Locked: RESEARCH queues it after what it needs.",
        };
        return $"{text}\n\n{status}";
    }

    private void DrawWindow(int windowId)
    {
        DrawPageTabs();
        float y = 34f;
        if (CommanderUiTheme.DrawHelpButton(windowRect.width, ref helpVisible))
        {
            string help = treePage
                ? "Every unit belongs to a programme. Once you have researched it you can buy its units and build the factories "
                    + "that make them. The first tier is yours from the start. Research costs no money, only time, and works on one programme at "
                    + "a time. Labs make it faster: x1 with one, x1.5 with two, never more than x2, and half speed without any. A "
                    + "programme the enemy already has takes you 30% less time. Queue as many as you like: a locked one brings what it needs with it. "
                    + "The enemy commander follows the same rules, and you are warned when it begins a programme of the last tier. "
                    + "An aircraft you fly yourself needs no research."
                : "Every research lab you hold makes research points (RP) into your pool. The pool pours into your queued "
                    + "techs a little at a time, 2 RP a second however many labs you hold (Research Efficiency raises it), so banked points speed research up but never finish "
                    + "a tech at once. Queue as many techs as you like: they share the points by priority (HIGH takes twice NORMAL, "
                    + "NORMAL twice LOW). A locked tech can be queued too: what it needs is queued with it, and it starts once that is "
                    + "done. Techs that add a percentage go to three levels (1/3, 2/3, 3/3); level 1 is enough to open what needs them. "
                    + "CANCEL puts its points back in the pool. Techs marked TREE come with a programme of the tech tree. "
                    + "STARTERS are cheap roots, and your first one is free and instant. No upgrade can be researched without a lab. "
                    + $"Deep in each branch is a choice of DOCTRINES (stars): you follow one per branch, in two branches, "
                    + $"and the others are barred. A doctrine line needs {CommanderEconomyService.DoctrineDepth} levels in its branch, a "
                    + $"CAPSTONE (crown) {CommanderEconomyService.CapstoneDepth}; some capstones need a doctrine of another branch too, and some "
                    + "unlock an ABILITY (bolt) you fire from the ABILITIES tab.";
            y = 34f + CommanderUiTheme.DrawHelpOverlay(new Rect(Margin, 34f, windowRect.width - (Margin * 2f), 150f), help) + 10f;
        }

        if (CommanderUiTheme.Press(new Rect(windowRect.width - 34f, 3f, 26f, 22f), "X", CommanderUiTheme.ChromeButton))
        {
            Hide();
            return;
        }

        FactionHQ? hq = CommanderGameAccess.GetLocalHq();
        float funds = hq != null ? hq.factionFunds : 0f;
        int labs = CommanderEconomyService.CountResearchLabs(hq);

        float width = windowRect.width - (Margin * 2f);
        if (treePage)
        {
            DrawProgrammePage(y, width, hq, funds, labs);
        }
        else
        {
            DrawUpgradePage(y, width, hq, funds, labs);
        }

        CommanderUiTheme.DrawTooltip(new Rect(0f, 0f, windowRect.width, windowRect.height));
        GUI.DragWindow(new Rect(0f, 0f, windowRect.width - 120f, 28f));
    }

    private void DrawUpgradePage(float y, float width, FactionHQ? hq, float funds, int labs)
    {
        DrawStrip(new Rect(Margin, y, width, StripHeight), hq, funds, labs);
        y += StripHeight + 8f;
        DrawTabs(new Rect(Margin, y, width, TabHeight), hq);
        y += TabHeight + 8f;

        float detailY = windowRect.height - DetailHeight - Margin;
        List<CommanderTech> queue = CommanderEconomyService.GetResearchQueue(hq);
        float queueRoom = queue.Count == 0 ? 0f : QueueCardHeight + ((queue.Count * (QueueCardWidth + ColumnGap)) - ColumnGap > width ? 16f : 0f) + 8f;
        Rect treeRect = new(Margin, y, width, detailY - y - 8f - queueRoom);
        if (branch == AbilitiesTab)
        {
            DrawAbilities(treeRect, hq);
        }
        else
        {
            DrawTree(treeRect, hq);
        }

        if (queue.Count > 0)
        {
            DrawQueue(new Rect(Margin, treeRect.yMax + 8f, width, queueRoom - 8f), hq, queue);
        }

        DrawDetail(new Rect(Margin, detailY, width, DetailHeight), hq);
    }

    /// <summary>The points banked, what the labs make and the flow, or how to get a lab when there is none.</summary>
    private void DrawStrip(Rect rect, FactionHQ? hq, float funds, int labs)
    {
        GUI.Box(rect, string.Empty, CommanderUiTheme.Inset);
        CommanderEconomyService.GetResearchRates(hq, out float made, out float flow);
        float x = rect.x + 12f;
        GUI.Label(new Rect(x, rect.y + 4f, 120f, 18f), "POINTS", CommanderUiTheme.Caption);
        GUI.Label(new Rect(x, rect.y + 20f, 120f, 24f), CommanderEconomyService.PointsLabel(CommanderEconomyService.GetResearchPoints(hq)), CommanderUiTheme.Figure);
        x += 116f;
        GUI.Label(new Rect(x, rect.y + 4f, 120f, 18f), "LABS", CommanderUiTheme.Caption);
        GUI.Label(new Rect(x, rect.y + 20f, 140f, 24f), labs > 0 ? $"{labs}  +{made:0.#}/s" : "NONE", labs > 0 ? CommanderUiTheme.Figure : CommanderUiTheme.WarningLabel);
        x += 104f;
        GUI.Label(new Rect(x, rect.y + 4f, 120f, 18f), "FLOW", CommanderUiTheme.Caption);
        GUI.Label(new Rect(x, rect.y + 20f, 120f, 24f), $"{flow:0.#}/s", CommanderUiTheme.Figure);
        x += 76f;
        Fill(new Rect(x, rect.y + 10f, 1f, rect.height - 20f), LockedLink);
        x += 14f;

        const float buttonWidth = 160f;
        Rect button = new(rect.xMax - buttonWidth - 12f, rect.y + 9f, buttonWidth, 30f);
        float textWidth = button.x - x - 14f;
        if (labs > 0)
        {
            GUI.Label(new Rect(x, rect.y + 4f, 160f, 18f), $"DOCTRINES {CommanderEconomyService.CountDoctrines(hq)}/{CommanderEconomyService.DoctrineSlots}", CommanderUiTheme.Caption);
            string doctrines = DoctrineSummary(hq);
            Rect line = new(x, rect.y + 20f, button.xMax - x, 24f);
            CommanderUiTheme.ClipLineLabel(line, doctrines, CommanderUiTheme.MutedLabel);
            GUI.Label(line, new GUIContent(string.Empty, $"{doctrines} Each branch offers a choice of doctrines (stars) once it holds {CommanderEconomyService.DoctrineDepth} levels."));
            return;
        }

        const string noLab = "Upgrades need a lab.";
        GUI.Label(new Rect(x, rect.y + 6f, textWidth, rect.height - 12f), noLab, CommanderUiTheme.WarningLabel);
        DrawLabButton(button, funds);
    }

    /// <summary>The queue, a row of cards under the tree: each tech with its bar, its priority button and a cancel.</summary>
    private void DrawQueue(Rect rect, FactionHQ? hq, List<CommanderTech> queue)
    {
        Rect content = new(0f, 0f, (queue.Count * (QueueCardWidth + ColumnGap)) - ColumnGap, QueueCardHeight);
        queueScroll = GUI.BeginScrollView(rect, queueScroll, content);
        for (int i = 0; i < queue.Count; i++)
        {
            CommanderTech tech = queue[i];
            CommanderEconomyService.TryGetResearchProject(hq, tech, out float progress, out float rate, out int priority);
            Rect row = new(i * (QueueCardWidth + ColumnGap), 0f, QueueCardWidth, QueueCardHeight);
            GUI.Box(row, string.Empty, CommanderUiTheme.Inset);
            if (selected == tech)
            {
                Outline(row, CommanderUiTheme.Accent, 1f);
            }

            const float priorityWidth = 66f;
            const float cancelWidth = 24f;
            float textWidth = row.width - cancelWidth - 12f;
            if (CommanderUiTheme.Press(new Rect(row.x, row.y, textWidth, 24f), new GUIContent(string.Empty, $"{progress * 100f:0}%   {TimeLeftLabel(hq, tech, progress, rate)}. Click to show it in the tree."), GUIStyle.none))
            {
                selected = tech;
                branch = CommanderEconomyService.GetTechBranch(tech);
            }

            CommanderUiTheme.FitLineLabel(new Rect(row.x + 4f, row.y + 2f, textWidth, 20f), CommanderEconomyService.GetTechName(tech), CommanderUiTheme.Label);
            CommanderUiTheme.ClipLineLabel(new Rect(row.x + 4f, row.y + 25f, row.width - priorityWidth - 12f, 18f), $"{progress * 100f:0}%   {TimeLeftLabel(hq, tech, progress, rate)}", CommanderUiTheme.Caption);
            CommanderUiTheme.DrawBar(new Rect(row.x + 4f, row.yMax - 6f, row.width - 8f, 4f), progress, CommanderEconomyService.IsTechUnlocked(hq, tech) ? CommanderUiTheme.Accent : CommanderUiTheme.StatusColor(0.4f));
            if (CommanderUiTheme.FitWordButton(new Rect(row.xMax - priorityWidth - 4f, row.y + 25f, priorityWidth, 19f), new GUIContent(CommanderEconomyService.PriorityNames[priority], "Priority: its share of the flow. Click to change."), priority == 2 ? CommanderUiTheme.SelectedButton : CommanderUiTheme.Button))
            {
                service.CycleResearchPriority(tech);
            }

            if (CommanderUiTheme.Press(new Rect(row.xMax - cancelWidth - 4f, row.y + 2f, cancelWidth, 21f), new GUIContent("X", "Cancel: its points, and those of anything queued that needs it, go back to the pool."), CommanderUiTheme.Button))
            {
                service.CancelResearch(tech);
            }
        }

        GUI.EndScrollView();
    }

    /// <summary>One button per branch, hover it for how many of its levels are done, and the ABILITIES tab.</summary>
    private void DrawTabs(Rect rect, FactionHQ? hq)
    {
        int branches = CommanderEconomyService.ResearchBranchNames.Length;
        const float gap = 4f;
        float tabWidth = (rect.width - (gap * branches)) / (branches + 1);
        Rect abilitiesTab = new(rect.x + (branches * (tabWidth + gap)), rect.y, tabWidth, rect.height);
        if (CommanderUiTheme.PressTab(abilitiesTab, new GUIContent("ABILITIES", "Powers your capstones unlock: fire them from here."), branch == AbilitiesTab))
        {
            branch = AbilitiesTab;
            treeScroll = Vector2.zero;
        }

        for (int b = 0; b < branches; b++)
        {
            int done = 0;
            int total = 0;
            for (int i = 0; i < CommanderEconomyService.TechCount; i++)
            {
                if (CommanderEconomyService.GetTechBranch((CommanderTech)i) == b && CommanderEconomyService.IsTechOffered((CommanderTech)i))
                {
                    total += CommanderEconomyService.GetTechMaxLevel((CommanderTech)i);
                    done += CommanderEconomyService.GetTechLevel(hq, (CommanderTech)i);
                }
            }

            Rect tab = new(rect.x + (b * (tabWidth + gap)), rect.y, tabWidth, rect.height);
            string doctrine = CommanderEconomyService.GetBranchDoctrine(hq, b) is CommanderTech chosen ? $", doctrine {CommanderEconomyService.GetTechName(chosen)}" : string.Empty;
            if (CommanderUiTheme.PressTab(tab, new GUIContent(CommanderEconomyService.ResearchBranchNames[b], $"{done}/{total} levels{doctrine}."), b == branch) && b != branch)
            {
                branch = b;
                treeScroll = Vector2.zero;
                selected = FirstOpenInBranch(hq, b);
            }
        }
    }

    /// <summary>
    /// The picked branch as a tree: roots on the left, each tech right of the one it needs. It is
    /// laid out from <see cref="CommanderEconomyService.GetTechParent"/>, so a new tech slots in by
    /// itself. A parent sits on its first child's row, with a trunk down to the rest, and the view
    /// scrolls once the tree outgrows the window.
    /// </summary>
    private void DrawTree(Rect rect, FactionHQ? hq)
    {
        const float pad = 12f;
        int count = CommanderEconomyService.TechCount;
        Vector2Int[] slots = new Vector2Int[count];
        for (int i = 0; i < count; i++)
        {
            slots[i] = new Vector2Int(-1, -1);
        }

        int rows = 0;
        int columns = 0;
        for (int i = 0; i < count; i++)
        {
            CommanderTech tech = (CommanderTech)i;
            if (CommanderEconomyService.GetTechBranch(tech) == branch && CommanderEconomyService.IsTechOffered(tech) && CommanderEconomyService.GetTechParent(tech) < 0)
            {
                Place(i, 0);
            }
        }

        // Ctrl+wheel zooms about the cursor; the -/+ buttons about the corner.
        Event e = Event.current;
        if (e.type == EventType.ScrollWheel && e.control && rect.Contains(e.mousePosition))
        {
            SetZoom(treeZoom * (e.delta.y < 0f ? 1.15f : 1f / 1.15f), e.mousePosition - rect.position);
            e.Use();
        }

        // Content in unscaled units, filling the view at any zoom; the scroll view sees it scaled.
        Rect content = new(
            0f,
            0f,
            Mathf.Max((rect.width - 16f) / treeZoom, (pad * 2f) + (columns * (NodeWidth + NodeColumnGap)) - NodeColumnGap),
            Mathf.Max((rect.height - 16f) / treeZoom, (pad * 2f) + (rows * (NodeHeight + NodeRowGap)) - NodeRowGap));

        // At the size it has when it isn't zoomed, so that zooming never moves the window's edge.
        wantedHeight = windowRect.height - rect.height + Mathf.Max(MinTreeHeight, (pad * 2f) + (rows * (NodeHeight + NodeRowGap)) - NodeRowGap + 16f);
        GUI.Box(rect, string.Empty, CommanderUiTheme.Inset);
        treeScroll = GUI.BeginScrollView(rect, treeScroll, new Rect(0f, 0f, content.width * treeZoom, content.height * treeZoom));

        // The zoom scales every rect and font by hand, not through GUI.matrix: Unity clips before the
        // matrix, so a scaled tree was cut off at the view's edges whichever way it was zoomed.
        float z = treeZoom;
        Color grid = new(1f, 1f, 1f, 0.04f);
        for (float gx = GridStep; gx < content.width; gx += GridStep)
        {
            Fill(Zoomed(new Rect(gx, 0f, 1f / z, content.height)), grid);
        }

        for (float gy = GridStep; gy < content.height; gy += GridStep)
        {
            Fill(Zoomed(new Rect(0f, gy, content.width, 1f / z)), grid);
        }

        // Links under the nodes: out of the parent, down a trunk, across into each child.
        for (int i = 0; i < count; i++)
        {
            if (slots[i].x < 0)
            {
                continue;
            }

            Rect from = NodeRect(slots[i]);
            float trunkX = from.xMax + (NodeColumnGap * 0.5f);
            Color link = CommanderEconomyService.HasTech(hq, (CommanderTech)i) ? CommanderUiTheme.Accent : LockedLink;
            float lowest = float.NaN;
            for (int j = 0; j < count; j++)
            {
                if (slots[j].x < 0 || CommanderEconomyService.GetTechParent((CommanderTech)j) != i)
                {
                    continue;
                }

                Rect to = NodeRect(slots[j]);
                Fill(Zoomed(new Rect(trunkX, to.center.y - 1f, to.x - trunkX, 2f)), link);
                lowest = float.IsNaN(lowest) ? to.center.y : Mathf.Max(lowest, to.center.y);
            }

            if (!float.IsNaN(lowest))
            {
                Fill(Zoomed(new Rect(from.xMax, from.center.y - 1f, trunkX - from.xMax, 2f)), link);
                Fill(Zoomed(new Rect(trunkX - 1f, from.center.y - 1f, 2f, lowest - from.center.y + 2f)), link);
            }
        }

        int labelSize = CommanderUiTheme.Label.fontSize;
        int captionSize = CommanderUiTheme.Caption.fontSize;
        rightCaption ??= new GUIStyle(CommanderUiTheme.Caption) { alignment = TextAnchor.MiddleRight };
        CommanderUiTheme.Label.fontSize = Mathf.Max(1, Mathf.RoundToInt(labelSize * z));
        CommanderUiTheme.Caption.fontSize = rightCaption.fontSize = Mathf.Max(1, Mathf.RoundToInt(captionSize * z));
        for (int i = 0; i < count; i++)
        {
            if (slots[i].x >= 0)
            {
                DrawNode(Zoomed(NodeRect(slots[i])), z, (CommanderTech)i, hq);
            }
        }

        CommanderUiTheme.Label.fontSize = labelSize;
        CommanderUiTheme.Caption.fontSize = rightCaption.fontSize = captionSize;
        GUI.EndScrollView();

        Rect zoomOut = new(rect.x + 8f, rect.yMax - 30f, 26f, 22f);
        if (CommanderUiTheme.Press(zoomOut, new GUIContent("-", "Zoom out (Ctrl+wheel)."), CommanderUiTheme.Button))
        {
            SetZoom(treeZoom / 1.25f, Vector2.zero);
        }

        if (CommanderUiTheme.Press(new Rect(zoomOut.xMax + 2f, zoomOut.y, 26f, 22f), new GUIContent("+", "Zoom in (Ctrl+wheel)."), CommanderUiTheme.Button))
        {
            SetZoom(treeZoom * 1.25f, Vector2.zero);
        }

        // Children first, so a parent takes its first child's row; a leaf takes the next free row.
        void Place(int tech, int column)
        {
            columns = Mathf.Max(columns, column + 1);
            int row = -1;
            for (int j = 0; j < count; j++)
            {
                if (slots[j].x < 0 && CommanderEconomyService.GetTechParent((CommanderTech)j) == tech)
                {
                    Place(j, column + 1);
                    row = row < 0 ? slots[j].y : row;
                }
            }

            slots[tech] = new Vector2Int(column, row >= 0 ? row : rows++);
        }

        static Rect NodeRect(Vector2Int slot)
        {
            return new Rect(pad + (slot.x * (NodeWidth + NodeColumnGap)), pad + (slot.y * (NodeHeight + NodeRowGap)), NodeWidth, NodeHeight);
        }

        Rect Zoomed(Rect r)
        {
            return new Rect(r.x * z, r.y * z, r.width * z, r.height * z);
        }
    }

    /// <summary>Sets the tree's zoom, keeping the content under <paramref name="anchor"/> (view-local) in place.</summary>
    private void SetZoom(float zoom, Vector2 anchor)
    {
        zoom = Mathf.Clamp(zoom, 0.3f, 1.5f);
        treeScroll = ((treeScroll + anchor) * (zoom / treeZoom)) - anchor;
        treeZoom = zoom;
    }

    /// <summary>A small box: icon, name, and its price or state; hover it for the rest.</summary>
    private void DrawNode(Rect rect, float s, CommanderTech tech, FactionHQ? hq)
    {
        NodeState state = StateOf(hq, tech, out float progress);
        bool isSelected = selected == tech;
        bool hovered = GUI.enabled && rect.Contains(Event.current.mousePosition);
        GUI.Box(rect, string.Empty, isSelected ? CommanderUiTheme.SelectedButton : CommanderUiTheme.Inset);

        Color accent = CommanderUiTheme.Accent;
        int level = CommanderEconomyService.GetTechLevel(hq, tech);
        if (state == NodeState.Done || level > 0)
        {
            Fill(rect, new Color(accent.r, accent.g, accent.b, 0.12f));
            Outline(rect, accent, 1f);
        }
        else if (state is NodeState.Active or NodeState.Queued)
        {
            Outline(rect, state == NodeState.Active ? accent : new Color(accent.r, accent.g, accent.b, 0.5f), 1f);
        }
        else if (hovered && !isSelected)
        {
            Outline(rect, new Color(1f, 1f, 1f, 0.35f), 1f);
        }

        Color previous = GUI.color;
        GUI.color = state switch
        {
            NodeState.Done or NodeState.Active => accent,
            NodeState.Locked or NodeState.InTree or NodeState.Barred => new Color(1f, 1f, 1f, 0.3f),
            _ => new Color(1f, 1f, 1f, 0.85f),
        };
        DrawSymbol(new Rect(rect.x + (6f * s), rect.y + (6f * s), 32f * s, 32f * s), tech);
        GUI.color = previous;

        // Under the words, which stay readable.
        if (state is NodeState.Locked or NodeState.InTree or NodeState.Barred)
        {
            Fill(rect, new Color(0f, 0f, 0f, state == NodeState.Barred ? 0.6f : 0.35f));
        }

        float x = rect.x + (44f * s);
        float inner = rect.xMax - x - (6f * s);
        CommanderUiTheme.FitLabel(new Rect(x, rect.y + (2f * s), inner, rect.height - (17f * s)), CommanderEconomyService.GetTechName(tech), CommanderUiTheme.Label);
        string tag = state switch
        {
            NodeState.Done => "DONE",
            NodeState.Active => $"{progress * 100f:0}%",
            NodeState.Queued => "QUEUED",
            NodeState.Locked => "LOCKED",
            NodeState.InTree => "TREE",
            NodeState.Barred => "BARRED",
            _ when IsFree(hq, tech) => "FREE",
            _ => CommanderEconomyService.PointsLabel(CommanderEconomyService.GetTechCost(hq, tech)),
        };
        tag += CommanderEconomyService.LevelSuffix(tech, level).Replace(" ", "   ");
        Color previousContent = GUI.contentColor;
        if (state is NodeState.Done or NodeState.Active)
        {
            GUI.contentColor = CommanderUiTheme.Ink(accent);
        }

        GUI.Label(new Rect(x, rect.yMax - (17f * s), inner, 15f * s), tag, CommanderUiTheme.Caption);
        GUI.contentColor = previousContent;
        if (state == NodeState.Active)
        {
            CommanderUiTheme.DrawBar(new Rect(rect.x + 1f, rect.yMax - (4f * s), (rect.width - 2f) * progress, 3f * s), 1f, accent);
        }

        if (CommanderEconomyService.GetTechKind(tech) == TechKind.Doctrine)
        {
            bool dim = state is NodeState.Locked or NodeState.InTree or NodeState.Barred;
            Color gold = dim ? new Color(DoctrineGold.r, DoctrineGold.g, DoctrineGold.b, 0.55f) : DoctrineGold;
            Fill(new Rect(rect.x, rect.y, 3f * s, rect.height), gold);
            GUI.contentColor = CommanderUiTheme.Ink(gold);
            GUI.Label(new Rect(rect.xMax - (76f * s), rect.yMax - (17f * s), 70f * s, 15f * s), "DOCTRINE", rightCaption!);
            GUI.contentColor = previousContent;
        }

        // Double-click researches or queues it; shift-click queues every level.
        if (CommanderUiTheme.Press(rect, new GUIContent(string.Empty, HoverText(hq, tech, state)), GUIStyle.none))
        {
            bool doubleClick = selected == tech && Time.unscaledTime - lastNodeClickAt < 0.35f;
            selected = tech;
            lastNodeClickAt = doubleClick ? -1f : Time.unscaledTime;
            if ((doubleClick || Event.current.shift) && state != NodeState.Done)
            {
                service.StartResearch(tech, Event.current.shift);
            }
        }
    }

    /// <summary>The picked tech in full, and the buttons that act on it.</summary>
    private void DrawDetail(Rect rect, FactionHQ? hq)
    {
        GUI.Box(rect, string.Empty, CommanderUiTheme.Inset);
        CommanderTech tech = selected;
        NodeState state = StateOf(hq, tech, out _);
        float cost = CommanderEconomyService.GetTechCost(hq, tech);
        int level = CommanderEconomyService.GetTechLevel(hq, tech);

        const float buttonWidth = 200f;
        Rect button = new(rect.xMax - buttonWidth - 14f, rect.y + ((rect.height - 40f) * 0.5f), buttonWidth, 40f);
        float textWidth = button.x - rect.x - 28f;
        float x = rect.x + 14f;
        GUI.Label(new Rect(x, rect.y + 10f, textWidth, 18f), $"{CommanderEconomyService.ResearchBranchNames[CommanderEconomyService.GetTechBranch(tech)]}   {TierLabel(tech)}", CommanderUiTheme.Caption);
        CommanderUiTheme.FitLineLabel(new Rect(x, rect.y + 26f, textWidth, 24f), CommanderEconomyService.GetTechName(tech).ToUpperInvariant() + CommanderEconomyService.LevelSuffix(tech, level), CommanderUiTheme.Figure);
        CommanderUiTheme.FitLabel(new Rect(x, rect.y + 50f, textWidth, 20f), CommanderEconomyService.GetTechEffect(tech), CommanderUiTheme.Label);
        string needs = NeedsText(hq, tech);
        string facts = (IsFree(hq, tech) ? "FREE" : CommanderEconomyService.PointsLabel(cost))
            + (needs.Length > 0 ? $"   {needs.ToUpperInvariant()}" : string.Empty);
        GUI.Label(new Rect(x, rect.y + 70f, textWidth, 18f), facts, CommanderUiTheme.Caption);

        switch (state)
        {
            case NodeState.Done:
                GUI.Label(button, "RESEARCHED", CommanderUiTheme.Header);
                return;
            case NodeState.Active or NodeState.Queued:
                if (CommanderUiTheme.Press(button, new GUIContent("CANCEL", "Takes it off the queue; its points go back to the pool."), CommanderUiTheme.Button))
                {
                    service.CancelResearch(tech);
                }

                return;
            case NodeState.InTree:
                if (CommanderEconomyService.GetMissingGrant(hq, tech) is CommanderTech grant
                    && CommanderEconomyService.GetGrantingProgramme(grant) is CommanderProgramme programme
                    && CommanderUiTheme.Press(button, new GUIContent("SHOW IN TREE ›", CommanderEconomyService.GetResearchBlock(hq, tech)), CommanderUiTheme.PrimaryButton))
                {
                    Show(programme);
                }

                return;
            case NodeState.Barred:
                CommanderUiTheme.FitLabel(button, CommanderEconomyService.GetDoctrineBlock(hq, tech), CommanderUiTheme.WarningLabel);
                return;
            case NodeState.Open when IsFree(hq, tech):
                if (CommanderUiTheme.Press(button, new GUIContent("TAKE FREE", "Your founding pick: researched at once, no points."), CommanderUiTheme.PrimaryButton))
                {
                    service.StartResearch(tech);
                }

                return;
            case NodeState.Open:
                string label = CommanderEconomyService.GetTechMaxLevel(tech) > 1 ? $"RESEARCH L{level + 1}" : "RESEARCH";
                if (CommanderUiTheme.Press(button, $"{label}  {CommanderEconomyService.PointsLabel(cost)}", CommanderUiTheme.PrimaryButton))
                {
                    service.StartResearch(tech, Event.current.shift);
                }

                return;
            default:
                if (CommanderUiTheme.Press(button, new GUIContent("QUEUE", "Queues it with what it needs; it starts once that is done."), CommanderUiTheme.Button))
                {
                    service.StartResearch(tech, Event.current.shift);
                }

                return;
        }
    }

    /// <summary>The ABILITIES tab: every ability, what it does, its state and its USE button.</summary>
    private void DrawAbilities(Rect rect, FactionHQ? hq)
    {
        GUI.Box(rect, string.Empty, CommanderUiTheme.Inset);
        CommanderEconomyService.AbilityInfo[] abilities = CommanderEconomyService.Abilities;
        Rect content = new(0f, 0f, rect.width - 16f, Mathf.Max(rect.height - 16f, 12f + (abilities.Length * AbilityRowHeight)));
        treeScroll = GUI.BeginScrollView(rect, treeScroll, content);
        for (int i = 0; i < abilities.Length; i++)
        {
            CommanderTech tech = abilities[i].Tech;
            bool owned = CommanderEconomyService.HasTech(hq, tech);
            Rect row = new(8f, 8f + (i * AbilityRowHeight), content.width - 12f, AbilityRowHeight - 6f);
            GUI.Box(row, string.Empty, selected == tech ? CommanderUiTheme.SelectedButton : CommanderUiTheme.Inset);
            Color previous = GUI.color;
            GUI.color = owned ? CommanderUiTheme.Accent : new Color(1f, 1f, 1f, 0.3f);
            DrawSymbol(new Rect(row.x + 8f, row.y + 10f, 32f, 32f), tech);
            GUI.color = previous;

            const float buttonWidth = 130f;
            float textWidth = row.width - buttonWidth - 70f;
            string branchName = CommanderEconomyService.ResearchBranchNames[CommanderEconomyService.GetTechBranch(tech)];
            CommanderUiTheme.FitLineLabel(new Rect(row.x + 50f, row.y + 4f, textWidth, 20f), $"{CommanderEconomyService.GetTechName(tech).ToUpperInvariant()}   {branchName}", CommanderUiTheme.Label);
            CommanderUiTheme.FitLabel(new Rect(row.x + 50f, row.y + 24f, textWidth, row.height - 26f), CommanderEconomyService.GetTechEffect(tech), CommanderUiTheme.MutedLabel);
            if (CommanderUiTheme.Press(new Rect(row.x, row.y, row.width - buttonWidth - 12f, row.height), GUIContent.none, GUIStyle.none))
            {
                selected = tech;
            }

            Rect button = new(row.xMax - buttonWidth - 8f, row.y + ((row.height - 30f) * 0.5f), buttonWidth, 30f);
            CommanderEconomyService.GetAbilityTimes(hq, tech, out float active, out float cooldown);
            string block = CommanderEconomyService.GetAbilityBlock(hq, tech);
            if (!owned)
            {
                GUI.Label(button, "NOT RESEARCHED", CommanderUiTheme.Caption);
            }
            else if (active > 0f)
            {
                GUI.Label(button, $"ACTIVE {CommanderBuildTimes.Format(active)}", CommanderUiTheme.Header);
            }
            else if (cooldown > 0f)
            {
                GUI.Label(button, $"READY IN {CommanderBuildTimes.Format(cooldown)}", CommanderUiTheme.Caption);
            }
            else if (CommanderUiTheme.Press(button, new GUIContent("USE", block.Length > 0 ? block : "Fire it now."), CommanderUiTheme.PrimaryButton))
            {
                service.UseAbility(tech);
            }
        }

        GUI.EndScrollView();
    }

    private void EnsurePosition()
    {
        if (positionInitialized)
        {
            return;
        }

        Vector2 size = CommanderWindowScale.Size(WindowId, DefaultSize, MinSize);
        windowRect = CommanderPanelLayout.Left(size);
        positionInitialized = true;
    }
}
