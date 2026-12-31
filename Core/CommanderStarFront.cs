using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// The door to Star Front, the mod that brings orbital rockets: puts up one of its launch pads, rolls out a rocket on
/// it when a side has paid for one, and reads how far that rocket is.
/// </summary>
/// <remarks>
/// <para>
/// Star Front launches by the mission clock, for free. A pad put up here never does that: its next launch is set out of
/// reach, and only <see cref="TryRollOut"/> starts one. From then on Star Front runs the launch itself, with its own
/// times and announcements. Pads that a mission brings along are never touched.
/// </para>
/// <para>
/// Everything is read by reflection. If anything is missing, one line in the log says so and <see cref="IsLinked"/>
/// stays false, which takes the launch site and its research out of the match.
/// </para>
/// </remarks>
internal static class CommanderStarFront
{
    /// <summary>What a pad put up here is called on every machine, which is how a guest's game knows it.</summary>
    private const string PadName = "GCRTS Launch Pad";

    private static bool looked;
    private static BuildingDefinition? rocketDefinition;
    private static Type? padType;
    private static Type? payloadType;
    private static FieldInfo? padDefinitionField;
    private static FieldInfo? rocketDefinitionField;
    private static FieldInfo? nextLaunchField;
    private static FieldInfo? rulesField;
    private static FieldInfo? stateField;
    private static FieldInfo? reconField;
    private static FieldInfo? rocketField;
    private static FieldInfo? stageField;
    private static FieldInfo? payloadField;
    private static FieldInfo? stageEndsField;
    private static FieldInfo? reconUpField;
    private static FieldInfo? lastEventField;
    private static FieldInfo? eventCountField;
    private static FieldInfo? betweenField;
    private static MethodInfo? rollOut;
    private static MethodInfo? changed;
    private static MethodInfo? target;
    private static IEnumerable? pads;
    private static FieldInfo? statusField;
    private static FieldInfo? bannerField;

    /// <summary>What a rocket carries. Same order as Star Front's own.</summary>
    internal enum Load
    {
        /// <summary>The Heimdall radar satellite.</summary>
        Radar,

        /// <summary>The Gungnir strike satellite.</summary>
        Strike,
    }

    /// <summary>How far a launch is. Same order as Star Front's own.</summary>
    internal enum Stage
    {
        Waiting,
        OnPad,
        Climbing,
        Deploying,
        Falling,
    }

    /// <summary>What happened last. Same order as Star Front's own.</summary>
    internal enum Happening
    {
        None,
        RolledOut,
        LostOnPad,
        LiftedOff,
        ShotDown,
        ReachedOrbit,
        SatelliteLost,
        StrikeLost,
        StrikeReleased,
    }

    /// <summary>True when Star Front is there and everything needed from it was found.</summary>
    internal static bool IsLinked
    {
        get
        {
            Look();
            return rollOut != null;
        }
    }

    /// <summary>The rocket as it stands on its pad. Its size is what the ground beside a launch site has to hold.</summary>
    internal static BuildingDefinition? RocketOnPad
    {
        get
        {
            if (rocketDefinition == null && IsLinked)
            {
                rocketDefinition = rocketDefinitionField!.GetValue(null) as BuildingDefinition;
            }

            return rocketDefinition;
        }
    }

    /// <summary>True for pads, rockets and satellites. They come and go by themselves, so they are no news as units.</summary>
    internal static bool IsHardware(Unit? unit)
    {
        return unit != null && unit.definition != null && IsHardware(unit.definition);
    }

    internal static bool IsHardware(UnitDefinition definition)
    {
        return definition.jsonKey != null && definition.jsonKey.StartsWith("SF_", StringComparison.Ordinal);
    }

    /// <summary>True for a launch pad, put up here or by a mission. It has no body: nothing can hit it.</summary>
    internal static bool IsPad(Unit unit)
    {
        return unit.definition != null && unit.definition.jsonKey == "SF_LaunchPad";
    }

    /// <summary>True for a rocket that stands on a pad, waiting for its launch.</summary>
    internal static bool IsRocketOnPad(Unit unit)
    {
        return unit.definition != null && unit.definition.jsonKey == "SF_PadRocket";
    }

