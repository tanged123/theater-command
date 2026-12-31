using System;
using NuclearOption.SavedMission;

namespace GroundControlRts;

internal static class CommanderFeatureGate
{
    /// <summary>The mission tag a map maker sets with the editor's "Theater Command" toggle. A
    /// tag is the one place a mission file keeps a flag of ours through a save, and the mission
    /// picker already lists every tag as a filter.</summary>
    internal const string MissionTag = "Theater Command";

    private static bool initialized;
    private static bool manuallyUnlocked;

    internal static string MissionName { get; private set; } = string.Empty;

    /// <summary>One of the missions this mod ships. The game's own missions are not on the list, and neither
    /// is a custom mission that merely shares a word with one ("Escalation"): other mods run their own
    /// rules there, so a mission has to ask for ours with <see cref="MissionTag"/>.</summary>
    internal static bool IsSupportedMission { get; private set; }

    /// <summary>A custom map made a Ground Control map in the editor. Off inside the editor itself,
    /// where nothing should be paying income or buying armies.</summary>
    internal static bool IsTaggedMission { get; private set; }

    /// <summary>A mission made to be commanded: one of ours, or a custom map made one in the editor.</summary>
    internal static bool IsRtsMission => IsSupportedMission || IsTaggedMission;

    /// <summary>On for the shipped and the tagged missions, by hand, or on every mission once the host's AI
    /// COMMANDERS setting reaches past those: the commander is an advanced service.</summary>
    internal static bool AdvancedFeaturesEnabled =>
        IsRtsMission || manuallyUnlocked || CommanderEnemyCommanderService.CommandersEverywhere;

    internal static void RefreshMission()
    {
        // Read every frame rather than cached with the name: the editor's toggle changes it under the
        // same name, and a scan of half a dozen tags is nothing.
        IsTaggedMission = GameManager.gameState != GameState.Editor && HasTag(MissionManager.CurrentMission);
        CommanderPackRules.SetExactDepots(AdvancedFeaturesEnabled);
        string currentName = MissionManager.CurrentMission?.Name?.Trim() ?? string.Empty;
        if (initialized && string.Equals(MissionName, currentName, StringComparison.Ordinal))
        {
            return;
        }

        MissionName = currentName;
        IsSupportedMission = CommanderMapSettings.IsGroundControlName(currentName);
        manuallyUnlocked = false;
        initialized = true;
    }

    internal static void UnlockAdvancedFeatures()
    {
        manuallyUnlocked = true;
    }

    internal static void ResetSession()
    {
        MissionName = string.Empty;
        IsSupportedMission = false;
        IsTaggedMission = false;
        manuallyUnlocked = false;
        initialized = false;
        CommanderPackRules.SetExactDepots(false);
    }

    internal static bool HasTag(Mission? mission)
    {
        return CommanderMapSettings.HasTag(mission, MissionTag);
    }

    internal static void SetTag(Mission mission, bool on)
    {
        CommanderMapSettings.SetTag(mission, MissionTag, on);
    }
}
