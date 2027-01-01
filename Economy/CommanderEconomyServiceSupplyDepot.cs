using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// The Supply Depot: a building that does nothing but raise its side's ground supply
/// (<see cref="CommanderSupply"/>), by the same amount for each of its three levels. And how an AI commander, or the
/// player's assist, makes room when its supply runs short.
/// </summary>
/// <remarks>
/// It wears the munitions bunker's prefab, but stores nothing: <see cref="IsSupplyDepot"/> keeps it out of the supply
/// stores, the warhead storage and the count of munitions bunkers. The containers in front show its level.
/// </remarks>
internal sealed partial class CommanderEconomyService
{
    internal const float SupplyDepotBuildCost = 150f;

    private const string SupplyDepotName = "Supply Depot";
    private const string SupplyPropsName = "Supply Containers";

    /// <summary>An AI commander makes room once less than this share of a supply is free.</summary>
    private const float ShortSupplyShare = 0.15f;

    /// <summary>The same for one with plenty of money, which can afford to build ahead of its army.</summary>
    private const float ShortSupplyShareRich = 0.3f;

    /// <summary>How long an AI commander waits after it found no place for a supply building.</summary>
    private const float SupplySiteRetrySeconds = 60f;

    private static readonly string[] SupplyDepotPrefabKeys = { "ammunitionBunker" };
    private static readonly string[] AirSupplyPrefabKeys = { "hangar_med" };
    private static readonly string[] SmallAirSupplyPrefabKeys = { "Helipad" };
    private static readonly string[] SupplyContainerPrefabs = { "Container1", "Container2", "Container3", "Container4" };

    /// <summary>What an AI commander looks at, in this order: an army is what every map needs.</summary>
    private static readonly CommanderSupply.Kind[] SupplyOrder = { CommanderSupply.Kind.Ground, CommanderSupply.Kind.Air, CommanderSupply.Kind.Sea };

    private readonly Dictionary<Unit, int> supplyDepotLevels = new();

    /// <summary>Handed to <see cref="CommanderSupply.DepotLevels"/>, and good until its next call.</summary>
    private readonly List<int> supplyLevelScratch = new();

    /// <summary>When a side may look for a site for this kind of supply again. Per kind, or one without a site would block the rest.</summary>
    private readonly Dictionary<(FactionHQ Hq, CommanderSupply.Kind Kind), float> supplySiteRetryAt = new();

    private readonly List<Unit> friendlySupplyDepots = new();

    /// <summary>The player's side's Supply Depots, for the Build window.</summary>
    internal IReadOnlyList<Unit> SupplyDepots => friendlySupplyDepots;

    /// <summary>Any side's Supply Depot, standing or wrecked.</summary>
    internal static bool IsSupplyDepot(Unit? unit)
    {
        return unit != null && Instance != null && Instance.supplyDepotLevels.ContainsKey(unit);
    }

    /// <summary>A building that gives supply and nothing else worth more: what a strike should look for after income.</summary>
    internal static bool IsSupplyTarget(Unit? unit)
    {
        return IsSupplyDepot(unit) || (Instance != null && Instance.IsBuiltNavalDock(unit));
    }

    /// <summary>Cost of taking a Supply Depot from <paramref name="level"/> to the next one.</summary>
    internal static float GetSupplyDepotUpgradeCost(int level)
    {
        return level <= 1 ? 250f : 350f;
    }

    internal int GetSupplyDepotLevel(Unit depot)
    {
        return supplyDepotLevels.TryGetValue(depot, out int level) ? level : 0;
    }

    internal void UpgradeSupplyDepot(Unit depot)
    {
        int level = GetSupplyDepotLevel(depot);
        FactionHQ? hq = CommanderGameAccess.GetLocalHq();
        if (level is <= 0 or >= MaxLevel || hq == null || !ReferenceEquals(depot.NetworkHQ, hq))
        {
            return;
        }

        float cost = GetSupplyDepotUpgradeCost(level);
        if (hq.factionFunds < cost)
        {
            CommandFeed.RaiseMoneyShort();
            StatusText = "Insufficient faction funds for that upgrade.";
            return;
        }

        // The levels are the host's to keep: a guest asks, and the level comes back in the sync.
        if (CommanderNetwork.Forward("upgrade", CommanderNetwork.Id(depot)))
        {
            StatusText = CommanderNetwork.HostHasMod ? "Upgrading." : CommanderNetwork.HostMissingReason;
            return;
        }

        hq.AddFunds(-cost);
        SetSupplyDepotLevel(depot, level + 1);
        StatusText = $"Supply Depot at level {level + 1}: {CommanderSupply.GroundGain(hq, CommanderSupply.SupplyDepotGives * (level + 1))}.";
    }

