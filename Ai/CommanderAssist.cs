using System.Collections.Generic;

namespace GroundControlRts;

/// <summary>
/// The assist: the player's own side is run by the same AI commander the other side has, except for what the player does.
/// This holds what the player decided: whether it runs, in which areas, and which units are theirs.
/// </summary>
internal static class CommanderAssist
{
    private static readonly HashSet<PersistentID> Yours = new();

    /// <summary>What the assist can take over, each with its own switch.</summary>
    [System.Flags]
    internal enum Area
    {
        /// <summary>Nothing.</summary>
        None = 0,

        /// <summary>Vehicles, aircraft and ships.</summary>
        Buying = 1,

        /// <summary>Buildings, upgrades and the repair vehicles that put them up.</summary>
        Building = 2,

        /// <summary>What the labs work on.</summary>
        Research = 4,

        /// <summary>Where vehicles go.</summary>
        Ground = 8,

        /// <summary>What aircraft take off for.</summary>
        Air = 16,

        /// <summary>Where ships go.</summary>
        Sea = 32,
    }

    /// <summary>The switch in the top bar.</summary>
    internal static bool On { get => CommanderSettings.AssistOn; set => CommanderSettings.AssistOn = value; }

    internal static bool May(Area area)
    {
        return ((Area)CommanderSettings.AssistAreas & area) == area;
    }

    internal static void Allow(Area area, bool allowed)
    {
        Area areas = (Area)CommanderSettings.AssistAreas;
        CommanderSettings.AssistAreas = (int)(allowed ? areas | area : areas & ~area);
    }

    internal static string NameOf(Area area)
    {
        return area.ToString();
    }

    /// <summary>What the assist is busy with in one area, in a few words.</summary>
    internal static string DoingIn(Area area)
    {
        return string.Empty;
    }

    /// <summary>How many units follow the player's orders and are left alone.</summary>
    internal static int CountYours()
    {
        return Yours.Count;
    }

    internal static void GiveAllBack()
    {
        Yours.Clear();
    }
}
