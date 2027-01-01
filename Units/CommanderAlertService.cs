using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// Tells the player what is happening to the faction while they are not looking: units taking
/// fire, units lost, kills scored and reinforcements arriving. Runs whether or not Commander
/// mode is active, because the whole point is to find out while you are flying.
/// </summary>
internal sealed class CommanderAlertService : ICommanderTickPersistent, ICommanderResetSession
{
    private const float DamageThrottleSeconds = 0.5f;

    /// <summary>A building this close to an airbase belongs to it.</summary>
    private const float BaseMeters = 5000f;

    /// <summary>A lost building worth this much, in millions, is news of its own.</summary>
    private const float DearBuilding = 50f;
    private const float BaseAttackSeconds = 40f;
    private const float OrderNoteSeconds = 12f;
    private const float SuperweaponSeconds = 180f;
    private const float AttackerMemorySeconds = 20f;
    private const float HqRefreshSeconds = 2f;
    private const int MaxLogEntries = 120;

    private readonly Dictionary<Unit, DamageState> damageStates = new();
    private readonly Dictionary<string, BaseAttack> baseAttacks = new();
    private readonly List<LogEntry> log = new();
    private readonly List<Unit> staleDamage = new();

    private FactionHQ? boundHq;
    private float nextHqRefreshAt;
    private float nextPruneAt;

    internal CommanderAlertService()
    {
        Instance = this;
        CommanderNetwork.OnGuest("alert", OnHostAlert);
    }

    internal enum LogKind
    {
        Attack,
        Loss,
        Kill,
        Arrival,
        Capture,

        /// <summary>Ground won: a base taken.</summary>
        Gain,

        /// <summary>Ground lost, or about to be.</summary>
        Setback,
        Supply,
    }

    internal static CommanderAlertService? Instance { get; private set; }

    internal CommanderAlertBook Book { get; } = new(NameOfPlace);

    internal IReadOnlyList<LogEntry> Log => log;

    /// <summary>Runs every frame from persistent operations, so alerts survive leaving RTS mode.</summary>
    public void TickPersistent()
    {
        if (CommanderScheduler.IsDue(ref nextHqRefreshAt, HqRefreshSeconds))
        {
            RebindHq(CommanderGameAccess.GetLocalHq());
        }

        CommanderRadioReports.Listen();
        if (CommanderAlertUi.Instance?.IsHeld != true)
        {
            Book.Prune(Time.unscaledTime);
        }

        if (!CommanderScheduler.IsDue(ref nextPruneAt, 10f) || damageStates.Count == 0)
        {
            return;
        }

        staleDamage.Clear();
        foreach (KeyValuePair<Unit, DamageState> entry in damageStates)
        {
            if (entry.Key == null
                || entry.Key.disabled
                || Time.unscaledTime - entry.Value.LastDamageAt > 60f)
            {
                staleDamage.Add(entry.Key!);
            }
        }

        for (int i = 0; i < staleDamage.Count; i++)
        {
            damageStates.Remove(staleDamage[i]);
        }
    }

    public void ResetSession()
    {
        RebindHq(null);
        CommanderCallSignPatches.Reset();
        damageStates.Clear();
        baseAttacks.Clear();
        Book.Reset();
        CommanderAlertPing.Clear();
        log.Clear();
        CommandFeed.Reset();
    }

    /// <summary>The unit that most recently damaged <paramref name="unit"/>, used by guard orders.</summary>
    internal static Unit? GetRecentAttacker(Unit? unit)
    {
        if (unit == null
            || Instance == null
            || !Instance.damageStates.TryGetValue(unit, out DamageState state)
            || state.Attacker == null
            || state.Attacker.disabled
            || Time.unscaledTime - state.LastDamageAt > AttackerMemorySeconds)
        {
            return null;
        }

        return state.Attacker;
    }

    internal static Airbase? NearestBase(GlobalPosition place, float within)
    {
        Airbase? nearest = null;
        float best = within * within;
        foreach (Airbase airbase in FactionRegistry.airbaseLookup.Values)
        {
            if (airbase == null || airbase.center == null)
            {
                continue;
            }

            float distance = FastMath.SquareDistance(airbase.center.GlobalPosition(), place);
            if (distance < best)
            {
                best = distance;
                nearest = airbase;
            }
        }

        return nearest;
    }

