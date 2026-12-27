using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Text;
using BepInEx;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// Writes down what each side of a match between AI commanders fields, loses and researches, with
/// prices, and its funds every minute: a tab-separated file per match, for balancing.
/// </summary>
/// <remarks>
/// Read off the units on the field rather than at each of the many places that buy one, so nothing
/// bought or built by a new route is missed. An aircraft that lands and is put away is "stored".
/// </remarks>
internal sealed class CommanderMatchRecord : ICommanderTickPersistent, ICommanderResetSession
{
    private const float ScanIntervalSeconds = 5f;
    private const float SummaryIntervalSeconds = 60f;
    private const string FolderName = "theater-command-matches";

    private static readonly CommanderTech[] Techs = (CommanderTech[])Enum.GetValues(typeof(CommanderTech));

    private readonly Dictionary<Unit, Entry> known = new();
    private readonly Dictionary<FactionHQ, Side> sides = new();
    private readonly List<Unit> goneScratch = new();
    private readonly List<Standing> standings = new();
    private readonly StringBuilder pending = new();
    private string? path;
    private float nextScanAt;
    private float nextSummaryAt;
    private bool started;
    private bool failed;

    internal CommanderMatchRecord()
    {
        Instance = this;
    }

    internal static CommanderMatchRecord? Instance { get; private set; }

    /// <summary>How each side stands, refreshed with every scan. Empty in a match that is not recorded.</summary>
    internal IReadOnlyList<Standing> Standings => standings;

    public void TickPersistent()
    {
        if (failed
            || !CommanderMapSettings.InMatch
            || CommanderNetwork.IsGuest
            || !CommanderEnemyCommanderService.BothSides
            || CommanderEnemyCommanderService.EffectiveMode == CommanderEnemyCommanderService.ModeOff
            || !CommanderScheduler.IsDue(ref nextScanAt, ScanIntervalSeconds))
        {
            return;
        }

        ScanField();
        ScanGone();
        ScanResearch();
        started = true;
        RefreshStandings();
        if (CommanderScheduler.IsDue(ref nextSummaryAt, SummaryIntervalSeconds))
        {
            Summarise();
            Save();
        }
    }

    public void ResetSession()
    {
        Save();
        known.Clear();
        sides.Clear();
        standings.Clear();
        path = null;
        nextScanAt = 0f;
        nextSummaryAt = 0f;
        started = false;
        failed = false;
    }

    private static string Kind(Unit unit)
    {
        return unit switch
        {
            Aircraft => "aircraft",
            GroundVehicle => "vehicle",
            Ship => "ship",
            Building => "building",
            _ => string.Empty,
        };
    }

    private static string Number(float value)
    {
        return value.ToString("0.##", CultureInfo.InvariantCulture);
    }

    private void ScanField()
    {
        foreach (Unit unit in UnitRegistry.allUnits)
        {
            if (unit == null || unit.disabled || unit.definition == null || known.ContainsKey(unit))
            {
                continue;
            }

            string kind = Kind(unit);
            FactionHQ hq = unit.NetworkHQ;
            if (kind.Length == 0 || hq == null || hq.faction == null)
            {
                continue;
            }

            known[unit] = new Entry(hq, kind, unit.definition.unitName, unit.definition.value);
            Side side = GetSide(hq);
            side.Fielded += started ? unit.definition.value : 0f;
            Write(hq, started ? "fielded" : "start", kind, unit.definition.unitName, unit.definition.value);
        }
    }

    private void ScanGone()
    {
        goneScratch.Clear();
        foreach (KeyValuePair<Unit, Entry> pair in known)
        {
            Entry entry = pair.Value;
            bool gone = pair.Key == null;
            if (!gone && !pair.Key!.disabled)
            {
                continue;
            }

            goneScratch.Add(pair.Key!);
            if (entry.Hq == null)
            {
                continue;
            }

            // One put away after landing is disabled as well, and removed two seconds later; a wreck stays longer.
            bool stored = entry.Kind == "aircraft" && (gone || pair.Key!.unitState == Unit.UnitState.Returned);
            if (!stored)
            {
                GetSide(entry.Hq).Lost += entry.Value;
            }

            Write(entry.Hq, stored ? "stored" : "lost", entry.Kind, entry.Name, entry.Value);
        }

        foreach (Unit unit in goneScratch)
        {
            known.Remove(unit);
        }
    }

