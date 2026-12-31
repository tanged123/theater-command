using System;
using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// Works out which unit marks to draw as one, on the maps and over the world. Marks of one side that would touch become
/// one group, the nearest pair first, until nothing touches. A group stands at the average place of its units and shows
/// its most common kind, or on the maps one shape per type (<see cref="CommanderBlockRow"/>), which must
/// not cover the next group's either. All distances are in widths of a mark, so zooming in takes the groups apart by itself.
/// </summary>
internal sealed class CommanderMarkLayout
{
    /// <summary>Marks closer than this, both across and up, touch.</summary>
    internal const float JoinDistance = 1.12f;

    /// <summary>Marks that were in one group stay together up to this, so that a unit at the edge doesn't flicker in and out.</summary>
    internal const float LeaveDistance = 1.4f;

    /// <summary>Marks nearly on top of each other start as one group, which saves most of the work in a crowd.</summary>
    private const float SamePlace = 0.3f;

    private readonly List<Group> groups = new();
    private readonly List<Group> spare = new();
    private readonly List<KindCount> kinds = new();

    /// <summary>
    /// How large the mark of a vehicle by itself is, in widths of a mark. 1 where it is drawn as a shape like a group;
    /// smaller where it keeps the game's own mark, so that vehicles stay apart for as long as those have room.
    /// </summary>
    internal float SingleVehicle { get; set; } = 1f;

    /// <summary>
    /// Sorts <paramref name="marks"/> into groups. Hand in the same objects each time: they remember their last group,
    /// which keeps groups and their symbols steady.
    /// </summary>
    internal void Arrange(List<Mark> marks)
    {
        spare.AddRange(groups);
        groups.Clear();
        for (int i = 0; i < marks.Count; i++)
        {
            Group group = spare.Count > 0 ? spare[spare.Count - 1] : new Group();
            if (spare.Count > 0)
            {
                spare.RemoveAt(spare.Count - 1);
            }

            group.Begin(marks[i], SingleVehicle);
            if (FindSamePlace(group) is Group there)
            {
                there.Take(group);
                spare.Add(group);
            }
            else
            {
                groups.Add(group);
            }
        }

        for (int i = 0; i < groups.Count; i++)
        {
            FindNearest(i);
        }

        while (FindClosestPair() is int one and >= 0)
        {
            Merge(one, groups[one].Nearest);
        }

        for (int i = 0; i < groups.Count; i++)
        {
            Settle(groups[i]);
        }
    }

    private float Distance(Group one, Group other)
    {
        if (one.Alone || other.Alone || one.Class != other.Class || !ReferenceEquals(one.Side, other.Side))
        {
            return float.MaxValue;
        }

        float distance = Math.Max(Math.Abs(one.Middle.x - other.Middle.x), Math.Abs(one.Middle.y - other.Middle.y));
        bool together = one.LastLead != null && ReferenceEquals(one.LastLead, other.LastLead);
        float size = one.HasShapes ? SingleVehicle : 1f;
        bool touch = distance < (together ? LeaveDistance : JoinDistance) * size || one.Covers(other, together ? LeaveDistance / JoinDistance : 1f);
        return touch ? distance : float.MaxValue;
    }

    private Group? FindSamePlace(Group group)
    {
        for (int i = 0; i < groups.Count; i++)
        {
            Vector2 place = groups[i].First!.Position;
            if (Math.Abs(place.x - group.Middle.x) < SamePlace && Math.Abs(place.y - group.Middle.y) < SamePlace
                && Distance(groups[i], group) < float.MaxValue)
            {
                return groups[i];
            }
        }

        return null;
    }

    /// <summary>Only looks at later groups: each pair is kept once, by its first.</summary>
    private void FindNearest(int index)
    {
        Group group = groups[index];
        group.Nearest = -1;
        group.NearestDistance = float.MaxValue;
        for (int i = index + 1; i < groups.Count; i++)
        {
            float distance = groups[i].Gone ? float.MaxValue : Distance(group, groups[i]);
            if (distance < group.NearestDistance)
            {
                group.Nearest = i;
                group.NearestDistance = distance;
            }
        }
    }

    private int FindClosestPair()
    {
        int best = -1;
        float bestDistance = float.MaxValue;
        for (int i = 0; i < groups.Count; i++)
        {
            if (!groups[i].Gone && groups[i].NearestDistance < bestDistance)
            {
                best = i;
                bestDistance = groups[i].NearestDistance;
            }
        }

        return best;
    }

    private void Merge(int into, int from)
    {
        Group group = groups[into];
        group.Take(groups[from]);
        FindNearest(into);
        for (int i = 0; i < from; i++)
        {
            Group other = groups[i];
            if (other.Gone || i == into)
            {
                continue;
            }

            if (other.Nearest == from || other.Nearest == into)
            {
                FindNearest(i);
            }
            else if (i < into)
            {
                float distance = Distance(other, group);
                if (distance < other.NearestDistance)
                {
                    other.Nearest = into;
                    other.NearestDistance = distance;
                }
            }
        }
    }

