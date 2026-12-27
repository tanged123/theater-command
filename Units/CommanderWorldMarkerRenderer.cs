using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace GroundControlRts;

internal sealed class CommanderWorldMarkerRenderer
{
    internal static readonly Color RescueColor = new(1f, 0.85f, 0.2f, 0.92f);

    private const float CrowdedRadius = 26f;

    private static readonly Color LzColor = new(0.35f, 0.9f, 0.42f, 0.95f);
    private static readonly Color DefendColor = new(0.3f, 0.62f, 1f, 0.92f);
    private static readonly Color RepairColor = new(0.45f, 0.95f, 1f, 0.95f);
    private static readonly Color ResupplyColor = new(0.45f, 0.8f, 1f, 0.85f);

    /// <summary>Terrain-following ring per store, sampled once: a building does not move, and a
    /// sample is a raycast per point.</summary>
    private static readonly Dictionary<Unit, GlobalPosition[]> ResupplyRings = new();
    private static readonly GlobalPosition[] MobileRingPoints = new GlobalPosition[72];

    /// <summary>Where this frame's markers already stand, in the 3D view and on the map.</summary>
    private static readonly List<Vector2> ScenePoints = new();
    private static readonly List<Vector2> MapPoints = new();
    private static readonly CommanderBuildLines BuildLines = new();
    private static readonly CommanderBuildLines RepairLines = new(repairs: true);

    private readonly CommanderSelectionService selectionService;
    private readonly CommanderMoveService moveService;
    private readonly CommanderSpawnService spawnService;
    private readonly CommanderSupplyHeliService supplyHeliService;
    private readonly CommanderSamSiteAnalyzerService samSiteAnalyzerService;
    private readonly CommanderSamSiteService samSiteService;
    private readonly List<GlobalPosition> deliveryTargets = new();
    private readonly List<GlobalPosition> supplyRoute = new();
    private readonly List<GlobalPosition> routePoints = new();
    private readonly List<Unit> routeTargets = new();
    private readonly List<CommanderSamSiteAnalyzerService.SiteLayoutMarker> samSiteLayout = new();
    private readonly List<CommanderSamSiteAnalyzerService.SiteCandidate> samSiteProposals = new();
    private readonly List<GlobalPosition> slingZones = new();

    internal CommanderWorldMarkerRenderer(
        CommanderSelectionService selectionService,
        CommanderMoveService moveService,
        CommanderSpawnService spawnService,
        CommanderSupplyHeliService supplyHeliService,
        CommanderSamSiteAnalyzerService samSiteAnalyzerService,
        CommanderSamSiteService samSiteService)
    {
        this.selectionService = selectionService;
        this.moveService = moveService;
        this.spawnService = spawnService;
        this.supplyHeliService = supplyHeliService;
        this.samSiteAnalyzerService = samSiteAnalyzerService;
        this.samSiteService = samSiteService;
    }

    /// <summary>
    /// True only while a map is actually covering the 3D view. The mod's own tactical map sets
    /// <c>DynamicMap.mapMaximized</c> as well, but it is a small window with the scene still
    /// visible behind it — testing that flag alone is what silently switched every route line and
    /// capture bracket off in the 3D view for anyone who leaves the RTS map open.
    /// </summary>
    private static bool IsSceneHiddenByMap =>
        DynamicMap.mapMaximized && CommanderTacticalMapService.Instance?.IsOpen != true;

    /// <summary>Where a place is on screen. False when it is off screen or behind the map or another panel, where a mark read as one on it.</summary>
    internal static bool TryGetScenePoint(Camera camera, GlobalPosition position, out Vector2 point)
    {
        point = default;
        Vector3 screen = camera.WorldToScreenPoint(position.ToLocalPosition());
        if (screen.z <= 0f || screen.x < 0f || screen.x > Screen.width || screen.y < 0f || screen.y > Screen.height)
        {
            return false;
        }

        point = CommanderUiScale.ScreenToGui(screen);
        return !CommanderScreenCover.Hides(point);
    }