    /// <summary>Puts up a pad for <paramref name="hq"/> with its rocket's foot on <paramref name="ground"/>. Host only.</summary>
    /// <returns>The pad, or null when it could not be put up.</returns>
    internal static Component? SpawnPad(FactionHQ hq, GlobalPosition ground, int number)
    {
        Spawner? spawner = NetworkSceneSingleton<Spawner>.i;
        if (!IsLinked || spawner == null || padDefinitionField!.GetValue(null) is not BuildingDefinition definition)
        {
            return null;
        }

        // The pad's position is the rocket's middle, not its foot.
        GlobalPosition middle = new(ground.x, ground.y + FootDepth(definition), ground.z);
        Unit built = spawner.SpawnBuilding(
            definition.unitPrefab, middle, Quaternion.identity, hq, null, $"{PadName} {number}", capturable: false, null);
        Component? pad = built != null ? built.GetComponent(padType) : null;
        if (pad != null)
        {
            Hold(pad);
        }

        return pad;
    }

    /// <summary>Rolls out a rocket now.</summary>
    /// <param name="pad">A pad from <see cref="SpawnPad"/>.</param>
    /// <param name="load">What it carries.</param>
    /// <returns>False while the pad is not ready for one.</returns>
    internal static bool TryRollOut(Component pad, Load load)
    {
        // Star Front reads its rules on the pad's first tick; before that it can't launch.
        object? rules = rulesField!.GetValue(pad);
        if (rules == null || Read(pad).Stage != Stage.Waiting)
        {
            return false;
        }

        rollOut!.Invoke(pad, new[] { Enum.ToObject(payloadType!, (int)load), OnPadSeconds(rules) });
        Hold(pad);
        return Read(pad).Stage == Stage.OnPad;
    }

    /// <summary>Seconds a side waits between two of its rockets, by Star Front's own setting.</summary>
    internal static float SecondsBetween(Component pad)
    {
        return rulesField!.GetValue(pad) is object rules ? (float)betweenField!.GetValue(rules) : 0f;
    }

    internal static Reading Read(Component pad)
    {
        object state = stateField!.GetValue(pad);
        return new Reading(
            (Stage)Convert.ToInt32(stageField!.GetValue(state)),
            (Load)Convert.ToInt32(payloadField!.GetValue(state)),
            (float)stageEndsField!.GetValue(state),
            (bool)reconUpField!.GetValue(state),
            (Happening)Convert.ToInt32(lastEventField!.GetValue(state)),
            (byte)eventCountField!.GetValue(state));
    }

    /// <summary>The rocket, on its pad or climbing, or the strike satellite it became.</summary>
    internal static Unit? RocketOf(Component pad)
    {
        return rocketField!.GetValue(pad) as Unit;
    }

    /// <summary>
    /// Every rocket and strike on its way, of every side, from pads of ours and of the mission. Star Front tells all
    /// players how far each launch is, so this gives nothing away.
    /// </summary>
    internal static void CopyFlights(List<Flight> into)
    {
        into.Clear();
        if (!IsLinked || pads == null || NetworkSceneSingleton<MissionManager>.i == null)
        {
            return;
        }

        FactionHQ? local = CommanderGameAccess.GetLocalHq();
        float now = NetworkSceneSingleton<MissionManager>.i.MissionTime;

        // With one other side "Enemy" is enough, as in the alerts. With more, or for a spectator, it takes a name.
        bool oneEnemy = local != null && FactionRegistry.GetAllHQs().Count(hq => hq != null) <= 2;
        foreach (object entry in pads)
        {
            if (entry is not Component pad || pad == null)
            {
                continue;
            }

            Reading reading = Read(pad);
            if (reading.Stage != Stage.Waiting && pad.TryGetComponent(out Unit unit) && unit.NetworkHQ is FactionHQ side && side != null)
            {
                into.Add(new Flight(
                    reading.Stage,
                    reading.Load,
                    ReferenceEquals(side, local),
                    oneEnemy || side.faction == null ? "Enemy" : side.faction.factionName,
                    Mathf.Max(0f, reading.StageEnds - now),
                    RocketOf(pad)));
            }
        }
    }

    /// <summary>The base a strike from <paramref name="pad"/> would hit now: the enemy's nearest to its own pad.</summary>
    internal static Airbase? TargetOf(Component pad)
    {
        return target!.Invoke(null, new object[] { pad }) as Airbase;
    }

