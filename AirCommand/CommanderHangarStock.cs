using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// Which aircraft each hangar offers, remembered instead of asked again.
/// </summary>
/// <remarks>
/// <para>
/// <c>Hangar.GetAvailableAircraft</c> and <c>Hangar.CanSpawnAircraft</c> are where aircraft mods add their
/// own planes, so in a large mod set one call can run a dozen or more hooks and take milliseconds. Every
/// planner here asks for each aircraft at each airbase, which multiplies that into a freeze.
/// </para>
/// <para>
/// So a hangar is asked once and its answer kept for <see cref="KeepSeconds"/>. At most
/// <see cref="ReadsPerFrame"/> hangars are asked in one frame; past that the previous answer stands, or, for a
/// hangar never asked, the game's own list without the mods' additions, which corrects itself within a few
/// frames. Anything that changes every moment (doors, damage, unit bans) is read live.
/// </para>
/// <para>
/// This is for choosing. The launch itself still goes through the game's own check, hooks included, so a
/// stale answer can cost a refused launch but never an illegal one.
/// </para>
/// </remarks>
internal static class CommanderHangarStock
{
    /// <summary>What a hangar offers changes only when a mod's settings do, so this is generous.</summary>
    private const float KeepSeconds = 60f;

    private const int ReadsPerFrame = 2;

    private static readonly AccessTools.FieldRef<Hangar, AircraftDefinition[]> OwnList =
        AccessTools.FieldRefAccess<Hangar, AircraftDefinition[]>("availableAircraft");

    private static readonly Dictionary<Hangar, Entry> Entries = new();
    private static int readFrame = -1;
    private static int readsThisFrame;

    /// <summary>Every aircraft the hangar offers, whether or not its doors are free. Not to be changed.</summary>
    internal static AircraftDefinition[] Of(Hangar hangar)
    {
        bool known = Entries.TryGetValue(hangar, out Entry entry);
        if (known && Time.unscaledTime < entry.RefreshAt)
        {
            return entry.Aircraft;
        }

        if (!TryTakeRead())
        {
            return known ? entry.Aircraft : OwnList(hangar) ?? System.Array.Empty<AircraftDefinition>();
        }

        AircraftDefinition[] aircraft = hangar.GetAvailableAircraft() ?? System.Array.Empty<AircraftDefinition>();

        // A wrecked hangar answers with an empty list. Keeping that would leave it empty once repaired.
        if (aircraft.Length > 0)
        {
            Entries[hangar] = new Entry(aircraft, Time.unscaledTime + KeepSeconds);
        }

        return aircraft;
    }

    /// <summary>True when the aircraft is on the hangar's list as it stands, without asking any mod.</summary>
    internal static bool IsOnOwnList(Hangar hangar, AircraftDefinition definition)
    {
        return Contains(OwnList(hangar) ?? System.Array.Empty<AircraftDefinition>(), definition);
    }

    /// <summary>True when a standing hangar of the airbase offers the aircraft, its doors free or not.</summary>
    internal static bool Offers(Airbase airbase, AircraftDefinition definition)
    {
        if (airbase.disabled)
        {
            return false;
        }

        List<Hangar> hangars = airbase.hangars;
        for (int i = 0; i < hangars.Count; i++)
        {
            Hangar hangar = hangars[i];
            if (hangar != null && !hangar.Disabled && Contains(Of(hangar), definition))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>True when the hangar could launch the aircraft now: it offers it, its doors are free and no
    /// unit ban holds it.</summary>
    internal static bool CanLaunch(Hangar hangar, AircraftDefinition definition)
    {
        return hangar != null
            && hangar.Available
            && Contains(Of(hangar), definition)
            && CommanderPackRules.Allows(hangar, definition)
            && !CommanderSledLane.IsBlocked(hangar, definition)
            && !CommanderUnitBanService.Holds(definition);
    }

    /// <summary><see cref="CanLaunch(Hangar, AircraftDefinition)"/> for any hangar of the airbase.</summary>
    internal static bool CanLaunch(Airbase airbase, AircraftDefinition definition)
    {
        if (airbase.disabled)
        {
            return false;
        }

        List<Hangar> hangars = airbase.hangars;
        for (int i = 0; i < hangars.Count; i++)
        {
            if (CanLaunch(hangars[i], definition))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Adds every aircraft a standing hangar of the airbase offers to <paramref name="into"/>.</summary>
    internal static void Collect(Airbase airbase, HashSet<AircraftDefinition> into)
    {
        if (airbase.disabled)
        {
            return;
        }

        List<Hangar> hangars = airbase.hangars;
        for (int i = 0; i < hangars.Count; i++)
        {
            Hangar hangar = hangars[i];
            if (hangar != null && !hangar.Disabled)
            {
                into.UnionWith(Of(hangar));
            }
        }
    }

    /// <summary>Forgets every hangar, for a scene change.</summary>
    internal static void Reset()
    {
        Entries.Clear();
    }

    private static bool TryTakeRead()
    {
        if (readFrame != Time.frameCount)
        {
            readFrame = Time.frameCount;
            readsThisFrame = 0;
        }

        return readsThisFrame++ < ReadsPerFrame;
    }

    private static bool Contains(AircraftDefinition[] aircraft, AircraftDefinition definition)
    {
        return System.Array.IndexOf(aircraft, definition) >= 0;
    }

    private readonly struct Entry
    {
        internal Entry(AircraftDefinition[] aircraft, float refreshAt)
        {
            Aircraft = aircraft;
            RefreshAt = refreshAt;
        }

        internal AircraftDefinition[] Aircraft { get; }

        internal float RefreshAt { get; }
    }
}