    /// <summary>Picks the mark that stands for a group: of its most common kind, and the last one again where it can be.</summary>
    private void Settle(Group group)
    {
        if (group.Gone)
        {
            return;
        }

        kinds.Clear();
        for (Mark? mark = group.First; mark != null; mark = mark.Next)
        {
            int at = 0;
            while (at < kinds.Count && !ReferenceEquals(kinds[at].Kind, mark.Kind))
            {
                at++;
            }

            KindCount known = at < kinds.Count ? kinds[at] : new KindCount(mark);
            if (at == kinds.Count)
            {
                kinds.Add(known);
            }

            known.Count++;
            if (mark.WasLead && !known.Lead.WasLead)
            {
                known.Lead = mark;
            }

            kinds[at] = known;
        }

        KindCount best = kinds[0];
        for (int i = 1; i < kinds.Count; i++)
        {
            KindCount kind = kinds[i];
            if (kind.Count > best.Count || (kind.Count == best.Count && kind.Lead.WasLead && !best.Lead.WasLead))
            {
                best = kind;
            }
        }

        for (Mark? mark = group.First; mark != null; mark = mark.Next)
        {
            mark.Lead = best.Lead;
        }

        group.CopyShapes(best.Lead);
        best.Lead.Count = group.Units;
        best.Lead.Middle = group.Middle;
    }

    private struct KindCount
    {
        internal KindCount(Mark first)
        {
            Kind = first.Kind;
            Lead = first;
            Count = 0;
        }

        internal object? Kind { get; }

        internal Mark Lead { get; set; }

        internal int Count { get; set; }
    }

    /// <summary>One mark: what goes in, and which group it ends up in.</summary>
    internal sealed class Mark
    {
        /// <summary>Only marks of one side share a group.</summary>
        internal object? Side { get; set; }

        /// <summary>Only marks of one class share a group.</summary>
        internal int Class { get; set; }

        /// <summary>It never shares a group.</summary>
        internal bool Alone { get; set; }

        /// <summary>What its symbol shows. A group shows the most common one.</summary>
        internal object? Kind { get; set; }

        /// <summary>Its shape among those of <see cref="CommanderBlockRow"/>, if it has one.</summary>
        internal int Shape { get; set; } = CommanderBlockRow.NoShape;

        /// <summary>How many units of each shape the group has. Only right for a lead with a shape.</summary>
        internal int[]? Shapes { get; set; }

        /// <summary>Its true place, in widths of a mark.</summary>
        internal Vector2 Position { get; set; }

        /// <summary>The mark drawn for its group, itself when it is that one; null before the first look.</summary>
        internal Mark? Lead { get; set; }

        /// <summary>How many marks the group has. Only right for a lead.</summary>
        internal int Count { get; set; }

        /// <summary>Where the group stands, in widths of a mark. Only right for a lead.</summary>
        internal Vector2 Middle { get; set; }

        /// <summary>How many marks it stood for when it was last drawn, 0 when another stood for it, -1 before that.</summary>
        internal int DrawnFor { get; set; } = -1;

        /// <summary>It stood for its group until now. Only right while the groups are worked out.</summary>
        internal bool WasLead { get; set; }

        /// <summary>The next mark of the same group.</summary>
        internal Mark? Next { get; set; }
    }

    private sealed class Group
    {
        private readonly int[] shapes = new int[CommanderBlockRow.Shapes];
        private float halfWidth;
        private float halfHeight;
        private Mark? last;

        internal bool HasShapes { get; private set; }

        internal Mark? First { get; private set; }

        internal object? Side { get; private set; }

        internal int Class { get; private set; }

        internal bool Alone { get; private set; }

        internal Mark? LastLead { get; private set; }

        internal int Units { get; private set; }

        internal Vector2 Middle { get; private set; }

        internal bool Gone { get; private set; }

        internal int Nearest { get; set; }

        internal float NearestDistance { get; set; }

        internal void Begin(Mark mark, float singleVehicle)
        {
            mark.WasLead = ReferenceEquals(mark.Lead, mark);
            mark.Next = null;
            First = mark;
            last = mark;
            Side = mark.Side;
            Class = mark.Class;
            Alone = mark.Alone;
            LastLead = mark.Lead;
            Units = 1;
            Middle = mark.Position;
            Gone = false;
            Array.Clear(shapes, 0, shapes.Length);
            HasShapes = mark.Shape != CommanderBlockRow.NoShape;
            if (HasShapes)
            {
                shapes[mark.Shape] = 1;
                Measure();
                if (singleVehicle < 1f)
                {
                    halfWidth = singleVehicle * 0.5f;
                    halfHeight = halfWidth;
                }
            }
        }

        /// <summary>Whether the shapes of both would cover each other.</summary>
        internal bool Covers(Group other, float margin)
        {
            return HasShapes && other.HasShapes
                && Math.Abs(Middle.x - other.Middle.x) < (halfWidth + other.halfWidth) * margin
                && Math.Abs(Middle.y - other.Middle.y) < (halfHeight + other.halfHeight) * margin;
        }

        internal void CopyShapes(Mark lead)
        {
            if (HasShapes)
            {
                lead.Shapes ??= new int[CommanderBlockRow.Shapes];
                Array.Copy(shapes, lead.Shapes, shapes.Length);
            }
        }

        internal void Take(Group other)
        {
            if (other.Units > Units)
            {
                LastLead = other.LastLead;
            }

            Middle = ((Middle * Units) + (other.Middle * other.Units)) * (1f / (Units + other.Units));
            Units += other.Units;
            last!.Next = other.First;
            last = other.last;
            other.Gone = true;
            other.NearestDistance = float.MaxValue;
            if (HasShapes)
            {
                for (int i = 0; i < shapes.Length; i++)
                {
                    shapes[i] += other.shapes[i];
                }

                Measure();
            }
        }

        private void Measure()
        {
            CommanderBlockRow.Measure(shapes, out float width, out float height);
            halfWidth = width * 0.5f / CommanderBlockRow.PicturePixels;
            halfHeight = height * 0.5f / CommanderBlockRow.PicturePixels;
        }
    }
}
