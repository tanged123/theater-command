using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace GroundControlRts;

internal sealed class CommanderCameraFollowService : ICommanderDeactivate, ICommanderTickActive, ICommanderResetSession
{
    private const float PovMouseLookScale = 2f;
    private const float PovNearClipPlane = 0.05f;
    private const int BookmarkCount = 4;
    private const float HoldSeconds = 0.45f;
    private const float SightCheckSeconds = 1f;

    /// <summary>How exactly a side must know where an enemy is for the camera to ride along with it.</summary>
    private const float SeenMeters = 100f;
    private static readonly FieldInfo? FreeCameraPanField = AccessTools.Field(typeof(CameraFreeState), "panView");
    private static readonly FieldInfo? FreeCameraTiltField = AccessTools.Field(typeof(CameraFreeState), "tiltView");

    private readonly CommanderSelectionService selectionService;
    private readonly List<PovCrewSeat> povCrewSeats = new();
    private readonly CommanderOrbitCamera orbit = new();
    private readonly CameraBookmark[] bookmarks = new CameraBookmark[BookmarkCount];
    private Unit? target;
    private Vector3 povLocalPosition;
    private Quaternion povLocalRotation;
    private Aircraft? povEffectsAircraft;
    private Vector3 povInertiaPosition;
    private Vector3 povInertiaVelocity;
    private Vector3 povPreviousVelocity;
    private float povAntiSlump;
    private float povPreviousGForce;
    private float povLowFrequencyShake;
    private float povHighFrequencyShake;
    private Aircraft? povCrewAircraft;
    private int povCrewTurretCount = -1;
    private Camera? povClipCamera;
    private float povPreviousNearClipPlane;
    private float spacePressedAt;
    private bool spaceHeld;
    private bool longSpaceTriggered;
    private int lastSelectionRevision = -1;
    private float nextSightCheckAt;
    private float lostAt = float.NegativeInfinity;

    /// <summary>Whether the game's look and zoom actions have shown that they have the mouse; until then it is read directly.</summary>
    private bool gameHasLook;
    private bool gameHasWheel;

    internal CommanderCameraFollowService(CommanderSelectionService selectionService)
    {
        this.selectionService = selectionService;
        Instance = this;
    }

    internal static CommanderCameraFollowService? Instance { get; private set; }

    internal static bool IsPovActive => Instance?.Enabled == true && Instance.PovMode;

    /// <summary>The camera circles a unit, as opposed to flying free or looking out of one.</summary>
    internal static bool IsOrbiting => Instance?.Enabled == true && !Instance.PovMode;

    /// <summary>
    /// The camera goes along with <see cref="Target"/>. Once it has begun that has nothing to do with the
    /// selection: orders and clicks on other units leave it alone.
    /// </summary>
    internal bool Enabled { get; private set; }

    internal Unit? Target => Enabled ? target : null;

    /// <summary>What the followed unit is called, kept when it is gone.</summary>
    internal string TargetName { get; private set; } = string.Empty;

    /// <summary>Why the camera had to let go of the last unit.</summary>
    internal string LostWords { get; private set; } = string.Empty;

    internal float SecondsSinceLost => Time.unscaledTime - lostAt;

    internal bool PovMode { get; private set; }

    internal bool CanFollow => selectionService.FocusedSelection is Unit unit && !unit.disabled;

    internal Aircraft? FollowedAircraft => Enabled ? target as Aircraft : null;

    internal int PovCrewIndex { get; private set; } = -1;

    internal IReadOnlyList<PovCrewSeat> PovCrewSeats
    {
        get
        {
            RefreshPovCrewSeats();
            return povCrewSeats;
        }
    }

    public void TickActive()
    {
        HandleSpaceShortcut();
        HandleCameraBookmarks();
        if (lastSelectionRevision != selectionService.SelectionRevision)
        {
            lastSelectionRevision = selectionService.SelectionRevision;
            HandleSelectionChanged();
        }

        if (!Enabled || !CheckTarget(out Unit followed))
        {
            return;
        }

        CameraStateManager? cameraManager = SceneSingleton<CameraStateManager>.i;
        if (PovMode && cameraManager != null)
        {
            cameraManager.transform.position = followed.transform.TransformPoint(povLocalPosition);
            cameraManager.transform.rotation = followed.transform.rotation * povLocalRotation;
            SyncFreeCameraAngles(cameraManager);
        }
    }

    public void Deactivate()
    {
        ExitPovMode();
        lostAt = float.NegativeInfinity;
        if (target != null)
        {
            target.SetDoppler(true);
        }

        Enabled = false;
        target = null;
    }

    /// <summary>Bookmarks are world positions, so they are meaningless in the next mission.</summary>
    public void ResetSession()
    {
        for (int i = 0; i < bookmarks.Length; i++)
        {
            bookmarks[i] = default;
        }
    }

