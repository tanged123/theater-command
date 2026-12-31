using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace GroundControlRts;

/// <summary>
/// What the alerts panel says, and in which order. It takes every report of a match and turns the flood into a few
/// lines: the important ones first and for longest, one line for each fight that is brought up to date where it
/// stands, and a running count for the small losses.
/// </summary>
/// <remarks>It knows no unit and draws nothing, so <see cref="SelfCheck"/> can play a match through it at load.</remarks>
internal sealed class CommanderAlertBook
{
    /// <summary>How long a line stays after the last news about it, by rank.</summary>
    internal const float MajorSeconds = 60f;
    internal const float NormalSeconds = 35f;

    /// <summary>This many units hit, or lost, make a fight worth its own line.</summary>
    internal const int FightHits = 3;
    internal const int FightLosses = 2;

    private const float FightMeters = 6000f;
    private const float HitSeconds = 30f;
    private const float FightSeconds = 40f;
    private const float SmallLossSeconds = 120f;
    private const float FoldSeconds = 120f;
    private const float MuteSeconds = 45f;

    private readonly List<Entry> entries = new();
    private readonly List<Fight> fights = new();
    private readonly Dictionary<string, float> mutedUntil = new();
    private readonly Func<GlobalPosition, string> placeName;
    private int nextFight;

    internal CommanderAlertBook(Func<GlobalPosition, string> placeName)
    {
        this.placeName = placeName;
    }

    internal enum Rank
    {
        /// <summary>Two lines with a bar at the side.</summary>
        Major,

        /// <summary>One line.</summary>
        Normal,
    }

    internal enum Tone
    {
        Plain,
        Good,
        Bad,

        /// <summary>Something the player should do.</summary>
        Ask,
    }

    /// <summary>What a click opens when the news has no place on the map.</summary>
    internal enum Opens
    {
        Nothing,
        Research,
        Supplies,
    }

    /// <summary>"3 × M12 Jackknife, Linebreaker and 4 more", the most numerous first.</summary>
    internal static string Count(IEnumerable<string> names, int kinds)
    {
        List<IGrouping<string, string>> groups = names.GroupBy(name => name).OrderByDescending(group => group.Count()).ToList();
        string text = string.Join(", ", groups.Take(kinds).Select(group => group.Count() > 1 ? $"{Number(group.Count())} × {group.Key}" : group.Key));
        int rest = groups.Skip(kinds).Sum(group => group.Count());
        return rest > 0 ? $"{text} and {Number(rest)} more" : text;
    }

    internal static void SelfCheck()
    {
        CommanderAlertBook book = new(_ => "Agrapol");
        List<Entry> shown = new();
        GlobalPosition here = new(0f, 0f, 0f);
        GlobalPosition far = new(50000f, 0f, 0f);
        book.NoteHit(1, here, 0f);
        book.NoteLoss(9, "Truck", far, 0f);
        book.Show(shown, 8);
        Expect(shown.Count == 0 && book.SmallLosses() == "Also lost: Truck", "one hit and one loss are small");

        book.NoteHit(2, here, 1f);
        book.NoteHit(3, here, 2f);
        book.NoteLoss(3, "Tank", here, 3f);
        book.NoteHit(4, here, 4f);
        book.Show(shown, 8);
        Expect(shown.Count == 1 && shown[0].Title == "Fight at Agrapol" && shown[0].Detail == "3 under attack, 1 lost", "a fight is one line");

        Expect(book.Post(new Entry("base", Rank.Major, Tone.Bad, "Base under attack", string.Empty), 5f), "new news is new");
        Expect(!book.Post(new Entry("base", Rank.Major, Tone.Bad, "Base under attack", "2 buildings hit"), 6f), "old news is not");
        book.Show(shown, 8);
        Expect(shown.Count == 2 && shown[0].Key == "base" && shown[0].Detail.Length > 0, "major news is on top and up to date");

        book.Fold(new Entry("tech", Rank.Normal, Tone.Good, "Research done", string.Empty), "Radar", 7f);
        book.Fold(new Entry("tech", Rank.Normal, Tone.Good, "Research done", string.Empty), "Armour", 8f);
        book.Show(shown, 8);
        Expect(shown.Count == 3 && shown[1].Names.Count == 2, "projects fold into one line");

        book.Dismiss(shown[0], 9f);
        Expect(!book.Post(new Entry("base", Rank.Major, Tone.Bad, "Base under attack", string.Empty), 10f), "dismissed news stays quiet");
        book.Prune(500f);
        book.Show(shown, 8);
        Expect(shown.Count == 0 && book.SmallLosses().Length == 0, "old news goes");
    }

