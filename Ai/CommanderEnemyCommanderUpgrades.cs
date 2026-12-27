using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// Under a unit cap a slot is worth more than the vehicle in it: once the ground share is full, a
/// commander that can afford better air defence scraps its weakest launcher (the LCV25 AA, usually)
/// and buys the better one into the reserve, which the game deploys into the freed slot. Fighting
/// vehicles waiting at a depot are renewed the same way, one a review. And a
/// builder that has stood idle for ten minutes is scrapped, so the slot goes to something that fights.
/// </summary>
internal sealed partial class CommanderEnemyCommanderService
{
    /// <summary>A replacement must be worth this many times the launcher it retires, so two
    /// launchers of nearly the same grade never trade places review after review.</summary>
    private const float AirDefenceUpgradeValueRatio = 2f;

    /// <summary>Scaled seconds a builder may stand with no blueprint and nothing to repair before a
    /// capped commander scraps it.</summary>
    private const float IdleBuilderScrapSeconds = 600f;

    /// <summary>Uncapped, air defence stops at this share of the fighting vehicles (escorts included),
    /// above the 30% <see cref="AirDefenceShareOfForce"/> that forces a launcher, so the two never fight.</summary>
    private const float MaxAirDefenceShareOfForce = 0.35f;

    /// <summary>Air defence a commander may always field, however small its army.</summary>
    private const int MinAirDefenceVehicles = 3;

    /// <summary>Air defence a commander may always field per base it holds, whatever the share says.
    /// The share alone left NORMAL Primeva, seven Champions bases, about one AA vehicle a base: every
    /// ring wanted nine and the buy stopped at 35% of a 25-vehicle army.</summary>
    private const int MinAirDefencePerBase = 2;

    /// <summary>A new vehicle must be worth this many times the one it replaces to the army.</summary>
    private const float ArmyRenewalRatio = 2f;

    /// <summary>A vehicle is only replaced while it stands this near one of its side's depots, in metres.</summary>
    private const float RenewalDepotRange = 2500f;

    /// <summary>Slower than this, in metres a second, a vehicle counts as standing.</summary>
    private const float StandingSpeed = 1f;

    /// <summary>When each AI repair vehicle last had a job, by unit. Pruned as they die.</summary>
    private readonly Dictionary<Unit, float> builderBusyAt = new();

    private readonly List<Unit> builderScratch = new();

    /// <summary>What each type waiting at a depot is worth this review. See <see cref="TryRenewArmy"/>.</summary>
    private readonly Dictionary<VehicleDefinition, float> renewalWorth = new();

    /// <summary>Bases the reviewing commander holds, read with the owned vehicles.</summary>
    private int ownedBases;

    /// <summary>A base of the reviewing commander's that can field air defence is below its own
    /// ring quota, read with the owned vehicles.</summary>
    private bool reviewAirShort;

    /// <summary>A SAM site of the reviewing commander's that can be fielded wants a launcher.</summary>
    private bool reviewSamWanted;

    /// <summary>A base of the reviewing commander's is short of its LADS, which sit beside the ring quota.</summary>
    private bool reviewLadsWanted;

    /// <summary>The reviewing commander is still short of a LADS and a CRAM per base.</summary>
    private bool ringGunsFirst;

    /// <summary>Base air defence a swap may touch: not convoy escorts, and not a radar SAM, which needs
    /// a fire control truck beside it. Checks the type as well as the prefab.</summary>
    private static bool IsRingAirDefence(VehicleDefinition definition)
    {
        return IsAirDefence(definition)
            && definition.vehicleType != VehicleType.R_SAM
            && !IsConvoyAirDefence(definition)
            && !CommanderRadarService.IsRadarGuidedLauncherDefinition(definition);
    }

