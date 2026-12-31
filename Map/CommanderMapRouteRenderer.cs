using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace GroundControlRts;

/// <summary>
/// Draws the route of every selected unit onto the tactical map as real map objects, cloned from
/// the game's own waypoint line and parented to its icon layer, so the map's transform pans, zooms
/// and clips them exactly like unit icons. With ROUTES on it shows every unit of the side that is on the
/// move, whoever sent it; units going from about the same place to the same goal share one line, which is
/// wider the more of them there are, or a whole army's lines would cover the map. A gold line leads from the
/// vehicle depot or naval dock picked in Buy to its rally point.
/// </summary>
internal sealed class CommanderMapRouteRenderer : ICommanderTickActive, ICommanderDeactivate, ICommanderResetSession
{
    /// <summary>On-screen line width, held constant as the map zooms.</summary>
    private const float LineWidthPixels = 3f;
    private const float WidestLinePixels = 9f;

    /// <summary>How often the orders are read again; the lines move with the map in between.</summary>
    private const float ReadIntervalSeconds = 0.25f;

    /// <summary>Units this close together, going to goals this close together, share a line.</summary>
    private const float SharedStartMeters = 4000f;
    private const float SharedGoalMeters = 1500f;

    /// <summary>A shorter way to go is parking, not travelling.</summary>
    private const float ArrivedMeters = 150f;

    private static readonly HarmonyLib.AccessTools.FieldRef<ShipAI, GlobalPosition> ShipDestination =
        HarmonyLib.AccessTools.FieldRefAccess<ShipAI, GlobalPosition>("destination");

    private static readonly Color MoveColor = new(0.30f, 0.92f, 0.80f, 0.9f);
    private static readonly Color AttackColor = new(1f, 0.42f, 0.24f, 0.9f);
    private static readonly Color DefendColor = new(0.3f, 0.62f, 1f, 0.92f);
    private static readonly Color RallyColor = new(0.95f, 0.78f, 0.22f, 0.9f);

    private readonly CommanderSelectionService selectionService;
    private readonly CommanderMoveService moveService;
    private readonly List<Segment> segments = new();
    private readonly List<GlobalPosition> routePoints = new();
    private readonly List<Unit> routeTargets = new();
    private readonly List<Route> routes = new();
    private readonly Dictionary<Unit, ShipAI?> shipPilots = new();
    private float nextReadAt;
    private int readSelection = -1;
    private bool readAll;
    private DynamicMap? boundMap;
    private float drawnScale;

    /// <summary>The lines on the map are those of the last reading.</summary>
    private bool drawn;
    private int used;

    internal CommanderMapRouteRenderer(CommanderSelectionService selectionService, CommanderMoveService moveService)
    {
        this.selectionService = selectionService;
        this.moveService = moveService;
    }

    /// <summary>ROUTES is on and no unit of the side is going anywhere.</summary>
    internal static bool NothingMoves { get; private set; }

    public void TickActive()
    {
        DynamicMap? map = SceneSingleton<DynamicMap>.i;
        if (map == null || !DynamicMap.mapMaximized || map.iconLayer == null || map.mapWaypointVector == null)
        {
            HideFrom(0);
            drawn = false;
            return;
        }

        // The icon layer is rebuilt with the map, so segments cloned under the old one are gone.
        if (!ReferenceEquals(boundMap, map))
        {
            Clear();
            boundMap = map;
        }

        bool all = CommanderSettings.MapAllRoutes;
        if (all != readAll || readSelection != selectionService.SelectionRevision)
        {
            nextReadAt = 0f;
        }

        bool read = CommanderScheduler.IsDueRealtime(ref nextReadAt, CommanderScheduler.LookInterval(ReadIntervalSeconds));
        if (read)
        {
            readAll = all;
            readSelection = selectionService.SelectionRevision;
            ReadRoutes(all);
            ReadRallyLines();
        }

        // The lines are part of the map and move with it. Only their width has to follow the zoom.
        float scale = map.iconLayer.transform.lossyScale.x;
        if (!read && drawn && Mathf.Approximately(scale, drawnScale))
        {
            return;
        }

        drawn = true;
        drawnScale = scale;
        used = 0;
        for (int i = 0; i < routes.Count; i++)
        {
            DrawRoute(map, routes[i]);
        }

        HideFrom(used);
    }

    public void Deactivate()
    {
        HideFrom(0);
        drawn = false;
        NothingMoves = false;
    }

    public void ResetSession()
    {
        Clear();
        routes.Clear();
        shipPilots.Clear();
        NothingMoves = false;
    }

    /// <summary>Line width for a group: it grows with the count, but slowly, and never past a road's worth.</summary>
    internal static float WidthFor(int units)
    {
        return Mathf.Min(WidestLinePixels, LineWidthPixels + (1.5f * Mathf.Log(Mathf.Max(1, units), 2f)));
    }

