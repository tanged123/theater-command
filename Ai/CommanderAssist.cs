using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// The assist: the player's own side is run by the same AI commander the other side has, except for what the player does.
/// This holds what the player decided: whether it runs, in which areas, what it may spend and which units are theirs.
/// The turn itself is <c>CommanderEnemyCommanderService.TickAssist</c>.
/// </summary>
internal static class CommanderAssist
{
    /// <summary>How long a unit stays the player's after its order is done, or after it was bought.</summary>
    private const float ReleaseSeconds = 120f;

    /// <summary>The player's units, and when each was last seen following an order.</summary>
    private static readonly Dictionary<PersistentID, float> Yours = new();

    private static readonly List<PersistentID> Released = new();
    private static readonly int[] Fielded = new int[3];
    private static int keptPercent = -1;

    /// <summary>What the assist can take over, each with its own switch.</summary>
    [System.Flags]
    internal enum Area
    {
        /// <summary>Nothing.</summary>
        None = 0,

        /// <summary>Vehicles, aircraft and ships.</summary>
        Buying = 1,

        /// <summary>Buildings, upgrades and the repair vehicles that put them up.</summary>
        Building = 2,

        /// <summary>What the labs work on, whenever the player's queue is empty.</summary>
        Research = 4,

        /// <summary>Where vehicles go.</summary>
        Ground = 8,

        /// <summary>Which aircraft take off, and what for.</summary>
        Air = 16,

        /// <summary>Where ships go.</summary>
        Sea = 32,

        /// <summary>Fuel and ammunition for every depot.</summary>
        Supplies = 64,
    }

    /// <summary>The switch in the top bar.</summary>
    internal static bool On { get => CommanderSettings.AssistOn; set => CommanderSettings.AssistOn = value; }

    /// <summary>The commander playing the side, with its own purse. Null until its first turn and once it is switched off.</summary>
    internal static CommanderEconomyService.HiredCommander? Commander { get; private set; }

    internal static string LastBuilt { get; set; } = string.Empty;

    internal static float LastRestock { get; set; }

    internal static bool May(Area area)
    {
        return ((Area)CommanderSettings.AssistAreas & area) == area;
    }

    internal static void Allow(Area area, bool allowed)
    {
        Area areas = (Area)CommanderSettings.AssistAreas;
        CommanderSettings.AssistAreas = (int)(allowed ? areas | area : areas & ~area);
    }

    internal static string NameOf(Area area)
    {
        return area.ToString();
    }

    /// <summary>
    /// Whether the assist plays <paramref name="hq"/>: the switch is on, it is the host's own side, and no AI
    /// commander has that side already (as with AI on both sides while the command view is closed).
    /// </summary>
    internal static bool Runs(FactionHQ? hq)
    {
        if (!On || hq == null || CommanderNetwork.IsGuest || !hq.IsServer)
        {
            return false;
        }

        if (CommanderBaseScope.Active)
        {
            return CommanderBaseScope.WholeSide && CommanderBaseScope.Covers(hq);
        }

        return GameManager.GetLocalHQ(out FactionHQ own)
            && ReferenceEquals(own, hq)
            && !CommanderEnemyCommanderService.IsAiFaction(hq, CommanderGameAccess.GetLocalHq());
    }

    /// <summary>The assist's commander for <paramref name="hq"/>, made at its first turn with its share of the treasury.</summary>
    internal static CommanderEconomyService.HiredCommander Take(FactionHQ hq)
    {
        if (Commander == null || !ReferenceEquals(Commander.Hq, hq))
        {
            Commander = new CommanderEconomyService.HiredCommander { Hq = hq, Name = "Assist", UnitCap = 0 };
            keptPercent = -1;
            CommanderPlugin.Log.LogInfo($"Assist: the AI commander helps {hq.faction?.name}.");
        }

        if (keptPercent != CommanderSettings.AssistKeptPercent)
        {
            keptPercent = CommanderSettings.AssistKeptPercent;
            Commander.Budget = Mathf.Max(0f, hq.factionFunds) * (100 - keptPercent) / 100f;
        }

        return Commander;
    }

    /// <summary>The assist's share of what the side earned.</summary>
    internal static void Pay(float earned)
    {
        if (Commander != null)
        {
            Commander.Budget += earned * (100 - CommanderSettings.AssistKeptPercent) / 100f;
        }
    }

    /// <summary>Switched off, or the match is over: what it bought and has not rolled out goes to the player's stock.</summary>
    internal static void End(bool matchOver)
    {
        if (Commander?.Hq is FactionHQ hq && !matchOver)
        {
            foreach (KeyValuePair<UnitDefinition, int> entry in Commander.Reserve)
            {
                if (entry.Value > 0)
                {
                    hq.ModifyUnitSupply(entry.Key, entry.Value);
                }
            }

            CommanderPlugin.Log.LogInfo($"Assist: off, {hq.faction?.name} is the player's alone.");
        }

        Commander = null;
        LastBuilt = string.Empty;
        LastRestock = 0f;
        Yours.Clear();
        System.Array.Clear(Fielded, 0, Fielded.Length);
    }

