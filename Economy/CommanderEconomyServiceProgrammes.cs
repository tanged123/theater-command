using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// What each side has done of the tech tree (<see cref="CommanderProgrammes"/>) and what it works on: one programme at
/// a time, in the order it queued them. The labs that make research points for the upgrades carry the tree as well,
/// and neither slows the other down. The host works it on and copies a guest's own side to the guest.
/// </summary>
internal sealed partial class CommanderEconomyService
{
    /// <summary>What Nuclear Deterrence leaves of the time for the nuclear programmes.</summary>
    private const float DeterrenceFactor = 0.5f;

    /// <summary>A side that has picked nothing by then is told once.</summary>
    private const float IdleReminderSeconds = 45f;

    /// <summary>How long an AI commander that found nothing worth researching waits before it looks again.</summary>
    private const float AiPickSeconds = 15f;

    /// <summary>How long the assist leaves the choice to a player who has just taken something off the queue.</summary>
    private const float PlayerPickSeconds = 60f;

    /// <summary>A standing launcher worth less than this in the game is a light one that needs no programme.</summary>
    private const float StandingSamPrice = 5f;
    private const float StandingLongRangeSamPrice = 14f;

    /// <summary>
    /// The upgrades that once opened units. They come with a programme now, so that everything that stands on them in
    /// the upgrade tree, the doctrines above all, goes on as it did.
    /// </summary>
    private static readonly Dictionary<CommanderTech, CommanderProgramme> GrantedBy = new()
    {
        [CommanderTech.MobileArtillery] = CommanderProgramme.FieldArtillery,
        [CommanderTech.RocketArtillery] = CommanderProgramme.FieldArtillery,
        [CommanderTech.BallisticMissiles] = CommanderProgramme.LongRangeFires,
        [CommanderTech.FireControlNetworks] = CommanderProgramme.RadarSams,
        [CommanderTech.RadarGuidedSams] = CommanderProgramme.RadarSams,
        [CommanderTech.StratolanceProgramme] = CommanderProgramme.RadarSams,
        [CommanderTech.EnrichmentProgramme] = CommanderProgramme.TacticalNuclear,
        [CommanderTech.TacticalClearance] = CommanderProgramme.TacticalNuclear,
        [CommanderTech.StrategicClearance] = CommanderProgramme.StrategicNuclear,
        [CommanderTech.SatelliteReconnaissance] = CommanderProgramme.ReconSatellites,
        [CommanderTech.SuperweaponProgramme] = CommanderProgramme.Superguns,
        [CommanderTech.OrbitalProgramme] = CommanderProgramme.LaunchSite,
    };

    /// <summary>Which programme each unit needs. Emptied whenever the prices are read again, because they decide it.</summary>
    private static readonly Dictionary<UnitDefinition, CommanderProgramme?> ProgrammeOfUnit = new();

    private float researchSince = -1f;
    private bool idleReminderDone;

    /// <summary>Whether a programme exists in this match. Rockets need Star Front, and infantry needs NO Infantry.</summary>
    internal static bool IsProgrammeOffered(CommanderProgramme programme)
    {
        return programme switch
        {
            CommanderProgramme.LaunchSite or CommanderProgramme.StrikeSatellites => CommanderStarFront.IsLinked,
            CommanderProgramme.InfantrySupport or CommanderProgramme.MissileTeams => CommanderInfantry.Exists,
            _ => true,
        };
    }

    /// <summary>True once <paramref name="hq"/> has finished the programme; the first tier is there from the start.
    /// With research off nobody has more than that, though nothing is locked either.</summary>
    internal static bool HasProgramme(FactionHQ? hq, CommanderProgramme programme)
    {
        return CommanderProgrammes.Of(programme).Tier <= 1
            || (ResearchEnabled
                && hq != null
                && Instance != null
                && Instance.research.TryGetValue(hq, out ResearchState state)
                && state.Programmes.Done[(int)programme]);
    }

    /// <summary>True while <paramref name="hq"/> may not field what the programme opens. Never with research off or in
    /// a draft, where nothing is researched.</summary>
    internal static bool IsProgrammeLocked(FactionHQ? hq, CommanderProgramme programme)
    {
        return ResearchEnabled && !CommanderDraftService.IsDraftMission && !HasProgramme(hq, programme);
    }