    private void ReadRoutes(bool all)
    {
        routes.Clear();

        // An enemy can be selected to inspect it, but its orders are not ours to see.
        FactionHQ? localHq = CommanderGameAccess.GetLocalHq();
        if (all && localHq?.factionUnits != null)
        {
            foreach (PersistentID unitId in localHq.factionUnits)
            {
                if (unitId.TryGetUnit(out Unit unit) && !unit.disabled && unit is not Missile)
                {
                    ReadRoute(unit, share: true);
                }
            }

            NothingMoves = routes.Count == 0;
            return;
        }

        NothingMoves = false;
        for (int i = 0; i < selectionService.SelectedUnits.Count; i++)
        {
            Unit unit = selectionService.SelectedUnits[i];
            if (CommanderGameAccess.IsFriendlyUnit(unit, localHq))
            {
                ReadRoute(unit, share: false);
            }
        }
    }

    /// <summary>Shows where the next units come out, and where they gather.</summary>
    private void ReadRallyLines()
    {
        CommanderSpawnService? depots = CommanderSpawnService.Instance;
        if (depots?.SelectedDepot != null
            && CommanderGameAccess.GetDepotOwner(depots.SelectedDepot) is Unit depot
            && depots.TryGetSelectedRallyPoint(out GlobalPosition rally))
        {
            AddRallyLine(depot, rally);
        }

        CommanderNavalPurchaseService? docks = CommanderNavalPurchaseService.Instance;
        if (docks?.SelectedDock is Unit dock && docks.TryGetSelectedRallyPoint(out GlobalPosition navalRally))
        {
            AddRallyLine(dock, navalRally);
        }
    }

    private void AddRallyLine(Unit source, GlobalPosition rally)
    {
        if (!FastMath.InRange(source.GlobalPosition(), rally, ArrivedMeters))
        {
            AddLeg(source, rally, RallyColor, share: false);
        }
    }

    private void DrawRoute(DynamicMap map, Route route)
    {
        float width = WidthFor(route.Units);
        for (int i = 1; i < route.Points.Count; i++)
        {
            PlaceSegment(map, route.Points[i - 1], route.Points[i], route.Color, width);
        }
    }

    /// <summary>Adds a route, or counts the unit in with one that leads the same way.</summary>
    private void Add(Color color, bool share)
    {
        if (routePoints.Count < 2)
        {
            return;
        }

        if (share)
        {
            GlobalPosition from = routePoints[0];
            GlobalPosition to = routePoints[routePoints.Count - 1];
            for (int i = 0; i < routes.Count; i++)
            {
                Route route = routes[i];
                if (route.Color == color
                    && FastMath.InRange(route.Points[0], from, SharedStartMeters)
                    && FastMath.InRange(route.Points[route.Points.Count - 1], to, SharedGoalMeters))
                {
                    route.Units++;
                    return;
                }
            }
        }

        routes.Add(new Route(color, routePoints.ToArray()));
    }

    /// <summary>One straight leg from the unit to where it is going.</summary>
    private void AddLeg(Unit unit, GlobalPosition to, Color color, bool share)
    {
        routePoints.Clear();
        routePoints.Add(unit.GlobalPosition());
        routePoints.Add(to);
        Add(color, share);
    }

    /// <summary>
    /// Where a unit goes that has no order from the RTS view: the base an AI commander sent it to take, or
    /// the goal the game itself gave it.
    /// </summary>
    private bool TryGetOwnGoal(Unit unit, out GlobalPosition goal)
    {
        goal = default;
        if (CommanderCaptureService.Instance?.TryGetDriveTarget(unit, out Airbase airbase) == true)
        {
            goal = airbase.center.position.ToGlobalPosition();
        }
        else if (unit is GroundVehicle vehicle)
        {
            goal = vehicle.GetDestination();
        }
        else if (unit is Ship)
        {
            if (!shipPilots.TryGetValue(unit, out ShipAI? pilot))
            {
                pilot = unit.GetComponent<ShipAI>();
                shipPilots.Add(unit, pilot);
            }

            if (pilot == null)
            {
                return false;
            }

            goal = ShipDestination(pilot);
        }
        else
        {
            return false;
        }

        // A unit that was never sent anywhere has the map's origin as its goal.
        return goal.AsVector3() != Vector3.zero && !FastMath.InRange(unit.GlobalPosition(), goal, ArrivedMeters);
    }

