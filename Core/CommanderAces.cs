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
/// Brings the squadrons of NO Aces High into matches that are commanded rather than flown, lets a commander call
/// one, and keeps the commanders' hands off them once they fly.
/// </summary>
/// <remarks>
/// <para>
/// NO Aces High sends aces after a side once its human pilots have shot down enough, and only while one of them is
/// flying. Here the kills of a side's whole army count, at a fraction, and a squadron hunts whatever that side has
/// in the air. While a human flies for a side, NO Aces High alone rolls for squadrons against it, as in any mission.
/// </para>
/// <para>
/// A side whose enemy has shot down enough can call its aces instead of waiting for a roll. A called squadron comes
/// for certain and uses up what had built up, as does one that a roll brings here.
/// </para>
/// <para>
/// In a mission made for commanding, the first squadron comes early and each later one takes more kills, and the
/// squadrons are of the tier that fits what the two sides have researched. Other missions keep the pace and the
/// tiers of NO Aces High and Ace Tiers.
/// </para>
/// <para>
/// Its settings hold: how much is needed, the chance and the wait of each roll, how many squadrons may be up, how many
/// a roll may bring in a mission (called ones are not limited), and which ones. It is read by reflection and not
/// required; without it nothing happens here.
/// </para>
/// </remarks>
internal static class CommanderAces
{
    /// <summary>What a kill by a commanded unit counts for, against one by a human pilot. A whole army kills
    /// in a minute what a pilot does in a sortie, and aces belong in the later part of a match.</summary>
    private const float ArmyKillShare = 0.25f;

    /// <summary>The same in a mission made for commanding, for a side's first squadron. The second needs twice the
    /// kills, the third three times: a battle kills faster and faster. Raise it for aces that come sooner.</summary>
    private const float RtsKillShare = 2f;

    /// <summary>An AI commander calls its aces once the enemy has this many aircraft up, or a human in one.</summary>
    private const int AiCallTargets = 3;

    /// <summary>How often the aces are bosses when a side has the best fighters or bombers short of a superplane.</summary>
    private const float EarlyBossChance = 0.35f;

    private const float CheckSeconds = 2f;

    /// <summary>How long after one squadron the next may come: NO Aces High brings its wingmen in one by one.</summary>
    private const float SpawnSeconds = 30f;

    /// <summary>Lower than this an aircraft counts as parked or just taking off.</summary>
    private const float MinTargetHeight = 100f;

    /// <summary>The sides whose commander has called, until the squadron is there.</summary>
    private static readonly HashSet<FactionHQ> Called = new();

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
    private static IDictionary<FactionHQ, float>? threats;
    private static IDictionary<FactionHQ, int>? launchedBy;
    private static FieldInfo? squadronTier;
    private static FieldInfo? skipMission;
    private static ConfigEntry<bool>? enabled;
    private static ConfigEntry<float>? unlockThreat;
    private static ConfigEntry<float>? rollInterval;
    private static ConfigEntry<float>? rollChance;
    private static ConfigEntry<int>? maxTier;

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
    /// How near <paramref name="hunted"/> is to having aces sent after it, 0 to 1. At 1 the other side can call them,
    /// and rolls may bring them. Null when none come in this mission.
    /// </summary>
    internal static float? ThreatShare(FactionHQ hunted)
    {
        return !IsLinked || !enabled!.Value || !inMission!() || skipMission!.GetValue(null) is true
            ? null
            : Mathf.Clamp01(threatOf!(hunted) / Mathf.Max(1f, unlockThreat!.Value));
    }

    /// <summary>The side that aces against <paramref name="hunted"/> fly for.</summary>
    internal static FactionHQ? OpponentOf(FactionHQ hunted)
    {
        return IsLinked ? opponentOf!(hunted) : null;
    }

    /// <summary>True when <paramref name="side"/> can call its aces now: enough has built up and none of its squadrons is up.</summary>
    internal static bool CanCall(FactionHQ side)
    {
        return !Called.Contains(side) && IsReady(side);
    }

    /// <summary>True from the call until the squadron is there.</summary>
    internal static bool IsCalled(FactionHQ side)
    {
        return Called.Contains(side);
    }

    /// <summary>Calls the aces of <paramref name="side"/>. They come as soon as the enemy has an aircraft in the air to
    /// hunt, and nothing is used up before that.</summary>
    internal static void Call(FactionHQ side)
    {
        if (CanCall(side))
        {
            Called.Add(side);
            CommanderPlugin.Log.LogInfo($"{side.faction?.name} calls its aces.");
        }
    }

    internal static void ResetSession()
    {
        Called.Clear();
        nextCheckAt = 0f;
    }