    /// <summary>True while <paramref name="hq"/> still has to finish the programme <paramref name="definition"/> needs.</summary>
    internal static bool IsResearchLocked(FactionHQ? hq, UnitDefinition definition)
    {
        return GetRequiredProgramme(definition) is CommanderProgramme programme && IsProgrammeLocked(hq, programme);
    }

    /// <summary>The programme that opens a unit or a building, or null for a building that needs none.</summary>
    internal static CommanderProgramme? GetRequiredProgramme(UnitDefinition definition)
    {
        if (!ProgrammeOfUnit.TryGetValue(definition, out CommanderProgramme? programme))
        {
            programme = PlaceUnit(definition);
            ProgrammeOfUnit[definition] = programme;
        }

        return programme;
    }

    /// <summary>The programme that brings an upgrade with it, or null for one that is researched by itself.</summary>
    internal static CommanderProgramme? GetGrantingProgramme(CommanderTech tech)
    {
        return GrantedBy.TryGetValue(tech, out CommanderProgramme programme) ? programme : null;
    }

    /// <summary>Lab minutes a minute of <paramref name="hq"/>, as the host last counted its labs.</summary>
    internal static float GetProgrammeSpeed(FactionHQ? hq)
    {
        return CommanderNetwork.IsGuest && ProgrammesOf(hq) is ProgrammeState state ? state.Speed : CommanderProgrammes.SpeedOf(CountResearchLabs(hq));
    }

    /// <summary>True for a programme that takes <paramref name="hq"/> less time because an enemy has it already.</summary>
    internal static bool IsCatchingUp(FactionHQ? hq, CommanderProgramme programme)
    {
        return ProgrammesOf(hq) is ProgrammeState state && state.EnemyHas[(int)programme];
    }

    /// <summary>Seconds one lab takes for the whole programme.</summary>
    internal static float GetProgrammeSeconds(FactionHQ? hq, CommanderProgramme programme)
    {
        float setting = CommanderNetwork.IsGuest && ProgrammesOf(hq) is ProgrammeState state ? state.Setting : CommanderSettings.ResearchSpeed;
        bool nuclear = programme is CommanderProgramme.TacticalNuclear or CommanderProgramme.StrategicNuclear;
        return CommanderProgrammes.MinutesOf(programme) * 60f
            / Mathf.Max(0.1f, setting)
            * (IsCatchingUp(hq, programme) ? CommanderProgrammes.CatchUpFactor : 1f)
            * (nuclear ? If(hq, CommanderTech.NuclearDeterrence, DeterrenceFactor) : 1f);
    }

    /// <summary>How much of the programme is done, from 0 to 1. A guest runs the host's last figure on.</summary>
    internal static float GetProgrammeProgress(FactionHQ? hq, CommanderProgramme programme)
    {
        if (HasProgramme(hq, programme))
        {
            return 1f;
        }

        if (ProgrammesOf(hq) is not ProgrammeState state)
        {
            return 0f;
        }

        float worked = state.Worked[(int)programme];
        if (CommanderNetwork.IsGuest && state.Queue.Count > 0 && state.Queue[0] == programme)
        {
            worked += (Time.time - state.ReceivedAt) * state.Speed / GetProgrammeSeconds(hq, programme);
        }

        return Mathf.Clamp01(worked);
    }

    /// <summary>Seconds until <paramref name="hq"/> has finished all of <paramref name="programmes"/> with the labs it has now.</summary>
    internal static float GetSecondsLeft(FactionHQ? hq, IEnumerable<CommanderProgramme> programmes)
    {
        return programmes.Sum(programme => GetProgrammeSeconds(hq, programme) * (1f - GetProgrammeProgress(hq, programme)))
            / GetProgrammeSpeed(hq);
    }

    /// <summary>The programmes <paramref name="hq"/> has queued. The first one is being worked on.</summary>
    internal static IReadOnlyList<CommanderProgramme> GetProgrammeQueue(FactionHQ? hq)
    {
        return ProgrammesOf(hq) is ProgrammeState state ? state.Queue : Array.Empty<CommanderProgramme>();
    }