    internal static void ApplyCommanderLatePose(CameraStateManager cameraManager)
    {
        CommanderCameraFollowService? service = Instance;
        Unit? followed = service?.Target;
        if (service == null || !service.PovMode || followed == null || followed.disabled)
        {
            return;
        }

        service.EnsurePovNearClip();

        // Keep FreeCam translation, but rebuild rotation from the complete unit pose.
        // CameraFreeState always produces a zero-roll Euler rotation, which otherwise
        // slowly removes aircraft bank from an attached POV.
        Vector3 movedPosition = cameraManager.transform.position;
        service.povLocalPosition = followed.transform.InverseTransformPoint(movedPosition);
        service.IntegratePovInertiaPosition();
        cameraManager.transform.position = movedPosition
            + (service.povInertiaPosition * PlayerSettings.cockpitCamInertia)
            + service.GetPovCameraShake();
        service.ApplyPovLookInput(cameraManager);
        cameraManager.transform.rotation = followed.transform.rotation * service.povLocalRotation;
        SyncFreeCameraAngles(cameraManager);
    }

    /// <summary>
    /// Places the camera for this frame around the unit it follows. Runs where the free camera would move, so
    /// after everything else of the frame. The unit stays in the middle while the player types or has the
    /// large map open; only the controls rest.
    /// </summary>
    internal static void PlaceOrbit(CameraStateManager cameraManager, bool controlsRest)
    {
        CommanderCameraFollowService? service = Instance;
        Unit? followed = service?.Target;
        if (service == null || service.PovMode || followed == null)
        {
            return;
        }

        service.orbit.Tick(cameraManager, followed, controlsRest ? default : service.ReadControls());
        SyncFreeCameraAngles(cameraManager);
    }

    /// <summary>Whether the camera circles this unit.</summary>
    internal bool IsCircling(Unit? unit)
    {
        return Enabled && !PovMode && unit != null && ReferenceEquals(target, unit);
    }

    /// <summary>Whether the camera looks out of this unit.</summary>
    internal bool IsAboard(Unit? unit)
    {
        return Enabled && PovMode && unit != null && ReferenceEquals(target, unit);
    }

    /// <summary>Follows the selection from where the camera is, or lets go of it.</summary>
    internal void Toggle()
    {
        Unit? selected = selectionService.FocusedSelection;
        if (IsCircling(selected))
        {
            Deactivate();
        }
        else if (selected != null)
        {
            // Out of a seat the camera is inside the unit, so it has to step back.
            Follow(selected, closeUp: PovMode || !IsComfortablyFramed(selected));
        }
    }

    internal void TogglePov()
    {
        Unit? selected = selectionService.FocusedSelection;
        if (selected == null || selected.disabled)
        {
            return;
        }

        bool leave = IsAboard(selected);
        Deactivate();
        if (leave)
        {
            return;
        }

        target = selected;
        TargetName = CommanderGameAccess.GetUnitLabel(selected);
        Enabled = true;
        PovMode = true;
        BindPovEffectsAircraft(selected as Aircraft);
        CapturePovOffset();
        TryMoveToFirstCrewPosition();
        EnsurePovNearClip();
    }

    internal bool TryMoveToCrewPosition(int crewIndex)
    {
        Aircraft? aircraft = FollowedAircraft;
        CameraStateManager? cameraManager = SceneSingleton<CameraStateManager>.i;
        IReadOnlyList<PovCrewSeat> seats = PovCrewSeats;
        if (!PovMode
            || aircraft == null
            || cameraManager == null
            || crewIndex < 0
            || crewIndex >= seats.Count
            || !seats[crewIndex].IsAvailable)
        {
            return false;
        }

        PovCrewSeat seat = seats[crewIndex];
        Transform crewTransform = seat.Anchor;
        Vector3 viewPosition;
        Quaternion viewRotation;

        Pilot? primaryPilot = aircraft.pilots != null && aircraft.pilots.Length > 0
            ? aircraft.pilots[0]
            : null;
        Transform? cockpitView = aircraft.cockpitViewPoint;
        if (seat.Pilot != null && primaryPilot != null && cockpitView != null)
        {
            Vector3 seatViewOffset = primaryPilot.transform.InverseTransformPoint(cockpitView.position);
            Quaternion seatViewRotation = Quaternion.Inverse(primaryPilot.transform.rotation) * cockpitView.rotation;
            viewPosition = crewTransform.TransformPoint(seatViewOffset);
            viewRotation = crewTransform.rotation * seatViewRotation;
        }
        else if (seat.Turret != null)
        {
            Transform aimTransform = seat.ViewDirection != null ? seat.ViewDirection : crewTransform;
            viewPosition = aimTransform.position
                - (aimTransform.forward * 0.55f)
                + (aircraft.transform.up * 0.35f);
            viewRotation = Quaternion.LookRotation(aimTransform.forward, aircraft.transform.up);
        }
        else
        {
            viewPosition = crewTransform.position + (aircraft.transform.forward * 0.05f);
            viewRotation = aircraft.transform.rotation;
        }

        cameraManager.transform.SetPositionAndRotation(viewPosition, viewRotation);
        cameraManager.cameraVelocity = Vector3.zero;
        povLocalPosition = aircraft.transform.InverseTransformPoint(viewPosition);
        povLocalRotation = Quaternion.Inverse(aircraft.transform.rotation) * viewRotation;
        PovCrewIndex = crewIndex;
        ResetPovMotionEffects();
        SyncFreeCameraAngles(cameraManager);
        return true;
    }

