using System;
using System.Collections.Generic;
using System.Linq;

namespace GroundControlRts;

/// <summary>
/// What a <see cref="CommanderShopList"/> shows, line by line: the groups' names, and under them the units. The
/// versions of one vehicle are one line, which the player can open.
/// </summary>
internal static class CommanderShopPlan
{
    /// <param name="rows">Everything there is, in the list's order.</param>
    /// <param name="groups">The open groups, in their order.</param>
    /// <param name="matches">Whether a row passes the search and the filters.</param>
    /// <param name="captions">Puts each group's name over it.</param>
    /// <param name="openFamily">The name of the family whose versions are listed under it, or null.</param>
    /// <param name="allOpen">Lists the versions of every family.</param>
    /// <returns>A family stands once, where its first version does, with its versions from all the open groups.</returns>
    internal static List<Line> Lines(
        IReadOnlyList<CommanderShopList.Row> rows, IEnumerable<string> groups, Func<CommanderShopList.Row, bool> matches, bool captions, string? openFamily, bool allOpen)
    {
        List<Line> lines = new();
        List<string> open = groups.ToList();
        List<CommanderShopList.Row> shown = rows.Where(row => open.Contains(row.Group) && matches(row)).ToList();
        Dictionary<string, List<CommanderShopList.Row>> families = shown
            .Where(static row => row.Family != null)
            .GroupBy(static row => row.Family!.Name)
            .Where(static family => family.Skip(1).Any())
            .ToDictionary(static family => family.Key, static family => family.OrderBy(static row => row.Family!.Place).ToList());
        ILookup<string, CommanderShopList.Row> byGroup = shown.ToLookup(static row => row.Group);
        foreach (string group in open)
        {
            bool named = !captions;
            foreach (CommanderShopList.Row row in byGroup[group])
            {
                List<CommanderShopList.Row>? versions = null;
                if (row.Family != null && families.TryGetValue(row.Family.Name, out versions) && !ReferenceEquals(versions[0], row))
                {
                    continue;
                }

                if (!named)
                {
                    named = true;
                    lines.Add(new Line { Caption = group });
                }

                bool opened = versions != null && (allOpen || row.Family!.Name == openFamily);
                lines.Add(new Line { Row = row, Versions = versions, Open = opened });
                if (opened)
                {
                    lines.AddRange(versions!.Select(static version => new Line { Row = version, IsVersion = true }));
                }
            }
        }

        return lines;
    }

    /// <summary>A group's name, or a unit, a family (with its versions) or one version under it.</summary>
    internal sealed class Line
    {
        internal string? Caption { get; set; }

        internal CommanderShopList.Row? Row { get; set; }

        internal List<CommanderShopList.Row>? Versions { get; set; }

        internal bool Open { get; set; }

        internal bool IsVersion { get; set; }

        /// <summary>How far down the list it stands, and in which column.</summary>
        internal float Y { get; set; }

        internal int Column { get; set; }
    }
}
