using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using HarmonyLib;
using NuclearOption.Effects;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// Judges whether a helicopter or tiltrotor can set down on a spot, and finds the nearest spot
/// where it can. The base game's own search asks for one thing, the slope at a single point, and
/// tries points at random; this looks at the whole footprint and at what stands on it.
/// </summary>
internal static class CommanderLandingGround
{
    private const float MarginMeters = 6f;
    private const float MinClearMeters = 15f;
    private const float RingStepMeters = 15f;

    private static readonly Collider[] Hits = new Collider[32];
    private static readonly FieldInfo? TreeRenderersField = AccessTools.Field(typeof(DetailRenderer), "treeRenderers");

    private static Task<CommanderTreeMap> trees = Task.FromResult(new CommanderTreeMap());
    private static DetailRenderer? treesReadFrom;

    /// <summary>Why a spot is no good, in the order the cheap checks run.</summary>
    internal enum Problem
    {
        None,
        Trees,
        Runway,
        Blueprint,
        Water,
        Uneven,
        Blocked,
    }

    /// <summary>
    /// The first problem with landing here. <paramref name="spot"/> comes back at the height of the
    /// ground.
    /// </summary>
    /// <param name="radius">Half the aircraft's largest dimension, <c>Unit.maxRadius</c>.</param>
    /// <param name="self">The aircraft, if it flies already: it is never in its own way.</param>
    /// <param name="spot">The place to look at.</param>
    internal static Problem Judge(float radius, Aircraft? self, ref GlobalPosition spot)
    {
        float clearance = ClearanceFor(radius);
        if (ReadTrees().Result.HasTreeWithin(spot.x, spot.z, clearance))
        {
            return Problem.Trees;
        }

        if (CommanderBuildPreview.IsOnAirfieldSurface(spot, clearance))
        {
            return Problem.Runway;
        }

        if (CommanderBuildPreview.IsOnBlueprint(spot, clearance))
        {
            return Problem.Blueprint;
        }

        spot = CommanderGameAccess.SnapToTerrain(spot);
        if (CommanderGameAccess.IsBelowSeaLevel(spot))
        {
            return Problem.Water;
        }

        if (!CommanderSupplyHeliService.IsFootprintLevel(spot, Mathf.Max(radius, 4f)))
        {
            return Problem.Uneven;
        }

        return IsBlocked(self, spot, clearance) ? Problem.Blocked : Problem.None;
    }

    /// <summary>How far around the middle of the spot nothing may stand.</summary>
    internal static float ClearanceFor(float radius)
    {
        return Mathf.Max(radius + MarginMeters, MinClearMeters);
    }

    /// <summary><c>Unit.maxRadius</c> of an aircraft that isn't built yet.</summary>
    internal static float RadiusOf(AircraftDefinition definition)
    {
        return Mathf.Max(definition.length, definition.width, definition.height) * 0.5f;
    }

    /// <summary>The problem in the words the player reads.</summary>
    internal static string Describe(Problem problem)
    {
        return problem switch
        {
            Problem.Trees => "Trees in the way",
            Problem.Runway => "On a runway or taxiway",
            Problem.Blueprint => "A building goes up here",
            Problem.Water => "Water",
            Problem.Uneven => "Not level enough",
            Problem.Blocked => "Something stands here",
            _ => "Good spot",
        };
    }

    /// <summary>
    /// The good spot nearest to <paramref name="target"/>, searched outward ring by ring.
    /// <paramref name="refuse"/> turns down spots for reasons of the caller's own.
    /// </summary>
    internal static bool TryFindNearest(
        float radius,
        Aircraft? self,
        GlobalPosition target,
        float maxDistance,
        Predicate<GlobalPosition> refuse,
        out GlobalPosition spot)
    {
        for (float ring = 0f; ring <= maxDistance; ring += RingStepMeters)
        {
            int points = ring > 0f ? Mathf.CeilToInt(2f * Mathf.PI * ring / RingStepMeters) : 1;
            for (int i = 0; i < points; i++)
            {
                float angle = 2f * Mathf.PI * i / points;
                spot = new GlobalPosition(
                    target.x + (Mathf.Sin(angle) * ring), target.y, target.z + (Mathf.Cos(angle) * ring));
                if (Judge(radius, self, ref spot) == Problem.None && !refuse(spot))
                {
                    return true;
                }
            }
        }

        spot = default;
        return false;
    }

    /// <summary>
    /// The map's trees, read once per map from the positions its tree renderers draw. Trees that
    /// were burnt away stay in it, which only sends a landing a little further. Without renderers
    /// (a server without graphics) no spot is turned down for trees.
    /// </summary>
    /// <remarks>
    /// Sorting them into cells takes about 0.14 s on the game's maps, so it runs beside the game. The air
    /// service calls this every frame, which starts it with the mission, long before anyone looks for a spot.
    /// </remarks>
    internal static Task<CommanderTreeMap> ReadTrees()
    {
        DetailRenderer? source = SceneSingleton<DetailRenderer>.i;
        if (ReferenceEquals(source, treesReadFrom))
        {
            return trees;
        }

        treesReadFrom = source;
        trees = Task.FromResult(new CommanderTreeMap());
        if (source == null || TreeRenderersField?.GetValue(source) is not TreeRenderer[] renderers)
        {
            return trees;
        }

        // Unity hands out its data on the main thread only.
        List<byte[]> data = new(renderers.Length);
        foreach (TreeRenderer renderer in renderers)
        {
            if (renderer == null || renderer.PositionData == null)
            {
                continue;
            }

            data.Add(renderer.PositionData.bytes);
        }

        trees = Task.Run(() => SortIntoCells(data));
        return trees;
    }

    /// <summary>
    /// Anything solid that is not terrain: buildings, units, wrecks and debris. The probe sits a
    /// metre off the ground, so neither level terrain nor flat paving counts.
    /// </summary>
    private static bool IsBlocked(Aircraft? self, GlobalPosition spot, float clearance)
    {
        int hits = Physics.OverlapSphereNonAlloc(
            spot.ToLocalPosition() + (Vector3.up * (clearance + 1f)),
            clearance,
            Hits,
            ~PhysicsLayers.ExclusionZonesMask,
            QueryTriggerInteraction.Ignore);
        for (int i = 0; i < hits; i++)
        {
            Collider hit = Hits[i];
            if (hit != null
                && (GameAssets.i == null || hit.sharedMaterial != GameAssets.i.terrainMaterial)
                && (self == null || hit.GetComponentInParent<Aircraft>() != self))
            {
                return true;
            }
        }

        return false;
    }

    private static CommanderTreeMap SortIntoCells(List<byte[]> data)
    {
        const int bytesPerTree = ScatterLoad.BYTES_PER_TREE;
        CommanderTreeMap map = new();
        foreach (byte[] positions in data)
        {
            for (int at = 0; at + bytesPerTree <= positions.Length; at += bytesPerTree)
            {
                map.Add(BitConverter.ToSingle(positions, at), BitConverter.ToSingle(positions, at + 8));
            }
        }

        CommanderPlugin.Log.LogInfo($"Landing spots: trees stand on {map.CellCount} patches of this map.");
        return map;
    }
}