    /// <summary>Stacks shipping containers either side of the bunker door, one layer per level. Every peer adds its own.</summary>
    private static void AddContainers(Unit depot, int level)
    {
        // The name holds the level, so that a guest's regular sync only touches a depot that changed.
        string name = $"{SupplyPropsName} {level}";
        if (depot.transform.Find(name) != null)
        {
            return;
        }

        for (int below = 1; below <= MaxLevel; below++)
        {
            Transform? old = depot.transform.Find($"{SupplyPropsName} {below}");
            if (old != null)
            {
                Object.Destroy(old.gameObject);
            }
        }

        List<SceneryDefinition>? scenery = Encyclopedia.i != null ? Encyclopedia.i.scenery : null;
        if (scenery == null)
        {
            return;
        }

        List<GameObject> looks = new();
        for (int i = 0; i < scenery.Count; i++)
        {
            GameObject? prefab = scenery[i] != null ? scenery[i].unitPrefab : null;
            if (prefab != null && System.Array.IndexOf(SupplyContainerPrefabs, prefab.name) >= 0 && prefab.TryGetComponent<MeshFilter>(out _))
            {
                looks.Add(prefab);
            }
        }

        if (looks.Count == 0)
        {
            return;
        }

        // Either side of the bunker's door, one container more on each stack per level.
        const float HalfHeight = 1.3f;
        GameObject props = new(name);
        props.transform.SetParent(depot.transform, false);
        for (int side = -1; side <= 1; side += 2)
        {
            Vector3 foot = depot.transform.TransformPoint(new Vector3(side * 11f, 0f, 20.5f));
            GlobalPosition ground = foot.ToGlobalPosition();
            ground = new GlobalPosition(ground.x, CommanderBuildPreview.GetSurfaceY(ground), ground.z);
            for (int layer = 0; layer < level; layer++)
            {
                GameObject look = looks[(layer + side + 1) % looks.Count];
                GameObject part = new("Container");
                part.AddComponent<MeshFilter>().sharedMesh = look.GetComponent<MeshFilter>().sharedMesh;
                part.AddComponent<MeshRenderer>().sharedMaterials = look.GetComponent<MeshRenderer>().sharedMaterials;
                part.transform.SetParent(props.transform, false);
                part.transform.SetPositionAndRotation(
                    ground.ToLocalPosition() + (Vector3.up * (HalfHeight * ((2 * layer) + 1))),
                    depot.transform.rotation * Quaternion.Euler(0f, 90f + (side * 3f) - (layer * 4f), 0f));
            }
        }
    }

    /// <summary>True when an AI commander could use more of a kind and little is left of its supply.</summary>
    private bool IsShortOf(FactionHQ hq, CommanderSupply.Kind kind)
    {
        int limit = CommanderSupply.Limit(hq, kind);
        if (limit <= 0 || CommanderSupply.Free(hq, kind) >= limit * (HasPlenty(hq) ? ShortSupplyShareRich : ShortSupplyShare))
        {
            return false;
        }

        // More supply is no use where another limit already holds the side back.
        return kind switch
        {
            CommanderSupply.Kind.Air => CommanderSettings.AircraftPerSide <= 0 || CommanderUnitCap.CountAircraft(hq) < CommanderSettings.AircraftPerSide,
            CommanderSupply.Kind.Sea => GetNavalDockLevel(hq) > 0,
            _ => !CommanderSupply.IsAtMost(hq, kind) && (!CommanderUnitCap.Enabled || CommanderUnitCap.CountUnits(hq) < CommanderUnitCap.Cap),
        };
    }

    private Unit? SpawnSupplyDepot(FactionHQ hq, GlobalPosition position, Quaternion rotation)
    {
        Unit? depot = SpawnBuilding(hq, position, ResolveDefinition(CommanderBuildKind.SupplyDepot), SupplyDepotName, facing: rotation);
        if (depot == null)
        {
            return null;
        }

        // Emptied first: from the next line on nothing counts it as a store any more.
        CommanderSupplyStoreService.Instance?.EmptyNewStore(depot);
        SetSupplyDepotLevel(depot, 1);
        return depot;
    }

