using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

/// <summary>COMMANDERS: hiring one for a base or carrier, and each one's pay, unit limit and focus.</summary>
internal sealed partial class CommanderEconomyUi
{
    private const float HireRowHeight = 44f;

    private static readonly float[] GiveAmounts = { 100f, 500f, 2000f };

    /// <summary>The bases a commander can be hired for, refilled each draw.</summary>
    private readonly List<Airbase> hireableBases = new();

    private CommanderEconomyService.HiredCandidate? selectedCandidate;

    /// <summary>The base whose commander's RANK UP picker is open.</summary>
    private Airbase? rankUpBase;

    private static bool Contains(
        IReadOnlyList<CommanderEconomyService.HiredCandidate> candidates,
        CommanderEconomyService.HiredCandidate candidate)
    {
        for (int i = 0; i < candidates.Count; i++)
        {
            if (ReferenceEquals(candidates[i], candidate))
            {
                return true;
            }
        }

        return false;
    }

    private void DrawCommanders(Rect body, FactionHQ? hq)
    {
        float funds = hq != null ? hq.factionFunds : 0f;
        CommanderEconomyService.CollectHireableBases(hireableBases);
        IReadOnlyList<CommanderEconomyService.HiredCandidate> candidates = service.GetCandidates();
        if (selectedCandidate != null && !Contains(candidates, selectedCandidate))
        {
            selectedCandidate = null;
        }

        const float candidateHeight = 48f;
        Rect viewRect = BeginList(body);
        GUI.Label(
            new Rect(8f, 0f, viewRect.width - 16f, 44f),
            $"A commander runs one of your bases for you. Hiring costs {CommanderEconomyService.FundsLabel(CommanderEconomyService.HireCost)}, then {CommanderEconomyService.FundsLabel(CommanderEconomyService.HiredWagePerMinute)} a minute. ASSIST in the top bar runs the rest of your side the same way.",
            CommanderUiTheme.MutedLabel);
        float rowY = DrawSection(viewRect, 46f, "CANDIDATES: PICK ONE, THEN A BASE", candidates.Count, string.Empty);
        for (int i = 0; i < candidates.Count; i++)
        {
            DrawCandidateRow(new Rect(0f, rowY, viewRect.width, candidateHeight - 6f), candidates[i]);
            rowY += candidateHeight;
        }

        rowY = DrawSection(viewRect, rowY, "YOUR BASES AND CARRIERS", hireableBases.Count, "You hold no land base or carrier.");
        for (int i = 0; i < hireableBases.Count; i++)
        {
            Airbase airbase = hireableBases[i];
            CommanderEconomyService.HiredCommander? hired = service.GetHiredCommander(airbase);
            if (hired == null)
            {
                DrawHireRow(new Rect(0f, rowY, viewRect.width, HireRowHeight - 6f), airbase, funds);
                rowY += HireRowHeight;
            }
            else
            {
                float hiredHeight = HiredHeight(airbase, hired);
                DrawHiredBlock(new Rect(0f, rowY, viewRect.width, hiredHeight - 6f), airbase, hired);
                rowY += hiredHeight;
            }
        }

        EndList(rowY + 8f);
    }

    /// <summary>A hired block's height: one row more while its RANK UP picker is open.</summary>
    private float HiredHeight(Airbase airbase, CommanderEconomyService.HiredCommander hired)
    {
        float fleetRow = CommanderEconomyService.IsCarrierDeck(airbase, out _) ? 30f : 0f;
        return (ReferenceEquals(rankUpBase, airbase) && hired.PendingRanks > 0 ? 202f : 168f) + fleetRow;
    }