    /// <summary>What <paramref name="hq"/> still has to queue for <paramref name="programme"/>, itself included, in order.
    /// Empty once it is done or queued.</summary>
    internal static List<CommanderProgramme> GetProgrammePath(FactionHQ? hq, CommanderProgramme programme)
    {
        IReadOnlyList<CommanderProgramme> queue = GetProgrammeQueue(hq);
        return CommanderProgrammes.PathTo(programme, step => HasProgramme(hq, step) || queue.Contains(step));
    }

    /// <summary>Seconds until <paramref name="hq"/> has the programme if it is queued now, after all that is queued already.</summary>
    internal static float GetSecondsUntil(FactionHQ? hq, CommanderProgramme programme)
    {
        IReadOnlyList<CommanderProgramme> queue = GetProgrammeQueue(hq);
        IEnumerable<CommanderProgramme> before = queue.Contains(programme)
            ? queue.TakeWhile(step => step != programme).Append(programme)
            : queue.Concat(GetProgrammePath(hq, programme));
        return GetSecondsLeft(hq, before);
    }

    /// <summary>How much <paramref name="hq"/>'s commander likes a programme, from 0 to 1. Drawn once a match, so that
    /// no two matches go the same way.</summary>
    internal static float GetProgrammeTaste(FactionHQ hq, CommanderProgramme programme)
    {
        return Instance == null ? 0.5f : Instance.GetResearchState(hq).Programmes.Taste[(int)programme];
    }

    /// <summary>
    /// Checks the tree at plugin load: one entry a programme, needs of a lower tier in the same area, everything
    /// reachable, and lab speeds that rise and never reach twice one lab.
    /// </summary>
    internal static void CheckProgrammes()
    {
        List<string> faults = new();
        for (int i = 0; i < CommanderProgrammes.Count; i++)
        {
            CommanderProgramme programme = (CommanderProgramme)i;
            CommanderProgrammes.Info info = CommanderProgrammes.Of(programme);
            if (info.Tier is < 1 or > CommanderProgrammes.TopTier || info.Area < 0 || info.Area >= CommanderProgrammes.AreaNames.Length)
            {
                faults.Add($"{info.Name}: tier or area out of range");
            }

            if (info.Needs.Any(need => CommanderProgrammes.Of(need).Tier >= info.Tier || CommanderProgrammes.Of(need).Area != info.Area))
            {
                faults.Add($"{info.Name}: needs something later, or of another area");
            }

            if (CommanderSymbols.Programme(info.Symbol) == null)
            {
                faults.Add($"{info.Name}: no symbol");
            }
        }

        for (int labs = 0; labs < 10; labs++)
        {
            if (CommanderProgrammes.SpeedOf(labs + 1) <= CommanderProgrammes.SpeedOf(labs) || CommanderProgrammes.SpeedOf(labs) >= CommanderProgrammes.TopSpeed)
            {
                faults.Add($"the speed with {labs} labs is wrong");
            }
        }

        foreach (string fault in faults)
        {
            CommanderPlugin.Log.LogError($"Tech tree self-check FAILED: {fault}.");
        }
    }

    /// <summary>The button of the tree: queues a programme, and whatever it needs first, here or on the host.</summary>
    internal void StartProgramme(CommanderProgramme programme)
    {
        if (CommanderNetwork.Forward("programme.start", CommanderNetwork.Num((int)programme)))
        {
            StatusText = CommanderNetwork.HostHasMod ? $"Queuing {CommanderProgrammes.Of(programme).Name}." : CommanderNetwork.HostMissingReason;
            return;
        }

        if (CommanderGameAccess.GetLocalHq() is FactionHQ hq)
        {
            TryStartProgramme(hq, programme);
        }
    }

    /// <summary>Takes a programme off the queue, with those that wait on it. What is done of it stays done.</summary>
    internal void CancelProgramme(CommanderProgramme programme)
    {
        if (CommanderNetwork.Forward("programme.cancel", CommanderNetwork.Num((int)programme)))
        {
            StatusText = CommanderNetwork.HostHasMod ? "Cancelling." : CommanderNetwork.HostMissingReason;
            return;
        }

        if (CommanderGameAccess.GetLocalHq() is FactionHQ hq)
        {
            CancelProgramme(hq, programme);
        }
    }