    /// <summary>
    /// Called from the <c>Unit.RecordDamage</c> patch for every damage event in the world, so
    /// everything here has to stay cheap and bail out on the first test that fails.
    /// </summary>
    internal void NotifyDamage(Unit unit, PersistentID dealerId)
    {
        if (boundHq == null
            || unit == null
            || unit.disabled
            || unit is Missile or PilotDismounted
            || !ReferenceEquals(unit.NetworkHQ, boundHq))
        {
            return;
        }

        if (!damageStates.TryGetValue(unit, out DamageState state))
        {
            state = new DamageState();
            damageStates[unit] = state;
        }

        if (Time.unscaledTime - state.LastDamageAt < DamageThrottleSeconds)
        {
            return;
        }

        state.LastDamageAt = Time.unscaledTime;
        if (unit is Building)
        {
            CommandFeed.Raise(CommandFeed.BaseAttacked, unit);
        }

        if (dealerId.TryGetUnit(out Unit dealer) && dealer != null && !dealer.disabled)
        {
            state.Attacker = dealer;
        }

        if (CommanderSettings.CombatAlerts)
        {
            ReportHit(unit);
        }
    }

    /// <summary>Called from the <c>Unit.ReportKilled</c> patch; the unit passed is the one that died.</summary>
    internal void NotifyKilled(Unit unit, Dictionary<PersistentID, float>? credit)
    {
        if (boundHq == null || unit == null || ReferenceEquals(unit.NetworkHQ, boundHq))
        {
            // Friendly losses come from the faction's own remove-unit event instead, which also
            // fires for a pure multiplayer client where ReportKilled never runs.
            return;
        }

        if (!CommanderGameAccess.ShouldAllowCommanderSelection(unit, boundHq)
            && unit is not Building)
        {
            return;
        }

        // Name the shooter when it was ours, which is what call signs are for.
        string by = CommanderGameAccess.GetTopDealer(credit).TryGetUnit(out Unit dealer)
            && ReferenceEquals(dealer.NetworkHQ, boundHq)
                ? $", by {CommanderGameAccess.GetUnitLabel(dealer)}"
                : string.Empty;
        AddLog(LogKind.Kill, $"Destroyed {CommanderGameAccess.GetUnitLabel(unit)}{by}", unit);
    }

    /// <summary>
    /// A base changed hands. Raises a real toast regardless of
    /// <see cref="CommanderSettings.CombatAlerts"/>, since it is the biggest event in a match.
    /// </summary>
    internal void NotifyCapture(string text, LogKind kind = LogKind.Capture, GlobalPosition? place = null, bool tellPilot = false)
    {
        bool good = kind is LogKind.Gain or LogKind.Arrival;
        bool bad = kind is LogKind.Setback or LogKind.Attack or LogKind.Loss;
        AddLog(kind, text, null);
        Post(new CommanderAlertBook.Entry(
            text,
            good || bad ? CommanderAlertBook.Rank.Major : CommanderAlertBook.Rank.Normal,
            good ? CommanderAlertBook.Tone.Good : bad ? CommanderAlertBook.Tone.Bad : CommanderAlertBook.Tone.Plain,
            text,
            string.Empty)
        {
            Place = place,
            ForPilot = tellPilot ? text : string.Empty,
        });
    }

    /// <summary>
    /// Research finished. The player's own is one line that lists what came together; the enemy's is a warning, and
    /// says nothing about where it was done.
    /// </summary>
    internal void NotifyResearch(CommanderTech item, bool own)
    {
        NotifyResearch(CommanderEconomyService.GetTechName(item), own, own ? "Research done" : "The enemy has researched");
    }

    /// <summary>A programme of the tech tree finished: new units for one side.</summary>
    internal void NotifyProgramme(CommanderProgramme programme, bool own)
    {
        NotifyResearch(CommanderProgrammes.Of(programme).Name, own, own ? "New units" : "The enemy has new units");
    }

