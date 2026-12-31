using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// Shows where news happened: brackets that close in on the spot, over the world with a few words and on the map,
/// for as long as a radio report about it may take to be spoken.
/// </summary>
internal static class CommanderAlertPing
{
    private const float LifetimeSeconds = 12f;
    private const float BeatSeconds = 1.2f;
    private const int MostAtOnce = 6;
    private const float WordsAbove = 44f;

    private static readonly List<Mark> Marks = new();

    internal static void Show(string words, GlobalPosition place, Color color)
    {
        if (Marks.Count >= MostAtOnce)
        {
            Marks.RemoveAt(0);
        }

        Marks.Add(new Mark(words, place, color, Time.unscaledTime));
    }

    internal static void Clear()
    {
        Marks.Clear();
    }

    /// <param name="camera">The camera of the command view.</param>
    /// <param name="sceneHidden">Whether a map covers the whole world.</param>
    internal static void Draw(Camera camera, bool sceneHidden)
    {
        for (int i = Marks.Count - 1; i >= 0; i--)
        {
            Mark mark = Marks[i];
            float age = Time.unscaledTime - mark.StartedAt;
            if (age >= LifetimeSeconds)
            {
                Marks.RemoveAt(i);
                continue;
            }

            float beat = Mathf.Repeat(age, BeatSeconds) / BeatSeconds;
            Color color = mark.Color;
            color.a = Mathf.Clamp01(LifetimeSeconds - age);
            if (!sceneHidden && CommanderWorldMarkerRenderer.TryGetScenePoint(camera, mark.Place, out Vector2 inScene))
            {
                CommanderUiTheme.DrawWorldMarker(inScene, string.Empty, color, Mathf.Lerp(76f, 34f, beat));

                // White words that stand still, while the brackets in the side's colour close in under them.
                CommanderUiTheme.DrawWorldLabel(inScene - new Vector2(0f, WordsAbove), mark.Words, new Color(1f, 1f, 1f, color.a));
            }

            CommanderTacticalMapService? map = CommanderTacticalMapService.Instance;
            if (map != null && map.TryWorldToMapScreen(mark.Place, out Vector2 onMap))
            {
                CommanderUiTheme.DrawWorldMarker(CommanderUiScale.ScreenToGui(onMap), string.Empty, color, Mathf.Lerp(48f, 18f, beat));
            }
        }
    }

    private readonly struct Mark
    {
        internal Mark(string words, GlobalPosition place, Color color, float startedAt)
        {
            Words = words;
            Place = place;
            Color = color;
            StartedAt = startedAt;
        }

        internal string Words { get; }

        internal GlobalPosition Place { get; }

        internal Color Color { get; }

        internal float StartedAt { get; }
    }
}