    /// <summary>
    /// Centers on the selection right now. A single unit is framed close up; a group (convoy,
    /// control group, box selection) is framed so that every selected unit fits on screen.
    /// </summary>
    internal void CenterOnSelection()
    {
        Unit? selected = selectionService.FocusedSelection;
        CameraStateManager? cameraManager = SceneSingleton<CameraStateManager>.i;
        if (selected == null || cameraManager == null)
        {
            return;
        }

        if (Enabled)
        {
            Follow(selected, closeUp: true);
            return;
        }

        if (!TryGetFramingPose(cameraManager.transform.forward, out Vector3 position, out Quaternion rotation))
        {
            return;
        }

        cameraManager.transform.SetPositionAndRotation(position, rotation);
        cameraManager.cameraVelocity = Vector3.zero;
        SyncFreeCameraAngles(cameraManager);
    }

    /// <summary>
    /// Go to whatever was just picked and keep following it: what a second click on a list row that selects
    /// a unit does, so it always shows you the unit without a trip to another button.
    /// </summary>
    internal void FocusSelection()
    {
        if (selectionService.FocusedSelection is Unit selected)
        {
            Follow(selected, closeUp: true);
        }
    }

    /// <summary>
    /// Selects a unit, takes the camera there and follows it: what a double click on it means on the maps,
    /// in Forces and in the alerts. An enemy out of sight is only shown where it was last seen.
    /// </summary>
    /// <returns>True when the camera is on the unit itself.</returns>
    internal bool GoTo(Unit unit)
    {
        if (unit == null || unit.disabled)
        {
            return false;
        }

        FactionHQ? hq = CommanderGameAccess.GetLocalHq();
        bool seen = CommanderGameAccess.IsFriendlyUnit(unit, hq) || (hq != null && hq.IsTargetPositionAccurate(unit, SeenMeters));
        if (seen)
        {
            selectionService.SelectUnit(unit, false);
            Follow(CommanderSamSiteCoreRegistry.ResolveSelection(unit) ?? unit, closeUp: true);
        }
        else if (hq != null && hq.TryGetKnownPosition(unit, out GlobalPosition known))
        {
            CommanderTacticalMapService.Instance?.JumpCameraToPosition(known);
        }

        return seen;
    }

    /// <summary>The camera goes somewhere else: it lets go of the unit and is free from where it is.</summary>
    internal void StopFollowing()
    {
        if (Enabled)
        {
            Deactivate();
        }
    }

    internal void FixedTick()
    {
        if (!PovMode || povEffectsAircraft == null || Time.deltaTime <= 0f)
        {
            return;
        }

        Rigidbody? cockpitRigidbody = povEffectsAircraft.CockpitRB();
        CameraStateManager? cameraManager = SceneSingleton<CameraStateManager>.i;
        if (cockpitRigidbody == null || cameraManager == null)
        {
            return;
        }

        Vector3 pointVelocity = cockpitRigidbody.GetPointVelocity(cameraManager.transform.position);
        Vector3 acceleration = povPreviousVelocity == Vector3.zero
            ? Vector3.zero
            : (pointVelocity - povPreviousVelocity) / Time.deltaTime;
        Vector3 springForce = -500f * povInertiaPosition;
        float verticalDisplacement = Vector3.Dot(cameraManager.transform.up, -povInertiaPosition);
        povAntiSlump += verticalDisplacement * 1000f * Time.deltaTime;
        springForce += cameraManager.transform.up * povAntiSlump;
        povInertiaVelocity += (-Vector3.ClampMagnitude(acceleration, 500f) + springForce) * Time.deltaTime;
        povInertiaVelocity -= Vector3.ClampMagnitude(
            povInertiaVelocity * 20f * Time.deltaTime,
            povInertiaVelocity.magnitude);
        float gForce = acceleration.magnitude / 9.81f;
        float jerk = povPreviousGForce == 0f ? 0f : (gForce - povPreviousGForce) / Time.deltaTime;
        povPreviousVelocity = pointVelocity;
        povPreviousGForce = gForce;
        povLowFrequencyShake = Mathf.Clamp(jerk * 0.005f, povLowFrequencyShake, 1f);
        povLowFrequencyShake = Mathf.Lerp(povLowFrequencyShake, 0f, 5f * Time.fixedDeltaTime);
        povHighFrequencyShake = Mathf.Lerp(povHighFrequencyShake, 0f, 4f * Time.fixedDeltaTime);
    }