    private static ProgrammeState? ProgrammesOf(FactionHQ? hq)
    {
        return hq != null && Instance != null && Instance.research.TryGetValue(hq, out ResearchState state) ? state.Programmes : null;
    }

    /// <summary>True when what <paramref name="programme"/> needs is done, or in <paramref name="before"/>.</summary>
    private static bool IsOpen(FactionHQ? hq, CommanderProgramme programme, ICollection<CommanderProgramme> before)
    {
        CommanderProgramme[] needs = CommanderProgrammes.Of(programme).Needs;
        return needs.Length == 0 || needs.Any(need => HasProgramme(hq, need) || before.Contains(need));
    }

    private static CommanderProgramme? PlaceUnit(UnitDefinition definition)
    {
        float price = AuthoredValues.TryGetValue(definition, out float authored) ? authored : definition.value;
        return definition switch
        {
            AircraftDefinition aircraft => CommanderProgrammes.PlaceAircraft(new CommanderProgrammes.AircraftFacts(
                aircraft.aircraftParameters != null ? aircraft.aircraftParameters.rankRequired : 0,
                price,
                CommanderPackRules.JobsOf(aircraft),
                CommanderAirCommandService.IsRotaryAirframe(aircraft),
                CommanderPackRules.UseOf(aircraft) == CommanderPackRules.AirUse.AceOnly,
                CommanderPackRules.IsSuperplane(aircraft),
                CommanderPackRules.IsBoat(aircraft))),
            ShipDefinition ship => CommanderProgrammes.PlaceShip(ship.shipType, CommanderPackRules.IsSuperShip(ship), CommanderPackRules.IsSubmarine(ship), price),
            VehicleDefinition when CommanderInfantry.IsSquad(definition) => CommanderInfantry.Programme(definition),
            VehicleDefinition vehicle => CommanderProgrammes.PlaceVehicle(new CommanderProgrammes.VehicleFacts(
                vehicle.vehicleType,
                price,
                CommanderPriceScale.IsNuclear(vehicle),
                Carries<Laser>(vehicle),
                CommanderEnemyCommanderService.IsFireControlVehicle(vehicle),
                Carries<JammingPod>(vehicle))),
            BuildingDefinition building when CommanderPriceScale.IsSuperweapon(building) => CommanderProgramme.Superguns,
            BuildingDefinition building when IsEnrichmentPlant(building) => CommanderProgramme.TacticalNuclear,
            BuildingDefinition { buildingType: BuildingType.DEF } building when price >= StandingSamPrice && CommanderPriceScale.IsLauncher(building)
                => price >= StandingLongRangeSamPrice ? CommanderProgramme.LayeredDefence : CommanderProgramme.RadarSams,
            _ => null,
        };

        static bool Carries<T>(UnitDefinition unit)
            where T : Component
        {
            return unit.unitPrefab != null && unit.unitPrefab.GetComponentInChildren<T>(true) != null;
        }
    }

    /// <summary>What the radio may call a finished programme: the upgrade it stands for, which other mods know.</summary>
    private static string FeedNameOf(CommanderProgramme programme)
    {
        return programme switch
        {
            CommanderProgramme.Superplanes or CommanderProgramme.Superfleet or CommanderProgramme.Superguns => nameof(CommanderTech.SuperweaponProgramme),
            CommanderProgramme.FieldArtillery => nameof(CommanderTech.MobileArtillery),
            CommanderProgramme.LongRangeFires => nameof(CommanderTech.BallisticMissiles),
            CommanderProgramme.RadarSams => nameof(CommanderTech.RadarGuidedSams),
            CommanderProgramme.LayeredDefence => nameof(CommanderTech.StratolanceProgramme),
            CommanderProgramme.TacticalNuclear => nameof(CommanderTech.TacticalClearance),
            CommanderProgramme.StrategicNuclear => nameof(CommanderTech.StrategicClearance),
            CommanderProgramme.ReconSatellites => nameof(CommanderTech.SatelliteReconnaissance),
            CommanderProgramme.LaunchSite or CommanderProgramme.StrikeSatellites => nameof(CommanderTech.OrbitalProgramme),
            _ => programme.ToString(),
        };
    }

