using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Reflection;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// Brings the squadrons of NO Aces High into matches that are commanded rather than flown, and keeps the
/// commanders' hands off them.
/// </summary>
/// <remarks>
/// <para>
/// NO Aces High sends aces after a side once its human pilots have shot down enough, and only while one of them is
/// flying. Here the kills of a side's whole army count, at a fraction, and a squadron hunts whatever that side has
/// in the air. While a human flies for a side, NO Aces High decides about that side alone, as in any mission.
/// </para>
/// <para>
/// All its own settings hold: how much is needed, the chance and the wait of each roll, how many squadrons may be up
/// and come in a mission, and which ones. It is read by reflection and not required; without it nothing happens here.
/// </para>
/// </remarks>
internal static class CommanderAces
{
    /// <summary>What a kill by a commanded unit counts for, against one by a human pilot. A whole army kills
    /// in a minute what a pilot does in a sortie, and aces belong in the later part of a match.</summary>
    private const float ArmyKillShare = 0.25f;

    private const float CheckSeconds = 2f;

    /// <summary>How long after one squadron the next may come: NO Aces High brings its wingmen in one by one.</summary>
    private const float SpawnSeconds = 30f;

    /// <summary>Lower than this an aircraft counts as parked or just taking off.</summary>
    private const float MinTargetHeight = 100f;

    private static bool looked;
    private static float nextCheckAt;
    private static Func<Unit, bool>? isAce;
    private static Func<Aircraft, bool>? isLeaving;
    private static Func<Unit, float>? threatValue;
    private static Func<FactionHQ, float>? threatOf;
    private static Func<FactionHQ, int>? squadronsLeft;
    private static Func<FactionHQ, bool>? roomFor;
    private static Func<FactionHQ, FactionHQ?>? opponentOf;
    private static Func<bool>? inMission;
    private static Func<bool>? introRunning;
    private static Func<bool>? isPvp;
    private static MethodInfo? addThreat;
    private static MethodInfo? launch;
    private static IDictionary<FactionHQ, float>? nextRoll;
    private static IDictionary<FactionHQ, float>? cooldownUntil;
    private static FieldInfo? skipMission;
    private static ConfigEntry<bool>? enabled;
    private static ConfigEntry<float>? unlockThreat;
    private static ConfigEntry<float>? rollInterval;
    private static ConfigEntry<float>? rollChance;

    /// <summary>True when NO Aces High is there and everything needed from it was found.</summary>
    internal static bool IsLinked
    {
        get
        {
            Look();
            return launch != null;
        }
    }

    /// <summary>True for an aircraft of an ace squadron, also on its way home. NO Aces High flies it, so no
    /// commander gives it orders or counts it as its own.</summary>
    internal static bool IsAce(Aircraft aircraft)
    {
        Look();
        return isAce?.Invoke(aircraft) == true || isLeaving?.Invoke(aircraft) == true;
    }

    /// <summary>
    /// How near <paramref name="hunted"/> is to having aces sent after it, 0 to 1. From 1 on NO Aces High rolls for a
    /// squadron again and again. Null when none can come in this mission any more, or at all.
    /// </summary>
    internal static float? ThreatShare(FactionHQ hunted)
    {
        return !IsLinked || !enabled!.Value || !inMission!() || skipMission!.GetValue(null) is true || squadronsLeft!(hunted) <= 0
            ? null
            : Mathf.Clamp01(threatOf!(hunted) / Mathf.Max(1f, unlockThreat!.Value));
    }

    /// <summary>The side that aces against <paramref name="hunted"/> fly for.</summary>
    internal static FactionHQ? OpponentOf(FactionHQ hunted)
    {
        return IsLinked ? opponentOf!(hunted) : null;
    }

