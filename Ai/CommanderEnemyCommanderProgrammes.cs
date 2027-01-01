using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// Which programme of the tech tree an AI commander, or the player's assist, works on next. There is no fixed order:
/// it weighs what the enemy has shown, what its own bases can launch and what it can pay for.
/// </summary>
internal sealed partial class CommanderEnemyCommanderService
{
    /// <summary>What counts of the best programme that a programme leads to.</summary>
    private const float LeadsToShare = 0.5f;

    /// <summary>This many kinds of units make a programme worth its full weight.</summary>
    private const int EnoughKinds = 3;

    /// <summary>A side counts on this many minutes of income when it asks what it could afford.</summary>
    private const float AffordMinutes = 5f;

    /// <summary>What is left of a programme's weight while the side can't pay for a single unit of it.</summary>
    private const float TooDearFactor = 0.2f;

    /// <summary>
    /// What a programme counts in an area the side has done nothing in yet. Each share of all its programmes that lies in the area
    /// takes as much off, so that a side with nothing but fighters turns to its tanks.
    /// </summary>
    private const float NewAreaFactor = 1.5f;

    /// <summary>How far a commander's own taste moves a weight, either way.</summary>
    private const float Taste = 0.2f;

    private static readonly List<AircraftDefinition> ProgrammeAircraft = new();
    private static readonly List<VehicleDefinition> ProgrammeVehicles = new();

    /// <summary>For each programme, how many kinds of units the side could field, and the price of the cheapest.</summary>
    private readonly (int Kinds, float Cheapest)[] programmeUnits = new (int, float)[CommanderProgrammes.Count];

    /// <summary>The programme <paramref name="hq"/> should work on next, or null when nothing is worth it.</summary>
    internal static CommanderProgramme? ChooseProgramme(FactionHQ hq)
    {
        if (Instance == null || !CommanderVictoryService.TryGetHomeBase(hq, out Airbase home))
        {
            return null;
        }

        FactionHQ? opponent = CommanderBaseScope.FindOpponent(hq, home.center.GlobalPosition());
        return Instance.ChooseProgramme(hq, opponent == null ? default : ReadForce(opponent, hq));
    }

    /// <summary>How much a programme is worth against what the enemy has shown, before what the side itself can do with it.</summary>
    private static float WeighProgramme(CommanderProgramme programme, in ForceRead enemy, EnemyPlan plan)
    {
        float seen = Mathf.Max(1f, enemy.Aircraft + enemy.Ground + enemy.Ships);
        float air = enemy.Aircraft / seen;
        float ground = enemy.Ground / seen;
        float sea = enemy.Ships / seen;
        float armour = enemy.Armour / seen;
        float airDefence = enemy.AirDefence / seen;
        float weight = programme switch
        {
            CommanderProgramme.BattleTanks or CommanderProgramme.HeavyArmour => 1f + (0.6f * ground),
            CommanderProgramme.FieldArtillery or CommanderProgramme.LongRangeFires => 0.8f + ground + airDefence,
            CommanderProgramme.Superguns => 0.5f + airDefence,
            CommanderProgramme.RadarSams => 0.9f + (1.8f * air),
            CommanderProgramme.LayeredDefence => 0.7f + (1.8f * air),
            CommanderProgramme.FrontlineFighters or CommanderProgramme.ModernFighters or CommanderProgramme.AirDominance => 1.1f + (1.4f * air),
            CommanderProgramme.StrikeWing => 1f + (0.8f * armour) + (0.6f * sea),
            CommanderProgramme.Bombers or CommanderProgramme.HeavyBombers => 1f + (0.5f * ground) + (0.6f * sea),
            CommanderProgramme.AirSupport or CommanderProgramme.AirliftAndJamming => 0.5f + (0.8f * airDefence),
            CommanderProgramme.Superplanes => 3.2f,
            CommanderProgramme.Escorts or CommanderProgramme.SurfaceFleet => 0.8f + (1.6f * sea),
            CommanderProgramme.Submarines or CommanderProgramme.MissileSubmarines => 0.6f + (1.6f * sea),
            CommanderProgramme.Carriers or CommanderProgramme.BattleLine => 0.7f + sea,
            CommanderProgramme.Superfleet => 2.4f + (1.6f * sea),
            CommanderProgramme.TacticalNuclear or CommanderProgramme.StrategicNuclear => 0.5f,
            CommanderProgramme.ReconSatellites or CommanderProgramme.LaunchSite => 0.5f,
            CommanderProgramme.StrikeSatellites => 1.6f,
            CommanderProgramme.InfantrySupport => 0.9f + (0.5f * ground),
            CommanderProgramme.MissileTeams => 0.9f + (0.8f * armour) + (0.8f * air),
            _ => 0f,
        };
        bool suitsPlan = plan switch
        {
            EnemyPlan.Spearhead => programme is CommanderProgramme.BattleTanks or CommanderProgramme.HeavyArmour,
            EnemyPlan.FireSupport => programme is CommanderProgramme.FieldArtillery or CommanderProgramme.LongRangeFires,
            EnemyPlan.AirDefence => programme is CommanderProgramme.RadarSams or CommanderProgramme.LayeredDefence,
            _ => false,
        };
        return suitsPlan ? weight * 1.5f : weight;
    }