    /// <summary>What the other sides are told to expect of a programme of the top tier.</summary>
    private static string ThreatOf(CommanderProgramme programme)
    {
        return programme switch
        {
            CommanderProgramme.Superplanes => "superplanes",
            CommanderProgramme.Superfleet => "supercarriers and superweapon ships",
            _ => "strikes from orbit",
        };
    }

    private static void FinishProgramme(FactionHQ hq, ResearchState state, CommanderProgramme programme)
    {
        CommanderProgrammes.Info info = CommanderProgrammes.Of(programme);
        state.Programmes.Queue.Remove(programme);
        MarkDone(hq, state, programme);
        string next = state.Programmes.Queue.Count > 0 ? $"Next: {CommanderProgrammes.Of(state.Programmes.Queue[0]).Name}." : "Nothing is next: pick one in Research.";
        NotifyResearch(hq, $"Research complete: {info.Name}. {info.Opens} {next}");
        CommandFeed.Raise(CommandFeed.ResearchDone, null, Vector3.zero, hq, FeedNameOf(programme));
        if (CommanderGameAccess.GetLocalHq() is FactionHQ local)
        {
            CommanderAlertService.Instance?.NotifyProgramme(programme, ReferenceEquals(hq, local));
        }
    }

    /// <summary>Takes a programme as done, with the upgrades that come with it.</summary>
    private static void MarkDone(FactionHQ hq, ResearchState state, CommanderProgramme programme)
    {
        state.Programmes.Done[(int)programme] = true;
        state.Programmes.Worked[(int)programme] = 0f;
        foreach (KeyValuePair<CommanderTech, CommanderProgramme> grant in GrantedBy)
        {
            if (grant.Value != programme || state.Levels[(int)grant.Key] > 0)
            {
                continue;
            }

            state.Levels[(int)grant.Key] = 1;
            if (grant.Key is CommanderTech.TacticalClearance or CommanderTech.StrategicClearance)
            {
                CommanderEscalationPatches.OnClearanceResearched(hq, grant.Key == CommanderTech.StrategicClearance);
            }
        }
    }

    /// <summary>The other sides hear of a programme of the top tier when it is begun, while there is time to answer it.</summary>
    private static void WarnOfStart(FactionHQ hq, ProgrammeState state, CommanderProgramme programme)
    {
        if (CommanderProgrammes.Of(programme).Tier < CommanderProgrammes.TopTier || state.Warned[(int)programme])
        {
            return;
        }

        state.Warned[(int)programme] = true;
        string minutes = CommanderBuildTimes.Format(GetSecondsLeft(hq, new[] { programme }));
        foreach (FactionHQ other in FactionRegistry.GetAllHQs())
        {
            if (other != null && other != hq)
            {
                TellFaction(other, $"Warning: {hq.faction?.factionName ?? "the enemy"} has begun work on {ThreatOf(programme)}. Ready in {minutes} with the labs it has now.");
            }
        }

        if (CommanderGameAccess.GetLocalHq() is FactionHQ local && !ReferenceEquals(local, hq))
        {
            CommanderAlertService.Instance?.NotifyProgrammeBegun(ThreatOf(programme), minutes);
        }
    }

    /// <summary>Host: works the first programme of the queue on. What is left over of a step goes into the next one.</summary>
    private void WorkProgrammes(FactionHQ hq, ResearchState research, int labs, float elapsed)
    {
        ProgrammeState state = research.Programmes;
        state.Speed = CommanderProgrammes.SpeedOf(labs);
        state.Setting = CommanderSettings.ResearchSpeed;
        for (int i = 0; i < CommanderProgrammes.Count; i++)
        {
            CommanderProgramme programme = (CommanderProgramme)i;
            state.EnemyHas[i] = CommanderProgrammes.Of(programme).Tier > 1
                && this.research.Any(side => !ReferenceEquals(side.Key, hq) && side.Value.Programmes.Done[i]);
        }

        float work = state.Speed * elapsed;
        while (state.Queue.Count > 0)
        {
            CommanderProgramme current = state.Queue[0];
            WarnOfStart(hq, state, current);
            float whole = GetProgrammeSeconds(hq, current);
            float left = whole * (1f - state.Worked[(int)current]);
            if (work < left)
            {
                state.Worked[(int)current] += work / whole;
                return;
            }

            work -= left;
            FinishProgramme(hq, research, current);
        }
    }

