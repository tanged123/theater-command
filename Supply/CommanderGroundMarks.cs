using UnityEngine;

namespace GroundControlRts;

/// <summary>Lines, rings and notes on the ground, drawn over the world while a destination is picked.</summary>
internal static class CommanderGroundMarks
{
    private const int RingSegments = 40;
    private const float LineThickness = 2f;

    internal static void DrawLine(Camera camera, Vector3 from, Vector3 to, Color color)
    {
        if (TryProject(camera, from, out Vector2 start) && TryProject(camera, to, out Vector2 end))
        {
            CommanderScreenCover.DrawLine(start, end, color, LineThickness);
        }
    }

    internal static void DrawRing(Camera camera, GlobalPosition center, float radius, Color color)
    {
        Vector3 local = center.ToLocalPosition() + Vector3.up;
        Vector3 last = local + (Vector3.forward * radius);
        for (int i = 1; i <= RingSegments; i++)
        {
            float angle = 2f * Mathf.PI * i / RingSegments;
            Vector3 next = local + (new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * radius);
            DrawLine(camera, last, next, color);
            last = next;
        }
    }

    /// <summary>The words stand above the ring, so that the mouse does not hide them.</summary>
    internal static void DrawNote(Camera camera, GlobalPosition center, float radius, string text, Color color)
    {
        Vector3 far = Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up).normalized * radius;
        if (TryProject(camera, center.ToLocalPosition() + far, out Vector2 at) && !CommanderScreenCover.Hides(at))
        {
            CommanderUiTheme.DrawNote(at + new Vector2(12f, -40f), text, color);
        }
    }

    private static bool TryProject(Camera camera, Vector3 local, out Vector2 point)
    {
        Vector3 screen = camera.WorldToScreenPoint(local);
        point = CommanderUiScale.ScreenToGui(screen);
        return screen.z > 0f;
    }
}
