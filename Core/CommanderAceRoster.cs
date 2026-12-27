using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace GroundControlRts;

/// <summary>The ace squadrons that are up on either side, read from NO Aces High for the lists of the command view.</summary>
/// <remarks>
/// NO Aces High tells every pilot the name and the losses of a squadron that hunts them, so both are given for enemy
/// squadrons too. Their aircraft are only given while the player's side sees them.
/// </remarks>
internal static class CommanderAceRoster
{
    private static bool looked;
    private static MethodInfo? live;
    private static FieldInfo? squadronName;
    private static FieldInfo? squadronMembers;
    private static FieldInfo? squadronSide;
    private static FieldInfo? memberAlive;
    private static FieldInfo? memberName;
    private static FieldInfo? memberAircraft;

    /// <summary>Fills <paramref name="squadrons"/> with those that still have an aircraft up, the player's side first.</summary>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Another mod's insides may change; the list then stays empty.")]
    internal static void Read(FactionHQ hq, List<Squadron> squadrons)
    {
        squadrons.Clear();
        Look();
        if (live == null)
        {
            return;
        }

        try
        {
            foreach (object encounter in (IEnumerable)live.Invoke(null, null))
            {
                if (ReadOne(encounter, hq) is Squadron squadron)
                {
                    squadrons.Insert(squadron.Own ? 0 : squadrons.Count, squadron);
                }
            }
        }
        catch (Exception exception)
        {
            live = null;
            squadrons.Clear();
            CommanderPlugin.Log.LogWarning($"Ace squadrons are not listed any more: {(exception.InnerException ?? exception).Message}");
        }
    }

    private static Squadron? ReadOne(object encounter, FactionHQ hq)
    {
        bool own = ReferenceEquals(squadronSide!.GetValue(encounter), hq);
        int size = 0;
        int left = 0;
        List<Unit> seen = new();
        List<Ace> aces = new();
        foreach (object member in (IEnumerable)squadronMembers!.GetValue(encounter))
        {
            size++;
            string name = memberName!.GetValue(member) as string ?? string.Empty;
            if (memberAlive!.GetValue(member) is not true || memberAircraft!.GetValue(member) is not Aircraft aircraft || aircraft == null || aircraft.disabled)
            {
                aces.Add(new Ace(name, up: false, null));
                continue;
            }

            left++;
            bool known = own || CommanderGameAccess.IsKnownToFaction(aircraft, hq);
            aces.Add(new Ace(name, up: true, known ? aircraft : null));
            if (known)
            {
                seen.Add(aircraft);
            }
        }

        return left == 0 ? null : new Squadron(squadronName!.GetValue(encounter) as string ?? "Aces", own, size, left, seen, aces);
    }

    private static void Look()
    {
        if (looked)
        {
            return;
        }

        looked = true;
        Assembly? mod = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(assembly => assembly.GetName().Name == "NOAcesHigh");
        if (mod == null)
        {
            return;
        }

        Type? encounters = mod.GetType("NOAcesHigh.Encounters");
        Type? encounter = mod.GetType("NOAcesHigh.ActiveEncounter");
        Type? member = mod.GetType("NOAcesHigh.AceMember");
        if (encounters != null && encounter != null && member != null)
        {
            squadronName = AccessTools.DeclaredField(encounter, "SquadronName");
            squadronMembers = AccessTools.DeclaredField(encounter, "Members");
            squadronSide = AccessTools.DeclaredField(encounter, "EnemyHQ");
            memberName = AccessTools.DeclaredField(member, "Callsign");
            memberAlive = AccessTools.DeclaredField(member, "Alive");
            memberAircraft = AccessTools.DeclaredField(member, "Aircraft");
            live = squadronName != null && squadronMembers != null && squadronSide != null && memberName != null && memberAlive != null && memberAircraft != null
                ? AccessTools.DeclaredPropertyGetter(encounters, "Live")
                : null;
        }

        if (live == null)
        {
            CommanderPlugin.Log.LogWarning("Ace squadrons are not listed in Forces: this NO Aces High keeps them differently.");
        }
    }

    /// <summary>One pilot of a squadron.</summary>
    internal sealed class Ace
    {
        internal Ace(string name, bool up, Aircraft? aircraft)
        {
            Name = name;
            Up = up;
            Aircraft = aircraft;
        }

        internal string Name { get; }

        /// <summary>Gets a value indicating whether it still flies. False once it is shot down or has left.</summary>
        internal bool Up { get; }

        /// <summary>Gets what it flies, or null while the player's side doesn't know where it is.</summary>
        internal Aircraft? Aircraft { get; }
    }

    /// <summary>One squadron that has aircraft up.</summary>
    internal sealed class Squadron
    {
        internal Squadron(string name, bool own, int size, int left, List<Unit> seen, List<Ace> aces)
        {
            Name = name;
            Own = own;
            Size = size;
            Left = left;
            Seen = seen;
            Aces = aces;
        }

        internal string Name { get; }

        /// <summary>Gets a value indicating whether it fights for the player's side.</summary>
        internal bool Own { get; }

        internal int Size { get; }

        internal int Left { get; }

        /// <summary>Gets its aircraft that the player's side knows the place of.</summary>
        internal List<Unit> Seen { get; }

        /// <summary>Gets all its pilots, also those that are down.</summary>
        internal List<Ace> Aces { get; }
    }
}
