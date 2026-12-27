using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

/// <summary>MONEY: every income line, every upkeep line, and what is left a minute, the figure the top bar shows.</summary>
internal sealed partial class CommanderEconomyUi
{
    private const float LedgerLineHeight = 22f;

    private readonly List<GUIStyle> rightAlignedSources = new();
    private readonly List<GUIStyle> rightAligned = new();

    private static float DrawLedgerCaption(Rect viewRect, float rowY, string caption)
    {
        GUI.Label(new Rect(10f, rowY + 2f, viewRect.width - 20f, LedgerLineHeight), caption, CommanderUiTheme.Caption);
        return rowY + LedgerLineHeight;
    }

    private static void DrawLedgerNote(Rect viewRect, ref float rowY, string text, GUIStyle style)
    {
        float height = Mathf.Max(LedgerLineHeight, style.CalcHeight(new GUIContent(text), viewRect.width - 20f));
        GUI.Label(new Rect(10f, rowY, viewRect.width - 20f, height), text, style);
        rowY += height;
    }

    private void DrawMoney(Rect body, FactionHQ? hq)
    {
        float funds = hq != null ? hq.factionFunds : 0f;
        Rect viewRect = BeginList(body);
        float rowY = 0f;
        float net = service.FriendlyNetIncomePerMinute;
        float gross = service.FriendlyGrossIncomePerMinute;
        float upkeep = service.FriendlyUpkeepPerMinute;
        rowY = CommanderUiTheme.DrawSection(
            new Rect(8f, rowY + 8f, viewRect.width - 16f, 20f),
            $"{CommanderEconomyService.SignedFundsLabel(net)} A MINUTE");

        rowY = DrawLedgerCaption(viewRect, rowY, "INCOME");
        for (int i = 0; i < CommanderEconomyService.IncomeKinds.Count; i++)
        {
            int count = service.GetLedgerIncomeCount(i);
            DrawLedgerRow(
                viewRect,
                rowY,
                CommanderEconomyService.GetIncomeName(CommanderEconomyService.IncomeKinds[i]),
                count > 0 ? $"{count} built   average level {(float)service.GetLedgerIncomeLevels(i) / count:0.#}" : "none built",
                count > 0 ? $"+{CommanderEconomyService.FundsLabel(service.GetLedgerIncome(i))}" : "-",
                CommanderUiTheme.Label,
                CommanderUiTheme.Label);
            rowY += LedgerLineHeight;
        }

        DrawLedgerRow(viewRect, rowY, "Gross income", string.Empty, $"+{CommanderEconomyService.FundsLabel(gross)}", CommanderUiTheme.Header, CommanderUiTheme.Header);
        rowY += LedgerLineHeight;

        rowY = DrawLedgerCaption(
            viewRect,
            rowY,
            $"UPKEEP   {Mathf.Max(0f, CommanderSettings.DefenceUpkeepPercentPerMinute):0.##}% OF PRICE A MINUTE");
        for (int i = 0; i < CommanderEconomyService.UpkeepLineNames.Length; i++)
        {
            int count = service.GetLedgerUpkeepCount(i);
            DrawLedgerRow(
                viewRect,
                rowY,
                CommanderEconomyService.UpkeepLineNames[i],
                count > 0 ? $"{count} held   worth {CommanderEconomyService.FundsLabel(service.GetLedgerUpkeepValue(i))}" : "none",
                count > 0 ? $"-{CommanderEconomyService.FundsLabel(service.GetLedgerUpkeepCost(i))}" : "-",
                CommanderUiTheme.Label,
                CommanderUiTheme.Label);
            rowY += LedgerLineHeight;
        }

        int hiredCount = service.LedgerHiredCount;
        DrawLedgerRow(
            viewRect,
            rowY,
            "Base commanders",
            hiredCount > 0 ? $"{hiredCount} hired   {CommanderEconomyService.FundsLabel(CommanderEconomyService.HiredWagePerMinute)}a minute each" : "none",
            hiredCount > 0 ? $"-{CommanderEconomyService.FundsLabel(hiredCount * CommanderEconomyService.HiredWagePerMinute)}" : "-",
            CommanderUiTheme.Label,
            CommanderUiTheme.Label);
        rowY += LedgerLineHeight;

        DrawLedgerRow(viewRect, rowY, "Total upkeep", string.Empty, $"-{CommanderEconomyService.FundsLabel(upkeep)}", CommanderUiTheme.Header, CommanderUiTheme.Header);
        rowY += LedgerLineHeight + 6f;

        DrawLedgerRow(
            viewRect,
            rowY,
            "NET INCOME",
            string.Empty,
            $"{CommanderEconomyService.SignedFundsLabel(net)}",
            CommanderUiTheme.Header,
            net < 0f ? CommanderUiTheme.WarningLabel : CommanderUiTheme.Figure);
        rowY += LedgerLineHeight + 4f;

        string share = gross > 0f
            ? $"Upkeep takes {upkeep / gross * 100f:0}% of what you earn."
            : upkeep > 0f ? "No income: upkeep comes straight out of your funds." : "Build income buildings under NEW.";
        DrawLedgerNote(viewRect, ref rowY, share, CommanderUiTheme.MutedLabel);

        string dearest = service.LedgerDearestLabel.Length > 0
            ? $"Costliest to hold: {service.LedgerDearestLabel}, {CommanderEconomyService.FundsLabel(service.LedgerDearestUpkeep)} a minute."
            : "Nothing you own costs upkeep. Armed buildings, air defence and artillery do.";
        DrawLedgerNote(viewRect, ref rowY, dearest, CommanderUiTheme.MutedLabel);

        // Upkeep is clamped to the funds on hand, so "runs out" means "defences stop being paid
        // for out of savings", never a negative balance.
        if (net < 0f)
        {
            string outlook = funds > 0f ? $"At this rate your funds run out in about {funds / -net:0} min." : "Your funds are empty: upkeep takes everything you earn.";
            DrawLedgerNote(viewRect, ref rowY, outlook, CommanderUiTheme.WarningLabel);
        }

        EndList(rowY + 8f);
    }