    /// <summary>The enemy has begun a programme of the top tier.</summary>
    internal void NotifyProgrammeBegun(string threat, string readyIn)
    {
        AddLog(LogKind.Setback, $"The enemy works on {threat}", null);
        Post(new CommanderAlertBook.Entry($"enemy {threat}", CommanderAlertBook.Rank.Major, CommanderAlertBook.Tone.Bad, $"The enemy works on {threat}", $"Ready in {readyIn} with the labs it has now")
        {
            Life = SuperweaponSeconds,
            ForPilot = $"The enemy works on {threat}",
            Opens = CommanderAlertBook.Opens.Research,
        });
    }

    /// <summary>Nothing of the tech tree is being worked on, though it would cost nothing.</summary>
    internal void NotifyIdleResearch()
    {
        Post(new CommanderAlertBook.Entry("idle research", CommanderAlertBook.Rank.Normal, CommanderAlertBook.Tone.Ask, "Pick a programme to research", string.Empty)
        {
            Opens = CommanderAlertBook.Opens.Research,
        });
    }

    /// <summary>
    /// One step of a rocket's launch, for the side that launched it or the one that has to stop it. All steps of a
    /// launch share one line, so it always tells the latest.
    /// </summary>
    internal void NotifyLaunch(CommanderLaunchService.News news, bool own)
    {
        string whose = own ? "Your" : "Enemy";
        string load = CommanderLaunchService.NameOf(news.Load);
        string clock = CommanderLaunchService.Clock(news.Seconds);
        bool strike = news.Load == CommanderStarFront.Load.Strike;
        bool setback = false;
        (string title, string detail) = news.What switch
        {
            CommanderStarFront.Happening.RolledOut => ($"{whose} rocket is on the pad", own ? $"{load}, liftoff in {clock}" : $"{load}. Destroy it within {clock}"),
            CommanderStarFront.Happening.LiftedOff => ($"{whose} rocket is climbing", own ? $"{load}, in orbit in {clock}" : $"{load}. It can still be shot down for {clock}"),
            CommanderStarFront.Happening.ReachedOrbit when strike => ($"{whose} strike satellite is in orbit", $"It hits {news.Target} in {clock}"),
            CommanderStarFront.Happening.ReachedOrbit => ($"{whose} radar satellite is in orbit", own ? "It finds enemy aircraft and ships" : "It finds your aircraft and ships"),
            CommanderStarFront.Happening.StrikeReleased => ($"{whose} strike is falling", news.Target),
            CommanderStarFront.Happening.None => ($"{whose} radar satellite has burned up", "Its time in orbit was over"),
            _ => (string.Empty, string.Empty),
        };
        if (title.Length == 0)
        {
            setback = true;
            (title, detail) = news.What switch
            {
                CommanderStarFront.Happening.LostOnPad => ($"{whose} rocket was destroyed", "On its pad"),
                CommanderStarFront.Happening.ShotDown => ($"{whose} rocket was shot down", load),
                _ => ($"{whose} satellite was destroyed", load),
            };
        }

        CommanderAlertBook.Tone tone = own != (setback || news.What == CommanderStarFront.Happening.None)
            ? CommanderAlertBook.Tone.Good
            : CommanderAlertBook.Tone.Bad;
        AddLog(tone == CommanderAlertBook.Tone.Good ? LogKind.Gain : LogKind.Setback, detail.Length > 0 ? $"{title}: {detail}" : title, null);
        Post(new CommanderAlertBook.Entry(own ? "own launch" : "enemy launch", CommanderAlertBook.Rank.Major, tone, title, detail)
        {
            Place = news.Place,
            Life = Mathf.Max(CommanderAlertBook.MajorSeconds, news.Seconds),
            ForPilot = detail.Length > 0 ? $"{title}\n{detail}" : title,
        });
    }

