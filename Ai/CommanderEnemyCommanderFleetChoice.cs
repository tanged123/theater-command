using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace GroundControlRts;

/// <summary>
/// How a commander chooses a ship: by what its weapons do to the enemy units its side has seen, by what its
/// fleet already has, and with variety between ships that are about equally good.
/// </summary>
/// <remarks>
/// Weapons, armour, class and price come from the ship itself. Which side sails it, how rare it is and whether it
/// hunts submarines comes from <see cref="CommanderPackRules"/>, so a newly installed ship joins in by itself.
/// </remarks>
internal sealed partial class CommanderEnemyCommanderService
{
    /// <summary>What a carrier counts for in place of its own few weapons: it brings a runway to the front.</summary>
    private const float CarrierWorth = 0.7f;

    /// <summary>How much more a ship that finds submarines is wanted with one about, and how much less without.</summary>
    private const float HunterNeeded = 4f;
    private const float HunterIdle = 0.4f;

    private const int RecentHullPurchases = 6;
    private const float RecentHullWeight = 0.3f;

    /// <summary>How much each ship of a class makes the next of that class less wanted.</summary>
    private const float HullClassDamping = 0.8f;

    private readonly List<(ShipDefinition Definition, float Weight)> hullOdds = new();
    private readonly Dictionary<ShipDefinition, int> hullsOwned = new();
    private readonly Dictionary<FactionHQ, Queue<ShipDefinition>> recentHulls = new();
    private int submarinesOwned;

    /// <summary>The fleet under review is as large as it gets, so only a ship with superweapons may still join.</summary>
    private bool superHullsOnly;

    private static bool IsCarrier(ShipDefinition definition)
    {
        return definition.shipType is ShipType.CV or ShipType.LHA or ShipType.LFD;
    }

    /// <summary>
    /// Draws a ship from everything the dock may build, or null when nothing suits. The first call of a review
    /// needs <see cref="ReadOpposition"/> done for the same side.
    /// </summary>
    /// <param name="hq">The buying side.</param>
    /// <param name="budget">The most it may cost.</param>
    /// <param name="dockLevel">The level of the side's best dock.</param>
    /// <param name="fleetFull">True when only ships from destroyers up are still worth a place.</param>
    /// <param name="reason">Why it was drawn, for the log.</param>
    private ShipDefinition? DrawHull(FactionHQ hq, float budget, int dockLevel, bool fleetFull, out string reason)
    {
        reason = string.Empty;
        hullOdds.Clear();
        float total = 0f;
        bool submarines = CommanderPackRules.KnowsEnemySubmarines(hq);
        for (int i = 0; i < shipCatalog.Count; i++)
        {
            ShipDefinition definition = shipCatalog[i];
            if (definition.value > budget || !MayLaunch(hq, definition, dockLevel, fleetFull))
            {
                continue;
            }

            float weight = WeighHull(hq, definition, submarines);
            if (weight > 0f)
            {
                hullOdds.Add((definition, weight));
                total += weight;
            }
        }

        float roll = Random.value * total;
        for (int i = 0; i < hullOdds.Count; i++)
        {
            (ShipDefinition definition, float weight) = hullOdds[i];
            roll -= weight;
            if (roll <= 0f || i == hullOdds.Count - 1)
            {
                reason = $"{weight / total:P0} odds among {hullOdds.Count} against "
                    + (oppositionAssumed ? "the enemy it expects" : "the enemy it has seen");
                return definition;
            }
        }

        return null;
    }

    private bool MayLaunch(FactionHQ hq, ShipDefinition definition, int dockLevel, bool fleetFull)
    {
        return dockLevel > 0
            && !CommanderEconomyService.IsResearchLocked(hq, definition)
            && !CommanderUnitBanService.IsBanned(definition)
            && CommanderPackRules.InArsenal(definition, hq)
            && ShareOfFleet(definition, hq) > 0f
            && (definition.shipType < ShipType.LC || hullsByType[(int)ShipType.LC] + hullsByType[(int)ShipType.PB] < SmallCraftMax)
            && (!superHullsOnly || CommanderPackRules.IsSuperShip(definition))
            && (!fleetFull || CommanderPackRules.IsSuperShip(definition) || definition.shipType == ShipType.DDG || IsCarrier(definition))
            && (!IsCarrier(definition) || CountEscorts() >= NavalEscortsBeforeCarrier);
    }

    /// <summary>
    /// How often a side should field the ship compared with an ordinary one. One with superweapons comes after the
    /// research, and only while the side has no other.
    /// </summary>
    private float ShareOfFleet(ShipDefinition definition, FactionHQ hq)
    {
        return !CommanderPackRules.IsSuperShip(definition) ? CommanderPackRules.ShipShare(definition, hq)
            : WantsSuperShip(hq) ? 1f
            : 0f;
    }

    /// <summary>True once the side has done the research and has no such ship at sea.</summary>
    private bool WantsSuperShip(FactionHQ hq)
    {
        if (!CommanderEconomyService.HasProgramme(hq, CommanderProgramme.Superfleet))
        {
            return false;
        }

        foreach (ShipDefinition owned in hullsOwned.Keys)
        {
            if (CommanderPackRules.IsSuperShip(owned))
            {
                return false;
            }
        }

        return true;
    }

    private float WeighHull(FactionHQ hq, ShipDefinition definition, bool submarines)
    {
        ScoreAgainstOpposition(definition, out float offence, out float exposure);
        bool carrier = IsCarrier(definition);
        if (carrier)
        {
            offence = Mathf.Max(offence, CarrierWorth);
        }

        float weight = CounterWeight(offence, exposure, definition.value, 0);
        weight = counterBuying ? weight : Mathf.Pow(weight, NormalJudgement);
        if (CommanderPackRules.IsSubmarineHunter(definition))
        {
            weight *= submarines ? HunterNeeded : HunterIdle;
        }

        hullsOwned.TryGetValue(definition, out int owned);
        int sameClass = CommanderPackRules.IsSubmarine(definition)
            ? submarinesOwned
            : carrier ? CountCarriers() : hullsByType[(int)definition.shipType];
        bool recent = recentHulls.TryGetValue(hq, out Queue<ShipDefinition> bought) && bought.Contains(definition);
        return weight
            * ShareOfFleet(definition, hq)
            * (recent ? RecentHullWeight : 1f)
            / ((1f + owned) * (1f + (HullClassDamping * sameClass)));
    }

    private int CountCarriers()
    {
        return hullsByType[(int)ShipType.CV] + hullsByType[(int)ShipType.LHA] + hullsByType[(int)ShipType.LFD];
    }

    private void NoteHullPurchase(FactionHQ hq, ShipDefinition definition)
    {
        if (!recentHulls.TryGetValue(hq, out Queue<ShipDefinition> bought))
        {
            bought = new Queue<ShipDefinition>();
            recentHulls[hq] = bought;
        }

        bought.Enqueue(definition);
        while (bought.Count > RecentHullPurchases)
        {
            bought.Dequeue();
        }
    }
}