    private void SetSupplyDepotLevel(Unit depot, int level)
    {
        supplyDepotLevels[depot] = level;
        AddContainers(depot, level);
    }

    /// <summary>The level of each Supply Depot a side has standing.</summary>
    private IReadOnlyList<int> CollectSupplyDepotLevels(FactionHQ hq)
    {
        supplyLevelScratch.Clear();
        foreach (KeyValuePair<Unit, int> entry in supplyDepotLevels)
        {
            if (entry.Key != null && !entry.Key.disabled && ReferenceEquals(entry.Key.NetworkHQ, hq))
            {
                supplyLevelScratch.Add(entry.Value);
            }
        }

        return supplyLevelScratch;
    }

    /// <summary>
    /// What an AI commander does next about a supply that runs short: a building it can level up first, then a new one.
    /// The plan and <see cref="GetEnemyBuildReserve"/> ask the same question, so what is saved is what is spent.
    /// </summary>
    /// <remarks>A hired base commander leaves it alone: the supply belongs to the whole side.</remarks>
    private bool TryPlanSupply(FactionHQ hq, out SupplyPlan plan)
    {
        plan = default;
        if (CommanderBaseScope.Active && !CommanderBaseScope.WholeSide)
        {
            return false;
        }

        for (int i = 0; i < SupplyOrder.Length; i++)
        {
            CommanderSupply.Kind kind = SupplyOrder[i];
            if (IsShortOf(hq, kind) && (TryPlanSupplyUpgrade(hq, kind, out plan) || TryPlanSupplyBuilding(hq, kind, out plan)))
            {
                return true;
            }
        }

        return false;
    }

    private bool TryPlanSupplyUpgrade(FactionHQ hq, CommanderSupply.Kind kind, out SupplyPlan plan)
    {
        Dictionary<Unit, int>? levels = kind switch
        {
            CommanderSupply.Kind.Ground => supplyDepotLevels,
            CommanderSupply.Kind.Sea => dockLevels,
            _ => null,
        };

        plan = default;
        if (levels == null)
        {
            return false;
        }

        foreach (KeyValuePair<Unit, int> entry in levels)
        {
            if (entry.Key == null || entry.Key.disabled || entry.Value >= MaxLevel || !ReferenceEquals(entry.Key.NetworkHQ, hq))
            {
                continue;
            }

            float cost = kind == CommanderSupply.Kind.Ground ? GetSupplyDepotUpgradeCost(entry.Value) : GetNavalDockUpgradeCost(entry.Value);
            if (plan.Upgrade == null || cost < plan.Cost)
            {
                plan = new SupplyPlan(kind, cost, entry.Key, CommanderBuildKind.None, null);
            }
        }

        return plan.Upgrade != null;
    }

    private bool TryPlanSupplyBuilding(FactionHQ hq, CommanderSupply.Kind kind, out SupplyPlan plan)
    {
        plan = default;
        if (!HasAnyBlueprintRoom(hq) || (supplySiteRetryAt.TryGetValue((hq, kind), out float retryAt) && Time.time < retryAt))
        {
            return false;
        }

        Encyclopedia? known = Encyclopedia.i;
        switch (kind)
        {
            case CommanderSupply.Kind.Ground when CountBlueprints(hq, CommanderBuildKind.SupplyDepot) == 0:
                plan = new SupplyPlan(kind, SupplyDepotBuildCost, null, CommanderBuildKind.SupplyDepot, ResolveDefinition(CommanderBuildKind.SupplyDepot));
                break;
            case CommanderSupply.Kind.Sea when CountBlueprints(hq, CommanderBuildKind.NavalDock) == 0 && !HasGivenUpOnDock(hq):
                plan = new SupplyPlan(kind, NavalDockBuildCost, null, CommanderBuildKind.NavalDock, ResolveDefinition(CommanderBuildKind.NavalDock));
                break;
            case CommanderSupply.Kind.Air when known != null && known.buildings != null:
                // The hangar gives four times what a pad does; a side that can't pay for one takes the pad.
                BuildingDefinition? hangar = FindBuilding(known, AirSupplyPrefabKeys);
                BuildingDefinition? pad = FindBuilding(known, SmallAirSupplyPrefabKeys);
                BuildingDefinition? chosen = hangar != null && (pad == null || hq.factionFunds >= GetStructureCost(hangar)) ? hangar : pad;
                if (chosen != null && !IsStructureUnderway(hq, hangar) && !IsStructureUnderway(hq, pad))
                {
                    plan = new SupplyPlan(kind, GetStructureCost(chosen), null, CommanderBuildKind.Structure, chosen);
                }

                break;
        }

        return plan.Definition != null;
    }