    /// <summary>One candidate: name, trait and how big it is at rank 1 and at the top rank. Click to pick.</summary>
    private void DrawCandidateRow(Rect rect, CommanderEconomyService.HiredCandidate candidate)
    {
        bool picked = ReferenceEquals(selectedCandidate, candidate);
        if (GUI.Button(rect, GUIContent.none, picked ? CommanderUiTheme.SelectedButton : CommanderUiTheme.Button))
        {
            selectedCandidate = picked ? null : candidate;
        }

        GUI.Label(
            new Rect(rect.x + 8f, rect.y + 3f, rect.width - 16f, 20f),
            $"{candidate.Name}, {CommanderEconomyService.GetTraitName(candidate.Trait)}",
            CommanderUiTheme.Label);
        string growth = $"Rank 1: {CommanderEconomyService.DescribeTrait(candidate.Trait, 1)}. "
            + $"Rank {CommanderEconomyService.HiredMaxRank}: {CommanderEconomyService.DescribeTrait(candidate.Trait, CommanderEconomyService.HiredMaxRank)}";
        GUI.Label(new Rect(rect.x + 8f, rect.y + 21f, rect.width - 16f, 20f), growth, CommanderUiTheme.MutedLabel);
    }

    private void DrawHireRow(Rect rect, Airbase airbase, float funds)
    {
        const float buttonWidth = 200f;
        GUI.Label(
            new Rect(rect.x + 6f, rect.y + 8f, rect.width - buttonWidth - 16f, 22f),
            CommanderCaptureService.GetAirbaseLabel(airbase),
            CommanderUiTheme.Label);
        string hireLabel = selectedCandidate != null
            ? $"HIRE {selectedCandidate.Name.ToUpperInvariant()}"
            : "PICK A CANDIDATE";
        string hireTip = CommanderEconomyService.IsCarrierDeck(airbase, out _)
            ? "A carrier commander buys and flies this carrier's aircraft and helicopters on the share of your income you give it, "
                + "and sails the ships you assign to it: an escort screen ahead, the carrier held back out of reach, "
                + "and synced missile volleys at the enemy's most valuable ship. It uses Fleet Tender, Shadow Fleet and Saturation Salvo. "
                + "It goes down with the carrier. The fee is its starting budget, and it draws a wage every minute after."
            : "A commander runs this base exactly as the AI commander runs a side, on the share of your income you give it: "
                + "it builds the base up, buys its guard, air defence and aircraft, takes neutral bases, attacks and fields nuclear launchers. "
                + "The fee is its starting budget, and it draws a wage every minute after.";
        bool oldEnabled = GUI.enabled;
        GUI.enabled = oldEnabled && selectedCandidate != null && funds >= CommanderEconomyService.HireCost;
        if (CommanderUiTheme.Press(new Rect(rect.xMax - buttonWidth, rect.y + 3f, buttonWidth - 4f, rect.height - 6f), new GUIContent(hireLabel, hireTip), CommanderUiTheme.Button))
        {
            service.HireCommander(airbase, selectedCandidate!);
            selectedCandidate = null;
        }

        GUI.enabled = oldEnabled;
    }

