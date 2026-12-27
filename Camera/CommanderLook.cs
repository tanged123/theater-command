using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// How far the view turns this frame, the same in the free view, around a followed unit and aboard one: the
/// game's own look actions, with the speed and inversion of its orbit camera.
/// </summary>
internal static class CommanderLook
{
    /// <summary>The game's orbit camera turns this fast per unit of its look actions, at a sensitivity of 1.</summary>
    private const float DegreesPerSecond = 90f;

    /// <summary>Degrees per unit of the mouse itself, for a game whose look actions are not on the mouse.</summary>
    private const float RawMouseScale = 2f;

    private static bool gameHasLook;

    /// <summary>
    /// Degrees to the right and down, zero unless the order button drags or the look key is held. Read it once
    /// a frame.
    /// </summary>
    internal static Vector2 Read(CameraStateManager cam)
    {
        if (!CommanderRightClick.Turning && !CommanderShortcutInput.IsPressed(CommanderSettings.CameraFreeLook))
        {
            return Vector2.zero;
        }

        Vector2 mouse = new(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y"));
        Vector2 look = new(GameManager.playerInput.GetAxis("Pan View"), GameManager.playerInput.GetAxis("Tilt View"));
        gameHasLook |= look != Vector2.zero && mouse != Vector2.zero;
        Vector2 degrees = gameHasLook || look != Vector2.zero
            ? look * (DegreesPerSecond * Time.unscaledDeltaTime)
            : new Vector2(mouse.x, -mouse.y) * RawMouseScale;
        degrees *= PlayerSettings.viewSensitivity * Mathf.Min(cam.mainCamera.fieldOfView / 20f, 1f);
        if (PlayerSettings.viewInvertPitch)
        {
            degrees.y = -degrees.y;
        }

        return degrees;
    }
}
