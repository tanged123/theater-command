using System.Collections.Generic;

namespace GroundControlRts;

/// <summary>
/// The optional per-side unit cap (Settings > Gameplay). Counts a faction's live vehicles, ships
/// and aircraft, and is asked at every door a unit comes out of: the depot, the hangar, the naval
/// purchase, and the enemy commander's buy review, so the AI stops spending on units it cannot
/// field. Starting builders and SAM site emplacements are not capped.
/// </summary>
/// <remarks>
/// The cap is the host's setting: every spawn runs on the host, and a guest is sent the host's
/// choice with the sync (<see cref="HostMode"/>), so its buttons refuse what the host would and
/// its settings show the host's cap, locked.
/// </remarks>
internal static class CommanderUnitCap
{
    internal const int ModePerformance = 0;
    internal const int ModeNormal = 1;
    internal const int ModeLarge = 2;

    /// <summary>Highest ship, artillery or aircraft cap the settings offer.</summary>
    internal const int MaxKindCap = 50;

    private const string RadarSamKind = "RADAR SAM";

    /// <summary>Radar SAM launchers a base may have: the three sites of four launchers an AI commander plans for one.</summary>
    private const int RadarSamsPerBase = 12;

    /// <summary>The most radar SAM launchers a side may field, however many bases it holds: the AI's ten sites.</summary>
    private const int MaxRadarSams = 40;

    private static readonly int[] Caps = { 60, 150, 300, 450 };
    private static readonly string[] Labels = { "PERFORMANCE", "NORMAL", "LARGE", "ULTRA" };

    // Factions refused since they last had room, so the log or the player's notice says "capped"
    // once, not every tick.
    private static readonly HashSet<FactionHQ> Logged = new();

    // Same, per faction and kind ("SHIP", "ARTILLERY", "RADAR SAM" or "AIRCRAFT").
    private static readonly HashSet<(FactionHQ, string)> LoggedKind = new();

    internal static int ModeCount => Caps.Length;

    /// <summary>
    /// Ships each side may have afloat, 0 for no limit. Set per mission (Theater Command Settings), apart from
    /// the unit cap, and read from the mission's tags, which reach every guest with the mission.
    /// </summary>
    internal static int ShipCap => UnityEngine.Mathf.Clamp(CommanderMapSettings.OverrideInt(CommanderMapSettings.ShipCapPrefix) ?? 0, 0, MaxKindCap);

    /// <summary>Artillery vehicles each side may field, 0 for no limit. Like <see cref="ShipCap"/>.</summary>
    internal static int ArtilleryCap => UnityEngine.Mathf.Clamp(CommanderMapSettings.OverrideInt(CommanderMapSettings.ArtilleryCapPrefix) ?? 0, 0, MaxKindCap);

    /// <summary>Aircraft each side may have up, 0 for no limit. Like <see cref="ShipCap"/>.</summary>
    internal static int AircraftCap => UnityEngine.Mathf.Clamp(CommanderMapSettings.OverrideInt(CommanderMapSettings.AircraftCapPrefix) ?? 0, 0, MaxKindCap);

    /// <summary>Radar SAM launchers <paramref name="hq"/> may field, 0 for no limit. It grows with the bases held, and a
    /// side that loses a base keeps the launchers it has. Only where the RTS rules are on.</summary>
    internal static int RadarSamCap(FactionHQ? hq)
    {
        return hq == null || !CommanderFeatureGate.AdvancedFeaturesEnabled
            ? 0
            : UnityEngine.Mathf.Clamp(CommanderVictoryService.CountBases(hq) * RadarSamsPerBase, RadarSamsPerBase, MaxRadarSams);
    }

    /// <summary>On a guest, the host's mode, -1 for off. A host without the mod sends nothing, and has no cap.</summary>
    internal static int HostMode { get; set; } = -1;

    internal static bool Enabled => CommanderNetwork.IsGuest ? HostMode >= 0 : CommanderSettings.UnitCapEnabled;

    internal static int Mode => CommanderNetwork.IsGuest ? HostMode : CommanderSettings.UnitCapMode;

    internal static int Cap => GetCap(Mode);

