using UnityEngine;

namespace GroundControlRts;

/// <summary>The sign under the top strip that says which unit the camera goes along with, and how to let go.</summary>
internal sealed partial class CommanderOverlayUi
{
    private const float FollowSignHeight = 28f;
    private const float FollowSignPadding = 12f;

    /// <summary>For this long the sign says why the camera let go.</summary>
    private const float FollowEndSeconds = 4f;

    /// <summary>The large map covers the world, so there is nothing to put a name to.</summary>
    private static bool FollowSignShown => CommanderTacticalMapService.Instance?.IsLarge != true
        && CommanderCameraFollowService.Instance is CommanderCameraFollowService camera
        && (camera.Enabled || camera.SecondsSinceLost < FollowEndSeconds);

    private void DrawFollowSign()
    {
        if (!FollowSignShown || Event.current.type != EventType.Repaint)
        {
            return;
        }

        CommanderCameraFollowService camera = CommanderCameraFollowService.Instance!;
        string caption = !camera.Enabled ? camera.LostWords : camera.PovMode ? "VIEW FROM" : "FOLLOWING";
        string key = CommanderKeys.Name(CommanderSettings.CameraCenterFollow.MainKey);
        float captionWidth = CommanderUiTheme.Caption.CalcSize(new GUIContent(caption)).x + 10f;
        float nameWidth = CommanderUiTheme.Label.CalcSize(new GUIContent(camera.TargetName)).x + 2f;
        float hintWidth = camera.Enabled ? KeyHintWidth(key, "LET GO") + 20f : 0f;

        // Between the open side panel and the map, like the selection at the bottom.
        float left = SidePanelRight;
        float right = CommanderUiScale.Width;
        if (CommanderTacticalMapService.Instance != null
            && CommanderTacticalMapService.Instance.TryGetOpenMapRect(out Rect map)
            && map.center.x > CommanderUiScale.Width * 0.5f)
        {
            right = map.x;
        }

        float wanted = captionWidth + nameWidth + hintWidth + (FollowSignPadding * 2f);
        (float x, float width) = CommanderPanelLayout.Between(left, right, wanted, Mathf.Min(wanted, 260f));
        Rect sign = new(x, CommanderPanelLayout.Top, width, FollowSignHeight);
        CommanderUiTheme.DrawStrip(sign);
        CommanderUiTheme.DrawAccentLine(sign);
        float at = sign.x + FollowSignPadding;
        GUI.Label(new Rect(at, sign.y, captionWidth, sign.height), caption, CommanderUiTheme.Caption);
        at += captionWidth;
        nameWidth = Mathf.Min(nameWidth, sign.xMax - FollowSignPadding - hintWidth - at);
        CommanderUiTheme.ClipLineLabel(new Rect(at, sign.y, nameWidth, sign.height), camera.TargetName, CommanderUiTheme.Label);
        if (camera.Enabled)
        {
            DrawKeyHint(at + nameWidth + 20f, sign, key, "LET GO");
        }
    }
}