    /// <summary>True for a vehicle that stands near a depot of its side with nothing to do.</summary>
    private static bool IsWaitingAtDepot(FactionHQ hq, Unit unit)
    {
        if (unit.speed > StandingSpeed
            || IsDefendingUnit(unit)
            || CommanderMoveService.Instance?.HasOrder(unit) == true
            || CommanderBaseScope.DepotsOf(hq) is not { } depots)
        {
            return false;
        }

        foreach ((VehicleDepot depot, _) in depots)
        {
            if (depot != null && (depot.transform.position - unit.transform.position).sqrMagnitude < RenewalDepotRange * RenewalDepotRange)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>LADS and CRAM come before the Boltstrike, the order the fund keeps too.</summary>
    private bool WaitsForRingGuns(VehicleDefinition definition)
    {
        return ringGunsFirst && definition.unitName == BoltstrikeName;
    }

    /// <summary>
    /// Whether this air-defence vehicle is past its limit. Base defence is limited per base, never
    /// for the faction as a whole: the ring guns (LADS, CRAM, SPAAGs, Boltstrikes) while some base
    /// with a depot is below its own ring quota, StratoLances while some site at a base that can
    /// field one has room.
    /// Convoy air defence is not base defence and keeps the faction share.
    /// </summary>
    private bool IsAirDefenceFull(VehicleDefinition definition)
    {
        return IsAirDefence(definition)
            && (IsConvoyAirDefence(definition) ? IsAirDefenceShareFull()
                : IsSamSiteLauncher(definition) ? !reviewSamWanted
                : !CommanderUnitCap.Enabled && definition.unitName == LadsName ? !reviewLadsWanted
                : !reviewAirShort);
    }

    /// <summary>No base wants air defence of any kind: every ring at its quota and every site full.</summary>
    private bool IsAirDefenceAtMax()
    {
        return !reviewAirShort && !reviewSamWanted && !reviewLadsWanted;
    }

    /// <summary>
    /// The convoys' air defence. Capped: the cap's air-defence slots. Uncapped: a share of the
    /// fighting vehicles. The floor keeps the first escorts coming before there is an army to share.
    /// </summary>
    private bool IsAirDefenceShareFull()
    {
        int owned = CountOwnedAirDefence() + ownedEscorts;
        return CommanderUnitCap.Enabled
            ? owned >= CommanderUnitCap.AirDefenceCap
            : owned >= Mathf.Max(
                Mathf.Max(MinAirDefenceVehicles, ownedBases * MinAirDefencePerBase),
                Mathf.CeilToInt(ownedCombat * MaxAirDefenceShareOfForce));
    }

    /// <summary>One swap a review, before the full-cap early-out: at the cap is exactly when it pays.
    /// Returns what it spent.</summary>
    private float TryUpgradeAirDefence(FactionHQ hq, float spendable)
    {
        if (spendable <= 0f || !CommanderUnitCap.Enabled || !CommanderUnitCap.IsGroundFull(hq))
        {
            return 0f;
        }

        Unit? weakest = null;
        float weakestValue = float.MaxValue;
        foreach (PersistentID id in CommanderBaseScope.UnitsOf(hq))
        {
            if (id.TryGetUnit(out Unit unit)
                && !unit.disabled
                && unit.definition is VehicleDefinition owned
                && IsRingAirDefence(owned)
                && owned.value < weakestValue)
            {
                weakest = unit;
                weakestValue = owned.value;
            }
        }

        if (weakest == null)
        {
            return 0f;
        }

        CollectCatalog(hq);
        VehicleDefinition? best = null;
        for (int i = 0; i < catalog.Count; i++)
        {
            VehicleDefinition candidate = catalog[i];
            if (IsRingAirDefence(candidate)
                && candidate.value <= spendable
                && candidate.value >= weakestValue * AirDefenceUpgradeValueRatio
                && (best == null || candidate.value > best.value))
            {
                best = candidate;
            }
        }

        // One already waiting in the reserve means the last swap has not rolled out yet, and a unit
        // at its 60% share would only sit there: scrapping for either leaves a slot empty.
        if (best == null
            || hq.GetUnitSupply(best) > 0
            || CommanderUnitCap.IsAiTypeFull(hq, best)
            || !CommanderGameAccess.TrySpend(hq, Mathf.Max(0f, best.value)))
        {
            return 0f;
        }

        string retired = CommanderGameAccess.GetVehicleLabel((VehicleDefinition)weakest.definition);
        weakest.DisableUnit();
        hq.ModifyUnitSupply(best, 1);
        TotalPurchases++;
        CommanderPlugin.Log.LogInfo(
            $"Enemy commander ({hq.faction.name}) scrapped a {retired} for a {CommanderGameAccess.GetVehicleLabel(best)} "
                + $"({best.value:0}) under the unit cap.");
        return best.value;
    }

    /// <summary>
    /// One swap a review for the fighting vehicles: with its ground share full, a commander sends home the vehicle
    /// that does least against the enemy it has seen and buys one that does much more. Without this a rich side
    /// kept the army of its first ten minutes for the whole match and banked everything it earned.
    /// Only vehicles waiting at a depot go, never one on the road, in a fight or on guard.
    /// </summary>
    /// <returns>What it spent.</returns>
    private float TryRenewArmy(FactionHQ hq, CommanderState state, float spendable)
    {
        if (spendable <= 0f || !CommanderUnitCap.Enabled || !CommanderUnitCap.IsGroundFull(hq))
        {
            return 0f;
        }

        renewalWorth.Clear();
        Unit? weakest = null;
        float weakestWorth = float.MaxValue;
        foreach (PersistentID id in CommanderBaseScope.UnitsOf(hq))
        {
            if (id.TryGetUnit(out Unit unit)
                && !unit.disabled
                && unit is GroundVehicle
                && unit.definition is VehicleDefinition owned
                && IsCombatVehicle(owned)
                && !IsAirDefence(owned)
                && owned.vehicleType != VehicleType.ART
                && IsWaitingAtDepot(hq, unit))
            {
                // By type: an army of a hundred is a few dozen types.
                if (!renewalWorth.TryGetValue(owned, out float worth))
                {
                    worth = WorthAgainstOpposition(owned);
                    renewalWorth[owned] = worth;
                }

                if (worth < weakestWorth)
                {
                    weakest = unit;
                    weakestWorth = worth;
                }
            }
        }

        if (weakest == null)
        {
            return 0f;
        }

        // One still in the reserve means the last swap has not rolled out yet.
        VehicleDefinition? better = Pick(hq, spendable, state.Plan, airDefenceOnly: false);
        if (better == null
            || WorthAgainstOpposition(better) < weakestWorth * ArmyRenewalRatio
            || hq.GetUnitSupply(better) > 0
            || CommanderUnitCap.IsAiTypeFull(hq, better)
            || !CommanderGameAccess.TrySpend(hq, Mathf.Max(0f, better.value)))
        {
            return 0f;
        }

        string retired = CommanderGameAccess.GetVehicleLabel((VehicleDefinition)weakest.definition);
        weakest.DisableUnit();
        hq.ModifyUnitSupply(better, 1);
        NoteVehiclePurchase(hq, better);
        TotalPurchases++;
        CommanderPlugin.Log.LogInfo(
            $"Enemy commander ({hq.faction.name}) replaced a {retired} with a {CommanderGameAccess.GetVehicleLabel(better)} "
                + $"for {better.value:0}{DescribeChoice(better)}.");
        return better.value;
    }

    /// <summary>What one vehicle is worth against the enemy seen, whatever else the army owns.</summary>
    private float WorthAgainstOpposition(VehicleDefinition definition)
    {
        ScoreAgainstOpposition(definition, out float offence, out float exposure);
        return CounterWeight(offence, exposure, definition.value, 0);
    }

    /// <summary>
    /// Under a unit cap with its ground share full, scraps one builder a review that has had no
    /// blueprint and nothing to repair for <see cref="IdleBuilderScrapSeconds"/>, down to
    /// <see cref="MinEnemyBuilders"/>. Never while a blueprint waits unattended, or it would scrap and
    /// rebuy every review.
    /// </summary>
    private void ScrapIdleBuilders(FactionHQ hq)
    {
        if (!CommanderUnitCap.Enabled || CommanderBaseScope.UnitsOf(hq) == null)
        {
            return;
        }

        float now = Time.time;
        builderScratch.Clear();
        foreach (KeyValuePair<Unit, float> entry in builderBusyAt)
        {
            if (entry.Key == null || entry.Key.disabled)
            {
                builderScratch.Add(entry.Key!);
            }
        }

        foreach (Unit gone in builderScratch)
        {
            builderBusyAt.Remove(gone);
        }

        builderScratch.Clear();
        CommanderRepairService? repair = CommanderRepairService.Instance;
        Unit? longestIdle = null;
        float idleSince = float.MaxValue;
        foreach (PersistentID id in CommanderBaseScope.UnitsOf(hq))
        {
            if (!id.TryGetUnit(out Unit unit) || unit is not GroundVehicle || unit.disabled || !CommanderRepairService.IsRepairUnit(unit))
            {
                continue;
            }

            builderScratch.Add(unit);
            if (CommanderEconomyService.IsBuilder(unit)
                || repair?.TryGetAssignedTarget(unit, out _) == true
                || CommanderSamSiteService.IsReservedConstructionJacknife(unit)
                || !builderBusyAt.TryGetValue(unit, out float busyAt))
            {
                builderBusyAt[unit] = now;
                continue;
            }

            if (busyAt < idleSince)
            {
                idleSince = busyAt;
                longestIdle = unit;
            }
        }

        if (longestIdle == null
            || now - idleSince < IdleBuilderScrapSeconds
            || builderScratch.Count <= GetBuilderBound(hq, min: true)
            || !CommanderUnitCap.IsGroundFull(hq)
            || CommanderEconomyService.Instance?.HasBlueprintWithoutBuilders(hq) != false)
        {
            return;
        }

        builderBusyAt.Remove(longestIdle);
        longestIdle.DisableUnit();
        CommanderPlugin.Log.LogInfo(
            $"Enemy commander ({hq.faction.name}) scrapped a builder idle for {(now - idleSince) / 60f:0} min "
                + $"under the unit cap ({builderScratch.Count - 1} left).");
    }
}
