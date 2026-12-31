using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// The camera as the marks over the world need it, read once a frame. Asking the camera itself for each of several
/// hundred units costs a call into the engine every time.
/// </summary>
internal readonly struct CommanderMarkCamera
{
    /// <summary>Marks shrink between these two distances in metres, to this size at the most.</summary>
    private const float ShrinkFrom = 12500f;
    private const float ShrinkOver = 25000f;
    private const float SmallestScale = 0.45f;

    private readonly Matrix4x4 worldToClip;
    private readonly Vector3 position;
    private readonly Vector3 forward;
    private readonly Rect screen;
    private readonly float width;
    private readonly float height;
    private readonly float marksPerRadian;

    internal CommanderMarkCamera(Camera camera, float markWidth)
        : this(camera.projectionMatrix * camera.worldToCameraMatrix, camera.transform.position, camera.transform.forward, camera.pixelRect)
    {
        width = Screen.width;
        height = Screen.height;
        marksPerRadian = CommanderMarkDistance.MarksPerRadian(camera.fieldOfView, height, markWidth);
    }

    private CommanderMarkCamera(Matrix4x4 worldToClip, Vector3 position, Vector3 forward, Rect screen)
    {
        this.worldToClip = worldToClip;
        this.position = position;
        this.forward = forward;
        this.screen = screen;
        width = screen.width;
        height = screen.height;
        marksPerRadian = 1f;
    }

    /// <summary>Checks the calculation at the start of the game with a camera made up for it.</summary>
    internal static void SelfCheck()
    {
        // A view 100 pixels wide and high that sees 45 degrees to each side, along the z axis from the origin.
        Matrix4x4 lens = Matrix4x4.zero;
        lens.m00 = 1f;
        lens.m11 = 1f;
        lens.m22 = 1f;
        lens.m32 = 1f;
        CommanderMarkCamera view = new(lens, Vector3.zero, Vector3.forward, new Rect(0f, 0f, 100f, 100f));
        if (!view.TryPlace(new Vector3(5f, 0f, 10f), out Vector2 place, out float distance)
            || Mathf.Abs(place.x - 75f) > 0.01f
            || Mathf.Abs(place.y - 50f) > 0.01f
            || Mathf.Abs(distance - 11.18f) > 0.01f
            || view.TryPlace(new Vector3(0f, 0f, -10f), out _, out _)
            || view.TryPlace(new Vector3(11f, 0f, 10f), out _, out _))
        {
            CommanderPlugin.Log.LogError("Self-check: marks over the world don't land where their units are.");
        }
    }

    /// <summary>The size of a mark that shrinks with the distance.</summary>
    /// <param name="distance">Metres from the camera.</param>
    internal static float ScaleAt(float distance)
    {
        return Mathf.Lerp(1f, SmallestScale, (distance - ShrinkFrom) / ShrinkOver);
    }

    /// <summary>Finds a place of the world on the screen. False when it is behind the camera or beside the screen.</summary>
    /// <param name="world">The place, in the engine's own coordinates.</param>
    /// <param name="place">The pixel, from the lower left corner.</param>
    /// <param name="distance">Metres from the camera.</param>
    internal bool TryPlace(Vector3 world, out Vector2 place, out float distance)
    {
        place = default;
        distance = 0f;
        Vector3 direction = world - position;
        if (Vector3.Dot(direction, forward) <= 0f)
        {
            return false;
        }

        Vector4 clip = worldToClip * new Vector4(world.x, world.y, world.z, 1f);
        if (clip.w <= 0f)
        {
            return false;
        }

        place = new Vector2(
            screen.x + (((clip.x / clip.w) + 1f) * 0.5f * screen.width),
            screen.y + (((clip.y / clip.w) + 1f) * 0.5f * screen.height));
        if (place.x < 0f || place.x > width || place.y < 0f || place.y > height)
        {
            return false;
        }

        distance = direction.magnitude;
        return true;
    }

    /// <summary>How strong the mark of a unit is, from 1 far away to 0 close by.</summary>
    /// <param name="radius">The unit's largest half size in metres.</param>
    /// <param name="distance">Metres from the camera.</param>
    internal float StrengthAt(float radius, float distance)
    {
        return CommanderMarkDistance.StrengthAt(radius, distance, marksPerRadian);
    }
}