    internal void Draw(bool supplyWindowVisible)
    {
        if (Event.current.type != EventType.Repaint)
        {
            return;
        }

        Camera? camera = SceneSingleton<CameraStateManager>.i?.mainCamera;
        if (camera == null)
        {
            return;
        }

        CommanderScreenCover.Refresh();
        ScenePoints.Clear();
        MapPoints.Clear();
        CommanderOrderPing.Draw(camera);
        CommanderAlertPing.Draw(camera, IsSceneHiddenByMap);
        CommanderGroupControl.Draw(camera);
        CommanderEconomyService.Instance?.DrawPlacementRing(camera);
        CommanderCockpitMarkerUi.DrawCommanderView(camera, IsSceneHiddenByMap);
        CommanderBaseMarkers.Draw(camera, IsSceneHiddenByMap);
        DrawRepairCountdowns(camera);
        DrawBuildCountdowns(camera);
        CommanderRadarExposure.Draw();

        // An enemy can be selected to inspect it, but its orders (the AI commander's capture runs)
        // are not ours to see.
        FactionHQ? selectionHq = CommanderGameAccess.GetLocalHq();
        for (int i = 0; i < selectionService.SelectedUnits.Count; i++)
        {
            Unit unit = selectionService.SelectedUnits[i];
            if (!CommanderGameAccess.IsFriendlyUnit(unit, selectionHq))
            {
                continue;
            }

            if (IsResupplyStore(unit))
            {
                DrawResupplyRing(camera, unit);
                continue;
            }

            if (unit is Aircraft helo && CommanderSlingLiftService.Instance?.TryGetRescueTarget(helo, out Unit pilot) == true)
            {
                DrawTargetLine(camera, unit, pilot, "RESCUE", RescueColor);
                continue;
            }

            if (moveService.TryGetDefendTarget(unit, out Unit defended))
            {
                DrawTargetLine(camera, unit, defended, "DEFEND", DefendColor);
                continue;
            }

            if (DrawOrderRoute(camera, unit))
            {
                continue;
            }

            if (moveService.TryGetPlayerDestination(unit, out GlobalPosition destination))
            {
                DrawMarker(camera, destination, "MOVE", new Color(0.2f, 0.85f, 0.82f, 0.9f));
            }
        }

        if (spawnService.SelectedDepot != null && CommanderGameAccess.GetDepotOwner(spawnService.SelectedDepot) is Unit source)
        {
            DrawMarker(camera, source.GlobalPosition(), CommanderGameAccess.GetUnitLabel(source).ToUpperInvariant(), new Color(0.95f, 0.78f, 0.22f, 0.9f));
        }

        if (spawnService.SelectedDepot != null && spawnService.TryGetSelectedRallyPoint(out GlobalPosition rallyPoint))
        {
            DrawMarker(camera, rallyPoint, "RALLY", new Color(0.95f, 0.78f, 0.22f, 0.9f));
        }

        if (CommanderNavalPurchaseService.Instance?.TryGetSelectedRallyPoint(out GlobalPosition navalRally) == true)
        {
            DrawMarker(camera, navalRally, "NAVAL RALLY", new Color(0.95f, 0.78f, 0.22f, 0.9f));
        }

        if (supplyHeliService.AwaitingTargetSelection && !supplyHeliService.DrawLandingPick(camera))
        {
            DrawCursorMarker("LZ", new Color(0.35f, 0.9f, 0.42f, 0.95f));
        }

        // Sling lifts get the same green LZ an air transport shows, for every lift, in the 3D view
        // and on the map.
        CommanderSlingLiftService? sling = CommanderSlingLiftService.Instance;
        if (sling != null)
        {
            if (sling.AwaitingLzClick)
            {
                DrawCursorMarker("LZ", LzColor);
            }

            sling.CopyLandingZones(slingZones);
            for (int i = 0; i < slingZones.Count; i++)
            {
                DrawLandingZone(camera, slingZones[i]);
            }
        }

        samSiteAnalyzerService.CopyProposalSites(samSiteProposals);
        for (int i = 0; i < samSiteProposals.Count; i++)
        {
            DrawLargeMarker(
                camera,
                samSiteProposals[i].Position,
                $"SAM SITE {i + 1}",
                new Color(0.1f, 0.82f, 1f, 0.95f));
        }

        samSiteAnalyzerService.CopyVisibleActiveLayout(samSiteLayout);
        for (int i = 0; i < samSiteLayout.Count; i++)
        {
            CommanderSamSiteAnalyzerService.SiteLayoutMarker marker = samSiteLayout[i];
            if (marker.Role == CommanderSamSiteAnalyzerService.SiteUnitRole.ControlTower)
            {
                continue;
            }

            DrawMarker(camera, marker.Position, GetSamLabel(marker.Role), GetSamColor(marker.Role));
        }

        samSiteService.CopyVisibleSupplyRoute(supplyRoute);
        for (int i = 0; i < supplyRoute.Count; i++)
        {
            string label = i == 0
                ? "AIRBASE"
                : i == supplyRoute.Count - 1 ? "SAM SITE" : $"ROUTE {i}";
            DrawMarker(camera, supplyRoute[i], label, new Color(0.2f, 0.78f, 1f, 0.92f));
        }

        if (!supplyWindowVisible)
        {
            return;
        }

        supplyHeliService.CopyActiveDeliveryTargets(deliveryTargets);
        for (int i = 0; i < deliveryTargets.Count; i++)
        {
            DrawMarker(camera, deliveryTargets[i], "LZ", new Color(0.35f, 0.9f, 0.42f, 0.9f));
        }
    }

