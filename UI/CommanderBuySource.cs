using System;
using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// The line above what is for sale that says which depot or dock it comes out of, with arrows to the next one and a
/// click on the name that goes there.
/// </summary>
internal static class CommanderBuySource
{
    internal const float Height = 26f;

    private const float ArrowWidth = 26f;
    private const float NearestWidth = 84f;

    private static GUIStyle? nameStyle;

    /// <param name="rect">The line, <see cref="Height"/> high.</param>
    /// <param name="places">Everything the side can order from.</param>
    /// <param name="current">The one that orders go to now.</param>
    /// <param name="level">What to say behind the name, such as "level 3".</param>
    /// <param name="pick">Called with the place the player chose instead.</param>
    /// <param name="nearer">A place nearer to where new units gather, or null when there is none.</param>
    /// <param name="pickNearer">Called with that place when the player takes it.</param>
    internal static void Draw(
        Rect rect,
        IReadOnlyList<Unit> places,
        Unit? current,
        string level,
        Action<Unit> pick,
        Unit? nearer = null,
        Action<Unit>? pickNearer = null)
    {
        nameStyle ??= new GUIStyle(CommanderUiTheme.Button) { alignment = TextAnchor.MiddleLeft };
        const float captionWidth = 48f;
        GUI.Label(new Rect(rect.x, rect.y, captionWidth, rect.height), "FROM", CommanderUiTheme.Caption);
        int at = -1;
        for (int i = 0; i < places.Count; i++)
        {
            at = ReferenceEquals(places[i], current) ? i : at;
        }

        bool several = places.Count > 1;
        float arrows = several ? (ArrowWidth + 4f) * 2f : 0f;
        bool offer = nearer != null && pickNearer != null;
        float beside = arrows + (offer ? NearestWidth + 4f : 0f);
        Rect name = new(rect.x + captionWidth, rect.y, rect.width - captionWidth - beside, rect.height);
        if (current == null)
        {
            GUI.Label(name, "nowhere yet", CommanderUiTheme.WarningLabel);
        }
        else if (CommanderUiTheme.FitButton(name, new GUIContent($"{CommanderGameAccess.GetUnitLabel(current)}, {level}", "Click to go there."), nameStyle))
        {
            CommanderCameraFollowService.Instance?.StopFollowing();
            CommanderTacticalMapService.Instance?.JumpCameraToPosition(current.GlobalPosition());
        }

        if (offer && CommanderUiTheme.FitButton(
            new Rect(name.xMax + 4f, rect.y, NearestWidth, rect.height),
            new GUIContent("NEAREST", $"{CommanderGameAccess.GetUnitLabel(nearer!)} is nearer to your rally point. Click to order there; the rally point comes along."),
            CommanderUiTheme.Button))
        {
            pickNearer!(nearer!);
            return;
        }

        if (!several)
        {
            return;
        }

        int step = 0;
        if (CommanderUiTheme.Press(new Rect(rect.xMax - (ArrowWidth * 2f) - 4f, rect.y, ArrowWidth, rect.height), new GUIContent("‹", "The one before."), CommanderUiTheme.Button))
        {
            step = -1;
        }

        if (CommanderUiTheme.Press(new Rect(rect.xMax - ArrowWidth, rect.y, ArrowWidth, rect.height), new GUIContent("›", $"The next of {places.Count}."), CommanderUiTheme.Button))
        {
            step = 1;
        }

        if (step != 0)
        {
            pick(places[(Mathf.Max(at, 0) + step + places.Count) % places.Count]);
        }
    }
}