    /// <summary>Counts a kill by a commanded unit. A human pilot's own kills are counted by NO Aces High.</summary>
    internal static void NotifyKilled(Unit killed, Dictionary<PersistentID, float>? damageCredit)
    {
        if (!CommanderFeatureGate.AdvancedFeaturesEnabled
            || !IsLinked
            || killed is Missile
            || killed.NetworkHQ == null
            || !CommanderGameAccess.GetTopDealer(damageCredit).TryGetUnit(out Unit killer)
            || killer.NetworkHQ == null
            || ReferenceEquals(killer.NetworkHQ, killed.NetworkHQ)
            || (killer is Aircraft aircraft && (aircraft.Player != null || IsAce(aircraft))))
        {
            return;
        }

        string name = killed.definition != null ? killed.definition.unitName : killed.name;
        addThreat!.Invoke(null, new object?[] { killer.NetworkHQ, null, threatValue!(killed) * ArmyKillShare, name });
    }

    /// <summary>Rolls for a squadron against each side that no human flies for, as NO Aces High does for the others.</summary>
    internal static void Tick()
    {
        if (Time.timeScale <= 0f
            || !CommanderScheduler.IsDue(ref nextCheckAt, CheckSeconds)
            || !CommanderFeatureGate.AdvancedFeaturesEnabled
            || !IsLinked
            || !enabled!.Value
            || !inMission!()
            || introRunning!()
            || isPvp!()
            || skipMission!.GetValue(null) is true)
        {
            return;
        }

        foreach (FactionHQ hunted in FactionRegistry.GetAllHQs())
        {
            if (hunted != null && IsRollDue(hunted) && PickTarget(hunted) is Aircraft target)
            {
                Roll(hunted, target);
                return;
            }
        }
    }

    private static bool IsRollDue(FactionHQ hunted)
    {
        return threatOf!(hunted) >= unlockThreat!.Value
            && Time.time >= At(nextRoll!, hunted)
            && Time.time >= At(cooldownUntil!, hunted)
            && !hunted.GetPlayers(sortByScore: false).Any(player => player != null && player.Aircraft != null && !player.Aircraft.disabled)
            && squadronsLeft!(hunted) > 0
            && opponentOf!(hunted) is FactionHQ aces
            && roomFor!(aces);
    }

    private static void Roll(FactionHQ hunted, Aircraft target)
    {
        nextRoll![hunted] = Time.time + rollInterval!.Value;
        bool hit = UnityEngine.Random.value < rollChance!.Value;
        CommanderPlugin.Log.LogInfo($"Ace roll against {hunted.faction?.name}, which has no human pilot up: {(hit ? "launch" : "miss")}.");
        if (!hit)
        {
            return;
        }

        // Its own order of arguments: target, hunted side, squadron, distance, speed, no intro, listed targets, hunt anyone.
        object? encounter = launch!.Invoke(null, new object?[] { target, hunted, null, null, null, true, null, true });
        if (encounter == null)
        {
            CommanderPlugin.Log.LogWarning("NO Aces High launched no squadron.");
            return;
        }

        nextCheckAt = Time.time + SpawnSeconds;
        if (ReferenceEquals(hunted, CommanderGameAccess.GetLocalHq()))
        {
            CommanderAlertService.Instance?.NotifyAces(own: false, "They come for your most valuable aircraft", target.GlobalPosition());
            CommandFeed.Raise(CommandFeed.AcesInbound, null, target.transform.position, hunted);
        }
        else
        {
            CommanderAlertService.Instance?.NotifyAces(own: true, "They choose their own targets", target.GlobalPosition());
        }
    }

    /// <summary>The hunted side's most valuable aircraft in the air. The squadron picks its own targets from there.</summary>
    private static Aircraft? PickTarget(FactionHQ hunted)
    {
        Aircraft? best = null;
        foreach (PersistentID id in hunted.factionUnits)
        {
            if (id.TryGetUnit(out Unit unit)
                && unit is Aircraft { disabled: false } aircraft
                && aircraft.radarAlt > MinTargetHeight
                && !IsAce(aircraft)
                && !CommanderPackRules.IsBoat(aircraft)
                && (best == null || aircraft.definition.value > best.definition.value))
            {
                best = aircraft;
            }
        }

        return best;
    }