    /// <summary>
    /// Adds a line, or brings the one with the same key up to date.
    /// </summary>
    /// <returns>True for a new line, which is when it deserves a mark on the map.</returns>
    internal bool Post(Entry news, float now)
    {
        if (mutedUntil.TryGetValue(news.Key, out float until) && now < until)
        {
            return false;
        }

        Entry? old = entries.Find(entry => entry.Key == news.Key);
        news.LastAt = now;
        news.FirstAt = old?.FirstAt ?? now;
        if (old == null)
        {
            entries.Add(news);
            return true;
        }

        entries[entries.IndexOf(old)] = news;
        return false;
    }

    /// <summary>Adds one more name to a line that lists them: three projects finished together are one line.</summary>
    internal bool Fold(Entry news, string name, float now)
    {
        Entry? old = entries.Find(entry => entry.Key == news.Key);
        news.Names.AddRange(old != null && now - old.FirstAt < FoldSeconds ? old.Names : Enumerable.Empty<string>());
        news.Names.Add(name);
        if (old != null && now - old.FirstAt >= FoldSeconds)
        {
            entries.Remove(old);
        }

        return Post(news, now);
    }

    /// <summary>One of the player's units was hit.</summary>
    internal void NoteHit(uint unit, GlobalPosition at, float now)
    {
        Fight fight = FightAt(at, now);
        fight.Hits[unit] = now;
        Report(fight, now);
    }

    /// <summary>The player lost a vehicle.</summary>
    internal void NoteLoss(uint unit, string type, GlobalPosition at, float now)
    {
        Fight fight = FightAt(at, now);
        fight.Hits.Remove(unit);
        fight.Lost.Add(type);
        Report(fight, now);
    }

    /// <summary>The player has seen this line, or wants it gone. The same news stays quiet for a while.</summary>
    internal void Dismiss(Entry entry, float now)
    {
        entries.Remove(entry);
        mutedUntil[entry.Key] = now + MuteSeconds;
    }

    internal void Clear(float now)
    {
        foreach (Entry entry in entries.ToArray())
        {
            Dismiss(entry, now);
        }

        fights.Clear();
    }

    internal void Reset()
    {
        entries.Clear();
        fights.Clear();
        mutedUntil.Clear();
    }

    internal void Prune(float now)
    {
        entries.RemoveAll(entry => now - entry.LastAt > entry.Life);
        fights.RemoveAll(fight => now - fight.LastAt > (fight.IsBig ? FightSeconds : SmallLossSeconds));
    }

    /// <summary>The lines to show: important ones on top, in each rank the newest first.</summary>
    internal void Show(List<Entry> shown, int most)
    {
        shown.Clear();
        shown.AddRange(entries
            .OrderBy(entry => entry.Rank)
            .ThenByDescending(entry => entry.FirstAt)
            .Take(most));
    }

    /// <summary>What was lost outside the fights that have a line of their own, or empty.</summary>
    internal string SmallLosses()
    {
        string names = Count(fights.Where(fight => !fight.IsBig).SelectMany(fight => fight.Lost), 2);
        return names.Length > 0 ? $"Also lost: {names}" : string.Empty;
    }

