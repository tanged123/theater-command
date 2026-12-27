using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// The lines over building sites, or over repairs, in the 3D view. Sites whose lines would cover each other share one that counts them.
/// </summary>
internal sealed class CommanderBuildLines
{
    /// <summary>Sites closer than this across the screen share a line: about the width of a line that counts them.</summary>
    internal const float JoinAcross = 260f;

    /// <summary>The same up and down: about what one base covers when it is seen from far away.</summary>
    internal const float JoinDown = 90f;

    private readonly List<Group> groups = new();
    private readonly bool repairs;

    /// <summary>Initializes a new instance of the <see cref="CommanderBuildLines"/> class.</summary>
    /// <param name="repairs">Lines over buildings a crew repairs, not over new ones.</param>
    internal CommanderBuildLines(bool repairs = false)
    {
        this.repairs = repairs;
    }

    /// <summary>How many lines there are to draw.</summary>
    internal int Count => groups.Count;

    internal void Clear()
    {
        groups.Clear();
    }

    /// <summary>Adds one site.</summary>
    /// <param name="point">Where it is on the screen.</param>
    /// <param name="secondsLeft">Until it stands, or null while nobody builds.</param>
    /// <param name="hasBuilder">A builder has the job, on site or on its way.</param>
    internal void Add(Vector2 point, float? secondsLeft, bool hasBuilder)
    {
        Group? group = null;
        for (int i = 0; i < groups.Count && group == null; i++)
        {
            Vector2 apart = groups[i].First - point;
            if (Mathf.Abs(apart.x) < JoinAcross && Mathf.Abs(apart.y) < JoinDown)
            {
                group = groups[i];
            }
        }

        if (group == null)
        {
            group = new Group(point);
            groups.Add(group);
        }

        group.Sum += point;
        group.Sites++;
        if (secondsLeft.HasValue)
        {
            group.Building++;
            group.Soonest = Mathf.Min(group.Soonest, secondsLeft.Value);
        }
        else if (hasBuilder)
        {
            group.Coming++;
        }
    }

    /// <summary>The middle of the sites that share line <paramref name="index"/>.</summary>
    internal Vector2 PointOf(int index)
    {
        return groups[index].Sum / groups[index].Sites;
    }

    /// <summary>What line <paramref name="index"/> says.</summary>
    internal string TextOf(int index)
    {
        Group group = groups[index];
        if (repairs)
        {
            string left = CommanderBuildTimes.Format(group.Soonest);
            return group.Sites == 1 ? $"REPAIRING  {left}" : $"{group.Sites} REPAIRS, FIRST DONE IN {left}";
        }

        if (group.Sites == 1)
        {
            return group.Building > 0 ? $"BUILDING  {CommanderBuildTimes.Format(group.Soonest)}"
                : group.Coming > 0 ? "BUILDER COMING"
                : "WAITING FOR BUILDER";
        }

        string text = $"{group.Sites} SITES:";
        if (group.Building > 0)
        {
            text += $" {group.Building} BUILDING,";
        }

        if (group.Coming > 0)
        {
            text += group.Coming == 1 ? " 1 BUILDER COMING," : $" {group.Coming} BUILDERS COMING,";
        }

        int without = group.Sites - group.Building - group.Coming;
        if (without > 0)
        {
            text += $" {without} WITHOUT BUILDER,";
        }

        return text.TrimEnd(',');
    }

    private sealed class Group
    {
        internal Group(Vector2 first)
        {
            First = first;
        }

        internal Vector2 First { get; }

        internal Vector2 Sum { get; set; }

        internal int Sites { get; set; }

        internal int Building { get; set; }

        internal int Coming { get; set; }

        internal float Soonest { get; set; } = float.PositiveInfinity;
    }
}
