using System;
using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// Marks every base that can be taken, and the player's own while someone is taking them, in the 3D
/// view and on the map. The colour says whose it is. The name shows where it helps: near the mouse, close
/// to the camera, on the full map, and always while the base is changing hands.
/// </summary>
internal static class CommanderBaseMarkers
{
    private const float CloseMeters = 12000f;
    private const float HoverRadius = 42f;
    private const float ProgressWidth = 72f;

    private static readonly Color NeutralColor = new(1f, 0.86f, 0.25f, 0.95f);
    private static readonly Color HostileColor = new(1f, 0.48f, 0.28f, 0.95f);
    private static readonly Color CapturingColor = new(0.35f, 1f, 0.5f, 0.98f);
    private static readonly Color LosingColor = new(1f, 0.3f, 0.3f, 0.98f);

    /// <summary>What a base name can do without on a map, longest first.</summary>
    private static readonly string[] Endings =
    {
        " International Airport",
        " General Aviation",
        " Airport",
        " Airbase",
        " Air Base",
        " Airfield",
        " Highway Strip",
    };

    private static readonly List<CommanderCaptureService.CaptureTarget> Targets = new();
    private static readonly Dictionary<string, string> ShortNames = new();
    private static readonly HashSet<string> TakenNames = new();
    private static int namedBases = -1;

    internal static void Draw(Camera camera, bool sceneHidden)
    {
        CommanderCaptureService? capture = CommanderCaptureService.Instance;
        if (capture == null)
        {
            return;
        }

        FactionHQ? localHq = CommanderGameAccess.GetLocalHq();
        if (localHq != null)
        {
            foreach (Airbase airbase in localHq.GetAirbases())
            {
                DrawOwn(camera, sceneHidden, airbase);
            }
        }

        capture.CopyDiscoveredTargets(Targets);
        for (int i = 0; i < Targets.Count; i++)
        {
            DrawTarget(camera, sceneHidden, Targets[i], localHq);
        }
    }

    /// <summary>
    /// The name without "General Aviation" and the like, unless that would make two bases read the same.
    /// </summary>
    internal static string ShortName(string name)
    {
        if (namedBases != FactionRegistry.airbaseLookup.Count)
        {
            RefreshShortNames();
        }

        if (!ShortNames.TryGetValue(name, out string shortName))
        {
            // Another map with as many bases as the last one. A name that is still missing stays as it is.
            RefreshShortNames();
            shortName = ShortNames.TryGetValue(name, out string found) ? found : name;
            ShortNames[name] = shortName;
        }

        return shortName;
    }

    private static string Shorten(string name)
    {
        for (int i = 0; i < Endings.Length; i++)
        {
            if (name.Length > Endings[i].Length && name.EndsWith(Endings[i], StringComparison.OrdinalIgnoreCase))
            {
                return name.Substring(0, name.Length - Endings[i].Length);
            }
        }

        return name;
    }

    private static void RefreshShortNames()
    {
        ShortNames.Clear();
        TakenNames.Clear();
        namedBases = FactionRegistry.airbaseLookup.Count;
        foreach (KeyValuePair<string, Airbase> entry in FactionRegistry.airbaseLookup)
        {
            string name = CommanderCaptureService.GetAirbaseLabel(entry.Value);
            string shortName = Shorten(name);
            ShortNames[name] = TakenNames.Add(shortName) ? shortName : name;
        }
    }

    private static void DrawTarget(Camera camera, bool sceneHidden, CommanderCaptureService.CaptureTarget target, FactionHQ? localHq)
    {
        float progress = target.CaptureProgress;
        if (progress <= 0.005f)
        {
            DrawBase(camera, sceneHidden, target.HoldPoint, target.Label, target.HeldByOther ? HostileColor : NeutralColor, string.Empty, 0f);
            return;
        }

        // A stalemate in the ring stands still; everything else is a bar that moves.
        bool ours = target.IsCapturedBy(localHq);
        string step = CommanderCapturePatches.IsContested(target.Airbase?.capture) ? "Contested"
            : !ours ? "Enemy is taking it"
            : target.Neutralising ? "Driving them out"
            : "Capturing";
        DrawBase(camera, sceneHidden, target.HoldPoint, target.Label, ours ? CapturingColor : LosingColor, step, progress);
    }

    /// <summary>One of the player's own bases, only while the enemy drains it. The bar fills towards the moment it is lost.</summary>
    private static void DrawOwn(Camera camera, bool sceneHidden, Airbase airbase)
    {
        if (airbase == null || airbase.center == null)
        {
            return;
        }

        float grip = CommanderCaptureService.GetOwnerGrip(airbase);
        if (grip >= 0.995f)
        {
            return;
        }

        string step = CommanderCapturePatches.IsContested(airbase.capture) ? "Contested"
            : CommanderCapturePatches.IsRecovering(airbase.capture) ? "Recovering"
            : "Being captured";
        DrawBase(camera, sceneHidden, airbase.center.GlobalPosition(), CommanderCaptureService.GetAirbaseLabel(airbase), LosingColor, step, 1f - grip);
    }

    private static void DrawBase(Camera camera, bool sceneHidden, GlobalPosition position, string name, Color color, string step, float progress)
    {
        Vector2 mouse = CommanderUiScale.ScreenToGui(Input.mousePosition);
        bool busy = step.Length > 0;
        if (!sceneHidden && CommanderWorldMarkerRenderer.TryGetScenePoint(camera, position, out Vector2 scenePoint))
        {
            bool named = busy
                || (scenePoint - mouse).sqrMagnitude <= HoverRadius * HoverRadius
                || FastMath.InRange(camera.transform.position.ToGlobalPosition(), position, CloseMeters);
            DrawAt(scenePoint, named ? ShortName(name) : string.Empty, color, 30f, step, progress);
        }

        CommanderTacticalMapService? map = CommanderTacticalMapService.Instance;
        if (DynamicMap.mapMaximized && map != null && map.TryWorldToMapScreen(position, out Vector2 mapScreen))
        {
            Vector2 mapPoint = CommanderUiScale.ScreenToGui(mapScreen);
            bool named = busy || !map.IsOpen || (mapPoint - mouse).sqrMagnitude <= HoverRadius * HoverRadius;
            DrawAt(mapPoint, named ? ShortName(name) : string.Empty, color, 20f, step, progress);
        }
    }

    private static void DrawAt(Vector2 point, string name, Color color, float size, string step, float progress)
    {
        CommanderUiTheme.DrawWorldMarker(point, name, color, size);
        if (step.Length == 0)
        {
            return;
        }

        float y = point.y + (size * 0.5f) + 4f;
        CommanderUiTheme.DrawBar(new Rect(point.x - (ProgressWidth * 0.5f), y, ProgressWidth, 4f), progress, color);
        CommanderUiTheme.DrawWorldLabel(new Vector2(point.x, y + 24f), $"{step}, {Mathf.RoundToInt(Mathf.Clamp01(progress) * 100f)}%", color);
    }
}