    /// <summary>
    /// Ground vehicles an AI side may field: two thirds of the cap. The cap counts aircraft too, and
    /// factories keep the vehicle reserve topped up, so on PERFORMANCE (60) both AI commanders filled
    /// every slot with APCs and never launched another aircraft.
    /// </summary>
    internal static int GroundCap => Cap * 2 / 3;

    /// <summary>The most of any one unit an AI side may field: 60% of the cap.</summary>
    internal static int TypeCap => Cap * 3 / 5;

    /// <summary>Air defence vehicles an AI side may own under the cap: 30% of its ground share.</summary>
    internal static int AirDefenceCap => GroundCap * 3 / 10;

    /// <summary>Free builders the Champions deal hands an AI side under the cap: a tenth of it.</summary>
    internal static int BuilderCap => Cap / 10;

    internal static int GetCap(int mode)
    {
        return Caps[UnityEngine.Mathf.Clamp(mode, 0, Caps.Length - 1)];
    }

    internal static string GetLabel(int mode)
    {
        return Labels[UnityEngine.Mathf.Clamp(mode, 0, Labels.Length - 1)];
    }

    /// <summary>Plants of one kind per base worth building under the cap: 1, 2, 5 for 60, 150, 300.
    /// Every plant fills the reserve whether or not there is room to field it, so past this the AI
    /// was saving its money for buildings that only made units to sit in storage.</summary>
    internal static int FactoriesPerBase(int uncapped)
    {
        return Enabled ? UnityEngine.Mathf.Clamp(Cap / 60, 1, uncapped) : uncapped;
    }

    /// <summary>An AI commander plays this side: every side with AI COMMANDERS on both, else
    /// <see cref="CommanderEnemyCommanderService.IsAiFaction"/>.</summary>
    internal static bool IsAiSide(FactionHQ? hq)
    {
        return CommanderEnemyCommanderService.BothSides
            || CommanderEnemyCommanderService.IsAiFaction(hq, CommanderGameAccess.GetLocalHq());
    }

    /// <summary>
    /// True when an AI side already fields 60% of the cap in this one unit. The spawn is refused and
    /// the unit stays in the faction's reserve, which the game deploys again once losses make room.
    /// </summary>
    internal static bool IsAiTypeFull(FactionHQ? hq, UnitDefinition? definition)
    {
        if (!Enabled || hq == null || hq.factionUnits == null || definition == null || !IsAiSide(hq))
        {
            return false;
        }

        int count = 0;
        foreach (PersistentID id in hq.factionUnits)
        {
            if (id.TryGetUnit(out Unit unit) && !unit.disabled && ReferenceEquals(unit.definition, definition))
            {
                count++;
            }
        }

        return count >= TypeCap;
    }

    /// <summary>True when an AI side's ground vehicles have taken their share of the cap.</summary>
    internal static bool IsGroundFull(FactionHQ? hq)
    {
        if (!Enabled || hq == null || hq.factionUnits == null)
        {
            return false;
        }

        int count = 0;
        foreach (PersistentID id in hq.factionUnits)
        {
            if (id.TryGetUnit(out Unit unit) && !unit.disabled && unit is GroundVehicle)
            {
                count++;
            }
        }

        return count >= GroundCap;
    }

