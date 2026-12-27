using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// The view of a unit the camera follows, made to feel like the game's own orbit camera
/// (<c>CameraOrbitState</c>): the unit in the middle, the view turning with its heading, the same
/// actions, speeds and smoothing. That camera itself can't be used here, because it reads the mouse only
/// while the cursor is hidden and goes back to the free camera at the first movement key.
/// </summary>
/// <remarks>
/// Only angles and distances are kept between frames, never a position, so a shift of the world's origin
/// can't make it jump.
/// </remarks>
internal sealed class CommanderOrbitCamera
{
    /// <summary>The wheel's pull on the zoom speed and how fast that dies away, as in the game's orbit camera.</summary>
    private const float WheelPull = 60f;
    private const float ZoomDecay = 4f;
    private const float MaxZoomSpeed = 10f;
    private const float DegreesPerSecond = 90f;
    private const float MaxTilt = 89f;

    /// <summary>The movement keys turn this fast, and pull this hard on the zoom.</summary>
    private const float KeyDegreesPerSecond = 45f;
    private const float KeyPull = 16f;

    /// <summary>The camera travels to the unit in this time, unless it is so far off that travelling is a blur.</summary>
    private const float ArriveSeconds = 0.35f;
    private const float FarthestTravel = 4000f;

    private float pan;
    private float tilt;
    private float adjust;
    private float zoomSpeed;
    private float shroudLift;
    private Vector3 heading;
    private Quaternion turn;
    private Vector3 arriveOffset;
    private Quaternion arriveRotation;
    private float arrived;

    /// <summary>
    /// Takes over from where the camera is now. With <paramref name="distance"/> it goes that close, looking
    /// the way it looks now; without, it stays where it is and only turns to the unit.
    /// </summary>
    internal void Begin(Transform camera, Unit unit, float? distance)
    {
        Vector3 pivot = Pivot(unit);
        Vector3 toUnit = pivot - camera.position;
        Vector3 look = distance.HasValue || toUnit.sqrMagnitude < 1f ? camera.forward : toUnit;
        heading = FlatHeading(unit);
        if (heading.sqrMagnitude < 0.001f)
        {
            heading = Vector3.forward;
        }

        // Never from underneath at the start: a camera that looked at the sky would arrive in the ground.
        Vector3 angles = Quaternion.LookRotation(look, Vector3.up).eulerAngles;
        pan = Mathf.DeltaAngle(Quaternion.LookRotation(heading, Vector3.up).eulerAngles.y, angles.y);
        tilt = Mathf.Clamp(Mathf.DeltaAngle(0f, angles.x), 5f, MaxTilt);
        adjust = CommanderCameraTuning.OrbitAdjust(unit.maxRadius, distance ?? toUnit.magnitude);
        zoomSpeed = 0f;
        shroudLift = 0f;
        turn = Wanted();
        arriveOffset = -toUnit;
        arriveRotation = camera.rotation;
        arrived = toUnit.magnitude > FarthestTravel ? 1f : 0f;
    }

    /// <summary>Places the camera for this frame.</summary>
    internal void Tick(CameraStateManager cam, Unit unit, in Controls controls)
    {
        float deltaTime = Time.unscaledDeltaTime;
        Turn(cam, controls, deltaTime);
        Zoom(unit, controls, deltaTime);

        Vector3 flat = FlatHeading(unit);
        if (flat.sqrMagnitude > 0.001f)
        {
            heading = Vector3.Lerp(heading, flat, 10f * deltaTime);
        }

        turn = Quaternion.Lerp(turn, Wanted(), 5f * deltaTime / Mathf.Max(PlayerSettings.viewSmoothing, 0.01f));
        Vector3 pivot = Pivot(unit);
        Vector3 offset = turn * Vector3.back * CommanderCameraTuning.OrbitDistance(unit.maxRadius, adjust);
        Vector3 position = KeepOutOfGround(unit, pivot, offset);
        position.y += Shroud(position, deltaTime);
        Quaternion rotation = Quaternion.LookRotation(pivot - position, Vector3.up);
        if (arrived < 1f)
        {
            arrived = Mathf.Clamp01(arrived + (deltaTime / ArriveSeconds));
            float blend = Mathf.SmoothStep(0f, 1f, arrived);
            position = pivot + Vector3.Lerp(arriveOffset, position - pivot, blend);
            rotation = Quaternion.Slerp(arriveRotation, rotation, blend);
        }

        cam.transform.SetPositionAndRotation(position, rotation);
    }