    /// <summary>One ledger line: what it is, a muted detail beside it, and the amount at the right edge.</summary>
    private void DrawLedgerRow(Rect viewRect, float rowY, string label, string detail, string amount, GUIStyle labelStyle, GUIStyle amountStyle)
    {
        const float amountWidth = 84f;
        const float labelWidth = 136f;
        float x = 14f;
        GUI.Label(new Rect(x, rowY, labelWidth, LedgerLineHeight), label, labelStyle);
        CommanderUiTheme.FitLineLabel(
            new Rect(x + labelWidth, rowY, viewRect.width - labelWidth - amountWidth - 34f, LedgerLineHeight),
            detail,
            CommanderUiTheme.MutedLabel);
        GUI.Label(new Rect(viewRect.width - amountWidth - 14f, rowY, amountWidth, LedgerLineHeight), amount, RightAligned(amountStyle));
    }

    /// <summary>
    /// A right-aligned copy of a theme style, rebuilt when the theme hands out a new one (a colour
    /// change rebuilds every style), so it never keeps stale colours.
    /// </summary>
    private GUIStyle RightAligned(GUIStyle source)
    {
        for (int i = 0; i < rightAlignedSources.Count; i++)
        {
            if (ReferenceEquals(rightAlignedSources[i], source))
            {
                return rightAligned[i];
            }
        }

        if (rightAlignedSources.Count > 8)
        {
            rightAlignedSources.Clear();
            rightAligned.Clear();
        }

        GUIStyle copy = new(source) { alignment = TextAnchor.MiddleRight, wordWrap = false };
        rightAlignedSources.Add(source);
        rightAligned.Add(copy);
        return copy;
    }
}
