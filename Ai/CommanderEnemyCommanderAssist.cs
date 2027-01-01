using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// The assist's turn: this AI, run for the whole of the player's own side (<see cref="CommanderAssist"/>) through the
/// same fence a hired base commander has. It sees every base but the hired ones and every unit but the player's, pays
/// from its own share of the income, and skips the areas the player kept.
/// </summary>
internal sealed partial class CommanderEnemyCommanderService
{
    private readonly List<VehicleDefinition> assistStock = new();

    /// <summary>Host side, every frame from <c>CommanderEconomyService</c>.</summary>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "One turn runs the whole AI; whatever it throws is logged and must not take the economy tick down with it.")]
    internal void TickAssist()
    {
        if (!GameManager.GetLocalHQ(out FactionHQ hq) || !CommanderAssist.Runs(hq) || CommanderDraftService.IsDraftMission)
        {
            if (CommanderAssist.Commander != null)
            {
                CommanderAssist.End(matchOver: hq == null);
            }

            return;
        }

        if (Time.timeScale <= 0f || CommanderUnitBanService.IsVoting || hq.factionUnits == null || !TryFindSeat(hq, out Airbase seat))
        {
            return;
        }

        CommanderEconomyService.HiredCommander commander = CommanderAssist.Take(hq);
        float now = Time.time;
        bool guard = now >= commander.NextGuardAt;
        bool review = !guard && now >= commander.NextReviewAt;

        // As with a hired commander, sending out what waits has a frame of its own.
        bool rollout = !guard && !review && now >= commander.NextRolloutAt;
        if ((!guard && !review && !rollout) || !CommanderScheduler.TryClaimHeavyFrame())
        {
            return;
        }

        FactionHQ? opponent = CommanderBaseScope.FindOpponent(hq, seat.center.GlobalPosition());
        if (opponent == null)
        {
            return;
        }

        if (review && CommanderAssist.May(CommanderAssist.Area.Buying))
        {
            TakeStock(hq, commander);
        }

        CommanderState state = commander.AiState as CommanderState ?? new CommanderState { Prepared = true };
        commander.AiState = state;
        bool hadOwn = states.TryGetValue(hq, out CommanderState own);
        states[hq] = state;
        try
        {
            CommanderBaseScope.RunSide(hq, seat, commander, opponent, () =>
            {
                if (guard)
                {
                    commander.NextGuardAt = now + DefenceReviewIntervalSeconds;
                    ReviewDefences(hq, opponent);
                }

                if (review)
                {
                    commander.NextReviewAt = now + ReviewIntervalSeconds;
                    ReviewSide(hq, opponent);
                }

                if (rollout)
                {
                    commander.NextRolloutAt = now + HiredRolloutSeconds;
                    RollOutHired(hq);
                    if (CommanderBaseScope.May(CommanderAssist.Area.Buying | CommanderAssist.Area.Air))
                    {
                        LaunchHiredAirframe(hq, state);
                    }
                }
            });
        }
        catch (System.Exception exception)
        {
            CommanderPlugin.Log.LogError($"Assist: its turn failed: {exception}");
        }
        finally
        {
            if (hadOwn)
            {
                states[hq] = own;
            }
            else
            {
                states.Remove(hq);
            }
        }
    }

    /// <summary>The base the side is led from: its home, or any other it holds.</summary>
    private static bool TryFindSeat(FactionHQ hq, out Airbase seat)
    {
        if (CommanderVictoryService.TryGetHomeBase(hq, out seat) && seat.center != null && ReferenceEquals(seat.CurrentHQ, hq))
        {
            return true;
        }

        foreach (Airbase airbase in hq.GetAirbases())
        {
            if (airbase != null && airbase.center != null && !airbase.disabled)
            {
                seat = airbase;
                return true;
            }
        }

        return false;
    }

    private static void NoteHiredPurchase(UnitDefinition definition)
    {
        if (CommanderBaseScope.Hired is { } commander)
        {
            commander.LastBought = definition.unitName;
        }
    }

    private void ReviewSide(FactionHQ hq, FactionHQ opponent)
    {
        Review(hq, opponent, ReadForce(opponent, hq));
        if (CommanderBaseScope.May(CommanderAssist.Area.Building))
        {
            CommanderEconomyService.Instance?.ReviewHiredEconomy(hq);
        }

        if (CommanderBaseScope.May(CommanderAssist.Area.Ground))
        {
            CommanderCaptureService.Instance?.ReviewHiredDrives();
        }

        if (CommanderBaseScope.May(CommanderAssist.Area.Research))
        {
            CommanderEconomyService.Instance?.ReviewAssistResearch(hq);
        }
    }

    /// <summary>What the factories made and the player has not queued: the assist rolls it out with what it buys.</summary>
    private void TakeStock(FactionHQ hq, CommanderEconomyService.HiredCommander commander)
    {
        assistStock.Clear();
        foreach (KeyValuePair<VehicleDefinition, FactionHQ.RuntimeSupply> entry in hq.VehicleSupply)
        {
            if (entry.Key != null && entry.Value.Count > 0)
            {
                assistStock.Add(entry.Key);
            }
        }

        for (int i = 0; i < assistStock.Count; i++)
        {
            VehicleDefinition definition = assistStock[i];
            int free = hq.GetUnitSupply(definition) - (CommanderSpawnService.Instance?.CountQueued(definition, unpaidOnly: true) ?? 0);
            if (free <= 0)
            {
                continue;
            }

            hq.ModifyUnitSupply(definition, -free);
            commander.Reserve[definition] = (commander.Reserve.TryGetValue(definition, out int held) ? held : 0) + free;
        }
    }
}