    /// <summary>
    /// What the radio is about to say. The words are Radio Director's; bases, own ships and research are left out
    /// because they start here and have their line already.
    /// </summary>
    internal void NotifyReport(string what, string about, Unit? unit, GlobalPosition? place)
    {
        if (boundHq == null)
        {
            return;
        }

        bool own = unit != null && ReferenceEquals(unit.NetworkHQ, boundHq);
        string name = about.Length > 0 ? about : unit != null ? CommanderGameAccess.GetUnitLabel(unit) : string.Empty;
        (string title, CommanderAlertBook.Tone tone) = what switch
        {
            "super.theirs" => ("Enemy superweapon", CommanderAlertBook.Tone.Bad),
            "super.ours" => ("Your superweapon is ready", CommanderAlertBook.Tone.Good),
            "super.down" => ("Superweapon destroyed", own ? CommanderAlertBook.Tone.Bad : CommanderAlertBook.Tone.Good),
            "aces.arrive" => own ? ("Aces have joined your side", CommanderAlertBook.Tone.Good) : ("Enemy aces", CommanderAlertBook.Tone.Bad),
            "aces.defeated" => ("Ace squadron down", own ? CommanderAlertBook.Tone.Bad : CommanderAlertBook.Tone.Good),
            "drones.lost" => ("Drone lost", CommanderAlertBook.Tone.Bad),
            _ => (string.Empty, CommanderAlertBook.Tone.Plain),
        };
        if (title.Length == 0)
        {
            return;
        }

        AddLog(tone == CommanderAlertBook.Tone.Good ? LogKind.Gain : LogKind.Setback, name.Length > 0 ? $"{title}: {name}" : title, unit);
        Post(new CommanderAlertBook.Entry(what == "aces.arrive" ? AcesKey(own) : $"{what} {name}", what == "drones.lost" ? CommanderAlertBook.Rank.Normal : CommanderAlertBook.Rank.Major, tone, title, name)
        {
            Unit = own ? unit : null,
            Place = own ? place : SeenPlace(unit),
            ForPilot = !what.StartsWith("super.", System.StringComparison.Ordinal) ? string.Empty : name.Length > 0 ? $"{title}: {name}" : title,
        });
    }

    /// <summary>An ace squadron is up. The radio's report of the same squadron takes this line's place.</summary>
    internal void NotifyAces(bool own, string detail, GlobalPosition? place)
    {
        string title = own ? "Aces have joined your side" : "Enemy aces are hunting your aircraft";
        AddLog(own ? LogKind.Arrival : LogKind.Attack, title, null);
        Post(new CommanderAlertBook.Entry(AcesKey(own), CommanderAlertBook.Rank.Major, own ? CommanderAlertBook.Tone.Good : CommanderAlertBook.Tone.Bad, title, detail)
        {
            Place = place,
        });
    }

    /// <summary>
    /// A capture order the player just gave. This one does raise a toast, and deliberately ignores
    /// <see cref="CommanderSettings.CombatAlerts"/>: it is the confirmation that a button press or
    /// a right-click did something, so it has to be on screen. Falls back to the log when there is
    /// no unit to anchor the toast to, because clicking a toast focuses its unit.
    /// </summary>
    internal void NotifyCaptureOrder(string text, Unit? anchor)
    {
        // A guest's order carried out on the host is not the host's news.
        if (CommanderNetwork.IsHandlingGuest || SendToOwner(capture: true, text, anchor))
        {
            return;
        }

        if (anchor == null)
        {
            AddLog(LogKind.Capture, text, null);
            return;
        }

        AddLog(LogKind.Capture, text, anchor);
        PostNote(text, CommanderAlertBook.Tone.Plain, anchor, OrderNoteSeconds);
    }

    /// <summary>
    /// A depot running out, or a unit that could not be resupplied because one had. Like a capture
    /// order this ignores <see cref="CommanderSettings.CombatAlerts"/>: an aircraft parked on a
    /// field with nothing to load looks exactly like a broken order unless the player is told why.
    /// </summary>
    internal void NotifySupply(string text, Unit? anchor)
    {
        if (CommanderNetwork.IsHandlingGuest || SendToOwner(capture: false, text, anchor))
        {
            return;
        }

        AddLog(LogKind.Supply, text, anchor);
        PostNote(text, CommanderAlertBook.Tone.Ask, anchor, CommanderAlertBook.NormalSeconds);
    }

