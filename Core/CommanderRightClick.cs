using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// The order button. A short click gives the order that fits what is under the cursor: move, attack,
/// guard, capture or build. Holding it opens a list of the other orders for the same spot. Dragging it turns
/// the view, as it does in the game's own cameras.
/// </summary>
internal sealed class CommanderRightClick
{
    /// <summary>Held this long, a click becomes the list. Short enough not to wait for, long enough for a slow click.</summary>
    private const float HoldSeconds = 0.28f;

    /// <summary>A drag begins after this part of the screen's height, 11 pixels on 1080: more than a click shakes.</summary>
    private const float DragFraction = 0.01f;

    private static bool turning;

    private readonly CommanderSelectionService selectionService;
    private readonly CommanderMoveService moveService;
    private readonly CommanderOrderMenu menu;
    private readonly List<CommanderOrderMenu.Line> lines = new();

    private bool pressed;
    private bool opened;
    private float pressedAt;
    private int openedForSelection;
    private Spot spot;
    private System.Action? soleOrder;
    private bool ignoreClick;

    internal CommanderRightClick(CommanderSelectionService selectionService, CommanderMoveService moveService, CommanderOrderMenu menu)
    {
        this.selectionService = selectionService;
        this.moveService = moveService;
        this.menu = menu;
    }

    /// <summary>The button is held to turn the view.</summary>
    internal static bool Turning
    {
        get => turning && CommanderShortcutInput.IsPressed(CommanderSettings.SecondaryAction);
        private set => turning = value;
    }

    /// <summary>True while the button is held or its list is open: nothing else may read the mouse.</summary>
    internal bool OwnsMouse => pressed || Turning || menu.IsOpen;

    /// <summary>The button went down over the world or the map.</summary>
    /// <param name="mousePosition">Where, in screen pixels.</param>
    /// <param name="map">The map it went down on, null for the world.</param>
    /// <param name="only">The one order there is, given on release in place of the usual ones and without a list.</param>
    internal void Press(Vector2 mousePosition, DynamicMap? map, System.Action? only = null)
    {
        menu.Close();
        soleOrder = only;
        spot = Read(mousePosition, map);
        pressed = true;
        opened = false;
        pressedAt = Time.unscaledTime;
    }

    /// <summary>
    /// Opens the list for a question that a left click raised, such as a landing place that is no
    /// good. The button is still down then, and letting it go must not count as a click beside the list.
    /// </summary>
    internal void Ask(Vector2 mousePosition, string heading, IReadOnlyList<CommanderOrderMenu.Line> answers)
    {
        Cancel();
        ignoreClick = true;
        openedForSelection = selectionService.SelectionRevision;
        menu.Open(mousePosition, heading, answers);
    }

    /// <summary>Per frame while <see cref="OwnsMouse"/>.</summary>
    internal void Tick(Vector2 mousePosition)
    {
        if (menu.IsOpen && openedForSelection != selectionService.SelectionRevision)
        {
            Cancel();
            return;
        }

        if (Turning)
        {
            return;
        }

        bool released = pressed && !CommanderShortcutInput.IsPressed(CommanderSettings.SecondaryAction);
        if (pressed && !opened)
        {
            if (released)
            {
                pressed = false;
                GiveDefault();
                return;
            }

            if (IsDrag(mousePosition))
            {
                pressed = false;
                Turning = true;
            }
            else if (soleOrder == null && selectionService.SelectedUnits.Count > 0 && Time.unscaledTime - pressedAt >= HoldSeconds)
            {
                OpenMenu();
            }

            return;
        }

        pressed &= !released;
        if (!pressed && CommanderShortcutInput.IsDown(CommanderSettings.SecondaryAction))
        {
            // Backs out, as it does everywhere else. The click is not an order as well.
            menu.Close();
            return;
        }

        bool clicked = CommanderShortcutInput.IsUp(CommanderSettings.PrimaryAction);
        menu.Tick(mousePosition, released, clicked && !ignoreClick);
        ignoreClick &= CommanderShortcutInput.IsPressed(CommanderSettings.PrimaryAction);
    }