    internal static int CountUnits(FactionHQ hq)
    {
        int count = 0;
        foreach (PersistentID id in hq.factionUnits)
        {
            if (id.TryGetUnit(out Unit unit) && !unit.disabled && (unit is GroundVehicle || unit is Ship || unit is Aircraft))
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>
    /// True when <paramref name="hq"/> may not field another unit. Shows the refusal to the local
    /// player when they asked for the unit (<paramref name="tellPlayer"/>; the game's own reserve
    /// deployment would repeat it every tick), and logs it once per capped stretch for anyone else.
    /// </summary>
    internal static bool IsFull(FactionHQ? hq, bool tellPlayer = true)
    {
        // A hired commander's own cap, set on its row: its buy review and launches stop there.
        if (CommanderBaseScope.Covers(hq) && CommanderBaseScope.IsAtHiredCap())
        {
            return true;
        }

        if (!Enabled || hq == null || hq.factionUnits == null)
        {
            return false;
        }

        int count = CountUnits(hq);
        if (count < Cap)
        {
            Logged.Remove(hq);
            return false;
        }

        // GetLocalHq is the guest's faction while the host runs a guest's request, and Fail then
        // sends the notice to that guest. Once per capped stretch: queued buys retry every few
        // seconds and kept the banner up for as long as the side stayed full.
        if (ReferenceEquals(hq, CommanderGameAccess.GetLocalHq()))
        {
            if (tellPlayer && Logged.Add(hq))
            {
                CommanderNotice.Fail($"You are at the limit of {Cap} units.");
            }
        }
        else if (Logged.Add(hq))
        {
            CommanderPlugin.Log.LogInfo($"{hq.faction?.factionName} is at the unit cap ({count} / {Cap}); its spawns are held.");
        }

        return true;
    }

    /// <summary>True when the side is at the aircraft cap, for spawns that pick their airframe later.</summary>
    internal static bool IsAircraftFull(FactionHQ? hq)
    {
        return AircraftCap > 0 && CountAircraft(hq) >= AircraftCap;
    }

    /// <summary>
    /// The most aircraft an AI launches for one side: <paramref name="authored"/>, or the player's
    /// performance setting or the mission's cap where one of those is lower.
    /// </summary>
    internal static int AiAircraftLimit(int authored)
    {
        int limit = authored;
        if (CommanderSettings.AiAircraftPerSide > 0)
        {
            limit = UnityEngine.Mathf.Min(limit, CommanderSettings.AiAircraftPerSide);
        }

        return AircraftCap > 0 ? UnityEngine.Mathf.Min(limit, AircraftCap) : limit;
    }

    /// <summary>Every aircraft the side has in the world, whoever flies it: parked and taxiing ones cost
    /// as much frame time as the ones in the air. Aces are extra: they come and go by themselves.</summary>
    internal static int CountAircraft(FactionHQ? hq)
    {
        if (hq == null || hq.factionUnits == null)
        {
            return 0;
        }

        int count = 0;
        foreach (PersistentID id in hq.factionUnits)
        {
            if (id.TryGetUnit(out Unit unit) && !unit.disabled && unit is Aircraft aircraft && !CommanderAces.IsAce(aircraft))
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>
    /// True when <paramref name="definition"/> is a ship, artillery, a radar SAM or an aircraft and the side is at
    /// that kind's cap. Tells and logs like <see cref="IsFull"/>.
    /// </summary>
    internal static bool IsKindFull(FactionHQ? hq, UnitDefinition? definition, bool tellPlayer = true)
    {
        string kind = definition is ShipDefinition ? "SHIP"
            : definition is AircraftDefinition ? "AIRCRAFT"
            : definition is VehicleDefinition { vehicleType: VehicleType.ART } ? "ARTILLERY"
            : definition is VehicleDefinition { vehicleType: VehicleType.R_SAM } ? RadarSamKind
            : string.Empty;
        int cap = kind switch { "SHIP" => ShipCap, "AIRCRAFT" => AircraftCap, "ARTILLERY" => ArtilleryCap, RadarSamKind => RadarSamCap(hq), _ => 0 };
        if (cap <= 0 || hq == null || hq.factionUnits == null)
        {
            return false;
        }

        int count = 0;
        foreach (PersistentID id in hq.factionUnits)
        {
            if (id.TryGetUnit(out Unit unit) && !unit.disabled
                && (kind == "SHIP" ? unit is Ship
                    : kind == "AIRCRAFT" ? unit is Aircraft
                    : kind == RadarSamKind ? unit.definition is VehicleDefinition { vehicleType: VehicleType.R_SAM }
                    : unit.definition is VehicleDefinition { vehicleType: VehicleType.ART }))
            {
                count++;
            }
        }

        if (count < cap)
        {
            LoggedKind.Remove((hq, kind));
            return false;
        }

        if (ReferenceEquals(hq, CommanderGameAccess.GetLocalHq()))
        {
            if (tellPlayer && LoggedKind.Add((hq, kind)))
            {
                CommanderNotice.Fail($"{kind}: you have {count}, and the limit is {cap}.");
            }
        }
        else if (LoggedKind.Add((hq, kind)))
        {
            CommanderPlugin.Log.LogInfo($"{hq.faction?.factionName} is at the {kind} cap ({count} / {cap}); those spawns are held.");
        }

        return true;
    }
}
