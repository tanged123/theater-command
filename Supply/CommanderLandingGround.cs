using System;
using System.Reflection;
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

    private static CommanderTreeMap trees = new();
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
    /// ground. <paramref name="aircraft"/> itself never counts as being in the way.
    /// </summary>
    internal static Problem Judge(Aircraft aircraft, ref GlobalPosition spot)
    {
        float clearance = Mathf.Max(aircraft.maxRadius + MarginMeters, MinClearMeters);
        if (GetTrees().HasTreeWithin(spot.x, spot.z, clearance))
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

        if (!CommanderSupplyHeliService.IsFootprintLevel(spot, Mathf.Max(aircraft.maxRadius, 4f)))
        {
            return Problem.Uneven;
        }

        return IsBlocked(aircraft, spot, clearance) ? Problem.Blocked : Problem.None;
    }

    /// <summary>
    /// The good spot nearest to <paramref name="target"/>, searched outward ring by ring.
    /// <paramref name="refuse"/> turns down spots for reasons of the caller's own.
    /// </summary>
    internal static bool TryFindNearest(
        Aircraft aircraft,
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
                if (Judge(aircraft, ref spot) == Problem.None && !refuse(spot))
                {
                    return true;
                }
            }
        }

        spot = default;
        return false;
    }

    /// <summary>
    /// Anything solid that is not terrain: buildings, units, wrecks and debris. The probe sits a
    /// metre off the ground, so neither level terrain nor flat paving counts.
    /// </summary>
    private static bool IsBlocked(Aircraft aircraft, GlobalPosition spot, float clearance)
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
                && hit.GetComponentInParent<Aircraft>() != aircraft)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The map's trees, read once per map from the positions its tree renderers draw. Trees that
    /// were burnt away stay in it, which only sends a landing a little further. Without renderers
    /// (a server without graphics) no spot is turned down for trees.
    /// </summary>
    private static CommanderTreeMap GetTrees()
    {
        DetailRenderer? source = SceneSingleton<DetailRenderer>.i;
        if (ReferenceEquals(source, treesReadFrom))
        {
            return trees;
        }

        treesReadFrom = source;
        trees = new CommanderTreeMap();
        if (source == null || TreeRenderersField?.GetValue(source) is not TreeRenderer[] renderers)
        {
            return trees;
        }

        const int bytesPerTree = ScatterLoad.BYTES_PER_TREE;
        foreach (TreeRenderer renderer in renderers)
        {
            if (renderer == null || renderer.PositionData == null)
            {
                continue;
            }

            byte[] positions = renderer.PositionData.bytes;
            for (int at = 0; at + bytesPerTree <= positions.Length; at += bytesPerTree)
            {
                trees.Add(BitConverter.ToSingle(positions, at), BitConverter.ToSingle(positions, at + 8));
            }
        }

        CommanderPlugin.Log.LogInfo($"Landing spots: trees stand on {trees.CellCount} patches of this map.");
        return trees;
    }
}
