using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// The landing place under the mouse while the player picks one: whether an aircraft can set down
/// there, why not, the nearest place where it can, and what covers it. Drawn as a red or green ring
/// on the ground.
/// </summary>
internal sealed class CommanderLandingPick
{
    private const float LookSeconds = 0.15f;

    /// <summary>The mouse has to rest this close to its last place before the search starts, which costs far more than one look.</summary>
    private const float RestMeters = 12f;

    private float nextLookAt;
    private bool searched;
    private GlobalPosition searchedFrom;

    internal bool HasSpot { get; private set; }

    internal GlobalPosition Spot { get; private set; }

    internal CommanderLandingGround.Problem Problem { get; private set; }

    /// <summary>The good spot nearest to a bad one, null if there is none in reach or it isn't known yet.</summary>
    internal GlobalPosition? Nearest { get; private set; }

    /// <summary>A known enemy that can shoot at the aircraft where it would land.</summary>
    internal Unit? Threat { get; private set; }

    internal void Clear()
    {
        HasSpot = false;
        searched = false;
        Nearest = null;
        Threat = null;
    }

    /// <summary>Follows the mouse, a few looks a second.</summary>
    internal void Follow(Vector2 screenPosition, float radius, Aircraft? self, FactionHQ hq)
    {
        if (!CommanderScheduler.IsDueRealtime(ref nextLookAt, LookSeconds))
        {
            return;
        }

        if (!CommanderGameAccess.TryRaycastWorldPosition(screenPosition, out GlobalPosition point))
        {
            Clear();
            return;
        }

        bool resting = HasSpot && CommanderGameAccess.ApproximatelyEqual(point, Spot, RestMeters);
        Look(point, radius, self, hq, search: resting);
    }

    /// <summary>Judges one place; with <paramref name="search"/> also looks for the nearest good one.</summary>
    internal void Look(GlobalPosition point, float radius, Aircraft? self, FactionHQ hq, bool search)
    {
        Problem = CommanderLandingGround.Judge(radius, self, ref point);
        Spot = point;
        HasSpot = true;
        if (Problem == CommanderLandingGround.Problem.None)
        {
            searched = false;
            Nearest = null;
        }
        else if (!searched || !CommanderGameAccess.ApproximatelyEqual(searchedFrom, point, RestMeters))
        {
            searched = search;
            searchedFrom = point;
            Nearest = search
                && CommanderLandingGround.TryFindNearest(
                    radius, self, point, CommanderSupplyHeliService.LandingSearchMeters, spot => !hq.IsDropZoneClear(spot), out GlobalPosition found)
                    ? found
                    : null;
        }

        Threat = CommanderAirDefenceMap.FindCovering(hq, Nearest ?? Spot);
    }

    internal void Draw(Camera camera, float radius)
    {
        if (!HasSpot)
        {
            return;
        }

        float ring = CommanderLandingGround.ClearanceFor(radius);
        bool good = Problem == CommanderLandingGround.Problem.None;
        Color here = good && Threat == null ? CommanderUiTheme.Done : CommanderUiTheme.Danger;
        CommanderGroundMarks.DrawRing(camera, Spot, ring, here);
        string cover = Threat != null ? $"Covered by {CommanderGameAccess.GetUnitLabel(Threat)}" : string.Empty;
        CommanderGroundMarks.DrawNote(camera, Spot, ring, good && cover.Length > 0 ? cover : CommanderLandingGround.Describe(Problem), here);
        if (Nearest is not GlobalPosition nearest)
        {
            return;
        }

        Color there = Threat == null ? CommanderUiTheme.Done : CommanderUiTheme.Danger;
        CommanderGroundMarks.DrawRing(camera, nearest, ring, there);
        string away = $"Nearest good spot, {DistanceTo(nearest):0} m away";
        CommanderGroundMarks.DrawNote(camera, nearest, ring, cover.Length > 0 ? $"{away}. {cover}" : away, there);
    }

    internal float DistanceTo(GlobalPosition other)
    {
        return CommanderGameAccess.HorizontalDistance(Spot.ToLocalPosition(), other.ToLocalPosition());
    }
}
