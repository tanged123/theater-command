using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// What happens in the command view, for other mods to react to: a radio voice, say. Subscribe to
/// <see cref="Raised"/> by reflection or by reference; nothing in this mod listens to it.
/// </summary>
/// <remarks>
/// Raised on the main thread, on the machine of the player it concerns, and only for their own side,
/// except <see cref="ResearchDone"/>, which also comes for the enemy. An order comes once for the whole
/// selection, with its first unit. The words below are stable: new ones may be added, none change meaning.
/// </remarks>
public static class CommandFeed
{
    /// <summary>The player sent units somewhere.</summary>
    public const string OrderMove = "order.move";

    /// <summary>The player ordered an attack. The position is the target's.</summary>
    public const string OrderAttack = "order.attack";

    /// <summary>The player sent units to take a base.</summary>
    public const string OrderCapture = "order.capture";

    /// <summary>The player told units to stop and hold.</summary>
    public const string OrderHold = "order.hold";

    /// <summary>The player sent units back for repairs or ammunition.</summary>
    public const string OrderRetreat = "order.retreat";

    /// <summary>The player told units to escort a friendly unit.</summary>
    public const string OrderGuard = "order.guard";

    /// <summary>The player set units patrolling.</summary>
    public const string OrderPatrol = "order.patrol";

    /// <summary>The player gave guns an area to shell.</summary>
    public const string OrderShell = "order.shell";

    /// <summary>The player sent a carrier's drones to a place or an enemy. The unit is the carrier.</summary>
    public const string OrderDronesSend = "order.drones.send";

    /// <summary>The player told a carrier to keep its drones close.</summary>
    public const string OrderDronesKeep = "order.drones.keep";

    /// <summary>The player told a carrier to call its drones back aboard.</summary>
    public const string OrderDronesRecall = "order.drones.recall";

    /// <summary>Units reached the end of their order.</summary>
    public const string OrderDone = "order.done";

    /// <summary>An order could not be carried out.</summary>
    public const string OrderFailed = "order.failed";

    /// <summary>The player placed a building.</summary>
    public const string BuildStarted = "build.started";

    /// <summary>A building of the player's side is finished.</summary>
    public const string BuildFinished = "build.finished";

    /// <summary>A building of the player's side was destroyed.</summary>
    public const string BuildLost = "build.lost";

    /// <summary>The player paid for a vehicle, an aircraft or a ship.</summary>
    public const string UnitBought = "unit.bought";

    /// <summary>A new unit of the player's side is ready.</summary>
    public const string UnitReady = "unit.ready";

    /// <summary>The player cannot pay for what they asked for.</summary>
    public const string MoneyShort = "money.short";

    /// <summary>A side finished a research project. The side says whose it is.</summary>
    public const string ResearchDone = "research.done";

    /// <summary>A building of the player's side is being hit.</summary>
    public const string BaseAttacked = "base.attacked";

    /// <summary>The player's side took a base.</summary>
    public const string BaseCaptured = "base.captured";

    /// <summary>The player's side lost a base.</summary>
    public const string BaseLost = "base.lost";

    /// <summary>An enemy ace squadron is hunting the player's aircraft. The position is its first target's.</summary>
    public const string AcesInbound = "aces.inbound";

    /// <summary>The player's side won the match.</summary>
    public const string MatchWon = "match.won";

    /// <summary>The player's side lost the match.</summary>
    public const string MatchLost = "match.lost";

    /// <summary>One report a word in this many seconds, so a barrage is one report and not forty.</summary>
    private const float QuietSeconds = 4f;

    private static readonly Dictionary<string, float> LastRaised = new();

    /// <summary>
    /// What happened (one of the words above), the unit it is about, where in scene coordinates, and
    /// whose side it is. The unit and the side can be missing.
    /// </summary>
    [SuppressMessage("Design", "CA1003:Use generic event handler instances", Justification = "Plain types let another mod subscribe by reflection without referencing this one.")]
    public static event Action<string, Unit?, Vector3, FactionHQ?>? Raised;

    /// <summary>
    /// What the event being raised is about, for a listener that wants to name it: the <c>CommanderTech</c> of finished
    /// research, or the <c>CommanderBuildKind</c> of a building. Null for the rest, and outside of <see cref="Raised"/>.
    /// </summary>
    public static string? Subject { get; private set; }

    /// <summary>
    /// The call sign this mod shows for a unit, the same for the unit's whole life, so that a voice or a caption can
    /// use it. Empty for a unit without one, such as a building or a vehicle of the enemy.
    /// </summary>
    /// <param name="unit">The unit to name.</param>
    /// <returns>The call sign, or an empty text.</returns>
    public static string NameOf(Unit? unit)
    {
        return unit is Ship or GroundVehicle or Aircraft { Player: null } ? CommanderCallSigns.Get(unit) : string.Empty;
    }

    /// <summary>Forgets the last match, so that the first report of the next one is not held back.</summary>
    internal static void Reset()
    {
        LastRaised.Clear();
    }

    /// <summary>Reports about <paramref name="unit"/>, where it is and for its side.</summary>
    internal static void Raise(string what, Unit? unit)
    {
        Raise(what, unit, unit != null ? unit.transform.position : Vector3.zero, unit != null ? unit.NetworkHQ : null);
    }

    /// <summary>The player asked for something their side cannot pay for. Silent outside the command view,
    /// where the AI commanders go through the same purchases.</summary>
    internal static void RaiseMoneyShort()
    {
        if (CommanderPlugin.Instance != null && CommanderPlugin.Instance.IsCommanderModeActive)
        {
            Raise(MoneyShort, null, Vector3.zero, CommanderGameAccess.GetLocalHq());
        }
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A listener that fails must not take the order it hears about down with it.")]
    internal static void Raise(string what, Unit? unit, Vector3 position, FactionHQ? side, string? subject = null)
    {
        // What the host does for a guest is the guest's news, not the host's.
        if (Raised == null
            || CommanderNetwork.IsHandlingGuest
            || (IsOften(what) && LastRaised.TryGetValue(what, out float last) && Time.unscaledTime - last < QuietSeconds))
        {
            return;
        }

        LastRaised[what] = Time.unscaledTime;
        Subject = subject;
        foreach (Delegate listener in Raised.GetInvocationList())
        {
            try
            {
                ((Action<string, Unit?, Vector3, FactionHQ?>)listener)(what, unit, position, side);
            }
            catch (Exception e)
            {
                CommanderPlugin.Log.LogWarning($"A mod listening to the command feed failed on {what}: {e.Message}");
            }
        }

        Subject = null;
    }

    /// <summary>Events that come in bursts. An order is never held back: the player waits for its answer.</summary>
    private static bool IsOften(string what)
    {
        return what is OrderDone or BuildLost or UnitReady or UnitBought or MoneyShort or BaseAttacked;
    }
}