    internal void Cancel()
    {
        pressed = false;
        opened = false;
        Turning = false;
        menu.Close();
    }

    private static bool Appending()
    {
        return CommanderShortcutInput.IsPressed(CommanderSettings.AddModifier);
    }

    private static string Km(float meters)
    {
        return meters < 1000f ? $"{meters:0} m" : $"{meters / 1000f:0} km";
    }

    private bool IsDrag(Vector2 mousePosition)
    {
        return !spot.OnMap
            && Vector2.Distance(mousePosition, spot.Screen) > Screen.height * DragFraction;
    }

    private Spot Read(Vector2 mousePosition, DynamicMap? map)
    {
        Spot read = new() { Screen = mousePosition, OnMap = map != null };
        if (map != null)
        {
            read.HasPoint = map.TryGetCursorCoordinates(out read.Point);
            if (CommanderInputController.TryGetMapUnitUnderCursor(map, out Unit unit))
            {
                bool friendly = CommanderGameAccess.IsFriendlyUnit(unit, CommanderGameAccess.GetLocalHq());
                read.Hostile = friendly ? null : unit;
                read.Friendly = friendly ? unit : null;
            }

            return read;
        }

        CommanderMoveService.FindUnitsAt(mousePosition, out read.Hostile, out read.Friendly);
        read.HasPoint = CommanderGameAccess.TryRaycastWorldPosition(mousePosition, out read.Point);
        if (moveService.SelectionIsNavalOnly() || !read.HasPoint)
        {
            read.HasPoint |= CommanderGameAccess.TryRaycastWaterPosition(mousePosition, out GlobalPosition water);
            read.Point = water;
        }

        return read;
    }

    /// <summary>What a short click does, at the spot where the button went down.</summary>
    private void GiveDefault()
    {
        if (soleOrder != null)
        {
            soleOrder();
            return;
        }

        if (selectionService.SelectedUnits.Count == 0)
        {
            return;
        }

        if (!spot.OnMap)
        {
            moveService.TryIssueMoveOrder(spot.Screen);
            return;
        }

        if (!spot.HasPoint)
        {
            return;
        }

        // Builders on a blueprint build it, even when a unit icon (often a builder parked there) is under the cursor.
        bool append = Appending();
        if (CommanderEconomyService.Instance?.TryAssignBuilders(selectionService.SelectedUnits, spot.Point, append) == true)
        {
            return;
        }

        if (spot.Friendly != null && CommanderSettings.GuardOrders && moveService.IssueGuardOrder(spot.Friendly))
        {
            return;
        }

        moveService.IssueOrderAt(spot.Point, spot.Hostile, append);
    }

    private void OpenMenu()
    {
        opened = true;
        lines.Clear();
        string heading = Collect();
        if (lines.Count == 0)
        {
            pressed = false;
            return;
        }

        openedForSelection = selectionService.SelectionRevision;
        menu.Open(spot.Screen, heading, lines);
    }

    /// <summary>Fills <see cref="lines"/> for what is under the cursor and returns the heading.</summary>
    private string Collect()
    {
        if (!moveService.HasCommandableSelection && !moveService.HasSelectedAircraft)
        {
            return string.Empty;
        }

        Unit? hostile = spot.Hostile;
        if (hostile != null && !hostile.disabled)
        {
            CollectAgainst(hostile);
            return CommanderGameAccess.GetUnitLabel(hostile).ToUpperInvariant();
        }

        Unit? friendly = spot.Friendly;
        if (friendly != null && !friendly.disabled && !selectionService.IsSelected(friendly))
        {
            CollectWith(friendly);
            return CommanderGameAccess.GetUnitLabel(friendly).ToUpperInvariant();
        }

        return spot.HasPoint ? CollectGround() : string.Empty;
    }

