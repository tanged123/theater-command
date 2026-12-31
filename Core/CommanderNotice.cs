using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// The one refusal banner: red, in the free middle of the screen, so a refused spawn or repair never looks like a
/// dead button.
/// </summary>
internal static class CommanderNotice
{
    private const float DurationSeconds = 6f;

    private static string text = string.Empty;
    private static float until;

    /// <summary>Something the player asked for did not happen, and this is why.</summary>
    internal static void Fail(string message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return;
        }

        // A refusal the host hits while carrying out a guest's click belongs on the guest's screen.
        if (CommanderNetwork.IsHandlingGuest)
        {
            CommanderNetwork.Reply("notice", message);
            return;
        }

        text = message;
        CommanderSounds.Refused();
        until = Time.unscaledTime + DurationSeconds;
    }

    internal static void Clear()
    {
        text = string.Empty;
        until = 0f;
    }

    /// <param name="top">The first row under the other lines along the top.</param>
    internal static void Draw(float top)
    {
        if (text.Length == 0 || Time.unscaledTime > until)
        {
            return;
        }

        CommanderUiTheme.Ensure();
        string message = text;
        GUIStyle style = CommanderUiTheme.Alert;

        // Between the open windows, not across them, and under the line that says what to click.
        (float x, float width) = CommanderOverlayUi.Instance?.FreeSpan(560f) ?? (20f, CommanderUiScale.Width - 40f);

        // The plate grows to however many lines the message takes.
        float height = CommanderUiTheme.RowHeight(style, width, message, 40f);

        Rect rect = new(x, top, width, height);
        GUI.Box(rect, message, style);
    }
}