    private void ReadRoute(Unit unit, bool share)
    {
        if (unit is Aircraft helo && CommanderSlingLiftService.Instance?.TryGetRescueTarget(helo, out Unit pilot) == true)
        {
            AddLeg(unit, pilot.GlobalPosition(), CommanderWorldMarkerRenderer.RescueColor, share);
            return;
        }

        // A guard or escort order is one blue leg to the unit being defended.
        if (moveService.TryGetDefendTarget(unit, out Unit defended))
        {
            AddLeg(unit, defended.GlobalPosition(), DefendColor, share);
            return;
        }

        IReadOnlyList<GlobalPosition> waypoints;
        int index;
        Unit? attackTarget;
        if (unit is Aircraft aircraft)
        {
            if (CommanderAirCommandService.Instance?.TryGetAircraftRoute(
                    aircraft, out waypoints, out index, out attackTarget) != true)
            {
                return;
            }
        }
        else if (!moveService.TryGetOrder(unit, out waypoints, out index, out attackTarget))
        {
            if (TryGetOwnGoal(unit, out GlobalPosition goal))
            {
                AddLeg(unit, goal, MoveColor, share);
            }

            return;
        }

        // Same shape as the 3D view: the leg in progress starts at the unit, so the plan reads as
        // one unbroken line from the unit through every point it has left.
        routePoints.Clear();
        routePoints.Add(unit.GlobalPosition());
        for (int i = Mathf.Max(0, index); i < waypoints.Count; i++)
        {
            routePoints.Add(waypoints[i]);
        }

        // The last sighting, not the live position, same as the 3D view, and every target queued
        // behind the first as well: a multi-target order reads as one line through all of them.
        bool attacking = false;
        if (attackTarget != null && unit.NetworkHQ is FactionHQ hq)
        {
            moveService.CollectAttackTargets(unit, routeTargets);
            for (int i = 0; i < routeTargets.Count; i++)
            {
                if (hq.TryGetKnownPosition(routeTargets[i], out GlobalPosition attackPosition))
                {
                    routePoints.Add(attackPosition);
                    attacking = true;
                }
            }
        }

        Add(attacking ? AttackColor : MoveColor, share);
    }

    /// <summary>
    /// Positions one leg the way <c>MapWaypoint.PlaceMarker</c> does: the line object sits on the
    /// later point, rotated back towards the earlier one, with its length in icon-layer units.
    /// </summary>
    private void PlaceSegment(DynamicMap map, GlobalPosition from, GlobalPosition to, Color color, float pixels)
    {
        Segment? segment = Take(map);
        if (segment == null)
        {
            return;
        }

        Vector2 start = new Vector2(from.x, from.z) * map.mapDisplayFactor;
        Vector2 end = new Vector2(to.x, to.z) * map.mapDisplayFactor;
        Vector2 delta = end - start;
        float length = delta.magnitude;
        if (length < 0.001f)
        {
            segment.SetVisible(false);
            return;
        }

        float width = pixels / Mathf.Max(0.0001f, map.iconLayer.transform.lossyScale.x);
        Transform transform = segment.Root.transform;
        transform.localPosition = new Vector3(end.x, end.y, 0f);
        transform.localEulerAngles = new Vector3(0f, 0f, (-Mathf.Atan2(delta.x, delta.y) * Mathf.Rad2Deg) + 180f);
        transform.localScale = new Vector3(width, length, width);
        segment.SetColor(color);
        segment.SetVisible(true);
    }

    private Segment? Take(DynamicMap map)
    {
        while (used < segments.Count && segments[used].Root == null)
        {
            segments.RemoveAt(used);
        }

        if (used < segments.Count)
        {
            return segments[used++];
        }

        GameObject root = Object.Instantiate(map.mapWaypointVector, map.iconLayer.transform);
        root.name = "GroundControl Route Leg";
        Segment segment = new(root);
        segments.Add(segment);
        used++;
        return segment;
    }

    private void HideFrom(int first)
    {
        for (int i = first; i < segments.Count; i++)
        {
            segments[i].SetVisible(false);
        }
    }

    private void Clear()
    {
        for (int i = 0; i < segments.Count; i++)
        {
            segments[i].Destroy();
        }

        segments.Clear();
        drawn = false;
        boundMap = null;
        used = 0;
    }

    /// <summary>One line on the map and how many units follow it.</summary>
    private sealed class Route
    {
        internal Route(Color color, IReadOnlyList<GlobalPosition> points)
        {
            Color = color;
            Points = points;
        }

        internal Color Color { get; }

        internal IReadOnlyList<GlobalPosition> Points { get; }

        internal int Units { get; set; } = 1;
    }

    private sealed class Segment
    {
        private readonly Image[] images;
        private Color appliedColor;
        private bool visible = true;

        internal Segment(GameObject root)
        {
            // The game's template can be switched off, and a copy of it starts that way.
            Root = root;
            Root.SetActive(true);
            images = root.GetComponentsInChildren<Image>(true);
            for (int i = 0; i < images.Length; i++)
            {
                images[i].raycastTarget = false;
            }
        }

        internal GameObject Root { get; }

        internal void SetColor(Color color)
        {
            if (appliedColor == color)
            {
                return;
            }

            appliedColor = color;
            for (int i = 0; i < images.Length; i++)
            {
                if (images[i] != null)
                {
                    images[i].color = color;
                }
            }
        }

        internal void SetVisible(bool value)
        {
            if (visible == value || Root == null)
            {
                return;
            }

            visible = value;
            Root.SetActive(value);
        }

        internal void Destroy()
        {
            if (Root != null)
            {
                Object.Destroy(Root);
            }
        }
    }
}
