using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// Orbital rockets for both sides: the launch site beside a home base, the launches bought there, and the time a
/// radar satellite lasts. Star Front flies the rockets (<see cref="CommanderStarFront"/>).
/// </summary>
/// <remarks>
/// <para>
/// A side has one site at a time, one rocket on its way and one radar satellite in orbit. A strike satellite is
/// spent on one base. The other side hears of every step, and sees the rocket on its pad on the map, because the
/// minutes there are when anything on the ground or in the air can stop it.
/// </para>
/// <para>
/// The site is a building with a pad beside it (<see cref="CommanderLaunchPadModel"/>). Losing the building ends its launches: a rocket already on
/// its way flies on, and the pad goes once nothing of it is left. The wait for the next rocket belongs to the side,
/// not to the site, so building a new site doesn't shorten it.
/// </para>
/// </remarks>
internal sealed class CommanderLaunchService : ICommanderTickPersistent, ICommanderResetSession
{
    internal const float SitePrice = 2500f;
    internal const float RadarPrice = 600f;
    internal const float StrikePrice = 2500f;

    /// <summary>How long a radar satellite works. No AI commander can shoot one down, so it must not last for good.</summary>
    internal const float RadarSeconds = 1200f;

    /// <summary>Ground kept free round a pad, from the rocket's foot.</summary>
    private const float PadClearMeters = 30f;

    private const float TickSeconds = 1f;
    private const float AiReviewSeconds = 20f;

    /// <summary>The most of its balance an AI commander keeps back for a strike, so its army goes on growing.</summary>
    private const float StrikeSavingShare = 0.4f;

    private static readonly float[] PadDistances = { 70f, 100f, 130f, 160f };

    private readonly List<Site> sites = new();
    private readonly Dictionary<FactionHQ, float> readyAt = new();
    private Status remote;
    private float remoteAt;
    private float nextTickAt;
    private float nextAiReviewAt;
    private int padCount;

    internal CommanderLaunchService()
    {
        Instance = this;
        CommanderNetwork.OnHost("launch", HostLaunch);
        CommanderNetwork.OnSync(SyncStatus);
        CommanderNetwork.OnGuest("launch.state", ApplyStatus);
        CommanderNetwork.OnGuest("launch.news", ApplyNews);
    }

    internal static CommanderLaunchService? Instance { get; private set; }

    private static float Now => NetworkSceneSingleton<MissionManager>.i is MissionManager manager ? manager.MissionTime : 0f;

    public void TickPersistent()
    {
        if (CommanderNetwork.IsGuest || !CommanderScheduler.IsDue(ref nextTickAt, TickSeconds))
        {
            return;
        }

        for (int i = sites.Count - 1; i >= 0; i--)
        {
            if (!Follow(sites[i]))
            {
                sites.RemoveAt(i);
            }
        }

        if (sites.Count > 0 && CommanderScheduler.IsDue(ref nextAiReviewAt, AiReviewSeconds))
        {
            CommanderNetwork.RunAsHostTeam(ReviewAi);
        }
    }

    public void ResetSession()
    {
        sites.Clear();
        readyAt.Clear();
        remote = default;
        remoteAt = 0f;
        nextTickAt = 0f;
        nextAiReviewAt = 0f;
        padCount = 0;
    }

    internal static float PriceOf(CommanderStarFront.Load load)
    {
        return load == CommanderStarFront.Load.Strike ? StrikePrice : RadarPrice;
    }

    internal static string NameOf(CommanderStarFront.Load load)
    {
        return load == CommanderStarFront.Load.Strike ? "Strike satellite" : "Radar satellite";
    }

    /// <summary>Whether <paramref name="hq"/> has a site standing. Being built is not standing.</summary>
    internal static bool HasSite(FactionHQ hq)
    {
        return Instance != null && Instance.SiteOf(hq) != null;
    }

    internal static bool IsSite(Unit? unit)
    {
        return unit != null && Instance != null
            && (Instance.sites.Any(site => ReferenceEquals(site.Building, unit))
                || (CommanderNetwork.IsGuest && ReferenceEquals(Instance.remote.Building, unit)));
    }

