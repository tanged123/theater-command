using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// Takes the mark off a unit that is large enough on the screen to be seen for what it is.
/// </summary>
internal static class CommanderMarkDistance
{
    /// <summary>A unit this many marks wide on the screen starts to lose its mark, and has none at the second size.</summary>
    private const float FadeFrom = 2f;
    private const float GoneFrom = 3f;

    /// <summary>How strong a unit's mark is, from 1 far away to 0 close by.</summary>
    /// <param name="radius">The unit's largest half size in metres.</param>
    /// <param name="distance">Metres from the camera.</param>
    /// <param name="marksPerRadian">The camera's scale: the widths of a mark that something one metre wide has at one metre.</param>
    internal static float StrengthAt(float radius, float distance, float marksPerRadian)
    {
        float width = 2f * radius * marksPerRadian / Mathf.Max(distance, 1f);
        return 1f - Mathf.InverseLerp(FadeFrom, GoneFrom, width);
    }

    /// <summary>The camera's scale for <see cref="StrengthAt"/>.</summary>
    /// <param name="fieldOfView">The camera's upright field of view in degrees.</param>
    /// <param name="screenHeight">The screen's height in pixels.</param>
    /// <param name="markWidth">A mark's width in pixels.</param>
    internal static float MarksPerRadian(float fieldOfView, float screenHeight, float markWidth)
    {
        return screenHeight / (2f * Mathf.Tan(fieldOfView * 0.5f * Mathf.Deg2Rad) * markWidth);
    }

    internal static void SelfCheck()
    {
        // A tank of 8 metres on a screen 1080 high: marked from 200 metres, not from 50.
        float scale = MarksPerRadian(60f, 1080f, 40f);
        if (StrengthAt(4f, 200f, scale) < 1f
            || StrengthAt(4f, 50f, scale) > 0f)
        {
            CommanderPlugin.Log.LogError("Self-check: the units' marks don't go away close by as they should.");
        }
    }
}
