using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// Fewer physics steps a second while the player commands and flies nothing. The game does 60, and
/// makes up for a slow frame with more of them, so late in a large battle the steps themselves take
/// most of the frame. Battles run at the same speed: each step covers a little more time.
/// </summary>
/// <remarks>
/// Flying always gets the game's own steps, and so does a match with other players, whose machines
/// keep to the game's own rate.
/// </remarks>
internal static class CommanderPhysicsSteps
{
    internal const int FewestPerSecond = 30;
    internal const int MostPerSecond = 60;

    private static float gameStep;
    private static float ourStep;

    /// <summary>Sets the length of a step for what the player does now. Called every frame.</summary>
    /// <param name="commanding">Whether the command view is open.</param>
    /// <param name="flying">Whether the player has an aircraft in operation.</param>
    internal static void Follow(bool commanding, bool flying)
    {
        bool alone = GameManager.gameState == GameState.SinglePlayer;
        float now = Time.fixedDeltaTime;
        float game = ourStep > 0f ? gameStep : now;
        float wanted = StepFor(commanding && !flying && alone, CommanderSettings.PhysicsStepsWhileCommanding, game);
        if (Mathf.Approximately(wanted, game))
        {
            Restore();
            return;
        }

        if (Mathf.Approximately(wanted, ourStep))
        {
            return;
        }

        gameStep = game;
        ourStep = wanted;
        Time.fixedDeltaTime = wanted;
        CommanderPlugin.Log.LogInfo($"Physics: {1f / wanted:0} steps a second while commanding, {1f / game:0} otherwise.");
    }

    /// <summary>Gives the game its own steps back, unless something else has changed them since.</summary>
    internal static void Restore()
    {
        if (ourStep <= 0f)
        {
            return;
        }

        if (Mathf.Approximately(Time.fixedDeltaTime, ourStep))
        {
            Time.fixedDeltaTime = gameStep;
        }

        ourStep = 0f;
        CommanderPlugin.Log.LogInfo($"Physics: back to {1f / Time.fixedDeltaTime:0} steps a second.");
    }

    internal static void SelfCheck()
    {
        const float Game = 1f / 60f;
        bool right = Mathf.Approximately(StepFor(true, 40, Game), 1f / 40f)
            && Mathf.Approximately(StepFor(false, 40, Game), Game)
            && Mathf.Approximately(StepFor(true, MostPerSecond, Game), Game)
            && Mathf.Approximately(StepFor(true, 40, 1f / 30f), 1f / 30f);
        if (!right)
        {
            CommanderPlugin.Log.LogError("Self-check: the physics steps while commanding are wrong.");
        }
    }

    /// <summary>The length of a step in seconds: never shorter than the game's own.</summary>
    private static float StepFor(bool fewer, int perSecond, float game)
    {
        return fewer ? Mathf.Max(game, 1f / perSecond) : game;
    }
}
