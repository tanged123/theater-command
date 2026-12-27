using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// How long an enemy's mark over the world stays after the side lost sight of the unit, and how strong it is meanwhile.
/// </summary>
/// <remarks>
/// A mark that went away with the sighting came back at full strength with the next one, so contacts at the edge of
/// detection blinked. The mark now waits, dimmed, where the unit was last seen, as the game's own map does with its symbols.
/// </remarks>
internal static class CommanderContactMemory
{
    /// <summary>How long a unit counts as seen after its last sighting, for its mark to be at full strength.</summary>
    internal const float SeenSeconds = 5f;

    /// <summary>From here on the unit can no longer be selected, and its mark is at its dimmest.</summary>
    internal const float LostSeconds = 8f;

    private const float MovingMemorySeconds = 60f;
    private const float FadeAwaySeconds = 5f;
    private const float DimStrength = 0.4f;

    /// <summary>Whether a contact that was last seen this long ago still has a mark. A building doesn't move, so its place stays true.</summary>
    internal static bool Keeps(Unit unit, float age)
    {
        return age <= MemorySeconds(unit is Building, unit is Missile);
    }

    /// <summary>How strong the mark is, from 0 to 1.</summary>
    internal static float StrengthOf(Unit unit, float age)
    {
        return Strength(age, MemorySeconds(unit is Building, unit is Missile));
    }

    internal static void SelfCheck()
    {
        float moving = MemorySeconds(building: false, missile: false);
        float building = MemorySeconds(building: true, missile: false);
        float missile = MemorySeconds(building: false, missile: true);
        if (!Mathf.Approximately(Strength(SeenSeconds, moving), 1f)
            || !Mathf.Approximately(Strength(LostSeconds, moving), DimStrength)
            || !Mathf.Approximately(Strength(moving, moving), 0f)
            || !Mathf.Approximately(Strength(3600f, building), DimStrength)
            || !Mathf.Approximately(Strength(missile, missile), 0f))
        {
            CommanderPlugin.Log.LogError("Self-check: the marks of lost contacts have the wrong strength.");
        }
    }

    private static float MemorySeconds(bool building, bool missile)
    {
        return building ? float.PositiveInfinity : missile ? LostSeconds : MovingMemorySeconds;
    }

    private static float Strength(float age, float memory)
    {
        float dimmed = Mathf.Lerp(1f, DimStrength, Mathf.InverseLerp(SeenSeconds, LostSeconds, age));
        float left = float.IsPositiveInfinity(memory) ? 1f : Mathf.Clamp01((memory - age) / Mathf.Min(FadeAwaySeconds, memory - SeenSeconds));
        return Mathf.Min(dimmed, left);
    }
}
