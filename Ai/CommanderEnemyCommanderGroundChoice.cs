using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace GroundControlRts;

/// <summary>
/// How a commander chooses a ground vehicle: by what it does against the enemy units its side has seen, how
/// much of that it already owns, and with variety between vehicles that are about equally good.
/// </summary>
/// <remarks>
/// Nothing here names a vehicle. Weapons, armour and role figures come from the vehicle itself, and which
/// ones a side may have at all comes from <see cref="CommanderPackRules"/>, so a newly installed one joins in
/// by itself.
/// </remarks>
internal sealed partial class CommanderEnemyCommanderService
{
    /// <summary>Purchases by one side that count as recent, and how much less likely such a type is.</summary>
    private const int RecentVehiclePurchases = 8;
    private const float RecentVehicleWeight = 0.35f;

    /// <summary>How hard a poor commander looks at the price of a vehicle any of which would do the job.</summary>
    private const float VehicleThriftPower = 0.5f;

    /// <summary>How much a rich commander prefers the stronger vehicle for its army, by price. It runs out of supply
    /// before money, and a light truck takes as much of that as a fighting vehicle.</summary>
    private const float RichTastePower = 0.35f;

    /// <summary>How much of its judgement a NORMAL commander uses: the odds are drawn toward each other by
    /// this power, so that it buys the second best more often than a CHALLENGING one.</summary>
    private const float NormalJudgement = 0.5f;

    /// <summary>The most of the army's guns that may be of one type, and how many of it are always allowed.</summary>
    private const float MaxShareOfOneGun = 0.34f;
    private const int MinGunsOfOneType = 2;

    private readonly List<(VehicleDefinition Definition, float Weight)> vehicleOdds = new();
    private readonly Dictionary<VehicleDefinition, int> vehiclesOwned = new();
    private readonly Dictionary<FactionHQ, Queue<VehicleDefinition>> recentVehicles = new();

    /// <summary>Why the last vehicle was drawn, for the log.</summary>
    private string vehicleReason = string.Empty;
    private VehicleDefinition? vehicleDrawn;

    /// <summary>The opposition was not seen but assumed. See <see cref="AssumeOpposition"/>.</summary>
    private bool oppositionAssumed;

    /// <summary>
    /// One vehicle for the army. Radar-guided launchers have a fund of their own (<see cref="TryBuySamLauncher"/>)
    /// and never come from here.
    /// </summary>
    /// <param name="hq">The buying side.</param>
    /// <param name="budget">The most it may cost.</param>
    /// <param name="plan">What a NORMAL commander leans toward. A CHALLENGING one goes by the opposition alone.</param>
    /// <param name="airDefenceOnly">For a base that is short of air defence.</param>
    private VehicleDefinition? Pick(FactionHQ hq, float budget, EnemyPlan plan, bool airDefenceOnly)
    {
        if (airDefenceOnly)
        {
            // Whatever is flying this minute, so the opposition doesn't come into it.
            return DrawVehicle(
                hq,
                "air defence",
                definition => CanJoinArmy(definition, budget) && IsAirDefence(definition)
                    ? definition.roleIdentity.antiAir * definition.roleIdentity.antiAir
                    : 0f);
        }

        return DrawVehicle(
            hq,
            oppositionAssumed ? "the army it expects" : "the enemy it has seen",
            definition => CanJoinArmy(definition, budget) ? WeighForArmy(definition, plan) : 0f);
    }

    private bool CanJoinArmy(VehicleDefinition definition, float budget)
    {
        return definition.value <= budget
            && IsCombatVehicle(definition)
            && !IsRadarGuidedAirDefence(definition)
            && !IsArtilleryCapped(definition)
            && !WaitsForRingGuns(definition)
            && !IsAirDefenceFull(definition);
    }

    private float WeighForArmy(VehicleDefinition definition, EnemyPlan plan)
    {
        // A CHALLENGING commander buys air defence to a count (see the review). It costs next to nothing,
        // rates a little against everything and never leaves the base, and one bought 117 of them as an army.
        if (counterBuying && IsAirDefence(definition))
        {
            return 0f;
        }

        ScoreAgainstOpposition(definition, out float offence, out float exposure);
        float weight = CounterWeight(offence, exposure, definition.value, CountOwnedType(definition.vehicleType))
            * Mathf.Pow(Mathf.Max(1f, definition.value), RichTastePower * dearLean);
        return counterBuying
            ? weight
            : Mathf.Pow(weight, NormalJudgement) * GetPlanWeight(plan, definition.vehicleType);
    }

    /// <summary>How many guns the army should have by now.</summary>
    private int GunsWanted()
    {
        return Mathf.Max(ChallengingMinArtillery, Mathf.CeilToInt(ownedCombat * ChallengingArtilleryShare));
    }

    /// <summary>
    /// True when the side has enough of this one gun. With the enemy far away a single long-range launcher can be
    /// the only gun that reaches, and it must not fill the army's whole share. A launcher that only fires at ships
    /// is worth one for each enemy ship that has been seen.
    /// </summary>
    private bool IsGunTypeFull(VehicleDefinition definition)
    {
        vehiclesOwned.TryGetValue(definition, out int owned);
        return owned >= (CommanderPackRules.FiresAtShipsOnly(definition)
            ? CountShipsSeen()
            : Mathf.Max(MinGunsOfOneType, Mathf.CeilToInt(GunsWanted() * MaxShareOfOneGun)));
    }