    /// <summary>Whether a building this large would stand under a rocket.</summary>
    internal static bool IsPadInTheWay(GlobalPosition target, Vector3 footprint)
    {
        return Instance != null && Instance.sites.Any(site =>
            site.Pad != null && FastMath.InRange(target, site.Ground, PadClearMeters + Mathf.Max(footprint.x, footprint.z)));
    }

    /// <summary>A clear spot for the pad beside a launch site at <paramref name="building"/>.</summary>
    internal static bool TryFindPadGround(CommanderBuildPreview preview, FactionHQ hq, GlobalPosition building, out GlobalPosition ground)
    {
        ground = default;
        if (CommanderStarFront.RocketOnPad is not BuildingDefinition rocket)
        {
            return false;
        }

        foreach (float distance in PadDistances)
        {
            for (int direction = 0; direction < 8; direction++)
            {
                Vector3 offset = Quaternion.Euler(0f, direction * 45f, 0f) * Vector3.forward * distance;
                GlobalPosition candidate = CommanderGameAccess.SnapToTerrain(
                    new GlobalPosition(building.x + offset.x, building.y, building.z + offset.z));
                if (CommanderLaunchPadModel.TryLevel(candidate, out GlobalPosition top) && preview.IsSiteAllowed(rocket, candidate, hq, out _))
                {
                    ground = top;
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>What an AI commander keeps back for its next rocket.</summary>
    internal static float GetAiSavings(FactionHQ hq)
    {
        if (Instance == null || CommanderBaseScope.Active || Instance.SiteOf(hq) == null || Instance.SecondsToReady(hq) > 0f)
        {
            return 0f;
        }

        return WantsRadar(hq) && Instance.RadarOf(hq) == null
            ? RadarPrice
            : CommanderEconomyService.IsProgrammeLocked(hq, CommanderProgramme.StrikeSatellites) ? 0f
            : Mathf.Min(StrikePrice, Mathf.Max(0f, hq.factionFunds) * StrikeSavingShare);
    }

    /// <summary>Why <paramref name="load"/> can't be launched now, or nothing.</summary>
    internal static string GetBlock(FactionHQ? hq, in Status status, CommanderStarFront.Load load)
    {
        if (status.Building == null)
        {
            return "No launch site";
        }

        if (status.Stage != CommanderStarFront.Stage.Waiting)
        {
            return "A rocket is on its way";
        }

        if (status.ReadyIn > 0f)
        {
            return $"Next rocket in {Clock(status.ReadyIn)}";
        }

        if (load == CommanderStarFront.Load.Radar && status.RadarLeft > 0f)
        {
            return $"One is in orbit for {Clock(status.RadarLeft)}";
        }

        if (load == CommanderStarFront.Load.Strike && CommanderEconomyService.IsProgrammeLocked(hq, CommanderProgramme.StrikeSatellites))
        {
            return $"Needs {CommanderProgrammes.Of(CommanderProgramme.StrikeSatellites).Name} research";
        }

        if (load == CommanderStarFront.Load.Strike && status.Target.Length == 0)
        {
            return "No enemy base to strike";
        }

        return hq == null || hq.factionFunds < PriceOf(load) ? "Not enough funds" : string.Empty;
    }

    internal static string Clock(float seconds)
    {
        int whole = Mathf.CeilToInt(seconds);
        return $"{whole / 60}:{whole % 60:00}";
    }

    /// <summary>A launch site has been finished: puts its pad up. Host only.</summary>
    internal bool Open(FactionHQ hq, Unit building, GlobalPosition ground)
    {
        Component? pad = CommanderStarFront.SpawnPad(hq, ground, ++padCount);
        if (pad == null)
        {
            return false;
        }

        sites.Add(new Site(hq, building, pad, ground));
        CommanderPlugin.Log.LogInfo($"{hq.faction?.name} has a launch site.");
        return true;
    }

    /// <summary>The LAUNCH buttons: buys a rocket here or on the host.</summary>
    internal void Launch(CommanderStarFront.Load load)
    {
        if (CommanderNetwork.Forward("launch", CommanderNetwork.Num((int)load)))
        {
            return;
        }

        if (CommanderGameAccess.GetLocalHq() is FactionHQ hq && !TryLaunch(hq, load, out string reason))
        {
            CommanderNotice.Fail(reason);
        }
    }

    /// <summary>What the player's own side has, on the host and on a guest.</summary>
    internal Status GetStatus()
    {
        if (!CommanderNetwork.IsGuest)
        {
            return CommanderGameAccess.GetLocalHq() is FactionHQ hq ? StatusOf(hq) : default;
        }

        float passed = Time.time - remoteAt;
        Status status = remote;
        status.ReadyIn = Mathf.Max(0f, remote.ReadyIn - passed);
        status.RadarLeft = Mathf.Max(0f, remote.RadarLeft - passed);
        status.StageLeft = Mathf.Max(0f, remote.StageLeft - passed);
        return status;
    }

    private static string TargetName(Component pad)
    {
        return CommanderStarFront.TargetOf(pad) is Airbase target ? CommanderCaptureService.GetAirbaseLabel(target) : string.Empty;
    }

    /// <summary>
    /// Whether an AI commander sees less of the enemy than it has itself in the air and at sea. It can't know how much
    /// it misses, so its own strength is its guess at the enemy's.
    /// </summary>
    private static bool WantsRadar(FactionHQ hq)
    {
        int own = hq.factionUnits.Count(id => id.TryGetUnit(out Unit unit) && unit != null && !unit.disabled && unit is Aircraft or Ship);
        int seen = 0;
        foreach (KeyValuePair<PersistentID, TrackingInfo> entry in hq.trackingDatabase)
        {
            if (entry.Value.TryGetUnit(out Unit unit) && unit != null && !unit.disabled && unit is Aircraft or Ship && !ReferenceEquals(unit.NetworkHQ, hq))
            {
                seen++;
            }
        }

        return seen < own;
    }

    private Site? SiteOf(FactionHQ? hq)
    {
        return hq == null ? null : sites.Find(site => site.Standing && ReferenceEquals(site.Hq, hq));
    }

    /// <summary>The pad whose radar satellite is up, also after its site was lost.</summary>
    private Site? RadarOf(FactionHQ hq)
    {
        return sites.Find(site => ReferenceEquals(site.Hq, hq) && site.Pad != null && CommanderStarFront.Read(site.Pad).RadarUp);
    }

    private float SecondsToReady(FactionHQ hq)
    {
        return readyAt.TryGetValue(hq, out float at) ? Mathf.Max(0f, at - Now) : 0f;
    }

    /// <summary>A rocket or satellite of <paramref name="hq"/> on its way, also from a site that was lost since.</summary>
    private Site? BusyOf(FactionHQ hq)
    {
        return sites.Find(site =>
            ReferenceEquals(site.Hq, hq) && site.Pad != null && CommanderStarFront.Read(site.Pad).Stage != CommanderStarFront.Stage.Waiting);
    }

    private Status StatusOf(FactionHQ hq)
    {
        Status status = new()
        {
            Building = SiteOf(hq)?.Building,
            ReadyIn = SecondsToReady(hq),
            RadarLeft = RadarOf(hq) is Site radar ? Mathf.Max(0f, radar.RadarEnds - Now) : 0f,
            Target = SiteOf(hq)?.Pad is Component pad ? TargetName(pad) : string.Empty,
        };
        if (BusyOf(hq)?.Pad is Component busy)
        {
            CommanderStarFront.Reading reading = CommanderStarFront.Read(busy);
            status.Stage = reading.Stage;
            status.Load = reading.Load;
            status.StageLeft = Mathf.Max(0f, reading.StageEnds - Now);
            status.Target = TargetName(busy);
        }

        return status;
    }

    private bool TryLaunch(FactionHQ hq, CommanderStarFront.Load load, out string reason)
    {
        reason = GetBlock(hq, StatusOf(hq), load);
        if (reason.Length > 0 || SiteOf(hq)?.Pad is not Component pad)
        {
            return false;
        }

        if (!CommanderStarFront.TryRollOut(pad, load))
        {
            reason = "The pad isn't ready yet";
            return false;
        }

        hq.AddFunds(-PriceOf(load));
        readyAt[hq] = Now + CommanderStarFront.SecondsBetween(pad);
        CommanderPlugin.Log.LogInfo($"{hq.faction?.name} launches: {NameOf(load)} for {CommanderEconomyService.FundsLabel(PriceOf(load))}.");

        // Every other side learns where it stands, so that its strike aircraft can go for it.
        if (CommanderStarFront.RocketOf(pad) is Unit rocket)
        {
            foreach (FactionHQ other in FactionRegistry.GetAllHQs())
            {
                if (other != null && !ReferenceEquals(other, hq))
                {
                    other.RpcUpdateTrackingInfo(rocket.persistentID);
                }
            }
        }

        return true;
    }

    /// <summary>One look at a pad: its news, the end of its satellite, and whether it is still needed.</summary>
    private bool Follow(Site site)
    {
        if (site.Hq == null || site.Pad == null)
        {
            return false;
        }

        CommanderStarFront.Reading reading = CommanderStarFront.Read(site.Pad);
        if (reading.Events != site.Events)
        {
            site.Events = reading.Events;
            if (reading.Last == CommanderStarFront.Happening.ReachedOrbit && reading.Load == CommanderStarFront.Load.Radar)
            {
                site.RadarEnds = Now + RadarSeconds;
            }

            Tell(site, reading);
        }

        if (reading.RadarUp && Now >= site.RadarEnds)
        {
            CommanderStarFront.RetireRadar(site.Pad);
            Tell(site.Hq, new News(CommanderStarFront.Happening.None, CommanderStarFront.Load.Radar, 0f, string.Empty, null));
            return true;
        }

        if (site.Standing || reading.RadarUp || reading.Stage != CommanderStarFront.Stage.Waiting)
        {
            return true;
        }

        if (site.Pad.TryGetComponent(out Unit unit) && unit.Identity != null)
        {
            CommanderNetwork.Manager?.ServerObjectManager?.Destroy(unit.Identity, true);
        }

        CommanderPlugin.Log.LogInfo($"{site.Hq.faction?.name} has lost its launch site.");
        return false;
    }

    private void Tell(Site site, in CommanderStarFront.Reading reading)
    {
        // Where the news is: the rocket while it stands or climbs, the base below a strike once it is in orbit.
        GlobalPosition? place = reading.Last is CommanderStarFront.Happening.RolledOut or CommanderStarFront.Happening.LostOnPad
            ? site.Ground
            : null;
        string target = string.Empty;
        bool strikes = reading.Last == CommanderStarFront.Happening.StrikeReleased
            || (reading.Last == CommanderStarFront.Happening.ReachedOrbit && reading.Load == CommanderStarFront.Load.Strike);
        if (strikes && CommanderStarFront.TargetOf(site.Pad!) is Airbase below)
        {
            place = below.center.GlobalPosition();
            target = CommanderCaptureService.GetAirbaseLabel(below);
        }

        Tell(site.Hq, new News(reading.Last, reading.Load, Mathf.Max(0f, reading.StageEnds - Now), target, place));
    }

    private void Tell(FactionHQ hq, News news)
    {
        FactionHQ? local = CommanderGameAccess.GetLocalHq();
        foreach (FactionHQ side in FactionRegistry.GetAllHQs())
        {
            if (side == null)
            {
                continue;
            }

            bool own = ReferenceEquals(side, hq);
            if (ReferenceEquals(side, local))
            {
                CommanderAlertService.Instance?.NotifyLaunch(news, own);
            }

            CommanderNetwork.SendToFaction(
                side,
                "launch.news",
                CommanderNetwork.Flag(own),
                CommanderNetwork.Num((int)news.What),
                CommanderNetwork.Num((int)news.Load),
                CommanderNetwork.Num(news.Seconds),
                news.Target,
                news.Place is GlobalPosition place ? CommanderNetwork.Position(place) : string.Empty);
        }
    }

    /// <summary>
    /// An AI commander's launches: a radar satellite while it sees too little of the enemy, else a strike once it has
    /// the money for one.
    /// </summary>
    private void ReviewAi()
    {
        FactionHQ? localHq = CommanderGameAccess.GetLocalHq();
        foreach (Site site in sites.ToArray())
        {
            if (!site.Standing || !CommanderEnemyCommanderService.IsAiFaction(site.Hq, localHq))
            {
                continue;
            }

            CommanderStarFront.Load load = RadarOf(site.Hq) == null && WantsRadar(site.Hq)
                ? CommanderStarFront.Load.Radar
                : CommanderStarFront.Load.Strike;
            TryLaunch(site.Hq, load, out _);
        }
    }

    private void HostLaunch(FactionHQ hq, string[] args)
    {
        CommanderStarFront.Load load = CommanderNetwork.Int(args, 1) == (int)CommanderStarFront.Load.Strike
            ? CommanderStarFront.Load.Strike
            : CommanderStarFront.Load.Radar;
        if (!TryLaunch(hq, load, out string reason))
        {
            CommanderNotice.Fail(reason);
        }
    }

    private void SyncStatus(FactionHQ hq, List<string[]> messages)
    {
        if (!CommanderStarFront.IsLinked)
        {
            return;
        }

        Status status = StatusOf(hq);
        messages.Add(new[]
        {
            "launch.state",
            CommanderNetwork.Id(status.Building),
            CommanderNetwork.Num(status.ReadyIn),
            CommanderNetwork.Num(status.RadarLeft),
            CommanderNetwork.Num((int)status.Stage),
            CommanderNetwork.Num((int)status.Load),
            CommanderNetwork.Num(status.StageLeft),
            status.Target,
        });
    }

    private void ApplyStatus(string[] args)
    {
        remote = new Status
        {
            Building = CommanderNetwork.TryUnit(args, 1, out Unit building) ? building : null,
            ReadyIn = CommanderNetwork.Float(args, 2),
            RadarLeft = CommanderNetwork.Float(args, 3),
            Stage = (CommanderStarFront.Stage)CommanderNetwork.Int(args, 4),
            Load = (CommanderStarFront.Load)CommanderNetwork.Int(args, 5),
            StageLeft = CommanderNetwork.Float(args, 6),
            Target = CommanderNetwork.Arg(args, 7),
        };
        remoteAt = Time.time;
    }

    private void ApplyNews(string[] args)
    {
        News news = new(
            (CommanderStarFront.Happening)CommanderNetwork.Int(args, 2),
            (CommanderStarFront.Load)CommanderNetwork.Int(args, 3),
            CommanderNetwork.Float(args, 4),
            CommanderNetwork.Arg(args, 5),
            CommanderNetwork.TryPosition(args, 6, out GlobalPosition place) ? place : null);
        CommanderAlertService.Instance?.NotifyLaunch(news, CommanderNetwork.Bool(args, 1));
    }

    /// <summary>What a side has of rockets. Times are seconds from now.</summary>
    internal struct Status
    {
        private string? target;

        internal Unit? Building { get; set; }

        internal float ReadyIn { get; set; }

        internal float RadarLeft { get; set; }

        internal CommanderStarFront.Stage Stage { get; set; }

        internal CommanderStarFront.Load Load { get; set; }

        internal float StageLeft { get; set; }

        /// <summary>The base a strike would hit, or nothing.</summary>
        internal string Target { readonly get => target ?? string.Empty; set => target = value; }
    }

    /// <summary>One step of a launch, told to both sides. <see cref="CommanderStarFront.Happening.None"/> is a radar
    /// satellite at the end of its time.</summary>
    internal readonly struct News
    {
        internal News(CommanderStarFront.Happening what, CommanderStarFront.Load load, float seconds, string target, GlobalPosition? place)
        {
            What = what;
            Load = load;
            Seconds = seconds;
            Target = target;
            Place = place;
        }

        internal CommanderStarFront.Happening What { get; }

        internal CommanderStarFront.Load Load { get; }

        /// <summary>Until the next step.</summary>
        internal float Seconds { get; }

        /// <summary>The base a strike hits, or nothing.</summary>
        internal string Target { get; }

        internal GlobalPosition? Place { get; }
    }

    private sealed class Site
    {
        internal Site(FactionHQ hq, Unit building, Component pad, GlobalPosition ground)
        {
            Hq = hq;
            Building = building;
            Pad = pad;
            Ground = ground;
        }

        internal FactionHQ Hq { get; }

        internal Unit Building { get; }

        /// <summary>Null once the game has taken it away.</summary>
        internal Component? Pad { get; }

        /// <summary>Where the rocket's foot stands.</summary>
        internal GlobalPosition Ground { get; }

        internal byte Events { get; set; }

        internal float RadarEnds { get; set; }

        /// <summary>A captured site is lost as well: its new owner has no pad.</summary>
        internal bool Standing => Pad != null && Building != null && !Building.disabled && ReferenceEquals(Building.NetworkHQ, Hq);
    }
}