    /// <summary>A hired base commander's news, such as a rank ready to claim.</summary>
    internal void NotifyCommander(string text)
    {
        AddLog(LogKind.Arrival, text, null);
        PostNote(text, CommanderAlertBook.Tone.Good, null, CommanderAlertBook.NormalSeconds);
    }

    /// <summary>A teammate's ping. Ignores <see cref="CommanderSettings.CombatAlerts"/>: a ping is a
    /// person asking for your attention, and it is the only sign of one a pilot gets off the map.</summary>
    internal void NotifyPing(string text, Unit? anchor)
    {
        AddLog(LogKind.Arrival, text, anchor);
        PostNote(text, CommanderAlertBook.Tone.Ask, anchor, CommanderAlertBook.NormalSeconds);
    }

    private static string AcesKey(bool own)
    {
        return own ? "aces ours" : "aces theirs";
    }

    /// <summary>Where the player's side has this unit: its own ones for certain, an enemy only if it has seen it.</summary>
    private static GlobalPosition? SeenPlace(Unit? unit)
    {
        FactionHQ? hq = CommanderGameAccess.GetLocalHq();
        if (hq == null || unit == null)
        {
            return null;
        }

        return CommanderGameAccess.IsFriendlyUnit(unit, hq) ? unit.GlobalPosition()
            : hq.TryGetKnownPosition(unit, out GlobalPosition known) ? known : null;
    }

    private static string NameOfPlace(GlobalPosition place)
    {
        Airbase? nearest = NearestBase(place, float.MaxValue);
        return nearest != null ? CommanderCaptureService.GetAirbaseLabel(nearest) : "the front";
    }

    /// <summary>
    /// Air missions and rearming run on the host whoever owns the unit, so without this a guest's
    /// aircraft reported to the host's screen and, on a dedicated server, to nobody. True when the
    /// unit is not the host's own team's and so nothing should show here.
    /// </summary>
    private static bool SendToOwner(bool capture, string text, Unit? anchor)
    {
        FactionHQ? owner = anchor != null ? anchor.NetworkHQ : null;
        if (owner == null || CommanderNetwork.IsGuest)
        {
            return false;
        }

        CommanderNetwork.SendToFaction(owner, "alert", CommanderNetwork.Flag(capture), text, CommanderNetwork.Id(anchor));
        return !ReferenceEquals(owner, GameManager.GetLocalHQ(out FactionHQ localHq) ? localHq : null);
    }

    /// <summary>The base a building stands on, or the building itself when it stands alone.</summary>
    private static string BaseKey(Unit building)
    {
        Airbase? home = NearestBase(building.GlobalPosition(), BaseMeters);
        return home != null ? CommanderCaptureService.GetAirbaseLabel(home) : CommanderGameAccess.GetUnitLabel(building);
    }

    private void NotifyResearch(string name, bool own, string heading)
    {
        AddLog(own ? LogKind.Gain : LogKind.Setback, own ? $"Research done: {name}" : $"The enemy has researched {name}", null);
        Book.Fold(
            new CommanderAlertBook.Entry(
                heading,
                CommanderAlertBook.Rank.Normal,
                own ? CommanderAlertBook.Tone.Good : CommanderAlertBook.Tone.Bad,
                heading,
                string.Empty)
            {
                Opens = CommanderAlertBook.Opens.Research,
            },
            name,
            Time.unscaledTime);
    }

    private void RebindHq(FactionHQ? hq)
    {
        if (ReferenceEquals(hq, boundHq))
        {
            return;
        }

        if (boundHq != null)
        {
            boundHq.onRegisterUnit -= OnUnitRegistered;
            boundHq.onRemoveUnit -= OnUnitRemoved;
        }

        boundHq = hq;
        if (boundHq != null)
        {
            boundHq.onRegisterUnit += OnUnitRegistered;
            boundHq.onRemoveUnit += OnUnitRemoved;
        }
    }