    private static void SyncFreeCameraAngles(CameraStateManager cameraManager)
    {
        if (cameraManager.currentState != cameraManager.freeState)
        {
            return;
        }

        Vector3 euler = cameraManager.transform.eulerAngles;
        FreeCameraPanField?.SetValue(cameraManager.freeState, euler.y);
        FreeCameraTiltField?.SetValue(cameraManager.freeState, euler.x);
    }

    private static int CountAircraftTurrets(Aircraft? aircraft)
    {
        if (aircraft?.weaponStations == null)
        {
            return 0;
        }

        int count = 0;
        for (int i = 0; i < aircraft.weaponStations.Count; i++)
        {
            WeaponStation? station = aircraft.weaponStations[i];
            if (station?.Turrets != null)
            {
                count += station.Turrets.Count;
            }
        }

        return count;
    }

    private static bool IsHeadBoneName(string name)
    {
        return name.EndsWith("head", StringComparison.OrdinalIgnoreCase)
            || name.IndexOf("headbone", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static bool IsNearRegisteredPilot(Aircraft aircraft, Vector3 position)
    {
        if (aircraft.pilots == null)
        {
            return false;
        }

        for (int i = 0; i < aircraft.pilots.Length; i++)
        {
            Pilot? pilot = aircraft.pilots[i];
            if (pilot != null && (pilot.transform.position - position).sqrMagnitude < 2.25f)
            {
                return true;
            }
        }

        return false;
    }

    private bool TryMoveToFirstCrewPosition()
    {
        IReadOnlyList<PovCrewSeat> seats = PovCrewSeats;
        for (int i = 0; i < seats.Count; i++)
        {
            if (seats[i].IsAvailable)
            {
                return TryMoveToCrewPosition(i);
            }
        }

        return false;
    }

    /// <summary>
    /// Where the camera has to sit to frame the selection, looking along <paramref name="viewDirection"/>
    /// so a jump reads as travelling rather than as being spun around.
    /// </summary>
    private bool TryGetFramingPose(Vector3 viewDirection, out Vector3 position, out Quaternion rotation)
    {
        position = Vector3.zero;
        rotation = Quaternion.identity;
        Unit? selected = selectionService.FocusedSelection;
        if (selected == null || selected.disabled)
        {
            return false;
        }

        float distance = FramingDistance(selected);
        Vector3 targetPosition = selected.transform.position + (Vector3.up * Mathf.Max(1f, selected.maxRadius * 0.35f));
        if (selectionService.SelectedUnits.Count > 1
            && TryGetSelectionBounds(out Vector3 center, out _))
        {
            targetPosition = center + (Vector3.up * Mathf.Max(1f, selected.maxRadius * 0.35f));
        }

        if (viewDirection.sqrMagnitude < 0.1f)
        {
            viewDirection = -selected.transform.forward;
        }

        position = targetPosition - (viewDirection.normalized * distance);
        rotation = Quaternion.LookRotation(targetPosition - position, Vector3.up);
        return true;
    }

    /// <summary>How far off the camera shows a unit well, or the whole selection when several units are selected.</summary>
    private float FramingDistance(Unit unit)
    {
        float length = unit.definition != null ? unit.definition.length : unit.maxRadius * 2f;
        float distance = Mathf.Max(20f, unit.maxRadius * 4f, length * 2f);
        return selectionService.SelectedUnits.Count > 1
            && selectionService.IsSelected(unit)
            && TryGetSelectionBounds(out _, out float extent)
            ? Mathf.Max(distance, (extent * 2.2f) + 60f)
            : distance;
    }

    /// <summary>
    /// True when the selection already sits comfortably on screen. Selecting something you can
    /// see should never move the camera you just aimed.
    /// </summary>
    private bool IsComfortablyFramed(Unit unit)
    {
        Camera? camera = SceneSingleton<CameraStateManager>.i?.mainCamera;
        if (camera == null)
        {
            return false;
        }

        Vector3 point = unit.transform.position;
        float radius = unit.maxRadius;
        if (selectionService.SelectedUnits.Count > 1 && TryGetSelectionBounds(out Vector3 center, out float extent))
        {
            point = center;
            radius = Mathf.Max(radius, extent);
        }

        // Size matters as much as screen position: a fast aircraft two screens' worth of sky away
        // is technically centred and completely invisible, and following it without framing it
        // just slides the world past at its speed.
        return CommanderCameraTuning.IsFramed(
            camera.WorldToViewportPoint(point),
            Vector3.Distance(camera.transform.position, point),
            CommanderCameraTuning.ReadableDistance(radius));
    }

    /// <summary>World-space centre and radius of everything currently selected.</summary>
    private bool TryGetSelectionBounds(out Vector3 center, out float extent)
    {
        center = Vector3.zero;
        extent = 0f;
        int count = 0;
        IReadOnlyList<Unit> units = selectionService.SelectedUnits;
        for (int i = 0; i < units.Count; i++)
        {
            if (units[i] == null || units[i].disabled)
            {
                continue;
            }

            center += units[i].transform.position;
            count++;
        }

        if (count == 0)
        {
            return false;
        }

        center /= count;
        for (int i = 0; i < units.Count; i++)
        {
            if (units[i] != null && !units[i].disabled)
            {
                extent = Mathf.Max(extent, Vector3.Distance(center, units[i].transform.position));
            }
        }

        return true;
    }

    /// <summary>
    /// Goes along with <paramref name="unit"/>. Close up, the camera comes as near as it needs to show the unit
    /// well, or all of the selection when several are selected; else it stays as far off as it is.
    /// </summary>
    private void Follow(Unit unit, bool closeUp)
    {
        CameraStateManager? cameraManager = SceneSingleton<CameraStateManager>.i;
        if (unit == null || unit.disabled || cameraManager == null)
        {
            return;
        }

        Deactivate();
        target = unit;
        TargetName = CommanderGameAccess.GetUnitLabel(unit);
        Enabled = true;
        nextSightCheckAt = Time.unscaledTime + SightCheckSeconds;

        // The selection that led here is dealt with; the next tick must not take it for a fresh one.
        lastSelectionRevision = selectionService.SelectionRevision;

        // The camera flies beside it, so its engine must not whine past. The game's orbit camera does the same.
        unit.SetDoppler(false);
        cameraManager.cameraVelocity = Vector3.zero;
        orbit.Begin(cameraManager.transform, unit, closeUp ? FramingDistance(unit) : null);
    }

    /// <summary>
    /// Lets go of a unit that is gone: shot down, back in its hangar, taken aboard. The camera stays where it
    /// was, as the game's does. An enemy is let go when the side no longer sees where it is.
    /// </summary>
    private bool CheckTarget(out Unit followed)
    {
        followed = target!;
        string why = "GONE:";
        bool there = followed != null && !followed.disabled && followed.gameObject.activeInHierarchy;
        if (there && Time.unscaledTime >= nextSightCheckAt)
        {
            nextSightCheckAt = Time.unscaledTime + SightCheckSeconds;
            FactionHQ? hq = CommanderGameAccess.GetLocalHq();
            there = hq == null
                || followed!.NetworkHQ == null
                || CommanderGameAccess.IsFriendlyUnit(followed, hq)
                || hq.IsTargetPositionAccurate(followed, SeenMeters);
            why = "OUT OF SIGHT:";
        }

        if (!there)
        {
            Deactivate();
            LostWords = why;
            lostAt = Time.unscaledTime;
        }

        return there;
    }

    /// <summary>
    /// The game's own look and zoom actions, so the player's bindings, sensitivity and inversion count. The
    /// movement keys are this mod's.
    /// </summary>
    private CommanderOrbitCamera.Controls ReadControls()
    {
        CommanderOrbitCamera.Controls controls = new()
        {
            Keys = new Vector3(
                CommanderShortcutInput.Axis(CommanderSettings.CameraRight, CommanderSettings.CameraLeft),
                CommanderShortcutInput.Axis(CommanderSettings.CameraUp, CommanderSettings.CameraDown),
                CommanderShortcutInput.Axis(CommanderSettings.CameraForward, CommanderSettings.CameraBackward)),
        };
        if (CommanderShortcutInput.IsPressed(CommanderSettings.AddModifier))
        {
            controls.Keys *= 2f;
        }

        if (CommanderRightClick.Turning || CommanderShortcutInput.IsPressed(CommanderSettings.CameraFreeLook))
        {
            Vector2 mouse = new(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y"));
            controls.Look = new Vector2(GameManager.playerInput.GetAxis("Pan View"), GameManager.playerInput.GetAxis("Tilt View"));
            gameHasLook |= controls.Look != Vector2.zero && mouse != Vector2.zero;
            if (!gameHasLook && controls.Look == Vector2.zero)
            {
                controls.RawLook = new Vector2(mouse.x, -mouse.y) * (PovMouseLookScale * CommanderSettings.CameraLookSensitivity);
            }
        }

        Vector3 cursor = Input.mousePosition;
        if (CommanderOverlayUi.Instance?.ContainsScreenPoint(cursor) != true
            && CommanderTacticalMapService.Instance?.ContainsScreenPoint(cursor) != true)
        {
            float notches = Input.mouseScrollDelta.y;
            controls.Wheel = GameManager.playerInput.GetAxis("Zoom View");
            bool moved = !Mathf.Approximately(controls.Wheel, 0f);
            gameHasWheel |= moved && !Mathf.Approximately(notches, 0f);
            controls.RawWheel = gameHasWheel || moved ? 0f : notches;
        }

        return controls;
    }

    /// <summary>
    /// With the setting on, every unit that is picked in the world is followed. The camera only comes closer
    /// when the unit is off the screen, at its edge or too far away to read. A pick on a map is left alone:
    /// the player is looking at the map, and the view behind it stays where they left it.
    /// </summary>
    private void HandleSelectionChanged()
    {
        if (!CommanderSettings.AutoFollowSelection
            || selectionService.FocusedSelection is not Unit selected
            || CommanderTacticalMapService.Instance?.ContainsScreenPoint(Input.mousePosition) == true
            || (DynamicMap.mapMaximized && SceneSingleton<DynamicMap>.i?.IsCursorInMapRectangle() == true))
        {
            return;
        }

        Follow(selected, closeUp: CommanderSettings.AutoFrameSelection && !IsComfortablyFramed(selected));
    }

    /// <summary>
    /// F1-F4 jump the camera to a saved viewpoint; the assign-group modifier (Ctrl by default)
    /// stores the current one, matching how control groups are stored.
    /// </summary>
    private void HandleCameraBookmarks()
    {
        if (!CommanderSettings.CameraBookmarks || CommanderShortcutInput.IsTyping)
        {
            return;
        }

        CameraStateManager? cameraManager = SceneSingleton<CameraStateManager>.i;
        if (cameraManager == null)
        {
            return;
        }

        for (int slot = 0; slot < BookmarkCount; slot++)
        {
            if (!Input.GetKeyDown(KeyCode.F1 + slot))
            {
                continue;
            }

            if (CommanderShortcutInput.IsPressed(CommanderSettings.GroupModifier))
            {
                bookmarks[slot] = new CameraBookmark(
                    cameraManager.transform.position,
                    cameraManager.transform.rotation);
                CommanderPlugin.Log.LogInfo($"Camera bookmark {slot + 1} stored.");
                return;
            }

            if (!bookmarks[slot].HasValue)
            {
                return;
            }

            // Following would drag the camera straight back off the bookmark.
            if (Enabled)
            {
                Deactivate();
            }

            cameraManager.transform.SetPositionAndRotation(
                bookmarks[slot].Position, bookmarks[slot].Rotation);
            cameraManager.cameraVelocity = Vector3.zero;
            SyncFreeCameraAngles(cameraManager);
            return;
        }
    }

    /// <summary>A tap goes to the selection, held it follows it. A tap also lets go of what the camera follows.</summary>
    private void HandleSpaceShortcut()
    {
        BepInEx.Configuration.KeyboardShortcut shortcut = CommanderSettings.CameraCenterFollow;
        if (CommanderShortcutInput.IsDown(shortcut))
        {
            spaceHeld = true;
            longSpaceTriggered = false;
            spacePressedAt = Time.unscaledTime;
        }

        if (spaceHeld && !longSpaceTriggered && CommanderShortcutInput.IsPressed(shortcut) && Time.unscaledTime - spacePressedAt >= HoldSeconds)
        {
            FocusSelection();
            longSpaceTriggered = true;
        }

        if (spaceHeld && CommanderShortcutInput.IsUp(shortcut))
        {
            spaceHeld = false;
            if (longSpaceTriggered)
            {
                return;
            }

            Unit? selected = selectionService.FocusedSelection;
            if (Enabled && (PovMode || selected == null || ReferenceEquals(selected, target)))
            {
                Deactivate();
            }
            else
            {
                CenterOnSelection();
            }
        }
    }

    private void CapturePovOffset()
    {
        Unit? followed = target;
        CameraStateManager? cameraManager = SceneSingleton<CameraStateManager>.i;
        if (followed == null || cameraManager == null)
        {
            return;
        }

        povLocalPosition = followed.transform.InverseTransformPoint(cameraManager.transform.position);
        Vector3 localForward = Quaternion.Inverse(followed.transform.rotation)
            * cameraManager.transform.forward;
        if (localForward.sqrMagnitude < 0.001f)
        {
            localForward = Vector3.forward;
        }

        // Preserve where the camera is looking, but do not preserve world-level roll as
        // a counter-rotation. POV roll must come entirely from the attached unit.
        Vector3 localUp = Mathf.Abs(Vector3.Dot(localForward.normalized, Vector3.up)) > 0.995f
            ? Vector3.forward
            : Vector3.up;
        povLocalRotation = Quaternion.LookRotation(localForward, localUp);
        cameraManager.transform.rotation = followed.transform.rotation * povLocalRotation;
        SyncFreeCameraAngles(cameraManager);
    }

    private void ApplyPovLookInput(CameraStateManager cameraManager)
    {
        if (CommanderShortcutInput.IsTyping
            || CommanderTacticalMapService.Instance?.IsFullscreenOpen == true
            || !CommanderShortcutInput.IsPressed(CommanderSettings.CameraFreeLook))
        {
            return;
        }

        float fovScale = Mathf.Min(cameraManager.mainCamera.fieldOfView / 20f, 1f);
        float pitch = (PlayerSettings.viewInvertPitch ? 1f : -1f)
            * fovScale
            * Input.GetAxisRaw("Mouse Y")
            * PovMouseLookScale
            * PlayerSettings.viewSensitivity;
        float yaw = fovScale
            * Input.GetAxisRaw("Mouse X")
            * PovMouseLookScale
            * PlayerSettings.viewSensitivity;

        if (Mathf.Approximately(pitch, 0f) && Mathf.Approximately(yaw, 0f))
        {
            return;
        }

        povLocalRotation = Quaternion.AngleAxis(yaw, Vector3.up)
            * povLocalRotation
            * Quaternion.AngleAxis(pitch, Vector3.right);
    }

    private void EnsurePovNearClip()
    {
        Camera? camera = SceneSingleton<CameraStateManager>.i?.mainCamera;
        if (camera == null)
        {
            return;
        }

        if (!ReferenceEquals(camera, povClipCamera))
        {
            RestorePovNearClip();
            povClipCamera = camera;
            povPreviousNearClipPlane = camera.nearClipPlane;
        }

        camera.nearClipPlane = PovNearClipPlane;
    }

    private void ExitPovMode()
    {
        BindPovEffectsAircraft(null);
        RestorePovNearClip();
        PovMode = false;
        PovCrewIndex = -1;
    }

    private void BindPovEffectsAircraft(Aircraft? aircraft)
    {
        if (ReferenceEquals(povEffectsAircraft, aircraft))
        {
            return;
        }

        if (!ReferenceEquals(povEffectsAircraft, null))
        {
            povEffectsAircraft.onShake -= OnPovAircraftShake;
        }

        povEffectsAircraft = aircraft;
        povCrewAircraft = null;
        povCrewTurretCount = -1;
        povCrewSeats.Clear();
        if (povEffectsAircraft != null)
        {
            povEffectsAircraft.onShake += OnPovAircraftShake;
        }

        ResetPovMotionEffects();
    }

    private void RefreshPovCrewSeats()
    {
        Aircraft? aircraft = FollowedAircraft;
        int turretCount = CountAircraftTurrets(aircraft);
        if (ReferenceEquals(povCrewAircraft, aircraft) && povCrewTurretCount == turretCount)
        {
            return;
        }

        povCrewAircraft = aircraft;
        povCrewTurretCount = turretCount;
        povCrewSeats.Clear();
        if (aircraft == null)
        {
            return;
        }

        if (aircraft.pilots != null)
        {
            for (int i = 0; i < aircraft.pilots.Length; i++)
            {
                Pilot? pilot = aircraft.pilots[i];
                if (pilot != null)
                {
                    povCrewSeats.Add(new PovCrewSeat(
                        i == 0 ? "PILOT" : $"CREW {i + 1}",
                        pilot.transform,
                        pilot));
                }
            }
        }

        HashSet<Transform> knownHeads = new();
        int gunnerCount = 0;
        Animator[] animators = aircraft.GetComponentsInChildren<Animator>(includeInactive: true);
        for (int animatorIndex = 0; animatorIndex < animators.Length; animatorIndex++)
        {
            Animator animator = animators[animatorIndex];
            if (animator == null || !animator.isHuman || animator.GetComponentInParent<Pilot>() != null)
            {
                continue;
            }

            Transform? head = animator.GetBoneTransform(HumanBodyBones.Head);
            if (head == null || !knownHeads.Add(head) || IsNearRegisteredPilot(aircraft, head.position))
            {
                continue;
            }

            gunnerCount++;
            povCrewSeats.Add(new PovCrewSeat($"GUNNER {gunnerCount}", head, null));
        }

        SkinnedMeshRenderer[] renderers = aircraft.GetComponentsInChildren<SkinnedMeshRenderer>(includeInactive: true);
        for (int rendererIndex = 0; rendererIndex < renderers.Length; rendererIndex++)
        {
            SkinnedMeshRenderer renderer = renderers[rendererIndex];
            if (renderer == null || renderer.GetComponentInParent<Pilot>() != null)
            {
                continue;
            }

            Transform[] bones = renderer.bones;
            for (int boneIndex = 0; boneIndex < bones.Length; boneIndex++)
            {
                Transform? bone = bones[boneIndex];
                if (bone == null
                    || !IsHeadBoneName(bone.name)
                    || !knownHeads.Add(bone)
                    || IsNearRegisteredPilot(aircraft, bone.position))
                {
                    continue;
                }

                gunnerCount++;
                povCrewSeats.Add(new PovCrewSeat(
                    $"GUNNER {gunnerCount}",
                    bone,
                    null));
            }
        }

        AddTurretCrewSeats(aircraft, knownHeads, ref gunnerCount);
    }

    private void AddTurretCrewSeats(
        Aircraft aircraft,
        HashSet<Transform> knownAnchors,
        ref int gunnerCount)
    {
        if (aircraft.weaponStations == null)
        {
            return;
        }

        for (int stationIndex = 0; stationIndex < aircraft.weaponStations.Count; stationIndex++)
        {
            WeaponStation? station = aircraft.weaponStations[stationIndex];
            if (station?.Turrets == null)
            {
                continue;
            }

            Transform? viewDirection = station.Weapons != null && station.Weapons.Count > 0
                ? station.Weapons[0]?.transform
                : null;
            for (int turretIndex = 0; turretIndex < station.Turrets.Count; turretIndex++)
            {
                Turret? turret = station.Turrets[turretIndex];
                if (turret == null || !knownAnchors.Add(turret.transform))
                {
                    continue;
                }

                gunnerCount++;
                povCrewSeats.Add(new PovCrewSeat(
                    $"GUNNER {gunnerCount}",
                    turret.transform,
                    null,
                    turret,
                    viewDirection));
            }
        }
    }

    private void IntegratePovInertiaPosition()
    {
        povInertiaPosition += povInertiaVelocity * Mathf.Min(Time.deltaTime, 1f / 60f);
        if (povInertiaPosition.magnitude > 0.15f)
        {
            povInertiaVelocity = Vector3.zero;
            povInertiaPosition = Vector3.ClampMagnitude(povInertiaPosition, 0.15f);
        }
    }

    private void OnPovAircraftShake(Aircraft.OnShake shake)
    {
        povLowFrequencyShake += shake.lowFreqShake;
        povHighFrequencyShake += shake.highFreqShake;
    }

    private Vector3 GetPovCameraShake()
    {
        povLowFrequencyShake = Mathf.Min(povLowFrequencyShake, 1f);
        povHighFrequencyShake = Mathf.Min(povHighFrequencyShake, 1f);
        if (povLowFrequencyShake < 0.01f && povHighFrequencyShake < 0.05f)
        {
            return Vector3.zero;
        }

        float time = Time.timeSinceLevelLoad;
        Vector3 lowFrequencyOffset = 0.03f * new Vector3(
            Mathf.PerlinNoise1D(time * 16f) - 0.5f,
            Mathf.PerlinNoise1D(time * 13.333334f) - 0.5f,
            Mathf.PerlinNoise1D(time * 9.6856f) - 0.5f);
        Vector3 highFrequencyOffset = 0.01f * new Vector3(
            Mathf.PerlinNoise1D(time * 32f) - 0.5f,
            Mathf.PerlinNoise1D(time * 26.666668f) - 0.5f,
            Mathf.PerlinNoise1D(time * 19.3712f) - 0.5f);
        return (lowFrequencyOffset * Mathf.Max(povLowFrequencyShake - 0.01f, 0f))
            + (highFrequencyOffset * Mathf.Max(povHighFrequencyShake - 0.05f, 0f));
    }

    private void ResetPovMotionEffects()
    {
        povInertiaPosition = Vector3.zero;
        povInertiaVelocity = Vector3.zero;
        povPreviousVelocity = Vector3.zero;
        povAntiSlump = 0f;
        povPreviousGForce = 0f;
        povLowFrequencyShake = 0f;
        povHighFrequencyShake = 0f;
    }

    private void RestorePovNearClip()
    {
        if (povClipCamera != null)
        {
            povClipCamera.nearClipPlane = povPreviousNearClipPlane;
        }

        povClipCamera = null;
    }

    private readonly struct CameraBookmark
    {
        internal CameraBookmark(Vector3 position, Quaternion rotation)
        {
            Position = position;
            Rotation = rotation;
            HasValue = true;
        }

        internal Vector3 Position { get; }

        internal Quaternion Rotation { get; }

        internal bool HasValue { get; }
    }
}