    /// <summary>Host, once a match: tells a player who has picked nothing yet that the slot is empty.</summary>
    private void RemindOfIdleResearch(FactionHQ? localHq)
    {
        if (idleReminderDone || localHq == null || CommanderDraftService.IsDraftMission || CommanderMapSettings.Sandbox)
        {
            return;
        }

        researchSince = researchSince < 0f ? Time.time : researchSince;
        if (GetProgrammeQueue(localHq).Count > 0)
        {
            idleReminderDone = true;
        }
        else if (Time.time - researchSince >= IdleReminderSeconds)
        {
            idleReminderDone = true;
            CommanderAlertService.Instance?.NotifyIdleResearch();
        }
    }

    /// <summary>Host: an AI commander, or the assist, picks a programme once the queue is empty. Never touches what is in it.</summary>
    private void PickAiProgramme(FactionHQ hq)
    {
        ProgrammeState state = GetResearchState(hq).Programmes;
        if (state.Queue.Count > 0 || CommanderDraftService.IsDraftMission || Time.time < state.NextPickAt)
        {
            return;
        }

        state.NextPickAt = Time.time + AiPickSeconds;
        if (CommanderEnemyCommanderService.ChooseProgramme(hq) is CommanderProgramme programme)
        {
            string status = StatusText;
            TryStartProgramme(hq, programme);
            StatusText = status;
        }
    }

    private bool TryStartProgramme(FactionHQ hq, CommanderProgramme programme)
    {
        string name = CommanderProgrammes.Of(programme).Name;
        ProgrammeState state = GetResearchState(hq).Programmes;
        StatusText = !ResearchEnabled ? "Research is off for this match."
            : !IsProgrammeOffered(programme) ? programme is CommanderProgramme.InfantrySupport or CommanderProgramme.MissileTeams ? "Needs the NO Infantry mod." : "Needs the Star Front mod."
            : HasProgramme(hq, programme) ? $"{name} is researched."
            : state.Queue.Contains(programme) ? $"{name} is queued."
            : string.Empty;
        if (StatusText.Length > 0)
        {
            return false;
        }

        foreach (CommanderProgramme step in CommanderProgrammes.PathTo(programme, step => HasProgramme(hq, step) || state.Queue.Contains(step)))
        {
            state.Queue.Add(step);
        }

        StatusText = state.Queue[0] == programme ? $"Work on {name} has begun." : $"Queued {name}.";
        CommanderPlugin.Log.LogInfo($"Research ({hq.faction?.name}): queued the programme {name}.");
        return true;
    }

    private void CancelProgramme(FactionHQ hq, CommanderProgramme programme)
    {
        ProgrammeState state = GetResearchState(hq).Programmes;
        if (!state.Queue.Remove(programme))
        {
            return;
        }

        // Whatever is left without anything to stand on goes too. In queue order one pass finds all of it.
        List<CommanderProgramme> kept = new();
        foreach (CommanderProgramme queued in state.Queue)
        {
            if (IsOpen(hq, queued, kept))
            {
                kept.Add(queued);
            }
        }

        state.Queue.Clear();
        state.Queue.AddRange(kept);
        state.NextPickAt = Time.time + PlayerPickSeconds;
        StatusText = $"{CommanderProgrammes.Of(programme).Name} cancelled. What is done of it stays done.";
    }