    private void OnUnitRegistered(Unit unit)
    {
        if (unit == null || unit is Missile || CommanderStarFront.IsHardware(unit) || Time.timeSinceLevelLoad < 10f)
        {
            return;
        }

        CommandFeed.Raise(CommandFeed.UnitReady, unit);
        AddLog(LogKind.Arrival, $"{CommanderGameAccess.GetUnitLabel(unit)} is ready", unit);
    }

    private void OnUnitRemoved(Unit unit)
    {
        if (unit == null || unit is Missile || CommanderStarFront.IsHardware(unit))
        {
            return;
        }

        if (unit is PilotDismounted)
        {
            AddLog(LogKind.Loss, $"Lost {CommanderGameAccess.GetUnitLabel(unit)}", unit);
            return;
        }

        damageStates.Remove(unit);
        if (unit is Building)
        {
            CommandFeed.Raise(CommandFeed.BuildLost, unit, unit.transform.position, boundHq);
        }

        int group = CommanderGroupService.Instance?.GetGroupOf(unit) ?? 0;
        string label = group > 0
            ? $"Lost {CommanderGameAccess.GetUnitLabel(unit)} of group {group}"
            : $"Lost {CommanderGameAccess.GetUnitLabel(unit)}";
        AddLog(LogKind.Loss, label, unit);
        if (CommanderSettings.CombatAlerts)
        {
            ReportLoss(unit);
        }
    }

    private void OnHostAlert(string[] args)
    {
        Unit? anchor = CommanderNetwork.TryUnit(args, 3, out Unit unit) ? unit : null;
        if (CommanderNetwork.Bool(args, 1))
        {
            NotifyCaptureOrder(CommanderNetwork.Arg(args, 2), anchor);
        }
        else
        {
            NotifySupply(CommanderNetwork.Arg(args, 2), anchor);
        }
    }

    private void ReportHit(Unit unit)
    {
        float now = Time.unscaledTime;
        switch (unit)
        {
            case Building:
                AttackOn(unit).Hit.Add(unit.persistentID);
                PostBaseAttack(unit);
                break;
            case Ship:
                Post(new CommanderAlertBook.Entry($"ship {unit.persistentID.Id}", CommanderAlertBook.Rank.Major, CommanderAlertBook.Tone.Bad, "Ship under attack", $"{CommanderGameAccess.GetUnitLabel(unit)}, {CommanderGameAccess.GetUnitCondition(unit) * 100f:0}%")
                {
                    Unit = unit,
                    Place = unit.GlobalPosition(),
                    Life = BaseAttackSeconds,
                    ForPilot = $"{CommanderGameAccess.GetUnitLabel(unit)} is under attack",
                });
                break;
            case GroundVehicle:
                Book.NoteHit(unit.persistentID.Id, unit.GlobalPosition(), now);
                break;
            default:
                // An aircraft that is hit is home or gone before anyone can help it.
                break;
        }
    }

    private void ReportLoss(Unit unit)
    {
        float now = Time.unscaledTime;
        GlobalPosition place = unit.GlobalPosition();
        string type = unit.definition != null ? unit.definition.unitName : unit.unitName;
        switch (unit)
        {
            case Building:
                AttackOn(unit).Lost.Add(type);
                if (unit.definition != null && CommanderEconomyService.PriceOf(unit.definition) >= DearBuilding)
                {
                    PostLoss($"building {unit.persistentID.Id}", $"Lost {type}", NameOfPlace(place), place);
                }
                else
                {
                    PostBaseAttack(unit);
                }

                break;
            case Ship:
                PostLoss($"ship {unit.persistentID.Id}", "Ship lost", CommanderGameAccess.GetUnitLabel(unit), place);
                break;
            case Aircraft aircraft when aircraft.definition is AircraftDefinition definition && CommanderPackRules.IsSuperplane(definition):
                PostLoss($"plane {unit.persistentID.Id}", "Superplane lost", CommanderGameAccess.GetUnitLabel(unit), place);
                break;
            case Aircraft:
                Book.Fold(
                    new CommanderAlertBook.Entry("aircraft", CommanderAlertBook.Rank.Normal, CommanderAlertBook.Tone.Bad, "Aircraft lost", string.Empty) { Place = place },
                    type,
                    now);
                break;
            case GroundVehicle:
                Book.NoteLoss(unit.persistentID.Id, type, place, now);
                break;
            default:
                break;
        }
    }