    /// <summary>
    /// How long is left on every building a crew is repairing, floated above the building itself.
    /// A wreck being rebuilt looks exactly like a wreck nobody has touched, so the scaffolding was
    /// the only sign the work was happening at all, and none of how far along it was. Lines that would
    /// cover each other are one line, as over building sites.
    /// </summary>
    private static void DrawRepairCountdowns(Camera camera)
    {
        CommanderRepairService? repair = CommanderRepairService.Instance;
        if (repair == null || IsSceneHiddenByMap)
        {
            return;
        }

        RepairLines.Clear();
        IReadOnlyList<Unit> damaged = repair.DamagedBuildings;
        for (int i = 0; i < damaged.Count; i++)
        {
            Unit building = damaged[i];
            if (building == null || !repair.TryGetRepairCountdown(building, out float seconds))
            {
                continue;
            }

            GlobalPosition above = building.GlobalPosition() + (Vector3.up * (building.definition.height + 10f));
            if (TryGetScenePoint(camera, above, out Vector2 point))
            {
                RepairLines.Add(point, seconds, hasBuilder: true);
            }
        }

        for (int i = 0; i < RepairLines.Count; i++)
        {
            CommanderUiTheme.DrawWorldMarker(RepairLines.PointOf(i), RepairLines.TextOf(i), RepairColor, 30f);
        }
    }

    /// <summary>
    /// How long is left on each of the local side's blueprints at the builders it has on site now,
    /// floated above it like a repair. One with no builder on site says whether one is on its way.
    /// Sites whose lines would cover each other share one line that counts them.
    /// </summary>
    private static void DrawBuildCountdowns(Camera camera)
    {
        IReadOnlyList<CommanderEconomyService.ConstructionSite>? sites = CommanderEconomyService.Blueprints;
        FactionHQ? hq = CommanderGameAccess.GetLocalHq();
        if (sites == null || hq == null || IsSceneHiddenByMap)
        {
            return;
        }

        BuildLines.Clear();
        for (int i = 0; i < sites.Count; i++)
        {
            CommanderEconomyService.ConstructionSite site = sites[i];
            GlobalPosition above = site.Site + (Vector3.up * (site.Definition.height + 10f));
            if (ReferenceEquals(site.Hq, hq) && TryGetScenePoint(camera, above, out Vector2 point))
            {
                float rate = CommanderEconomyService.GetBuildRate(site);
                BuildLines.Add(point, rate > 0f ? (1f - site.Progress) / rate : null, site.Builders.Count > 0);
            }
        }

        for (int i = 0; i < BuildLines.Count; i++)
        {
            CommanderUiTheme.DrawWorldMarker(BuildLines.PointOf(i), BuildLines.TextOf(i), RepairColor, 30f);
        }
    }