    /// <summary>A hired commander: who and what it is, what it is doing, its pay, its focus and DISMISS.</summary>
    private void DrawHiredBlock(Rect rect, Airbase airbase, CommanderEconomyService.HiredCommander hired)
    {
        GUI.Box(rect, string.Empty, CommanderUiTheme.Inset);
        float x = rect.x + 8f;
        float width = rect.width - 16f;
        GUI.Label(
            new Rect(x, rect.y + 4f, width - 200f, 20f),
            $"{CommanderCaptureService.GetAirbaseLabel(airbase)}: {hired.Name}",
            CommanderUiTheme.Label);
        bool picking = ReferenceEquals(rankUpBase, airbase) && hired.PendingRanks > 0;
        if (hired.PendingRanks > 0
            && CommanderUiTheme.Press(
                new Rect(rect.xMax - 200f, rect.y + 4f, 104f, 22f),
                new GUIContent(hired.PendingRanks > 1 ? $"RANK UP x{hired.PendingRanks}" : "RANK UP", "Pick the upgrade this rank buys."),
                picking ? CommanderUiTheme.SelectedButton : CommanderUiTheme.Button))
        {
            rankUpBase = picking ? null : airbase;
        }

        if (CommanderUiTheme.Press(
            new Rect(rect.xMax - 92f, rect.y + 4f, 84f, 22f),
            new GUIContent("DISMISS", "Dismiss the commander. The fee is not refunded."),
            CommanderUiTheme.DangerButton))
        {
            service.DismissCommander(airbase);
            return;
        }

        const string summaryTip = "Time served earns ranks: 10% more pay and an upgrade each. Under attack it may be killed.";
        GUI.Label(
            new Rect(x, rect.y + 24f, width, 20f),
            new GUIContent(
                $"Rank {hired.Rank} of {CommanderEconomyService.HiredMaxRank}, {CommanderEconomyService.GetTraitName(hired.Trait)}. "
                    + $"Budget {CommanderEconomyService.FundsLabel(hired.Budget)}, +{CommanderEconomyService.FundsLabel(hired.AllowancePerMinute)} a minute.",
                summaryTip),
            CommanderUiTheme.MutedLabel);
        GUI.Label(new Rect(x, rect.y + 44f, width, 20f), CommanderEconomyService.DescribeSkills(hired), CommanderUiTheme.MutedLabel);
        CommanderUiTheme.FitLineLabel(new Rect(x, rect.y + 64f, width, 20f), hired.Status, CommanderUiTheme.MutedLabel);

        float y = rect.y + 90f;
        if (picking)
        {
            DrawRankUpPicker(new Rect(x, y, width, 26f), airbase, hired);
            y += 34f;
        }

        if (CommanderEconomyService.IsCarrierDeck(airbase, out _))
        {
            DrawFleetRow(new Rect(x, y, width, 24f), airbase, hired);
            y += 30f;
        }

        DrawGiveRow(new Rect(x, y, width, 24f), airbase, hired);
        y += 30f;

        // Its share of your net income: PAY - 10% +
        GUI.Label(new Rect(x, y + 2f, 40f, 20f), "PAY", CommanderUiTheme.Caption);
        if (CommanderUiTheme.Press(new Rect(x + 40f, y, 24f, 24f), "-", CommanderUiTheme.Button))
        {
            service.AdjustHiredShare(airbase, -CommanderEconomyService.HiredShareStep);
        }

        GUI.Label(
            new Rect(x + 66f, y + 2f, 44f, 20f),
            new GUIContent($"{hired.IncomePercent}%", "Its share of your net income, or of 2% of your treasury a minute where that is more."),
            CommanderUiTheme.Header);
        if (CommanderUiTheme.Press(new Rect(x + 110f, y, 24f, 24f), "+", CommanderUiTheme.Button))
        {
            service.AdjustHiredShare(airbase, CommanderEconomyService.HiredShareStep);
        }

        // Most units it may field at once: CAP - 20 +
        GUI.Label(new Rect(x + 150f, y + 2f, 40f, 20f), "CAP", CommanderUiTheme.Caption);
        if (CommanderUiTheme.Press(new Rect(x + 190f, y, 24f, 24f), "-", CommanderUiTheme.Button))
        {
            service.AdjustHiredUnitCap(airbase, -CommanderEconomyService.HiredUnitCapStep);
        }

        GUI.Label(
            new Rect(x + 216f, y + 2f, 44f, 20f),
            new GUIContent(hired.UnitCap > 0 ? $"{hired.UnitCap}" : "NONE", "Most vehicles, ships and aircraft this commander fields at once. It stops buying at the cap."),
            CommanderUiTheme.Header);
        if (CommanderUiTheme.Press(new Rect(x + 260f, y, 24f, 24f), "+", CommanderUiTheme.Button))
        {
            service.AdjustHiredUnitCap(airbase, CommanderEconomyService.HiredUnitCapStep);
        }

        // DEFENCE [----o----] ATTACK, with where it sits now underneath.
        float sliderX = x + 300f;
        float sliderWidth = rect.xMax - 8f - sliderX;
        GUI.Label(new Rect(sliderX, y - 4f, 80f, 18f), "DEFENCE", CommanderUiTheme.Caption);
        GUI.Label(new Rect(sliderX + sliderWidth - 70f, y - 4f, 70f, 18f), "ATTACK", RightAligned(CommanderUiTheme.Caption));
        float focus = GUI.HorizontalSlider(new Rect(sliderX, y + 16f, sliderWidth, 12f), hired.Focus, 0f, 1f);

        // Snaps to the middle so BALANCED is easy to hit.
        if (Mathf.Abs(focus - CommanderEconomyService.HiredBalancedFocus) < 0.03f)
        {
            focus = CommanderEconomyService.HiredBalancedFocus;
        }

        service.SetHiredFocus(airbase, focus);
    }