    private void CollectAgainst(Unit hostile)
    {
        GlobalPosition point = hostile.GlobalPosition();
        Add("Attack", () => moveService.IssueOrderAt(point, hostile, Appending()));
        Add("Close in, don't fire", () =>
        {
            moveService.SetSelectionStance(CommanderStance.HoldFire);
            moveService.IssueOrderAt(point, hostile, Appending());
        });
        if (hostile is Building && FindCapture(point) is Airbase airbase)
        {
            AddCapture(airbase);
        }

        AddShelling(point);
        CommanderAirCommandService? air = CommanderAirCommandService.Instance;
        if (air?.FindStrikeAircraft(hostile, selectionService.SelectedUnits, out float distance) is Aircraft plane)
        {
            Add(
                "Call an air strike",
                () => air.OrderStrike(plane, hostile),
                $"{CommanderGameAccess.GetUnitLabel(plane)}, {Km(distance)}");
        }
    }

    private void CollectWith(Unit friendly)
    {
        if (moveService.HasCommandableSelection && CommanderSupplyStoreService.IsSupplyStore(friendly))
        {
            Add("Refill here", () => moveService.IssueResupplyOrder(friendly, Appending()));
        }

        if (CommanderSettings.GuardOrders)
        {
            Add("Guard", () => moveService.IssueGuardOrder(friendly));
        }

        GlobalPosition point = friendly.GlobalPosition();
        Add("Move here", () => moveService.IssueOrderAt(point, null, Appending()));
    }

    private string CollectGround()
    {
        GlobalPosition point = spot.Point;
        string heading = "ORDERS HERE";
        if (CommanderEconomyService.Instance?.GetBlueprintLabel(point) is string blueprint && moveService.SelectionIsBuilders())
        {
            heading = blueprint.ToUpperInvariant();
            Add("Build this", () => CommanderEconomyService.Instance?.TryAssignBuilders(selectionService.SelectedUnits, point, Appending()));
        }
        else if (FindCapture(point) is Airbase airbase)
        {
            heading = CommanderCaptureService.GetAirbaseLabel(airbase).ToUpperInvariant();
            AddCapture(airbase);
        }

        Add("Move here", () => moveService.MoveSelectionTo(point, Appending()));
        Add("Move, don't fire", () =>
        {
            moveService.SetSelectionStance(CommanderStance.HoldFire);
            moveService.MoveSelectionTo(point, Appending());
        });
        Add("Patrol to here and back", () => moveService.PatrolSelectionTo(point));
        if (moveService.HasCommandableSelection)
        {
            Add(
                "Add a stop here",
                () => moveService.MoveSelectionTo(point, append: true, CommanderWaypointAction.Hold),
                $"waits {CommanderSettings.WaypointHoldSeconds:0} s");
            if (CommanderRadarService.Instance?.TryGetSelectionRadar(out bool radarOn) == true)
            {
                CommanderWaypointAction change = radarOn ? CommanderWaypointAction.RadarOff : CommanderWaypointAction.RadarOn;
                Add(radarOn ? "Move, then radar off" : "Move, then radar on", () => moveService.MoveSelectionTo(point, Appending(), change));
            }
        }

        AddShelling(point);
        return heading;
    }

    private Airbase? FindCapture(GlobalPosition point)
    {
        return moveService.SelectionIsNavalOnly() ? null : CommanderCaptureService.Instance?.FindTakeableBase(point, out _);
    }

    private void AddCapture(Airbase airbase)
    {
        GlobalPosition center = airbase.center.GlobalPosition();
        Add("Capture the base", () => moveService.IssueOrderAt(center, null, Appending()));
    }

    private void AddShelling(GlobalPosition point)
    {
        if (CommanderAreaFire.SelectionCanAreaFire(selectionService.SelectedUnits))
        {
            Add("Shell this area", () => CommanderAreaFire.Place(selectionService.SelectedUnits, point));
        }
    }

    private void Add(string label, System.Action order, string note = "")
    {
        lines.Add(new CommanderOrderMenu.Line(label, order, note));
    }

    /// <summary>What was under the cursor when the button went down; the camera may move while the list is open.</summary>
    private struct Spot
    {
        internal Vector2 Screen;
        internal bool OnMap;
        internal bool HasPoint;
        internal GlobalPosition Point;
        internal Unit? Hostile;
        internal Unit? Friendly;
    }
}