    /// <summary>Where the newest of the small losses was, for a click on their line.</summary>
    internal bool TryGetSmallLossPlace(out GlobalPosition place)
    {
        Fight? newest = fights.Where(fight => !fight.IsBig && fight.Lost.Count > 0).OrderByDescending(fight => fight.LastAt).FirstOrDefault();
        place = newest?.LastPlace ?? default;
        return newest != null;
    }

    private static void Expect(bool holds, string what)
    {
        if (!holds)
        {
            CommanderPlugin.Log.LogError($"Self-check: alerts, {what}.");
        }
    }

    private static string Number(int number)
    {
        return number.ToString(CultureInfo.InvariantCulture);
    }

    private Fight FightAt(GlobalPosition at, float now)
    {
        Fight? fight = fights.Find(known => FastMath.InRange(known.Place, at, FightMeters));
        if (fight == null)
        {
            fight = new Fight($"fight {Number(nextFight++)}", at);
            fights.Add(fight);
        }

        fight.LastAt = now;
        fight.LastPlace = at;
        return fight;
    }

    private void Report(Fight fight, float now)
    {
        foreach (uint quiet in fight.Hits.Where(hit => now - hit.Value > HitSeconds).Select(hit => hit.Key).ToArray())
        {
            fight.Hits.Remove(quiet);
        }

        fight.IsBig |= fight.Hits.Count >= FightHits || fight.Lost.Count >= FightLosses;
        if (!fight.IsBig)
        {
            return;
        }

        string hits = fight.Hits.Count > 0 ? $"{Number(fight.Hits.Count)} under attack" : string.Empty;
        string lost = fight.Lost.Count > 0 ? $"{Number(fight.Lost.Count)} lost" : string.Empty;
        string separator = hits.Length > 0 && lost.Length > 0 ? ", " : string.Empty;
        Post(
            new Entry(fight.Key, Rank.Normal, Tone.Bad, $"Fight at {placeName(fight.Place)}", hits + separator + lost)
            {
                Place = fight.LastPlace,
                Life = FightSeconds,
            },
            now);
    }

    /// <summary>One line of the panel.</summary>
    internal sealed class Entry
    {
        internal Entry(string key, Rank rank, Tone tone, string title, string detail)
        {
            Key = key;
            Rank = rank;
            Tone = tone;
            Title = title;
            Detail = detail;
            Life = rank == Rank.Major ? MajorSeconds : NormalSeconds;
        }

        /// <summary>What this line is about. News with the same key replaces it.</summary>
        internal string Key { get; }

        internal Rank Rank { get; }

        internal Tone Tone { get; }

        internal string Title { get; }

        internal string Detail { get; }

        /// <summary>
        /// The same news for a player who is flying, or empty where the game tells it already: losses and
        /// captured bases.
        /// </summary>
        internal string ForPilot { get; set; } = string.Empty;

        /// <summary>The names a folded line lists, instead of a detail.</summary>
        internal List<string> Names { get; } = new();

        internal float Life { get; set; }

        internal Unit? Unit { get; set; }

        internal GlobalPosition? Place { get; set; }

        internal Opens Opens { get; set; }

        internal float FirstAt { get; set; }

        internal float LastAt { get; set; }

        /// <summary>The dim half of the line.</summary>
        internal string Words => Names.Count > 0 ? Count(Names, 3) : Detail;

        internal bool Leads => Unit != null || Place != null || Opens != Opens.Nothing;
    }

    private sealed class Fight
    {
        internal Fight(string key, GlobalPosition place)
        {
            Key = key;
            Place = place;
            LastPlace = place;
        }

        internal string Key { get; }

        internal GlobalPosition Place { get; }

        internal GlobalPosition LastPlace { get; set; }

        /// <summary>Who was hit, and when last.</summary>
        internal Dictionary<uint, float> Hits { get; } = new();

        internal List<string> Lost { get; } = new();

        internal bool IsBig { get; set; }

        internal float LastAt { get; set; }
    }
}