    /// <summary>
    /// Counts a kill by a commanded unit. NO Aces High counts a human pilot's own kills, so of those only what they
    /// count for more in a mission made for commanding is added.
    /// </summary>
    internal static void NotifyKilled(Unit killed, Dictionary<PersistentID, float>? damageCredit)
    {
        if (!CommanderFeatureGate.AdvancedFeaturesEnabled
            || !IsLinked
            || killed is Missile
            || killed.NetworkHQ == null
            || !CommanderGameAccess.GetTopDealer(damageCredit).TryGetUnit(out Unit killer)
            || killer.NetworkHQ == null
            || ReferenceEquals(killer.NetworkHQ, killed.NetworkHQ)
            || (killer is Aircraft ace && IsAce(ace)))
        {
            return;
        }

        float share = GetKillShare(killer.NetworkHQ);
        if (killer is Aircraft { Player: not null })
        {
            share -= 1f;
        }

        if (share <= 0f)
        {
            return;
        }

        string name = killed.definition != null ? killed.definition.unitName : killed.name;
        addThreat!.Invoke(null, new object?[] { killer.NetworkHQ, null, threatValue!(killed) * share, name });
    }

    /// <summary>Brings the squadrons that were called, then rolls for one against each side that no human flies for,
    /// as NO Aces High does for the others.</summary>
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

