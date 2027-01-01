using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// What stands round a rocket at a launch site: a concrete pad, a lattice tower with three arms and a red light, and a
/// row of fuel tanks. All of it is put together from pieces the game ships with every map, so every machine in a match
/// builds the same one by itself.
/// </summary>
/// <remarks>
/// The pieces are looks and colliders only. Shots, aircraft and vehicles meet something solid, but nothing here can be
/// destroyed: what ends the launches is the rocket or the building beside it. Everything hangs under the pad's own
/// object and goes away with it. The arms have no collider, because the rocket climbs past them.
/// </remarks>
internal static class CommanderLaunchPadModel
{
    /// <summary>Half the width of the concrete, which is the clear ground a launch site needs beside it.</summary>
    internal const float HalfWidth = 22f;

    /// <summary>The most the ground under the concrete may rise from one side to the other.</summary>
    internal const float MaxRise = 4f;

    /// <summary>How far the top of the concrete is above the highest ground under it.</summary>
    internal const float Lift = 0.6f;

    private const string SlabPiece = "Platform_flat";
    private const string TowerPiece = "Truss1";
    private const string LightPiece = "TowerCrane";
    private const string TankPiece = "fuelContainer10000";

    /// <summary>Deep enough to reach the lowest ground that <see cref="MaxRise"/> allows.</summary>
    private const float SlabDepth = 6f;

    private const float TowerX = -14f;
    private const float TowerWidth = 7f;
    private const float ArmWidth = 3f;
    private const float ArmLength = 5.6f;
    private const float TankSpacing = 5.2f;
    private const float LightSize = 2.5f;

    private static readonly float[] ArmHeights = { 30f, 58f, 86f };

    /// <summary>Builds everything under <paramref name="pad"/>, with the top of the concrete at the rocket's foot.</summary>
    /// <param name="pad">The pad's own object, which stands upright.</param>
    /// <param name="footDepth">How far the rocket's foot is below it.</param>
    internal static void Build(Transform pad, float footDepth)
    {
        Transform root = new GameObject("Launch pad").transform;
        root.SetParent(pad, false);
        root.localPosition = Vector3.down * footDepth;

        GameObject? tower = Find(TowerPiece);
        bool complete = AddBox(root, "Concrete", Find(SlabPiece), new Vector3(0f, -SlabDepth * 0.5f, 0f), new Vector3(HalfWidth * 2f, SlabDepth, HalfWidth * 2f));
        float height = 0f;
        for (int section = 0; section < 2 && tower != null; section++)
        {
            float length = SizeOf(tower).y;
            complete &= AddBox(root, "Tower", tower, new Vector3(TowerX, height + (length * 0.5f), 0f), new Vector3(TowerWidth, length, TowerWidth));
            height += length;
        }

        foreach (float at in ArmHeights)
        {
            float middle = TowerX + ((TowerWidth + ArmLength) * 0.5f);
            Transform? arm = AddLook(root, "Arm", tower, new Vector3(middle, at, 0f), new Vector3(ArmWidth, ArmLength, ArmWidth));
            if (arm != null)
            {
                arm.localRotation = Quaternion.Euler(0f, 0f, 90f);
            }
        }

        GameObject? tank = Find(TankPiece);
        for (int i = 0; i < 4 && tank != null; i++)
        {
            Vector3 size = SizeOf(tank);
            complete &= AddBox(root, "Fuel tank", tank, new Vector3(-8f + (i * TankSpacing), size.y * 0.5f, HalfWidth - 5f), size);
        }

        complete &= AddLight(root, new Vector3(TowerX, height + 1f, 0f));
        if (!complete || tower == null || tank == null)
        {
            CommanderPlugin.Log.LogWarning("Launch pad: a piece of it is missing from this version of the game, so it stands without that.");
        }
    }

