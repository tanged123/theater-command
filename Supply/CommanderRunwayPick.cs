using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// Where an aeroplane would land for the point under the mouse: the nearest runway of its side that
/// fits it, drawn as an outline, with the way the vehicles drive from there.
/// </summary>
internal sealed class CommanderRunwayPick
{
    private const float LookSeconds = 0.15f;
    private const float PointRadiusMeters = 15f;
    private const int RouteDashes = 24;

    private float nextLookAt;

    internal bool HasPoint { get; private set; }

    internal GlobalPosition Point { get; private set; }

    /// <summary>Null when no runway fits.</summary>
    internal Airbase? Field { get; private set; }

    /// <summary>A known enemy that can shoot at the aircraft where it would land.</summary>
    internal Unit? Threat { get; private set; }

    internal float DriveMeters => Field == null
        ? 0f
        : CommanderGameAccess.HorizontalDistance(Field.center.position, Point.ToLocalPosition());

    internal static string DistanceLabel(float meters)
    {
        return meters < 1000f ? $"{meters:0} m" : $"{meters / 1000f:0.0} km";
    }

    internal void Clear()
    {
        HasPoint = false;
        Field = null;
        Threat = null;
    }

    /// <summary>Follows the mouse, a few looks a second.</summary>
    internal void Follow(Vector2 screenPosition, AircraftDefinition definition, FactionHQ hq, Airbase? leaving)
    {
        if (!CommanderScheduler.IsDueRealtime(ref nextLookAt, LookSeconds))
        {
            return;
        }

        if (CommanderGameAccess.TryRaycastWorldPosition(screenPosition, out GlobalPosition point))
        {
            Look(point, definition, hq, leaving);
        }
        else
        {
            Clear();
        }
    }

    internal void Look(GlobalPosition point, AircraftDefinition definition, FactionHQ hq, Airbase? leaving)
    {
        HasPoint = true;
        Point = point;
        Field = CommanderAirCommandService.FindUnloadField(hq, definition, point, leaving);
        Threat = Field == null ? null : CommanderAirDefenceMap.FindCovering(hq, Field.center.GlobalPosition());
    }

    internal void Draw(Camera camera, AircraftDefinition definition)
    {
        if (!HasPoint)
        {
            return;
        }

        if (Field == null || CommanderAirCommandService.FindUnloadRunway(definition, Field) is not Airbase.Runway runway)
        {
            CommanderGroundMarks.DrawRing(camera, Point, PointRadiusMeters, CommanderUiTheme.Danger);
            CommanderGroundMarks.DrawNote(camera, Point, PointRadiusMeters, "No other runway of yours is long enough", CommanderUiTheme.Danger);
            return;
        }

        Color color = Threat == null ? CommanderUiTheme.Done : CommanderUiTheme.Danger;
        Vector3 start = runway.Start.position + Vector3.up;
        Vector3 end = runway.End.position + Vector3.up;
        Vector3 side = Vector3.Cross(Vector3.up, end - start).normalized * (runway.GetWidth() * 0.5f);
        CommanderGroundMarks.DrawLine(camera, start - side, end - side, color);
        CommanderGroundMarks.DrawLine(camera, end - side, end + side, color);
        CommanderGroundMarks.DrawLine(camera, end + side, start + side, color);
        CommanderGroundMarks.DrawLine(camera, start + side, start - side, color);

        Vector3 middle = (start + end) * 0.5f;
        string note = Threat != null ? $"Covered by {CommanderGameAccess.GetUnitLabel(Threat)}"
            : runway.OtherAircraftUsingRunway(null) ? "Lands on this runway once it is free"
            : "Lands on this runway";
        CommanderGroundMarks.DrawNote(camera, middle.ToGlobalPosition(), side.magnitude, note, color);

        Vector3 goal = Point.ToLocalPosition() + Vector3.up;
        for (int i = 0; i < RouteDashes; i += 2)
        {
            CommanderGroundMarks.DrawLine(
                camera,
                Vector3.Lerp(middle, goal, i / (float)RouteDashes),
                Vector3.Lerp(middle, goal, (i + 1) / (float)RouteDashes),
                CommanderUiTheme.Accent);
        }

        CommanderGroundMarks.DrawRing(camera, Point, PointRadiusMeters, CommanderUiTheme.Accent);
        CommanderGroundMarks.DrawNote(
            camera, Point, PointRadiusMeters, $"Vehicles drive the rest, {DistanceLabel(DriveMeters)}", CommanderUiTheme.Accent);
    }
}