    /// <summary>Takes the radar satellite out of orbit at the end of its time, without calling it destroyed. Host only.</summary>
    internal static void RetireRadar(Component pad)
    {
        object state = stateField!.GetValue(pad);
        reconUpField!.SetValue(state, false);
        stateField.SetValue(pad, state);
        Unit? satellite = reconField!.GetValue(pad) as Unit;
        reconField.SetValue(pad, null);
        if (satellite != null && satellite.Identity != null)
        {
            CommanderNetwork.Manager?.ServerObjectManager?.Destroy(satellite.Identity, true);
        }

        ((Mirage.NetworkBehaviour)pad).SetDirtyBit(1uL);
        changed!.Invoke(pad, new object[] { false });
    }

    /// <summary>Keeps Star Front's own clock from launching: it sends the next rocket once this time has come.</summary>
    internal static void Hold(Component pad)
    {
        nextLaunchField!.SetValue(pad, float.PositiveInfinity);
    }

    /// <summary>Star Front puts a copy of the map's whole launch complex, hundreds of metres wide, round a pad. Beside a
    /// home base there is no room for one, and most maps have none, so a pad from here gets a small one of its own.
    /// Every machine comes through here for every pad.</summary>
    private static bool PlacePrefix(Transform pad)
    {
        if (!pad.TryGetComponent(out Unit unit) || unit.UniqueName == null || !unit.UniqueName.StartsWith(PadName, StringComparison.Ordinal))
        {
            return true;
        }

        if (unit.definition is BuildingDefinition definition)
        {
            CommanderLaunchPadModel.Build(pad, FootDepth(definition));
        }

        return false;
    }

    /// <summary>Star Front writes the countdown across the top of the screen, in the game's message font. The command
    /// view has a line of its own for it, so there Star Front's stays away.</summary>
    private static void RedrawPostfix(object __instance)
    {
        if (CommanderPlugin.Instance?.IsCommanderModeActive != true)
        {
            return;
        }

        Hide(statusField!.GetValue(__instance));
        Hide(bannerField!.GetValue(__instance));
    }

    private static void Hide(object text)
    {
        if (text is Behaviour shown && shown != null)
        {
            shown.enabled = false;
        }
    }

    private static float OnPadSeconds(object rules)
    {
        return (float)FieldOf(rules.GetType(), "OnPad").GetValue(rules);
    }