    private static bool IsSelected(IReadOnlyList<Unit> selected, Unit unit)
    {
        for (int i = 0; i < selected.Count; i++)
        {
            if (ReferenceEquals(selected[i], unit))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>A munitions bunker, an ammo dump or a munitions truck: the stores a unit parked beside rearms from.</summary>
    private static bool IsResupplyStore(Unit unit)
    {
        if (CommanderSupplyStoreService.GetRearmer(unit) == null)
        {
            return false;
        }

        return CommanderSupplyStoreService.IsMobileStore(unit)
            || CommanderSupplyStoreService.IsDump(unit)
            || (unit.definition is BuildingDefinition building && building.buildingType == BuildingType.AMMO);
    }

    /// <summary>
    /// Where a unit rearms from this store on its own: the larger of the base game's own rearm range
    /// and the reach a unit parked at the end of a move order rearms within, the same measure
    /// <c>CommanderMoveService.TryRearmOnArrival</c> uses. 3D view and tactical map.
    /// </summary>
    private static void DrawResupplyRing(Camera camera, Unit store)
    {
        // A truck moves, so its ring is rebuilt every frame; a building's never changes and is cached.
        bool mobile = store is not Building;
        if (mobile || !ResupplyRings.TryGetValue(store, out GlobalPosition[] points))
        {
            Rearmer? rearmer = CommanderSupplyStoreService.GetRearmer(store);
            float reach = Mathf.Max(rearmer != null ? rearmer.Range : 0f, CommanderMoveService.GroundRearmReachMeters);
            GlobalPosition centre = rearmer != null ? rearmer.GetPosition() : store.GlobalPosition();
            points = mobile ? MobileRingPoints : new GlobalPosition[72];
            for (int i = 0; i < points.Length; i++)
            {
                float angle = i * Mathf.PI * 2f / points.Length;
                GlobalPosition ground = new(
                    centre.x + (Mathf.Cos(angle) * reach),
                    centre.y,
                    centre.z + (Mathf.Sin(angle) * reach));

                // The top surface, not bare terrain: a runway or pad stands over the terrain collider
                // and a terrain-only ring dipped under it. Global y 0 is sea level; over water it is the seabed.
                points[i] = new GlobalPosition(ground.x, Mathf.Max(CommanderBuildPreview.GetSurfaceY(ground, overUnits: true), 0f) + 3f, ground.z);
            }

            if (!mobile)
            {
                ResupplyRings[store] = points;
            }
        }

        CommanderTacticalMapService? map = CommanderTacticalMapService.Instance;
        bool sceneVisible = !IsSceneHiddenByMap;
        for (int i = 0; i < points.Length; i++)
        {
            GlobalPosition a = points[i];
            GlobalPosition b = points[(i + 1) % points.Length];
            if (sceneVisible)
            {
                Vector3 screenA = camera.WorldToScreenPoint(a.ToLocalPosition());
                Vector3 screenB = camera.WorldToScreenPoint(b.ToLocalPosition());
                if (screenA.z > 0f && screenB.z > 0f)
                {
                    CommanderScreenCover.DrawLine(CommanderUiScale.ScreenToGui(screenA), CommanderUiScale.ScreenToGui(screenB), ResupplyColor);
                }
            }

            if (map != null && map.TryWorldToMapScreen(a, out Vector2 mapA) && map.TryWorldToMapScreen(b, out Vector2 mapB))
            {
                CommanderUiTheme.DrawLine(CommanderUiScale.ScreenToGui(mapA), CommanderUiScale.ScreenToGui(mapB), ResupplyColor);
            }
        }
    }

    private static void DrawLandingZone(Camera camera, GlobalPosition position)
    {
        if (!IsSceneHiddenByMap)
        {
            DrawMarker(camera, position, "LZ", LzColor);
        }

        CommanderTacticalMapService? map = CommanderTacticalMapService.Instance;
        if (DynamicMap.mapMaximized && map != null && map.TryWorldToMapScreen(position, out Vector2 mapPoint))
        {
            CommanderUiTheme.DrawWorldMarker(CommanderUiScale.ScreenToGui(mapPoint), "LZ", LzColor, 18f);
        }
    }

    /// <summary>
    /// Projects one route leg into GUI space. A point behind the camera projects mirrored, so
    /// the leg is clipped against the camera plane instead of being dropped: dropping it is
    /// what made routes look like disconnected fragments whenever a waypoint went off screen.
    /// </summary>
    private static bool TryGetRouteSegment(
        Camera camera,
        GlobalPosition start,
        GlobalPosition end,
        out Vector2 from,
        out Vector2 to)
    {
        from = default;
        to = default;
        Vector3 a = start.ToLocalPosition();
        Vector3 b = end.ToLocalPosition();
        float aDepth = camera.transform.InverseTransformPoint(a).z;
        float bDepth = camera.transform.InverseTransformPoint(b).z;
        const float NearClip = 1f;

        if (aDepth < NearClip && bDepth < NearClip)
        {
            return false;
        }

        if (aDepth < NearClip)
        {
            a = Vector3.Lerp(a, b, (NearClip - aDepth) / (bDepth - aDepth));
        }
        else if (bDepth < NearClip)
        {
            b = Vector3.Lerp(b, a, (NearClip - bDepth) / (aDepth - bDepth));
        }

        from = CommanderUiScale.ScreenToGui(camera.WorldToScreenPoint(a));
        to = CommanderUiScale.ScreenToGui(camera.WorldToScreenPoint(b));
        return true;
    }

    /// <summary>
    /// Travel point: an open bracket with its number above it. Points off screen are clamped
    /// to the screen edge so the route still tells you which way it goes.
    /// </summary>
    private static void DrawRoutePoint(Camera camera, GlobalPosition position, string label, Color color, float size, string? below = null)
    {
        Vector3 screen = camera.WorldToScreenPoint(position.ToLocalPosition());
        if (screen.z <= 0f)
        {
            return;
        }

        Vector2 guiPoint = CommanderUiScale.ScreenToGui(screen);

        // Clamped to the screen so a route that runs off the edge still shows which way it goes.
        guiPoint.x = Mathf.Clamp(guiPoint.x, 16f, Mathf.Max(16f, CommanderUiScale.Width - 16f));
        guiPoint.y = Mathf.Clamp(guiPoint.y, 16f, Mathf.Max(16f, CommanderUiScale.Height - 12f));
        if (!CommanderScreenCover.Hides(guiPoint) && !IsCrowded(ScenePoints, guiPoint))
        {
            CommanderUiTheme.DrawWorldMarker(guiPoint, label, color, size, below);
        }
    }

    private static string FormatDistance(float metres)
    {
        return metres < 1000f
            ? $"{metres:0} m"
            : $"{metres / 1000f:0.0} km";
    }

    private static string GetSamLabel(CommanderSamSiteAnalyzerService.SiteUnitRole role)
    {
        return role switch
        {
            CommanderSamSiteAnalyzerService.SiteUnitRole.Radar => "RADAR",
            CommanderSamSiteAnalyzerService.SiteUnitRole.Platform => "PLATFORM",
            CommanderSamSiteAnalyzerService.SiteUnitRole.ControlTower => "SITE CORE",
            CommanderSamSiteAnalyzerService.SiteUnitRole.Gun23mm => "23MM",
            CommanderSamSiteAnalyzerService.SiteUnitRole.Irm => "IRM",
            CommanderSamSiteAnalyzerService.SiteUnitRole.StratoLauncher => "STRATOLANCE",
            CommanderSamSiteAnalyzerService.SiteUnitRole.Ammo => "AMMO",
            CommanderSamSiteAnalyzerService.SiteUnitRole.FireControl => "FIRE CTRL",
            _ => "SITE",
        };
    }

    private static Color GetSamColor(CommanderSamSiteAnalyzerService.SiteUnitRole role)
    {
        return role switch
        {
            CommanderSamSiteAnalyzerService.SiteUnitRole.Radar => new Color(1f, 0.78f, 0.12f, 0.95f),
            CommanderSamSiteAnalyzerService.SiteUnitRole.Platform => new Color(0.72f, 0.7f, 1f, 0.95f),
            CommanderSamSiteAnalyzerService.SiteUnitRole.ControlTower => new Color(0.6f, 0.78f, 1f, 0.95f),
            CommanderSamSiteAnalyzerService.SiteUnitRole.Gun23mm => new Color(1f, 0.46f, 0.12f, 0.95f),
            CommanderSamSiteAnalyzerService.SiteUnitRole.Irm => new Color(1f, 0.2f, 0.08f, 0.95f),
            CommanderSamSiteAnalyzerService.SiteUnitRole.StratoLauncher => new Color(0.95f, 0.12f, 0.12f, 0.95f),
            CommanderSamSiteAnalyzerService.SiteUnitRole.Ammo => new Color(0.35f, 1f, 0.35f, 0.95f),
            CommanderSamSiteAnalyzerService.SiteUnitRole.FireControl => new Color(0.1f, 0.9f, 1f, 0.95f),
            _ => Color.white,
        };
    }

    /// <summary>Bracket parked below the cursor, so the cursor and what it is over stay clear.</summary>
    private static void DrawCursorMarker(string label, Color color)
    {
        Vector2 guiPoint = CommanderUiScale.ScreenToGui(Input.mousePosition);
        CommanderUiTheme.DrawWorldMarker(new Vector2(guiPoint.x, guiPoint.y + 30f), label, color, 22f);
    }

    private static void DrawMarker(Camera camera, GlobalPosition position, string label, Color color)
    {
        DrawWorldPoint(camera, position, label, color, 26f);
    }

    private static void DrawLargeMarker(Camera camera, GlobalPosition position, string label, Color color)
    {
        DrawWorldPoint(camera, position, label, color, 44f);
    }

    private static void DrawWorldPoint(Camera camera, GlobalPosition position, string label, Color color, float size)
    {
        if (TryGetScenePoint(camera, position, out Vector2 point) && !IsCrowded(ScenePoints, point))
        {
            CommanderUiTheme.DrawWorldMarker(point, label, color, size);
        }
    }

    /// <summary>
    /// True when a marker already stands there this frame. A dozen units sent to one place drew a dozen
    /// brackets and labels over each other.
    /// </summary>
    private static bool IsCrowded(List<Vector2> drawn, Vector2 point)
    {
        for (int i = 0; i < drawn.Count; i++)
        {
            if ((drawn[i] - point).sqrMagnitude < CrowdedRadius * CrowdedRadius)
            {
                return true;
            }
        }

        drawn.Add(point);
        return false;
    }

    /// <summary>
    /// Draws the remaining travel points of a RTS order in the 3D view, plus the attack marker
    /// when the route ends on a target. Under the <em>fullscreen</em> map the route lines come from
    /// <see cref="CommanderMapRouteRenderer"/> instead — camera-projected lines drawn over a map
    /// that fills the screen sweep across it as the camera turns, which is what made routes look
    /// wrong there — so only the numbered point labels are drawn on the map itself.
    /// </summary>
    private bool DrawOrderRoute(Camera camera, Unit unit)
    {
        IReadOnlyList<GlobalPosition> waypoints;
        int index;
        Unit? attackTarget;
        if (unit is Aircraft aircraft)
        {
            if (CommanderAirCommandService.Instance?.TryGetAircraftRoute(
                    aircraft, out waypoints, out index, out attackTarget) != true)
            {
                return false;
            }
        }
        else if (!moveService.TryGetOrder(unit, out waypoints, out index, out attackTarget))
        {
            return false;
        }

        routePoints.Clear();

        // The leg the unit is flying or driving right now starts at the unit, so the whole
        // plan reads as one unbroken line from the unit through every remaining point.
        routePoints.Add(unit.GlobalPosition());
        for (int i = Mathf.Max(0, index); i < waypoints.Count; i++)
        {
            routePoints.Add(waypoints[i]);
        }

        // Where the faction last saw each target, not where it really is: a contact that drops off
        // radar keeps its bracket on the last sighting until something sees it again. Every target
        // queued behind the first is bracketed too, so a multi-target order is visible as one.
        int firstAttackPoint = int.MaxValue;
        if (attackTarget != null && unit.NetworkHQ is FactionHQ hq)
        {
            moveService.CollectAttackTargets(unit, routeTargets);
            for (int i = 0; i < routeTargets.Count; i++)
            {
                if (hq.TryGetKnownPosition(routeTargets[i], out GlobalPosition attackPosition))
                {
                    firstAttackPoint = Mathf.Min(firstAttackPoint, routePoints.Count);
                    routePoints.Add(attackPosition);
                }
            }
        }

        bool attacking = firstAttackPoint < routePoints.Count;

        if (routePoints.Count < 2)
        {
            return false;
        }

        Color routeColor = attacking
            ? new Color(1f, 0.42f, 0.24f, 0.9f)
            : new Color(0.30f, 0.92f, 0.80f, 0.9f);
        bool mapOpen = DynamicMap.mapMaximized;
        bool sceneHidden = IsSceneHiddenByMap;
        if (!sceneHidden)
        {
            DrawRouteLines(camera, routeColor);
        }

        // Passed points still count, so the labels match the numbering the player placed.
        CommanderTacticalMapService? map = CommanderTacticalMapService.Instance;
        for (int i = 1; i < routePoints.Count; i++)
        {
            bool attackPoint = i >= firstAttackPoint;

            // Several targets are numbered in the order they are worked; a single one is not, or
            // every ordinary attack order would read "ATTACK 1".
            string label = attackPoint
                ? (routePoints.Count - firstAttackPoint > 1
                    ? $"ATTACK {i - firstAttackPoint + 1}"
                    : "ATTACK")
                : (index + i).ToString(CultureInfo.CurrentCulture);

            // The attack bracket is sized to frame the target it is aimed at; travel points
            // stay small so a long route does not clutter the view.
            float size = attackPoint ? 48f : 14f;

            // Straight-line range from the unit now, not the distance along the route.
            string distance = FormatDistance(FastMath.Distance(routePoints[0], routePoints[i]));
            if (!sceneHidden)
            {
                DrawRoutePoint(camera, routePoints[i], label, routeColor, size, distance);
            }

            if (mapOpen
                && map != null
                && map.TryWorldToMapScreen(routePoints[i], out Vector2 mapPoint)
                && !IsCrowded(MapPoints, CommanderUiScale.ScreenToGui(mapPoint)))
            {
                CommanderUiTheme.DrawWorldMarker(
                    CommanderUiScale.ScreenToGui(mapPoint), label, routeColor, attackPoint ? 20f : 14f, distance);
            }
        }

        return true;
    }

    /// <summary>A guard or escort order (blue DEFEND) or a pilot pickup (yellow RESCUE): a line from
    /// the unit to the one it is going for, bracketed the way an attack target is.</summary>
    private void DrawTargetLine(Camera camera, Unit unit, Unit target, string label, Color color)
    {
        routePoints.Clear();
        routePoints.Add(unit.GlobalPosition());
        routePoints.Add(target.GlobalPosition());
        if (!IsSceneHiddenByMap)
        {
            DrawRouteLines(camera, color);
            DrawRoutePoint(camera, routePoints[1], label, color, 48f);
        }

        CommanderTacticalMapService? map = CommanderTacticalMapService.Instance;
        if (DynamicMap.mapMaximized && map != null && map.TryWorldToMapScreen(routePoints[1], out Vector2 mapPoint))
        {
            CommanderUiTheme.DrawWorldMarker(CommanderUiScale.ScreenToGui(mapPoint), label, color, 20f);
        }
    }

    private void DrawRouteLines(Camera camera, Color color)
    {
        for (int i = 1; i < routePoints.Count; i++)
        {
            if (TryGetRouteSegment(camera, routePoints[i - 1], routePoints[i], out Vector2 from, out Vector2 to))
            {
                CommanderScreenCover.DrawLine(from, to, color, 2f);
            }
        }
    }
}