    private void ScanResearch()
    {
        foreach (KeyValuePair<FactionHQ, Side> pair in sides)
        {
            if (pair.Key == null)
            {
                continue;
            }

            for (int i = 0; i < Techs.Length; i++)
            {
                int level = CommanderEconomyService.GetTechLevel(pair.Key, Techs[i]);
                if (level > pair.Value.TechLevels[i])
                {
                    Write(pair.Key, "researched", $"level {level}", CommanderEconomyService.GetTechName(Techs[i]), 0f);
                    pair.Value.Researched += level - pair.Value.TechLevels[i];
                    pair.Value.LatestTech = CommanderEconomyService.GetTechName(Techs[i]);
                }

                pair.Value.TechLevels[i] = level;
            }

            for (int i = 0; i < CommanderProgrammes.Count; i++)
            {
                CommanderProgramme programme = (CommanderProgramme)i;
                bool opened = CommanderProgrammes.Of(programme).Tier > 1 && CommanderEconomyService.HasProgramme(pair.Key, programme);
                if (opened && !pair.Value.Programmes[i])
                {
                    Write(pair.Key, "researched", "programme", CommanderProgrammes.Of(programme).Name, 0f);
                    pair.Value.Researched++;
                    pair.Value.LatestTech = CommanderProgrammes.Of(programme).Name;
                }

                pair.Value.Programmes[i] = opened;
            }
        }
    }

    private void RefreshStandings()
    {
        standings.Clear();
        foreach (KeyValuePair<FactionHQ, Side> pair in sides)
        {
            if (pair.Key == null)
            {
                continue;
            }

            Standing standing = new(pair.Key, CommanderEconomyService.GetEnemyIncomePerMinute(pair.Key), pair.Value);
            foreach (Entry entry in known.Values)
            {
                if (ReferenceEquals(entry.Hq, pair.Key))
                {
                    standing.Count(entry.Kind);
                }
            }

            standings.Add(standing);
        }
    }

    private void Summarise()
    {
        foreach (Standing side in standings)
        {
            string field = $"{side.Aircraft} aircraft, {side.Vehicles} vehicles, {side.Ships} ships, {side.Buildings} buildings";
            Write(side.Hq, "funds", "now", field, side.Hq.factionFunds);
            Write(side.Hq, "funds", "income a minute", field, side.Income);
            CommanderPlugin.Log.LogInfo(
                $"Match record, {side.Hq.faction.factionName}: funds {side.Hq.factionFunds:0}, fielded {side.Fielded:0}, lost {side.Lost:0}; {field}.");
        }
    }

    private Side GetSide(FactionHQ hq)
    {
        if (!sides.TryGetValue(hq, out Side side))
        {
            side = new Side();
            sides[hq] = side;
        }

        return side;
    }

    private void Write(FactionHQ hq, string what, string kind, string name, float value)
    {
        pending.Append(Number(Time.timeSinceLevelLoad)).Append('\t').Append(hq.faction.factionName).Append('\t').Append(what)
            .Append('\t').Append(kind).Append('\t').Append(name).Append('\t').Append(Number(value)).Append('\n');
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A record that cannot be written must not disturb the match.")]
    private void Save()
    {
        if (pending.Length == 0)
        {
            return;
        }

        try
        {
            if (path == null)
            {
                string folder = Path.Combine(Paths.BepInExRootPath, FolderName);
                Directory.CreateDirectory(folder);
                path = Path.Combine(folder, DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".tsv");
                File.WriteAllText(path, "seconds\tside\twhat\tkind\tname\tvalue\n");
                CommanderPlugin.Log.LogInfo($"Recording this match in {FolderName}/{Path.GetFileName(path)}.");
            }

            File.AppendAllText(path, pending.ToString());
        }
        catch (Exception e)
        {
            failed = true;
            CommanderPlugin.Log.LogWarning($"This match is not recorded any further: {e.Message}");
        }

        pending.Clear();
    }

    /// <summary>One side as the spectator's overview shows it.</summary>
    internal sealed class Standing
    {
        internal Standing(FactionHQ hq, float income, Side side)
        {
            Hq = hq;
            Income = income;
            Fielded = side.Fielded;
            Lost = side.Lost;
            Researched = side.Researched;
            LatestTech = side.LatestTech;
        }

        internal FactionHQ Hq { get; }

        internal float Income { get; }

        internal float Fielded { get; }

        internal float Lost { get; }

        internal int Researched { get; }

        internal string LatestTech { get; }

        internal int Aircraft { get; private set; }

        internal int Vehicles { get; private set; }

        internal int Ships { get; private set; }

        internal int Buildings { get; private set; }

        internal void Count(string kind)
        {
            switch (kind)
            {
                case "aircraft":
                    Aircraft++;
                    break;
                case "vehicle":
                    Vehicles++;
                    break;
                case "ship":
                    Ships++;
                    break;
                default:
                    Buildings++;
                    break;
            }
        }
    }

    internal sealed class Side
    {
        internal float Fielded { get; set; }

        internal float Lost { get; set; }

        internal int Researched { get; set; }

        internal string LatestTech { get; set; } = string.Empty;

        internal int[] TechLevels { get; } = new int[Techs.Length];

        internal bool[] Programmes { get; } = new bool[CommanderProgrammes.Count];
    }

    private sealed class Entry
    {
        internal Entry(FactionHQ hq, string kind, string name, float value)
        {
            Hq = hq;
            Kind = kind;
            Name = name;
            Value = value;
        }

        internal FactionHQ Hq { get; }

        internal string Kind { get; }

        internal string Name { get; }

        internal float Value { get; }
    }
}