    /// <summary>
    /// The units the assist may move this turn. A unit the player gave an order, stopped or told to hold is theirs from
    /// then on, one they have selected is left alone as well, and a unit whose order is long done comes back.
    /// </summary>
    internal static void Collect(FactionHQ hq, List<PersistentID> into)
    {
        float now = Time.time;
        System.Array.Clear(Fielded, 0, Fielded.Length);
        CommanderMoveService? moves = CommanderMoveService.Instance;
        CommanderAirCommandService? air = CommanderAirCommandService.Instance;
        foreach (PersistentID id in hq.factionUnits)
        {
            if (!id.TryGetUnit(out Unit unit) || unit == null || unit.disabled || CommanderMissionUnits.Keeps(unit)
                || CommanderEconomyService.Instance?.IsHiredUnit(id) == true)
            {
                continue;
            }

            int kind = KindOf(unit);
            if (kind < 0)
            {
                into.Add(id);
                continue;
            }

            bool claimed = Yours.TryGetValue(id, out float seen);
            bool busy = unit is Aircraft aircraft
                ? claimed && air?.IsCommandedAircraft(aircraft) == true
                : moves?.IsPlayerHeld(unit) == true;
            if (busy)
            {
                Yours[id] = now;
                continue;
            }

            if (claimed && now - seen < ReleaseSeconds)
            {
                continue;
            }

            Yours.Remove(id);
            Fielded[kind]++;
            if (moves?.IsSelected(unit) != true)
            {
                into.Add(id);
            }
        }

        foreach (PersistentID id in Yours.Keys)
        {
            if (!id.TryGetUnit(out Unit unit) || unit == null || unit.disabled)
            {
                Released.Add(id);
            }
        }

        for (int i = 0; i < Released.Count; i++)
        {
            Yours.Remove(Released[i]);
        }

        Released.Clear();
    }

    /// <summary>The player ordered, launched or bought this unit. What an AI commander does in its own turn doesn't count.</summary>
    internal static void Claim(Unit? unit)
    {
        if (Commander != null && !CommanderBaseScope.Active && unit != null && KindOf(unit) >= 0 && ReferenceEquals(unit.NetworkHQ, Commander.Hq))
        {
            Yours[unit.persistentID] = Time.time;
        }
    }

    internal static bool IsYours(Unit? unit)
    {
        return Commander != null && unit != null && Yours.ContainsKey(unit.persistentID);
    }

    /// <summary>What the assist is busy with in one area, in a few words.</summary>
    internal static string DoingIn(Area area)
    {
        if (Commander == null)
        {
            return string.Empty;
        }

        return area switch
        {
            Area.Buying => Commander.LastBought.Length > 0 ? $"Last: {Commander.LastBought}" : "Nothing yet",
            Area.Building => LastBuilt.Length > 0 ? $"Last: {LastBuilt}" : "Nothing yet",
            Area.Research => CommanderEconomyService.GetProgrammeQueue(Commander.Hq) is { Count: > 0 } programmes ? CommanderProgrammes.Of(programmes[0]).Name
                : CommanderEconomyService.GetResearchQueue(Commander.Hq) is { Count: > 0 } queue ? CommanderEconomyService.GetTechName(queue[0]) : "Nothing right now",
            Area.Ground => Count(Fielded[0], "vehicle"),
            Area.Air => Count(Fielded[1], "aircraft", "aircraft"),
            Area.Sea => Count(Fielded[2], "ship"),
            Area.Supplies => LastRestock > 0f ? $"Last: {CommanderEconomyService.FundsLabel(LastRestock)}" : "Depots are stocked",
            _ => string.Empty,
        };
    }

    /// <summary>How many units follow the player's orders and are left alone.</summary>
    internal static int CountYours()
    {
        return Yours.Count;
    }

    /// <summary>Hands a unit back: its order ends, and the assist may use it from its next turn on.</summary>
    internal static void GiveBack(Unit unit)
    {
        CommanderMoveService.Instance?.Release(unit);
        Yours.Remove(unit.persistentID);
    }

    internal static void GiveAllBack()
    {
        foreach (PersistentID id in Yours.Keys)
        {
            if (id.TryGetUnit(out Unit unit) && unit != null)
            {
                CommanderMoveService.Instance?.Release(unit);
            }
        }

        Yours.Clear();
    }

    private static string Count(int count, string one, string? many = null)
    {
        return count == 1 ? $"1 {one}" : $"{count} {many ?? one + "s"}";
    }

    /// <summary>0 a vehicle, 1 an aircraft, 2 a ship, -1 anything that takes no orders.</summary>
    private static int KindOf(Unit unit)
    {
        return unit is GroundVehicle ? 0 : unit is Aircraft ? 1 : unit is Ship ? 2 : -1;
    }
}