    /// <summary>What stays in the middle. A building stands on its origin, so there it is a little higher.</summary>
    private static Vector3 Pivot(Unit unit)
    {
        Vector3 position = unit.transform.position;
        return unit is Building ? position + (Vector3.up * Mathf.Max(1f, unit.maxRadius * 0.35f)) : position;
    }

    private static Vector3 FlatHeading(Unit unit)
    {
        Vector3 flat = unit.transform.forward * 10f;
        if (unit.rb != null)
        {
            flat += unit.rb.velocity;
        }

        flat.y = 0f;
        return flat;
    }

    private static Vector3 KeepOutOfGround(Unit unit, Vector3 pivot, Vector3 offset)
    {
        Vector3 position = pivot + offset;
        if (unit is Building)
        {
            // Its own walls would stop the line below.
            float ground = CommanderCameraPatches.CommanderFreeCameraInputPatch.GroundHeightBelow(position);
            position.y = Mathf.Max(position.y, ground + CommanderCameraTuning.HardGroundClearance);
        }
        else if (Physics.Linecast(pivot, position, out RaycastHit hit, PhysicsLayers.StaticsMask))
        {
            Vector3 toUnit = -offset.normalized;
            position = hit.point + (toUnit / Mathf.Max(Vector3.Dot(toUnit, hit.normal), 0.1f));
        }

        return position;
    }

    private void Turn(CameraStateManager cam, in Controls controls, float deltaTime)
    {
        float lens = Mathf.Min(cam.mainCamera.fieldOfView / 20f, 1f);
        float rate = lens * DegreesPerSecond * PlayerSettings.viewSensitivity * deltaTime;
        float upright = PlayerSettings.viewInvertPitch ? -1f : 1f;
        pan += (controls.Look.x * rate) + (lens * controls.RawLook.x);
        tilt += upright * ((controls.Look.y * rate) + (lens * controls.RawLook.y));

        // The keys move the camera the way they do in the free view, only around the unit.
        pan -= controls.Keys.x * KeyDegreesPerSecond * deltaTime;
        tilt += controls.Keys.y * KeyDegreesPerSecond * deltaTime;
        pan = Mathf.DeltaAngle(0f, pan);
        tilt = Mathf.Clamp(tilt, -MaxTilt, MaxTilt);
    }

    private void Zoom(Unit unit, in Controls controls, float deltaTime)
    {
        zoomSpeed -= ((controls.Wheel * WheelPull) + (controls.Keys.z * KeyPull)) * deltaTime;
        zoomSpeed -= controls.RawWheel;
        zoomSpeed = Mathf.Lerp(zoomSpeed, 0f, ZoomDecay * deltaTime);
        zoomSpeed = Mathf.Clamp(zoomSpeed, -MaxZoomSpeed, MaxZoomSpeed);
        adjust += zoomSpeed * CommanderCameraTuning.OrbitZoomScale(adjust) * deltaTime;
        adjust = Mathf.Clamp(adjust, 0f, CommanderCameraTuning.FarthestOrbitAdjust(unit.maxRadius));
    }

    /// <summary>Under fog of war the camera stays above the shade over ground its side can't see now.</summary>
    private float Shroud(Vector3 position, float deltaTime)
    {
        float wanted = Mathf.Max(0f, CommanderFogShroud.CameraFloor(position) - position.y);
        shroudLift = Mathf.Lerp(shroudLift, wanted, CommanderCameraTuning.SmoothBlend(0.2f, deltaTime));
        return shroudLift;
    }

    private Quaternion Wanted()
    {
        return Quaternion.LookRotation(heading, Vector3.up) * Quaternion.Euler(tilt, pan, 0f);
    }

    /// <summary>What the player does to the view this frame.</summary>
    internal struct Controls
    {
        /// <summary>The game's "Pan View" and "Tilt View" actions.</summary>
        internal Vector2 Look;

        /// <summary>Degrees straight from the mouse, for a player who has no mouse on those actions.</summary>
        internal Vector2 RawLook;

        /// <summary>The game's "Zoom View" action.</summary>
        internal float Wheel;

        /// <summary>Notches straight from the wheel, for a player who has none on that action.</summary>
        internal float RawWheel;

        /// <summary>The movement keys: to the right, up and closer.</summary>
        internal Vector3 Keys;
    }
}