    private CommanderProgramme? ChooseProgramme(FactionHQ hq, ForceRead enemy)
    {
        float means = hq.factionFunds + (AffordMinutes * CommanderEconomyService.GetEnemyIncomePerMinute(hq));
        CountProgrammeUnits(hq);
        EnemyPlan plan = GetPlan(hq);
        CommanderProgramme? best = null;
        float bestScore = 0f;
        for (int i = 0; i < CommanderProgrammes.Count; i++)
        {
            CommanderProgramme programme = (CommanderProgramme)i;
            CommanderProgramme[] needs = CommanderProgrammes.Of(programme).Needs;
            if (CommanderEconomyService.HasProgramme(hq, programme)
                || !CommanderEconomyService.IsProgrammeOffered(programme)
                || !(needs.Length == 0 || needs.Any(need => CommanderEconomyService.HasProgramme(hq, need))))
            {
                continue;
            }

            float minutes = CommanderEconomyService.GetSecondsLeft(hq, new[] { programme }) / 60f;
            float score = Worth(programme) * (NewAreaFactor - ShareOfArea(programme)) / Mathf.Sqrt(Mathf.Max(0.5f, minutes));
            if (score > bestScore)
            {
                best = programme;
                bestScore = score;
            }
        }

        if (best is CommanderProgramme chosen)
        {
            CommanderPlugin.Log.LogInfo(
                $"Research ({hq.faction.name}): chose {CommanderProgrammes.Of(chosen).Name} ({bestScore:0.00}) after seeing "
                    + $"{enemy.Aircraft} aircraft, {enemy.Ground} vehicles and {enemy.Ships} ships.");
        }

        return best;

        // Its own weight, and half of the best one it leads to: a dull step on the way to something good is worth taking.
        float Worth(CommanderProgramme programme)
        {
            float further = 0f;
            for (int i = 0; i < CommanderProgrammes.Count; i++)
            {
                CommanderProgramme next = (CommanderProgramme)i;
                if (CommanderProgrammes.Of(next).Needs.Contains(programme) && !CommanderEconomyService.HasProgramme(hq, next) && CommanderEconomyService.IsProgrammeOffered(next))
                {
                    further = Mathf.Max(further, Worth(next));
                }
            }

            float taste = Mathf.Lerp(1f - Taste, 1f + Taste, CommanderEconomyService.GetProgrammeTaste(hq, programme));
            return (WeighProgramme(programme, enemy, plan) * UseOf(programme) * taste) + (LeadsToShare * further);
        }

        // How much of what the side has researched lies in the same area.
        float ShareOfArea(CommanderProgramme programme)
        {
            int all = 0;
            int same = 0;
            for (int i = 0; i < CommanderProgrammes.Count; i++)
            {
                CommanderProgrammes.Info info = CommanderProgrammes.Of((CommanderProgramme)i);
                if (info.Tier > 1 && CommanderEconomyService.HasProgramme(hq, (CommanderProgramme)i))
                {
                    all++;
                    same += info.Area == CommanderProgrammes.Of(programme).Area ? 1 : 0;
                }
            }

            return all == 0 ? 0f : (float)same / all;
        }

        float UseOf(CommanderProgramme programme)
        {
            switch (programme)
            {
                case CommanderProgramme.ReconSatellites:
                    return 1f;
                case CommanderProgramme.TacticalNuclear or CommanderProgramme.StrategicNuclear:
                    return means >= CommanderSettings.EnrichmentPlantCost * 2f ? 1f : TooDearFactor;
                case CommanderProgramme.LaunchSite or CommanderProgramme.StrikeSatellites:
                    return means >= CommanderLaunchService.SitePrice + CommanderLaunchService.StrikePrice ? 1f : TooDearFactor;
            }

            (int kinds, float cheapest) = programmeUnits[(int)programme];
            return kinds == 0 ? 0f
                : Mathf.Lerp(0.6f, 1f, (kinds - 1f) / (EnoughKinds - 1f)) * (cheapest <= means ? 1f : TooDearFactor);
        }
    }

    /// <summary>What the side could field of each programme once it has it: aircraft its airfields launch, vehicles its
    /// faction has, and ships only while it has a dock.</summary>
    private void CountProgrammeUnits(FactionHQ hq)
    {
        for (int i = 0; i < programmeUnits.Length; i++)
        {
            programmeUnits[i] = (0, float.MaxValue);
        }

        CollectLaunchable(hq, ProgrammeAircraft);
        foreach (AircraftDefinition definition in ProgrammeAircraft)
        {
            if (CommanderPackRules.IsBoat(definition) || (CommanderPackRules.MayEverFly(definition, hq) && CommanderAirCommandService.CanAiFly(definition)))
            {
                Count(definition, CommanderEconomyService.AirframePriceOf(definition, hq));
            }
        }

        CommanderGameAccess.CollectFactionVehicleDefinitions(ProgrammeVehicles, hq);
        foreach (VehicleDefinition definition in ProgrammeVehicles)
        {
            if (!CommanderUnitBanService.IsBanned(definition) && CommanderPackRules.IsForSide(definition, hq))
            {
                Count(definition, definition.value);
            }
        }

        if (CommanderEconomyService.GetShipDockLevel(hq) <= 0)
        {
            return;
        }

        RefreshShipCatalog();
        foreach (ShipDefinition definition in shipCatalog)
        {
            if (!CommanderUnitBanService.IsBanned(definition)
                && CommanderPackRules.InArsenal(definition, hq)
                && (CommanderPackRules.IsSuperShip(definition) || CommanderPackRules.ShipShare(definition, hq) > 0f))
            {
                Count(definition, CommanderEconomyService.ShipPriceOf(definition, hq));
            }
        }

        void Count(UnitDefinition definition, float price)
        {
            if (CommanderEconomyService.GetRequiredProgramme(definition) is CommanderProgramme programme)
            {
                (int kinds, float cheapest) = programmeUnits[(int)programme];
                programmeUnits[(int)programme] = (kinds + 1, Mathf.Min(cheapest, price));
            }
        }
    }
}