    private int CountShipsSeen()
    {
        int ships = 0;
        foreach (KeyValuePair<UnitDefinition, int> entry in opposition)
        {
            ships += entry.Key is ShipDefinition ? entry.Value : 0;
        }

        return ships;
    }

    /// <summary>One gun, by what it does against the opposition. Null when no gun is for sale.</summary>
    private VehicleDefinition? ChooseGun(FactionHQ hq)
    {
        return DrawVehicle(
            hq,
            "artillery",
            definition =>
            {
                if (definition.vehicleType != VehicleType.ART || !IsCombatVehicle(definition) || IsArtilleryCapped(definition))
                {
                    return 0f;
                }

                ScoreAgainstOpposition(definition, out float offence, out float exposure);
                return CounterWeight(offence, exposure, definition.value, 0) / PriceDamping(definition);
            });
    }

    /// <summary>One vehicle that can take a base. A poor commander looks for a cheap one.</summary>
    private VehicleDefinition? ChooseCaptureUnit(FactionHQ hq, float budget)
    {
        return DrawVehicle(
            hq,
            "taking bases",
            definition => definition.value <= budget && IsCombatVehicle(definition) && !IsAirDefence(definition)
                ? definition.captureStrength * definition.captureStrength / PriceDamping(definition)
                : 0f);
    }

    /// <summary>One mount that shoots down shells and rockets.</summary>
    private VehicleDefinition? ChooseCounterBatteryUnit(FactionHQ hq, float budget)
    {
        return DrawVehicle(
            hq,
            "shooting down shells",
            definition => definition.value <= budget && IsCounterBatteryDefence(definition)
                ? definition.roleIdentity.antiMissile * definition.roleIdentity.antiMissile / PriceDamping(definition)
                : 0f);
    }

    /// <summary>1 for a rich commander, and more the dearer the vehicle is for a poor one.</summary>
    private float PriceDamping(VehicleDefinition definition)
    {
        return Mathf.Pow(Mathf.Max(1f, definition.value), VehicleThriftPower * (1f - dearLean));
    }

    /// <summary>
    /// Draws a vehicle from everything the depot sells, by the odds <paramref name="judge"/> gives times how
    /// common the pack wants it and how new it would be to this army. Null when nothing scores.
    /// </summary>
    private VehicleDefinition? DrawVehicle(FactionHQ hq, string purpose, Func<VehicleDefinition, float> judge)
    {
        vehicleOdds.Clear();
        vehicleDrawn = null;
        float total = 0f;
        for (int i = 0; i < catalog.Count; i++)
        {
            VehicleDefinition definition = catalog[i];
            float weight = judge(definition);
            if (weight <= 0f)
            {
                continue;
            }

            weight *= CommanderPackRules.VehicleShare(definition, hq) * VehicleNovelty(hq, definition);
            if (weight > 0f)
            {
                vehicleOdds.Add((definition, weight));
                total += weight;
            }
        }

        float roll = Random.value * total;
        for (int i = 0; i < vehicleOdds.Count; i++)
        {
            (VehicleDefinition definition, float weight) = vehicleOdds[i];
            roll -= weight;
            if (roll <= 0f || i == vehicleOdds.Count - 1)
            {
                vehicleDrawn = definition;
                vehicleReason = $"for {purpose}, {weight / total:P0} odds among {vehicleOdds.Count}";
                return definition;
            }
        }

        return null;
    }

    /// <summary>Why this vehicle was bought, to end a log line with. Empty for one that was not drawn.</summary>
    private string DescribeChoice(VehicleDefinition definition)
    {
        return definition == vehicleDrawn ? $", {vehicleReason}" : string.Empty;
    }

    private float VehicleNovelty(FactionHQ hq, VehicleDefinition definition)
    {
        vehiclesOwned.TryGetValue(definition, out int owned);
        bool recent = recentVehicles.TryGetValue(hq, out Queue<VehicleDefinition> bought) && bought.Contains(definition);
        return (recent ? RecentVehicleWeight : 1f) / (1f + owned);
    }

    private void NoteVehiclePurchase(FactionHQ hq, VehicleDefinition definition)
    {
        NoteOwned(definition);
        NoteHiredPurchase(definition);
        if (!recentVehicles.TryGetValue(hq, out Queue<VehicleDefinition> bought))
        {
            bought = new Queue<VehicleDefinition>();
            recentVehicles[hq] = bought;
        }

        bought.Enqueue(definition);
        while (bought.Count > RecentVehiclePurchases)
        {
            bought.Dequeue();
        }
    }

    /// <summary>
    /// Before a side has seen any enemy vehicle it expects one of each that the enemy's convoys bring, which
    /// anyone knows about the other side.
    /// </summary>
    private void AssumeOpposition(FactionHQ opponent)
    {
        oppositionAssumed = false;
        foreach (UnitDefinition seen in opposition.Keys)
        {
            if (seen is VehicleDefinition)
            {
                return;
            }
        }

        oppositionAssumed = true;
        List<Faction.ConvoyGroup> groups = opponent.faction.GetConvoyGroups();
        for (int i = 0; i < groups.Count; i++)
        {
            foreach (Faction.ConvoyUnit unit in groups[i].Constituents)
            {
                if (unit.Type is VehicleDefinition definition && !opposition.ContainsKey(definition))
                {
                    opposition[definition] = 1;
                    oppositionWeight += OppositionWeight(definition);
                }
            }
        }
    }
}