    /// <summary>
    /// The height for the top of the concrete at <paramref name="middle"/>, or false where the ground is too uneven for
    /// it or falls into the sea.
    /// </summary>
    internal static bool TryLevel(GlobalPosition middle, out GlobalPosition top)
    {
        float lowest = float.MaxValue;
        float highest = float.MinValue;
        for (int x = -1; x <= 1; x++)
        {
            for (int z = -1; z <= 1; z++)
            {
                GlobalPosition ground = CommanderGameAccess.SnapToTerrain(
                    new GlobalPosition(middle.x + (x * HalfWidth), middle.y, middle.z + (z * HalfWidth)));
                lowest = Mathf.Min(lowest, ground.y);
                highest = Mathf.Max(highest, ground.y);
                if (CommanderGameAccess.IsBelowSeaLevel(ground))
                {
                    top = middle;
                    return false;
                }
            }
        }

        top = new GlobalPosition(middle.x, highest + Lift, middle.z);
        return highest - lowest <= MaxRise;
    }

    /// <summary>A piece stretched to <paramref name="size"/>, solid.</summary>
    private static bool AddBox(Transform root, string name, GameObject? piece, Vector3 middle, Vector3 size)
    {
        Transform? part = AddLook(root, name, piece, middle, size);
        if (part == null)
        {
            return false;
        }

        Bounds bounds = part.GetComponent<MeshFilter>().sharedMesh.bounds;
        part.gameObject.layer = PhysicsLayers.Statics;
        BoxCollider box = part.gameObject.AddComponent<BoxCollider>();
        box.center = bounds.center;
        box.size = bounds.size;
        return true;
    }

    /// <summary>A piece's looks alone, stretched to <paramref name="size"/> with its middle at <paramref name="middle"/>.</summary>
    private static Transform? AddLook(Transform root, string name, GameObject? piece, Vector3 middle, Vector3 size)
    {
        if (piece == null)
        {
            return null;
        }

        Mesh mesh = piece.GetComponent<MeshFilter>().sharedMesh;
        Vector3 own = mesh.bounds.size;
        GameObject part = new(name);
        part.AddComponent<MeshFilter>().sharedMesh = mesh;
        part.AddComponent<MeshRenderer>().sharedMaterials = piece.GetComponent<MeshRenderer>().sharedMaterials;
        part.transform.SetParent(root, false);
        part.transform.localScale = new Vector3(size.x / own.x, size.y / own.y, size.z / own.z);
        part.transform.localPosition = middle - Vector3.Scale(mesh.bounds.center, part.transform.localScale);
        return part.transform;
    }

    /// <summary>The red light that blinks on the game's own tower crane.</summary>
    private static bool AddLight(Transform root, Vector3 place)
    {
        GameObject? crane = Find(LightPiece);
        MeshLightSettings? light = crane != null ? crane.GetComponentInChildren<MeshLightSettings>(true) : null;
        if (light == null)
        {
            return false;
        }

        GameObject copy = Object.Instantiate(light.gameObject, root, false);
        copy.transform.localPosition = place;
        copy.transform.localRotation = Quaternion.identity;
        copy.transform.localScale = Vector3.one * LightSize;
        return true;
    }

    private static Vector3 SizeOf(GameObject piece)
    {
        return piece.GetComponent<MeshFilter>().sharedMesh.bounds.size;
    }

    private static GameObject? Find(string prefabName)
    {
        Encyclopedia? book = Encyclopedia.i;
        return book == null ? null : Find(book.scenery, prefabName) ?? Find(book.otherUnits, prefabName);
    }

    private static GameObject? Find<T>(List<T>? definitions, string prefabName)
        where T : UnitDefinition
    {
        for (int i = 0; definitions != null && i < definitions.Count; i++)
        {
            GameObject? prefab = definitions[i] != null ? definitions[i].unitPrefab : null;
            if (prefab != null && prefab.name == prefabName
                && prefab.TryGetComponent(out MeshFilter filter) && filter.sharedMesh != null && prefab.TryGetComponent<MeshRenderer>(out _))
            {
                return prefab;
            }
        }

        return null;
    }
}