    private bool IsStructureUnderway(FactionHQ hq, BuildingDefinition? definition)
    {
        for (int i = 0; definition != null && i < constructionSites.Count; i++)
        {
            if (ReferenceEquals(constructionSites[i].Hq, hq) && ReferenceEquals(constructionSites[i].Definition, definition))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>What an AI commander saves for its next supply, 0 while it has enough.</summary>
    private float GetEnemySupplyCost(FactionHQ hq)
    {
        return TryPlanSupply(hq, out SupplyPlan plan) ? plan.Cost : 0f;
    }

    private bool TryRaiseEnemySupply(FactionHQ hq)
    {
        if (!TryPlanSupply(hq, out SupplyPlan plan))
        {
            return false;
        }

        if (plan.Upgrade != null)
        {
            if (!CommanderGameAccess.TrySpend(hq, plan.Cost))
            {
                return false;
            }

            if (plan.Kind == CommanderSupply.Kind.Ground)
            {
                SetSupplyDepotLevel(plan.Upgrade, GetSupplyDepotLevel(plan.Upgrade) + 1);
            }
            else
            {
                dockLevels[plan.Upgrade]++;
            }

            CommanderSupply.ReadAgain(hq);
            CommanderPlugin.Log.LogInfo(
                $"Enemy commander ({hq.faction.name}) upgraded {CommanderGameAccess.GetUnitLabel(plan.Upgrade)} for more supply, with {CommanderSupply.Describe(hq, plan.Kind)} in use.");
            return true;
        }

        // The price is held back above; looking for a site before it is there would only cost frame time.
        if (hq.factionFunds < BuildPriceFor(hq, plan.Cost))
        {
            return false;
        }

        bool queued = plan.Building == CommanderBuildKind.NavalDock ? TryBuildEnemyNavalDock(hq) : TryQueueSupplyBuilding(hq, plan);
        if (queued)
        {
            CommanderPlugin.Log.LogInfo($"Enemy commander ({hq.faction.name}) builds for more supply, with {CommanderSupply.Describe(hq, plan.Kind)} in use.");
        }
        else
        {
            supplySiteRetryAt[(hq, plan.Kind)] = Time.time + SupplySiteRetrySeconds;
        }

        return queued;
    }

    /// <summary>At the home base first, then at any other land base that is not being taken.</summary>
    private bool TryQueueSupplyBuilding(FactionHQ hq, SupplyPlan plan)
    {
        string label = plan.Building == CommanderBuildKind.Structure ? GetStructureLabel(plan.Definition!) : BuildLabel(plan.Building);
        Airbase? home = CommanderVictoryService.TryGetHomeBase(hq, out Airbase found) ? found : null;
        if (home != null && TryQueueAt(home))
        {
            return true;
        }

        foreach (Airbase airbase in hq.GetAirbases())
        {
            if (airbase != null && !ReferenceEquals(airbase, home) && TryQueueAt(airbase))
            {
                return true;
            }
        }

        return false;

        bool TryQueueAt(Airbase airbase)
        {
            return !airbase.disabled
                && CommanderGameAccess.IsLandBase(airbase)
                && !CommanderCaptureService.IsBeingCaptured(airbase)
                && TryFindSiteNear(hq, plan.Definition!, airbase.center.GlobalPosition(), out GlobalPosition site)
                && QueueEnemyBlueprint(hq, plan.Building, plan.Definition, null, site, plan.Cost, label);
        }
    }

    /// <summary>One step towards more supply: a building to level up, or one to build.</summary>
    private readonly struct SupplyPlan
    {
        internal SupplyPlan(CommanderSupply.Kind kind, float cost, Unit? upgrade, CommanderBuildKind building, BuildingDefinition? definition)
        {
            Kind = kind;
            Cost = cost;
            Upgrade = upgrade;
            Building = building;
            Definition = definition;
        }

        internal CommanderSupply.Kind Kind { get; }

        internal float Cost { get; }

        internal Unit? Upgrade { get; }

        internal CommanderBuildKind Building { get; }

        internal BuildingDefinition? Definition { get; }
    }
}