        foreach (FactionHQ side in FactionRegistry.GetAllHQs())
        {
            if (side != null && ShouldAiCall(side))
            {
                Call(side);
            }

            if (side != null && Called.Contains(side) && Answer(side))
            {
                return;
            }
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

    private static bool IsReady(FactionHQ side)
    {
        return OpponentOf(side) is FactionHQ hunted
            && ThreatShare(hunted) >= 1f
            && !isPvp!()
            && roomFor!(side);
    }

    /// <summary>What a kill by an army of <paramref name="killers"/> counts for, by how many squadrons have come against it.</summary>
    private static float GetKillShare(FactionHQ killers)
    {
        if (!CommanderFeatureGate.IsRtsMission)
        {
            return ArmyKillShare;
        }

        int come = opponentOf!(killers) is FactionHQ aces && launchedBy!.TryGetValue(aces, out int count) ? count : 0;
        return RtsKillShare / (1 + come);
    }

    /// <summary>
    /// An AI commander calls when there is something to hunt. It keeps the wait that NO Aces High sets after a
    /// squadron is beaten, so the player gets a break.
    /// </summary>
    private static bool ShouldAiCall(FactionHQ side)
    {
        // With an AI on every side the host's own is one too, unless the command view is open.
        FactionHQ? own = CommanderEnemyCommanderService.BothSides ? null : CommanderGameAccess.GetLocalHq();
        return CommanderEnemyCommanderService.IsAiFaction(side, own)
            && CanCall(side)
            && opponentOf!(side) is FactionHQ hunted
            && Time.time >= At(cooldownUntil!, hunted)
            && (PickPilot(hunted) != null || GetTargets(hunted).Take(AiCallTargets).Count() == AiCallTargets);
    }

    /// <summary>Launches the squadron that <paramref name="side"/> called, once there is something to hunt.</summary>
    /// <returns>True when it tried, so nothing else launches in this moment.</returns>
    private static bool Answer(FactionHQ side)
    {
        if (!IsReady(side))
        {
            // Another squadron came first. What has built up stays, for the next call.
            Called.Remove(side);
            return false;
        }

        FactionHQ hunted = opponentOf!(side)!;
        Aircraft? pilot = PickPilot(hunted);
        if ((pilot ?? PickTarget(hunted)) is not Aircraft target)
        {
            return false;
        }

        Called.Remove(side);
        Launch(hunted, target, piloted: pilot != null);
        return true;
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

        Launch(hunted, target, piloted: false);
    }

    private static void Launch(FactionHQ hunted, Aircraft target, bool piloted)
    {
        // Another try after a failure waits as long as the next squadron does.
        nextCheckAt = Time.time + SpawnSeconds;

        // Its own order of arguments: target, hunted side, squadron, distance, speed, no intro, listed targets, hunt anyone.
        // A human who is hunted gets the intro, as in any mission.
        object? encounter = launch!.Invoke(null, new object?[] { target, hunted, null, null, null, !piloted, null, !piloted });
        if (encounter == null)
        {
            CommanderPlugin.Log.LogWarning("NO Aces High launched no squadron.");
            return;
        }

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

    /// <summary>
    /// The tier of aces that fits the match, by the better of the two sides: ordinary fighters until one has fighters
    /// or bombers of rank 4, then advanced jets, and superplanes with the tech tree's last ones. Null where nothing is
    /// researched or the mission isn't made for commanding: the squadron's tier is then left alone.
    /// </summary>
    private static int? GetStageTier()
    {
        if (!CommanderFeatureGate.IsRtsMission || !CommanderEconomyService.ResearchEnabled || CommanderDraftService.IsDraftMission)
        {
            return null;
        }

        return Has(CommanderProgramme.Superplanes) ? 3
            : Has(CommanderProgramme.AirDominance) || Has(CommanderProgramme.HeavyBombers) ? UnityEngine.Random.value < EarlyBossChance ? 3 : 2
            : Has(CommanderProgramme.ModernFighters) || Has(CommanderProgramme.Bombers) ? 2
            : 1;

        static bool Has(CommanderProgramme programme)
        {
            return FactionRegistry.GetAllHQs().Any(hq => hq != null && CommanderEconomyService.HasProgramme(hq, programme));
        }
    }

    /// <summary>
    /// Runs after NO Aces High, and Ace Tiers behind it, picked a squadron. One of another tier gives way to a made-up
    /// one, which Ace Tiers then arms by its tier.
    /// </summary>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The squadron then comes as it was picked.")]
    private static void PickSquadronPostfix(ref object? __result)
    {
        try
        {
            if (__result == null || GetStageTier() is not int stage)
            {
                return;
            }

            int tier = Mathf.Clamp(stage, 1, Mathf.Clamp(maxTier!.Value, 1, 3));
            if (squadronTier!.GetValue(__result) is int own && own == tier)
            {
                return;
            }

            object fitting = Activator.CreateInstance(squadronTier.DeclaringType, nonPublic: true);
            squadronTier.SetValue(fitting, (int?)tier);
            __result = fitting;
        }
        catch (Exception exception)
        {
            CommanderPlugin.Log.LogWarning($"These aces don't follow the match's research: {exception.Message}");
        }
    }

    /// <summary>A squadron uses up what had built up, also one that NO Aces High sends after a human pilot.</summary>
    private static void LaunchPostfix(object? __result, FactionHQ targetHQ)
    {
        if (__result != null && CommanderFeatureGate.AdvancedFeaturesEnabled)
        {
            threats![targetHQ] = 0f;
        }
    }

    /// <summary>The aircraft of a human who flies for the hunted side, the most valuable one.</summary>
    private static Aircraft? PickPilot(FactionHQ hunted)
    {
        return GetTargets(hunted).Where(aircraft => aircraft.Player != null).OrderByDescending(aircraft => aircraft.definition.value).FirstOrDefault();
    }

    /// <summary>The hunted side's most valuable aircraft in the air. The squadron picks its own targets from there.</summary>
    private static Aircraft? PickTarget(FactionHQ hunted)
    {
        return GetTargets(hunted).OrderByDescending(aircraft => aircraft.definition.value).FirstOrDefault();
    }

    /// <summary>What aces can hunt of a side: its aircraft in the air, but no aces.</summary>
    private static IEnumerable<Aircraft> GetTargets(FactionHQ hunted)
    {
        foreach (PersistentID id in hunted.factionUnits)
        {
            if (id.TryGetUnit(out Unit unit)
                && unit is Aircraft { disabled: false } aircraft
                && aircraft.radarAlt > MinTargetHeight
                && !IsAce(aircraft)
                && !CommanderPackRules.IsBoat(aircraft))
            {
                yield return aircraft;
            }
        }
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
        threats = (IDictionary<FactionHQ, float>)ValueOf(encounters, "Threats");
        launchedBy = (IDictionary<FactionHQ, int>)ValueOf(encounters, "LaunchedBy");
        squadronTier = FieldOf(TypeOf(mod, "SquadronDef"), "Tier");
        skipMission = FieldOf(TypeOf(mod, "SettingsMenu"), "SkipThisMission");
        enabled = (ConfigEntry<bool>)ValueOf(plugin, "Enabled");
        unlockThreat = (ConfigEntry<float>)ValueOf(plugin, "UnlockThreat");
        rollInterval = (ConfigEntry<float>)ValueOf(plugin, "RollInterval");
        rollChance = (ConfigEntry<float>)ValueOf(plugin, "RollChance");
        maxTier = (ConfigEntry<int>)ValueOf(plugin, "MaxTier");
        addThreat = MethodOf(encounters, "AddThreat", 4);
        Harmony harmony = new(PluginInfo.Guid + ".aces");
        harmony.Patch(
            MethodOf(encounters, "PickSquadron", 1),
            postfix: new HarmonyMethod(typeof(CommanderAces), nameof(PickSquadronPostfix), null) { priority = Priority.Last });
        MethodInfo launching = MethodOf(encounters, "Launch", 8);
        harmony.Patch(launching, postfix: new HarmonyMethod(typeof(CommanderAces), nameof(LaunchPostfix)));
        launch = launching;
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