    private BaseAttack AttackOn(Unit building)
    {
        string key = BaseKey(building);
        if (!baseAttacks.TryGetValue(key, out BaseAttack attack) || Time.unscaledTime - attack.LastAt > BaseAttackSeconds)
        {
            attack = new BaseAttack();
            baseAttacks[key] = attack;
        }

        attack.LastAt = Time.unscaledTime;
        return attack;
    }

    private void PostBaseAttack(Unit building)
    {
        string name = BaseKey(building);
        BaseAttack attack = AttackOn(building);
        string hit = attack.Hit.Count == 1 ? "1 building hit" : $"{attack.Hit.Count} buildings hit";
        string lost = attack.Lost.Count > 0 ? $", lost {CommanderAlertBook.Count(attack.Lost, 2)}" : string.Empty;
        Post(new CommanderAlertBook.Entry($"base {name}", CommanderAlertBook.Rank.Major, CommanderAlertBook.Tone.Bad, $"{name} is under attack", hit + lost)
        {
            Place = building.GlobalPosition(),
            Life = BaseAttackSeconds,
            ForPilot = $"{name} is under attack",
        });
    }

    private void PostLoss(string key, string title, string detail, GlobalPosition place)
    {
        Post(new CommanderAlertBook.Entry(key, CommanderAlertBook.Rank.Major, CommanderAlertBook.Tone.Bad, title, detail) { Place = place });
    }

    /// <summary>A sentence about one unit, or none. The same sentence again only renews it.</summary>
    private void PostNote(string text, CommanderAlertBook.Tone tone, Unit? unit, float seconds)
    {
        Post(new CommanderAlertBook.Entry(text, CommanderAlertBook.Rank.Normal, tone, text, string.Empty)
        {
            Unit = unit,
            Place = SeenPlace(unit),
            Life = seconds,
            Opens = unit == null && tone == CommanderAlertBook.Tone.Ask ? CommanderAlertBook.Opens.Supplies : CommanderAlertBook.Opens.Nothing,
        });
    }

    /// <summary>
    /// Adds the line. Important news with a place also gets its mark on the map, and a pilot is told what is
    /// meant for one, both once.
    /// </summary>
    private void Post(CommanderAlertBook.Entry entry)
    {
        if (!Book.Post(entry, Time.unscaledTime))
        {
            return;
        }

        CommanderPilotNews.Tell(entry.ForPilot);
        if (entry.Rank == CommanderAlertBook.Rank.Major && entry.Place is GlobalPosition place)
        {
            CommanderAlertPing.Show(entry.Title, place, CommanderAlertUi.ToneColor(entry.Tone));
        }
    }

    private void AddLog(LogKind kind, string text, Unit? unit)
    {
        log.Insert(0, new LogEntry(kind, text, unit));
        if (log.Count > MaxLogEntries)
        {
            log.RemoveAt(log.Count - 1);
        }
    }

    internal sealed class LogEntry
    {
        internal LogEntry(LogKind kind, string text, Unit? unit)
        {
            Kind = kind;
            Text = text;
            Unit = unit;
            MissionTime = Time.timeSinceLevelLoad;
        }

        internal LogKind Kind { get; }

        internal string Text { get; }

        internal Unit? Unit { get; }

        internal float MissionTime { get; }

        internal string Timestamp => $"{Mathf.FloorToInt(MissionTime / 60f):00}:{Mathf.FloorToInt(MissionTime % 60f):00}";
    }

    private sealed class DamageState
    {
        internal float LastDamageAt { get; set; }

        internal Unit? Attacker { get; set; }
    }

    /// <summary>What one attack has done to a base so far.</summary>
    private sealed class BaseAttack
    {
        internal HashSet<PersistentID> Hit { get; } = new();

        internal List<string> Lost { get; } = new();

        internal float LastAt { get; set; }
    }
}