    private static float At(IDictionary<FactionHQ, float> times, FactionHQ hq)
    {
        return times.TryGetValue(hq, out float time) ? time : 0f;
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Another mod's insides may change; the match then goes on without aces.")]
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
            CommanderPlugin.Log.LogInfo("NO Aces High is not installed, so no ace squadrons come in commanded matches.");
            return;
        }

        try
        {
            Find(mod);
            CommanderPlugin.Log.LogInfo("NO Aces High found: ace squadrons also come against a side that no human flies for.");
        }
        catch (Exception exception)
        {
            launch = null;
            CommanderPlugin.Log.LogWarning($"This NO Aces High can't be used in commanded matches: {exception.Message}");
        }
    }

    private static void Find(Assembly mod)
    {
        Type encounters = TypeOf(mod, "Encounters");
        Type plugin = TypeOf(mod, "Plugin");
        isAce = Bind<Func<Unit, bool>>(encounters, "IsAce");
        isLeaving = Bind<Func<Aircraft, bool>>(encounters, "IsEgressing");
        threatOf = Bind<Func<FactionHQ, float>>(encounters, "ThreatOf");
        squadronsLeft = Bind<Func<FactionHQ, int>>(encounters, "SquadronsLeft");
        roomFor = Bind<Func<FactionHQ, bool>>(encounters, "RoomFor");
        isPvp = Bind<Func<bool>>(encounters, "IsPvp");
        opponentOf = Bind<Func<FactionHQ, FactionHQ?>>(TypeOf(mod, "Factions"), "Opponent");
        threatValue = Bind<Func<Unit, float>>(TypeOf(mod, "Patches"), "ThreatValue");
        inMission = Bind<Func<bool>>(TypeOf(mod, "Session"), "get_InMission");
        introRunning = Bind<Func<bool>>(TypeOf(mod, "IntroDirector"), "get_Active");
        nextRoll = (IDictionary<FactionHQ, float>)ValueOf(encounters, "NextRoll");
        cooldownUntil = (IDictionary<FactionHQ, float>)ValueOf(encounters, "CooldownUntil");
        skipMission = FieldOf(TypeOf(mod, "SettingsMenu"), "SkipThisMission");
        enabled = (ConfigEntry<bool>)ValueOf(plugin, "Enabled");
        unlockThreat = (ConfigEntry<float>)ValueOf(plugin, "UnlockThreat");
        rollInterval = (ConfigEntry<float>)ValueOf(plugin, "RollInterval");
        rollChance = (ConfigEntry<float>)ValueOf(plugin, "RollChance");
        addThreat = MethodOf(encounters, "AddThreat", 4);
        launch = MethodOf(encounters, "Launch", 8);
    }

    private static Type TypeOf(Assembly mod, string name)
    {
        return mod.GetType("NOAcesHigh." + name) ?? throw new MissingMemberException("NOAcesHigh", name);
    }

    private static FieldInfo FieldOf(Type type, string name)
    {
        return AccessTools.DeclaredField(type, name) ?? throw new MissingFieldException(type.Name, name);
    }

    private static object ValueOf(Type type, string name)
    {
        return FieldOf(type, name).GetValue(null) ?? throw new MissingFieldException(type.Name, name);
    }

    private static MethodInfo MethodOf(Type type, string name, int parameters)
    {
        MethodInfo? method = AccessTools.DeclaredMethod(type, name);
        return method != null && method.GetParameters().Length == parameters ? method : throw new MissingMethodException(type.Name, name);
    }

    private static T Bind<T>(Type type, string name)
        where T : Delegate
    {
        MethodInfo method = AccessTools.DeclaredMethod(type, name) ?? throw new MissingMethodException(type.Name, name);
        return (T)Delegate.CreateDelegate(typeof(T), method);
    }
}
