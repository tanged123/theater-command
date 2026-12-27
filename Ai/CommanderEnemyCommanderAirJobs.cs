using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// How a commander judges aircraft for a purchase: what each is worth for the job, against what the enemy has
/// been seen flying, for the money there is, and with some variety between equals.
/// </summary>
internal sealed partial class CommanderEnemyCommanderService
{
    /// <summary>Anti-air weapon rating, summed over the pylons, that counts as fully armed.</summary>
    private const float FullAirArmament = 6f;

    /// <summary>The same for weapons against ground targets.</summary>
    private const float FullGroundArmament = 5f;

    private const float FullRadarMeters = 50000f;

    /// <summary>An aircraft at least this suited to bombing is worth saving money for.</summary>
    private const float BomberSuitability = 0.6f;

    /// <summary>With something this much better for the job within reach, the commander saves instead of settling.</summary>
    private const float SettleShare = 0.5f;

    /// <summary>How hard a poor commander looks at the price. A rich one ignores it.</summary>
    private const float ThriftPower = 0.6f;

    /// <summary>How much a rich commander leans to the dearer of two aircraft that suit equally.</summary>
    private const float RichPricePower = 0.3f;

    /// <summary>Launches by one side that count as recent, and how much less likely such a type is.</summary>
    private const int RecentLaunches = 6;
    private const float RecentWeight = 0.25f;

    /// <summary>Superplanes one side has up at once, and the seconds before it launches the next.</summary>
    private const int SuperplaneLimit = 2;
    private const float SuperplaneSeconds = 300f;

    private static readonly Dictionary<AircraftDefinition, float> GroundArmaments = new();

    private readonly List<float> airWeights = new();
    private readonly Dictionary<FactionHQ, Queue<AircraftDefinition>> recentLaunches = new();
    private readonly Dictionary<FactionHQ, float> nextSuperplaneAt = new();

    /// <summary>
    /// How well an aircraft does a job, 0 (not its job) to 1: what kind of aircraft it is, times how well its
    /// pylons and radar serve that job. With no job named it is the best of the three.
    /// </summary>
    private static float GetSuitability(AircraftDefinition definition, AirRole? role, bool bombing)
    {
        // Helicopters are bought by rules of their own (ChooseAirRole). Among them, armed ones come first.
        if (!CommanderAirCommandService.HasPlanePilot(definition) || role == AirRole.Transport)
        {
            return HelicopterShare(CommanderPackRules.JobsOf(definition));
        }

        return role switch
        {
            AirRole.Fighter => FighterSuitability(definition),
            AirRole.Strike => StrikeSuitability(definition, bombing),
            _ => Mathf.Max(
                FighterSuitability(definition),
                StrikeSuitability(definition, bombing: false),
                StrikeSuitability(definition, bombing: true)),
        };
    }

    private static float FighterSuitability(AircraftDefinition definition)
    {
        float share = FighterShare(CommanderPackRules.JobsOf(definition));
        float weapons = Mathf.Clamp01(GetInterceptorScore(definition) / FullAirArmament);
        float radar = Mathf.Clamp01(GetRadarRange(definition) / FullRadarMeters);
        return share * (0.4f + (0.4f * weapons) + (0.2f * radar));
    }

    private static float StrikeSuitability(AircraftDefinition definition, bool bombing)
    {
        CommanderPackRules.AirJobs jobs = CommanderPackRules.JobsOf(definition);
        if (Has(jobs, CommanderPackRules.AirJobs.SubmarineHunter))
        {
            // Only up for a choice while there is a submarine to hunt.
            return bombing ? 0f : 1f;
        }

        float weapons = Mathf.Clamp01(GetGroundArmament(definition) / FullGroundArmament);
        return (bombing ? BombingShare(jobs) : CloseSupportShare(jobs)) * (0.4f + (0.6f * weapons));
    }

    private static float FighterShare(CommanderPackRules.AirJobs jobs)
    {
        return Has(jobs, CommanderPackRules.AirJobs.Fighter) ? 1f
            : Has(jobs, CommanderPackRules.AirJobs.Light) ? 0.6f
            : Has(jobs, CommanderPackRules.AirJobs.Prop | CommanderPackRules.AirJobs.Drone) ? 0.35f
            : 0f;
    }

    private static float CloseSupportShare(CommanderPackRules.AirJobs jobs)
    {
        return Has(jobs, CommanderPackRules.AirJobs.Attack | CommanderPackRules.AirJobs.AttackHelo) ? 1f
            : Has(jobs, CommanderPackRules.AirJobs.Prop) ? 0.7f
            : Has(jobs, CommanderPackRules.AirJobs.Light) ? 0.6f
            : Has(jobs, CommanderPackRules.AirJobs.Fighter) ? 0.5f
            : Has(jobs, CommanderPackRules.AirJobs.Drone) ? 0.35f
            : 0f;
    }

