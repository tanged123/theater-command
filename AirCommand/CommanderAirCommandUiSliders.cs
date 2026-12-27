using UnityEngine;

namespace GroundControlRts;

/// <summary>The sliders for a flight's height and the size of its area.</summary>
internal sealed partial class CommanderAirCommandUi
{
    /// <summary>
    /// The altitude slider: LOW LEVEL, AUTO, then free whole metres. Returns the change as a step
    /// delta, because that is what the networked order carries.
    /// </summary>
    internal static float AltitudeSlider(Rect rect, float altitude, bool rotary = false)
    {
        float end = rotary
            ? CommanderAirCommandService.AltitudeSliderPosition(CommanderAirCommandService.MaxHeloAltitudeMeters)
            : 1f;
        float picked = CommanderAirCommandService.AltitudeAt(
            GUI.HorizontalSlider(rect, CommanderAirCommandService.AltitudeSliderPosition(altitude), 0f, end));
        return picked == altitude ? 0f : CommanderAirCommandService.AltitudeDelta(altitude, picked);
    }

    /// <summary>The mission radius slider, whole kilometres; returns the change in km.</summary>
    internal static float RadiusSlider(Rect rect, float radiusKm)
    {
        float current = Mathf.Round(radiusKm);
        return Mathf.Round(GUI.HorizontalSlider(rect, current, 5f, 150f)) - current;
    }
}