    private void RegisterProgrammeRemote()
    {
        CommanderNetwork.OnHost("programme.start", (hq, args) => OnProgramme(args, programme => TryStartProgramme(hq, programme)));
        CommanderNetwork.OnHost("programme.cancel", (hq, args) => OnProgramme(args, programme => CancelProgramme(hq, programme)));

        // programmes, done (a digit each), those an enemy has (a digit each), speed, setting, the queue, then number and share done of each one begun.
        CommanderNetwork.OnSync((hq, messages) =>
        {
            ProgrammeState state = ProgrammesOf(hq) ?? new ProgrammeState();
            List<string> message = new()
            {
                "programmes",
                Mask(state.Done),
                Mask(state.EnemyHas),
                CommanderNetwork.Num(state.Speed),
                CommanderNetwork.Num(state.Setting),
                string.Join(",", state.Queue.Select(programme => CommanderNetwork.Num((int)programme))),
            };
            for (int i = 0; i < CommanderProgrammes.Count; i++)
            {
                if (state.Worked[i] > 0f)
                {
                    message.Add(CommanderNetwork.Num(i));
                    message.Add(CommanderNetwork.Num(state.Worked[i]));
                }
            }

            messages.Add(message.ToArray());
        });
        CommanderNetwork.OnGuest("programmes", args =>
        {
            if (CommanderGameAccess.GetLocalHq() is not FactionHQ hq)
            {
                return;
            }

            ProgrammeState state = GetResearchState(hq).Programmes;
            Unmask(CommanderNetwork.Arg(args, 1), state.Done);
            Unmask(CommanderNetwork.Arg(args, 2), state.EnemyHas);
            state.Speed = Mathf.Max(0.1f, CommanderNetwork.Float(args, 3));
            state.Setting = Mathf.Max(0.1f, CommanderNetwork.Float(args, 4));
            state.Queue.Clear();
            foreach (string queued in CommanderNetwork.Arg(args, 5).Split(','))
            {
                if (int.TryParse(queued, out int number) && number >= 0 && number < CommanderProgrammes.Count)
                {
                    state.Queue.Add((CommanderProgramme)number);
                }
            }

            Array.Clear(state.Worked, 0, state.Worked.Length);
            for (int i = 6; i + 1 < args.Length; i += 2)
            {
                int number = CommanderNetwork.Int(args, i);
                if (number >= 0 && number < CommanderProgrammes.Count)
                {
                    state.Worked[number] = CommanderNetwork.Float(args, i + 1);
                }
            }

            state.ReceivedAt = Time.time;
        });

        static string Mask(bool[] flags)
        {
            return string.Concat(flags.Select(flag => flag ? '1' : '0'));
        }

        static void Unmask(string mask, bool[] flags)
        {
            for (int i = 0; i < flags.Length; i++)
            {
                flags[i] = i < mask.Length && mask[i] == '1';
            }
        }

        void OnProgramme(string[] args, Action<CommanderProgramme> act)
        {
            int number = CommanderNetwork.Int(args, 1);
            if (number >= 0 && number < CommanderProgrammes.Count)
            {
                RunForGuest(() => act((CommanderProgramme)number));
            }
        }
    }

    /// <summary>One side's way through the tree. Arrays are in <see cref="CommanderProgramme"/> order.</summary>
    private sealed class ProgrammeState
    {
        internal bool[] Done { get; } = new bool[CommanderProgrammes.Count];

        /// <summary>The share done of each one begun, from 0 to 1. It stays when the side turns to another.</summary>
        internal float[] Worked { get; } = new float[CommanderProgrammes.Count];

        /// <summary>Host: the other sides have heard that this one has begun.</summary>
        internal bool[] Warned { get; } = new bool[CommanderProgrammes.Count];

        /// <summary>Programmes some other side has finished.</summary>
        internal bool[] EnemyHas { get; } = new bool[CommanderProgrammes.Count];

        /// <summary>What the side's AI commander makes of each one, from 0 to 1.</summary>
        internal float[] Taste { get; } = Enumerable.Range(0, CommanderProgrammes.Count).Select(_ => UnityEngine.Random.value).ToArray();

        /// <summary>Host: when an AI commander looks for its next one again.</summary>
        internal float NextPickAt { get; set; }

        /// <summary>The first one is being worked on.</summary>
        internal List<CommanderProgramme> Queue { get; } = new();

        /// <summary>Lab minutes a minute, as last counted.</summary>
        internal float Speed { get; set; } = 0.5f;

        /// <summary>The host's research speed setting.</summary>
        internal float Setting { get; set; } = 1f;

        /// <summary>When a guest last heard from the host.</summary>
        internal float ReceivedAt { get; set; }
    }
}