    private static float BombingShare(CommanderPackRules.AirJobs jobs)
    {
        return Has(jobs, CommanderPackRules.AirJobs.Bomber) ? 1f
            : Has(jobs, CommanderPackRules.AirJobs.Attack | CommanderPackRules.AirJobs.Fighter) ? 0.5f
            : Has(jobs, CommanderPackRules.AirJobs.Light) ? 0.3f
            : 0f;
    }

    private static float HelicopterShare(CommanderPackRules.AirJobs jobs)
    {
        return Has(jobs, CommanderPackRules.AirJobs.AttackHelo | CommanderPackRules.AirJobs.SubmarineHunter) ? 1f
            : Has(jobs, CommanderPackRules.AirJobs.UtilityHelo) ? 0.6f
            : 0.3f;
    }

    private static bool Has(CommanderPackRules.AirJobs jobs, CommanderPackRules.AirJobs any)
    {
        return (jobs & any) != 0;
    }

    /// <summary>The best rating against ground targets each pylon offers, summed, like <see cref="GetInterceptorScore"/>.</summary>
    private static float GetGroundArmament(AircraftDefinition definition)
    {
        if (GroundArmaments.TryGetValue(definition, out float known))
        {
            return known;
        }

        float total = 0f;
        HardpointSet[]? sets = definition.unitPrefab != null
            ? definition.unitPrefab.GetComponent<Aircraft>()?.weaponManager?.hardpointSets
            : null;
        for (int i = 0; sets != null && i < sets.Length; i++)
        {
            float best = 0f;
            List<WeaponMount>? options = sets[i].weaponOptions;
            for (int m = 0; options != null && m < options.Count; m++)
            {
                WeaponInfo? info = options[m]?.info;
                if (info != null && !info.nuclear && !info.gun && !CommanderPackRules.IsOversized(options[m]))
                {
                    best = Mathf.Max(best, info.effectiveness.antiSurface);
                }
            }

            total += best;
        }

        GroundArmaments[definition] = total;
        return total;
    }

    /// <summary>
    /// How strong the enemy aircraft this side has seen are for its fighters to meet, 0 (none, or only helicopters
    /// and trainers) to 1.
    /// </summary>
    private static float ReadAirThreat(FactionHQ hq)
    {
        float threat = 0f;
        foreach (KeyValuePair<PersistentID, TrackingInfo> entry in hq.trackingDatabase)
        {
            if (entry.Value.TryGetUnit(out Unit unit)
                && unit is Aircraft { disabled: false } aircraft
                && !ReferenceEquals(unit.NetworkHQ, hq)
                && aircraft.definition != null
                && CommanderAirCommandService.HasPlanePilot(aircraft.definition))
            {
                threat = Mathf.Max(threat, FighterSuitability(aircraft.definition));
            }
        }

        return threat;
    }

    /// <summary>
    /// Pins the point of the scoring: a plane built for a job beats a trainer at it whichever mod it comes from,
    /// and nothing is sent on a job it can't do.
    /// </summary>
    private static void CheckAirJobs()
    {
        bool sane = FighterShare(CommanderPackRules.AirJobs.Fighter) > FighterShare(CommanderPackRules.AirJobs.Light)
            && FighterShare(CommanderPackRules.AirJobs.Attack) == 0f
            && FighterShare(CommanderPackRules.AirJobs.Support) == 0f
            && CloseSupportShare(CommanderPackRules.AirJobs.Attack) > CloseSupportShare(CommanderPackRules.AirJobs.Light)
            && CloseSupportShare(CommanderPackRules.AirJobs.Transport) == 0f
            && BombingShare(CommanderPackRules.AirJobs.Bomber) >= BomberSuitability
            && BombingShare(CommanderPackRules.AirJobs.Prop) == 0f;
        if (!sane)
        {
            CommanderPlugin.Log.LogError("Aircraft job self-check FAILED.");
        }
    }

    /// <summary>Whether the pack's rules let this side fly one more of the type now. Needs <c>airframesOwned</c>.</summary>
    private bool IsAllowedByPack(FactionHQ hq, AircraftDefinition definition)
    {
        if (!CommanderPackRules.MayFly(definition, hq)
            || !CommanderPackRules.IsRankReached(definition, GetAirRoster(hq)))
        {
            return false;
        }

        if (CommanderPackRules.IsSubmarineHunter(definition) && !CommanderPackRules.KnowsEnemySubmarines(hq))
        {
            return false;
        }

        if (CommanderPackRules.IsSuperplane(definition))
        {
            return HasRoomForSuperplane(hq);
        }

        if (CommanderPackRules.UseOf(definition) != CommanderPackRules.AirUse.Rare)
        {
            return true;
        }

        // Rare types come as one squadron at a time: a new one waits until all of it fits.
        airframesOwned.TryGetValue(definition, out int flying);
        int rare = 0;
        foreach (KeyValuePair<AircraftDefinition, int> owned in airframesOwned)
        {
            rare += CommanderPackRules.UseOf(owned.Key) == CommanderPackRules.AirUse.Rare ? owned.Value : 0;
        }

        int room = CommanderPackRules.RareLimit(GetAirborneLimit()) - rare;
        return flying < CommanderPackRules.RareSquadron
            && room >= (flying > 0 ? 1 : CommanderPackRules.RareSquadron);
    }

