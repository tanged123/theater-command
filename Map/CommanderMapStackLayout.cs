using System;
using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// Works out which marks on the map to draw as one. The marks of one side that lie close together share a place. There,
/// each kind has one mark with a number, and the kinds stand in a small block. Blocks that would cover each other
/// are pushed apart. All distances are in widths of a mark, so zooming in takes the places apart by itself.
/// </summary>
internal sealed class CommanderMapStackLayout
{
    /// <summary>Marks closer than this to the first one of a place belong to it.</summary>
    internal const float JoinDistance = 1.5f;

    /// <summary>A mark leaves its place only beyond this, so that a unit at the edge doesn't flicker in and out.</summary>
    internal const float LeaveDistance = 2f;

    /// <summary>From one mark of a block to the next.</summary>
    internal const float Step = 1.12f;

    /// <summary>Marks in a row of a block before the next row begins.</summary>
    internal const int RowLength = 3;

    private const int Pushes = 12;

    private readonly List<Place> places = new();

    /// <summary>
    /// Sorts <paramref name="marks"/> into places and blocks. The order of the list decides who comes first, so a caller
    /// that keeps the order gets the same picture again.
    /// </summary>
    internal void Arrange(List<Mark> marks)
    {
        places.Clear();
        for (int i = 0; i < marks.Count; i++)
        {
            Mark mark = marks[i];
            mark.Lead = i;
            mark.Count = 1;
            mark.Moved = false;
            Place? place = FindPlace(mark);
            if (place == null)
            {
                place = new Place(mark);
                places.Add(place);
            }

            place.Sum += mark.Position;
            place.Units++;
            mark.First = place.First.Owner;
            int lead = FindKind(marks, place, mark);
            if (lead < 0)
            {
                place.Leads.Add(i);
            }
            else
            {
                mark.Lead = lead;
                marks[lead].Count++;
            }
        }

        for (int i = 0; i < places.Count; i++)
        {
            places[i].Settle();
        }

        PushApart();
        for (int i = 0; i < places.Count; i++)
        {
            Draw(marks, places[i]);
        }
    }

    private static int FindKind(List<Mark> marks, Place place, Mark mark)
    {
        for (int i = 0; i < place.Leads.Count; i++)
        {
            if (Equals(marks[place.Leads[i]].Kind, mark.Kind))
            {
                return place.Leads[i];
            }
        }

        return -1;
    }

    private static void Draw(List<Mark> marks, Place place)
    {
        // A unit by itself that nobody pushed keeps the game's own place, which moves with every frame.
        bool moved = place.Units > 1 || place.Pushed;
        for (int i = 0; i < place.Leads.Count; i++)
        {
            Mark mark = marks[place.Leads[i]];
            mark.Moved = moved;
            mark.Drawn = place.Middle + new Vector2(
                ((i % RowLength) - ((place.Columns - 1) * 0.5f)) * Step,
                (((place.Rows - 1) * 0.5f) - (i / RowLength)) * Step);
        }
    }

    /// <summary>Moves two blocks half the way each, along the side where they overlap least.</summary>
    private static bool PushApart(Place one, Place other)
    {
        float apartX = other.Middle.x - one.Middle.x;
        float apartY = other.Middle.y - one.Middle.y;
        float overX = ((one.Columns + other.Columns) * 0.5f * Step) - Math.Abs(apartX);
        float overY = ((one.Rows + other.Rows) * 0.5f * Step) - Math.Abs(apartY);
        if (overX <= 0.01f || overY <= 0.01f)
        {
            return false;
        }

        Vector2 push = overX < overY
            ? new Vector2(apartX < 0f ? -overX : overX, 0f)
            : new Vector2(0f, apartY < 0f ? -overY : overY);
        one.Middle -= push * 0.5f;
        other.Middle += push * 0.5f;
        one.Pushed = true;
        other.Pushed = true;
        return true;
    }

    private Place? FindPlace(Mark mark)
    {
        Place? best = null;
        float bestDistance = JoinDistance * JoinDistance;
        for (int i = 0; i < places.Count; i++)
        {
            Place place = places[i];
            float distance = (place.First.Position - mark.Position).sqrMagnitude;
            if (distance >= LeaveDistance * LeaveDistance || !Equals(place.First.Side, mark.Side))
            {
                continue;
            }

            if (mark.LastFirst != null && ReferenceEquals(place.First.Owner, mark.LastFirst))
            {
                return place;
            }

            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = place;
            }
        }

        return best;
    }

    private void PushApart()
    {
        for (int round = 0; round < Pushes; round++)
        {
            bool any = false;
            for (int i = 0; i < places.Count; i++)
            {
                for (int j = i + 1; j < places.Count; j++)
                {
                    any |= PushApart(places[i], places[j]);
                }
            }

            if (!any)
            {
                return;
            }
        }
    }

    /// <summary>One mark: what goes in, and where it ends up.</summary>
    internal sealed class Mark
    {
        /// <summary>What the mark belongs to, to know it again next time.</summary>
        internal object? Owner { get; set; }

        /// <summary>Only marks of one side share a place.</summary>
        internal object? Side { get; set; }

        /// <summary>Marks of an equal kind at one place become one.</summary>
        internal object? Kind { get; set; }

        /// <summary>The <see cref="First"/> of last time.</summary>
        internal object? LastFirst { get; set; }

        /// <summary>The owner of the mark its place began with.</summary>
        internal object? First { get; set; }

        /// <summary>Its true place, in widths of a mark.</summary>
        internal Vector2 Position { get; set; }

        /// <summary>The mark drawn for this one; its own index when it is drawn itself.</summary>
        internal int Lead { get; set; }

        /// <summary>How many marks it stands for, itself included. Only right for a mark that is drawn.</summary>
        internal int Count { get; set; }

        /// <summary>It is drawn at <see cref="Drawn"/> and not at its true place.</summary>
        internal bool Moved { get; set; }

        /// <summary>Where it is drawn, in widths of a mark. Only right for a mark that is drawn.</summary>
        internal Vector2 Drawn { get; set; }
    }

    private sealed class Place
    {
        internal Place(Mark first)
        {
            First = first;
        }

        internal Mark First { get; }

        internal List<int> Leads { get; } = new();

        internal Vector2 Sum { get; set; }

        internal int Units { get; set; }

        internal Vector2 Middle { get; set; }

        internal int Columns { get; private set; }

        internal int Rows { get; private set; }

        internal bool Pushed { get; set; }

        internal void Settle()
        {
            Middle = Sum * (1f / Units);
            Columns = Math.Min(Leads.Count, RowLength);
            Rows = ((Leads.Count - 1) / RowLength) + 1;
        }
    }
}