    /// <summary>How far the rocket's foot is below its middle.</summary>
    private static float FootDepth(BuildingDefinition pad)
    {
        BuildingDefinition? rocket = RocketOnPad;
        return rocket != null && rocket.unitPrefab.TryGetComponent(out MeshFilter filter) && filter.sharedMesh != null
            ? -filter.sharedMesh.bounds.min.y
            : pad.height * 0.5f;
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Another mod's insides may change; the match then goes on without its rockets.")]
    private static void Look()
    {
        if (looked)
        {
            return;
        }

        looked = true;
        Assembly? mod = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(assembly => assembly.GetName().Name == "StarFront");
        if (mod == null)
        {
            CommanderPlugin.Log.LogInfo("Star Front is not installed, so there are no launch sites.");
            return;
        }

        try
        {
            Find(mod);
            CommanderPlugin.Log.LogInfo("Star Front found: the tech tree has a launch site.");
        }
        catch (Exception exception)
        {
            rollOut = null;
            CommanderPlugin.Log.LogWarning($"This Star Front can't be used in commanded matches, so there are no launch sites: {exception.Message}");
            return;
        }

        try
        {
            TakeOverCountdown(mod);
        }
        catch (Exception exception)
        {
            pads = null;
            CommanderPlugin.Log.LogWarning($"The rocket countdown in the command view stays Star Front's own: {exception.Message}");
        }
    }

    private static void Find(Assembly mod)
    {
        padType = TypeOf(mod, "LaunchPad");
        payloadType = TypeOf(mod, "Payload");
        Type state = TypeOf(mod, "LaunchState");
        Type units = TypeOf(mod, "RaceUnits");
        CheckNames(payloadType, "Recon", "Strike");
        CheckNames(TypeOf(mod, "LaunchStage"), Enum.GetNames(typeof(Stage)));
        CheckNames(TypeOf(mod, "LaunchEvent"), Enum.GetNames(typeof(Happening)));
        padDefinitionField = FieldOf(units, "Pad");
        rocketDefinitionField = FieldOf(units, "PadRocket");
        nextLaunchField = FieldOf(padType, "nextLaunch");
        rulesField = FieldOf(padType, "rules");
        stateField = FieldOf(padType, "state");
        reconField = FieldOf(padType, "recon");
        rocketField = FieldOf(padType, "rocket");
        stageField = FieldOf(state, "Stage");
        payloadField = FieldOf(state, "Payload");
        stageEndsField = FieldOf(state, "StageEnds");
        reconUpField = FieldOf(state, "ReconUp");
        lastEventField = FieldOf(state, "LastEvent");
        eventCountField = FieldOf(state, "EventCount");
        betweenField = FieldOf(TypeOf(mod, "RaceRules"), "BetweenLaunches");
        FieldOf(TypeOf(mod, "RaceRules"), "OnPad");
        target = MethodOf(TypeOf(mod, "OrbitalStrike"), "Target", 1);
        changed = MethodOf(padType, "Changed", 1);
        MethodInfo place = MethodOf(TypeOf(mod, "LaunchComplex"), "Place", 1);
        MethodInfo roll = MethodOf(padType, "RollOut", 2);
        new Harmony("theater-command.star-front").Patch(place, prefix: new HarmonyMethod(typeof(CommanderStarFront), nameof(PlacePrefix)));

        // Last, because IsLinked asks for it: only a link with every part counts.
        rollOut = roll;
    }

    private static void TakeOverCountdown(Assembly mod)
    {
        Type words = TypeOf(mod, "RaceHud");
        statusField = FieldOf(words, "status");
        bannerField = FieldOf(words, "banner");
        IEnumerable all = FieldOf(padType!, "All").GetValue(null) as IEnumerable ?? throw new MissingFieldException("LaunchPad", "All");
        new Harmony("theater-command.star-front.countdown")
            .Patch(MethodOf(words, "Redraw", 0), postfix: new HarmonyMethod(typeof(CommanderStarFront), nameof(RedrawPostfix)));
        pads = all;
    }

    private static void CheckNames(Type type, params string[] expected)
    {
        if (!Enum.GetNames(type).SequenceEqual(expected))
        {
            throw new MissingMemberException(type.Name, string.Join(", ", expected));
        }
    }

    private static Type TypeOf(Assembly mod, string name)
    {
        return mod.GetType("StarFront." + name) ?? throw new MissingMemberException("StarFront", name);
    }

    private static FieldInfo FieldOf(Type type, string name)
    {
        return AccessTools.DeclaredField(type, name) ?? throw new MissingFieldException(type.Name, name);
    }

    private static MethodInfo MethodOf(Type type, string name, int parameters)
    {
        MethodInfo? method = AccessTools.DeclaredMethod(type, name);
        return method != null && method.GetParameters().Length == parameters ? method : throw new MissingMethodException(type.Name, name);
    }

    /// <summary>A rocket or a strike on its way.</summary>
    internal readonly struct Flight
    {
        internal Flight(Stage stage, Load load, bool own, string side, float secondsLeft, Unit? rocket)
        {
            Stage = stage;
            Load = load;
            Own = own;
            Side = side;
            SecondsLeft = secondsLeft;
            Rocket = rocket;
        }

        internal Stage Stage { get; }

        internal Load Load { get; }

        internal bool Own { get; }

        /// <summary>What to call the side whose it is, when it is not the player's own.</summary>
        internal string Side { get; }

        /// <summary>Until it lifts off, reaches orbit or hits.</summary>
        internal float SecondsLeft { get; }

        /// <summary>Null on a guest's machine, and for a strike that is falling.</summary>
        internal Unit? Rocket { get; }
    }

    /// <summary>A pad's state at one moment. Times are in seconds of the mission.</summary>
    internal readonly struct Reading
    {
        internal Reading(Stage stage, Load load, float stageEnds, bool radarUp, Happening last, byte events)
        {
            Stage = stage;
            Load = load;
            StageEnds = stageEnds;
            RadarUp = radarUp;
            Last = last;
            Events = events;
        }

        internal Stage Stage { get; }

        internal Load Load { get; }

        internal float StageEnds { get; }

        internal bool RadarUp { get; }

        internal Happening Last { get; }

        /// <summary>Counts every happening, so that two of the same kind are told apart.</summary>
        internal byte Events { get; }
    }
}