    private bool HasRoomForSuperplane(FactionHQ hq)
    {
        if (nextSuperplaneAt.TryGetValue(hq, out float next) && Time.timeSinceLevelLoad < next)
        {
            return false;
        }

        int flying = 0;
        foreach (KeyValuePair<AircraftDefinition, int> owned in airframesOwned)
        {
            flying += CommanderPackRules.IsSuperplane(owned.Key) ? owned.Value : 0;
        }

        return flying < SuperplaneLimit;
    }

    /// <summary>
    /// The odds of one candidate. Being suited counts more on a harder commander and against strong enemy
    /// aircraft, the price counts while money is short, and every one already flying or launched lately makes
    /// way for another type.
    /// </summary>
    private float WeighCandidate(FactionHQ hq, AircraftDefinition definition, float suitability, float threat, float thrift)
    {
        float judgement = (IsChallenging(hq) ? 2f : 1f) + threat;
        float weight = Mathf.Pow(Mathf.Clamp01(suitability), judgement);
        if (thrift > 0f && hq.GetUnitSupply(definition) <= 0)
        {
            weight /= Mathf.Pow(Mathf.Max(1f, CommanderEconomyService.PriceOf(definition)), thrift);
        }

        // The ceiling runs out before the money does, so a rich commander leans to the dearer of two equals.
        if (thrift <= 0f)
        {
            weight *= Mathf.Pow(Mathf.Max(1f, CommanderEconomyService.PriceOf(definition)), RichPricePower);
        }

        airframesOwned.TryGetValue(definition, out int flying);
        if (CommanderPackRules.UseOf(definition) == CommanderPackRules.AirUse.Rare && flying == 0)
        {
            weight *= CommanderPackRules.RareWeight;
        }

        weight /= 1f + (2f * flying);
        return recentLaunches.TryGetValue(hq, out Queue<AircraftDefinition> recent) && recent.Contains(definition)
            ? weight * RecentWeight
            : weight;
    }

    /// <summary>Draws one of the candidates by its odds. <paramref name="reason"/> says why, for the log.</summary>
    private AircraftDefinition? PickCandidate(
        FactionHQ hq, AirRole? role, bool bombing, bool antiShip, float wealthSteps, out Airbase? field, out string reason)
    {
        field = null;
        reason = string.Empty;
        float threat = role == AirRole.Fighter ? ReadAirThreat(hq) : 0f;
        float thrift = ThriftPower * (1f - Mathf.Clamp01(wealthSteps / DearAirframeDecades));
        airWeights.Clear();
        float total = 0f;
        for (int i = 0; i < airCandidates.Count; i++)
        {
            AircraftDefinition definition = airCandidates[i].Definition;
            float suitability = antiShip ? 1f : GetSuitability(definition, role, bombing);
            float weight = WeighCandidate(hq, definition, suitability, threat, thrift);
            airWeights.Add(weight);
            total += weight;
        }

        float roll = Random.value * total;
        for (int i = 0; i < airCandidates.Count; i++)
        {
            roll -= airWeights[i];
            if (roll > 0f && i < airCandidates.Count - 1)
            {
                continue;
            }

            AircraftDefinition choice = airCandidates[i].Definition;
            field = airCandidates[i].Field;
            string job = antiShip ? "ships" : role == AirRole.Fighter ? "air combat" : role == AirRole.Strike ? (bombing ? "bombing" : "strikes") : "any job";
            reason = $"for {job}, suited {GetSuitability(choice, role, bombing):0.00}, "
                + $"{(total > 0f ? airWeights[i] / total : 1f):P0} odds among {airCandidates.Count}"
                + (threat > 0f ? $", enemy fighters seen up to {threat:0.00}" : string.Empty);
            return choice;
        }

        return null;
    }

    private void NoteLaunch(FactionHQ hq, AircraftDefinition definition)
    {
        if (CommanderPackRules.IsSuperplane(definition))
        {
            nextSuperplaneAt[hq] = Time.timeSinceLevelLoad + SuperplaneSeconds;
        }

        if (!recentLaunches.TryGetValue(hq, out Queue<AircraftDefinition> recent))
        {
            recent = new Queue<AircraftDefinition>();
            recentLaunches[hq] = recent;
        }

        recent.Enqueue(definition);
        while (recent.Count > RecentLaunches)
        {
            recent.Dequeue();
        }
    }
}