    /// <summary>Money at once, out of the treasury: GIVE [$100m] [$500m] [$2b].</summary>
    private void DrawGiveRow(Rect rect, Airbase airbase, CommanderEconomyService.HiredCommander hired)
    {
        float funds = CommanderGameAccess.GetLocalHq()?.factionFunds ?? 0f;
        GUI.Label(new Rect(rect.x, rect.y + 2f, 40f, 20f), "GIVE", CommanderUiTheme.Caption);
        bool oldEnabled = GUI.enabled;
        for (int i = 0; i < GiveAmounts.Length; i++)
        {
            float amount = GiveAmounts[i];
            GUI.enabled = oldEnabled && hired.Budget + amount <= funds;
            if (CommanderUiTheme.Press(
                new Rect(rect.x + 40f + (i * 84f), rect.y, 80f, rect.height),
                new GUIContent(CommanderEconomyService.FundsLabel(amount), "It may spend this much more. Nothing leaves your treasury until it buys."),
                CommanderUiTheme.Button))
            {
                service.GiveHired(airbase, amount);
            }
        }

        GUI.enabled = oldEnabled;
    }

    /// <summary>A carrier commander's fleet: how many ships it has, ASSIGN SELECTED SHIPS and RELEASE.</summary>
    private void DrawFleetRow(Rect rect, Airbase airbase, CommanderEconomyService.HiredCommander hired)
    {
        GUI.Label(
            new Rect(rect.x, rect.y + 2f, rect.width - 330f, 20f),
            new GUIContent($"FLEET   {hired.FleetSize} SHIPS", "The ships this commander sails. Release them before giving them orders of your own."),
            CommanderUiTheme.Caption);
        IReadOnlyList<Unit>? selection = CommanderSelectionService.Instance?.SelectedUnits;
        int ships = 0;
        for (int i = 0; selection != null && i < selection.Count; i++)
        {
            ships += selection[i] is Ship ? 1 : 0;
        }

        bool oldEnabled = GUI.enabled;
        GUI.enabled = oldEnabled && ships > 0;
        if (CommanderUiTheme.Press(
            new Rect(rect.xMax - 326f, rect.y, 220f, rect.height),
            new GUIContent(ships > 0 ? $"ASSIGN {ships} SELECTED SHIPS" : "SELECT SHIPS TO ASSIGN", "Put the selected ships under this carrier's commander."),
            CommanderUiTheme.Button))
        {
            service.AssignFleet(airbase, selection!);
        }

        GUI.enabled = oldEnabled && hired.FleetSize > 0;
        if (CommanderUiTheme.Press(new Rect(rect.xMax - 100f, rect.y, 100f, rect.height), new GUIContent("RELEASE", "Hand every assigned ship back to you where it stands."), CommanderUiTheme.Button))
        {
            service.ReleaseFleet(airbase);
        }

        GUI.enabled = oldEnabled;
    }

    /// <summary>One button per trait with what a level of it adds; the commander's own is highlighted.</summary>
    private void DrawRankUpPicker(Rect rect, Airbase airbase, CommanderEconomyService.HiredCommander hired)
    {
        HiredTrait[] traits = CommanderEconomyService.AllTraits;
        float buttonWidth = (rect.width - ((traits.Length - 1) * 4f)) / traits.Length;
        for (int i = 0; i < traits.Length; i++)
        {
            HiredTrait trait = traits[i];
            bool own = trait == hired.Trait;
            int step = CommanderEconomyService.GetTraitStep(trait, own);
            string tip = $"{CommanderEconomyService.GetTraitName(trait)}: {CommanderEconomyService.DescribeBonus(trait, step)} more"
                + (own ? " (its own trait: the full step)." : ".");
            if (CommanderUiTheme.Press(
                new Rect(rect.x + (i * (buttonWidth + 4f)), rect.y, buttonWidth, rect.height),
                new GUIContent($"{CommanderEconomyService.GetTraitName(trait)} +{step}%", tip),
                own ? CommanderUiTheme.SelectedButton : CommanderUiTheme.Button))
            {
                service.ClaimRankUp(airbase, trait);
                if (hired.PendingRanks <= 0)
                {
                    rankUpBase = null;
                }
            }
        }
    }
}
