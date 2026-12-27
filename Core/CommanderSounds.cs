using HarmonyLib;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// The two sounds the command view makes, both the game's own from its target selection: one when an
/// order is taken, one when it is refused.
/// </summary>
internal static class CommanderSounds
{
    /// <summary>One click can order many units, or be refused by several of them.</summary>
    private const float QuietSeconds = 0.12f;

    private static readonly AccessTools.FieldRef<CombatHUD, AudioClip> SelectSound =
        AccessTools.FieldRefAccess<CombatHUD, AudioClip>("selectSound");

    private static readonly AccessTools.FieldRef<CombatHUD, AudioClip> DeselectSound =
        AccessTools.FieldRefAccess<CombatHUD, AudioClip>("deselectSound");

    private static float quietUntil;

    internal static void Order()
    {
        Play(SelectSound);
    }

    internal static void Refused()
    {
        Play(DeselectSound);
    }

    private static void Play(AccessTools.FieldRef<CombatHUD, AudioClip> sound)
    {
        CombatHUD? hud = SceneSingleton<CombatHUD>.i;
        if (!CommanderSettings.OrderSounds || hud == null || Time.unscaledTime < quietUntil)
        {
            return;
        }

        AudioClip clip = sound(hud);
        if (clip != null)
        {
            quietUntil = Time.unscaledTime + QuietSeconds;
            SoundManager.PlayInterfaceOneShot(clip);
        }
    }
}
