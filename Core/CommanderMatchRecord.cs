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
    private readonly StringBuilder pending = new();
    private string? path;
    private float nextScanAt;
    private float nextSummaryAt;
    private bool started;
    private bool failed;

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
                }

                pair.Value.TechLevels[i] = level;
            }
        }
    }

    private void Summarise()
    {
        foreach (KeyValuePair<FactionHQ, Side> pair in sides)
        {
            FactionHQ hq = pair.Key;
            if (hq == null)
            {
                continue;
            }

            Dictionary<string, int> alive = new() { ["aircraft"] = 0, ["vehicle"] = 0, ["ship"] = 0, ["building"] = 0 };
            foreach (Entry entry in known.Values)
            {
                if (ReferenceEquals(entry.Hq, hq))
                {
                    alive[entry.Kind]++;
                }
            }

            string field = $"{alive["aircraft"]} aircraft, {alive["vehicle"]} vehicles, {alive["ship"]} ships, {alive["building"]} buildings";
            Write(hq, "funds", "now", field, hq.factionFunds);
            Write(hq, "funds", "income a minute", field, CommanderEconomyService.GetEnemyIncomePerMinute(hq));
            CommanderPlugin.Log.LogInfo(
                $"Match record, {hq.faction.factionName}: funds {hq.factionFunds:0}, fielded {pair.Value.Fielded:0}, lost {pair.Value.Lost:0}; {field}.");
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

    private sealed class Side
    {
        internal float Fielded { get; set; }

        internal float Lost { get; set; }

        internal int[] TechLevels { get; } = new int[Techs.Length];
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
