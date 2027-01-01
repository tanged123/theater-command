using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// The launch site as a building: when it may be built, its pad, and how an AI commander comes to one. What is
/// launched from it is <see cref="CommanderLaunchService"/>.
/// </summary>
internal sealed partial class CommanderEconomyService
{
    /// <summary>The station whose dishes follow the rockets.</summary>
    private static readonly string[] LaunchSitePrefabKeys = { "radarStation1" };

    /// <summary>Whether the upgrades list a research item: not one that comes with a programme of the tech tree and
    /// has nothing standing on it.</summary>
    internal static bool IsTechOffered(CommanderTech tech)
    {
        if (IsForInfantry(tech))
        {
            return CommanderInfantry.Exists;
        }

        if (!GrantedBy.ContainsKey(tech))
        {
            return true;
        }

        for (int i = 0; i < TechCount; i++)
        {
            if (Techs[i].Parent == (int)tech && !GrantedBy.ContainsKey((CommanderTech)i))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Why <paramref name="hq"/> can't build a launch site, or nothing.</summary>
    internal static string GetLaunchSiteBlock(FactionHQ hq)
    {
        if (!CommanderStarFront.IsLinked)
        {
            return "Needs the Star Front mod";
        }

        if (IsProgrammeLocked(hq, CommanderProgramme.LaunchSite))
        {
            return $"Research {CommanderProgrammes.Of(CommanderProgramme.LaunchSite).Name} before building a launch site.";
        }

        return CommanderLaunchService.HasSite(hq) || CountBlueprints(hq, CommanderBuildKind.LaunchSite) > 0
            ? "You have a launch site already"
            : string.Empty;
    }

    private Unit? SpawnLaunchSite(FactionHQ hq, GlobalPosition position, Quaternion rotation)
    {
        if (!CommanderLaunchService.TryFindPadGround(preview, hq, position, out GlobalPosition ground))
        {
            return null;
        }

        Unit? building = SpawnBuilding(hq, position, ResolveDefinition(CommanderBuildKind.LaunchSite), "Launch Site", facing: rotation);
        if (building == null)
        {
            return null;
        }

        if (CommanderLaunchService.Instance?.Open(hq, building, ground) == true)
        {
            return building;
        }

        Despawn(building);
        return null;
    }

    /// <summary>
    /// The price of an AI commander's launch site, 0 while the rung is closed: it waits for the research and for an
    /// economy that can pay for the rockets as well. The assist leaves it to the player, like every superweapon.
    /// </summary>
    private float GetEnemyLaunchSiteCost(FactionHQ hq, out BuildingDefinition? building, out GlobalPosition anchor)
    {
        building = null;
        anchor = default;
        if (CommanderBaseScope.Active
            || GetLaunchSiteBlock(hq).Length > 0
            || (GetIncomePerMinute(hq) < EnemyEnrichmentIncomePerMinute && hq.factionFunds < CommanderLaunchService.SitePrice * EnemyReserveMultiple)
            || !CommanderVictoryService.TryGetHomeBase(hq, out Airbase home)
            || !CommanderGameAccess.IsLandBase(home))
        {
            return 0f;
        }

        building = ResolveDefinition(CommanderBuildKind.LaunchSite);
        anchor = home.center.GlobalPosition();
        return building == null ? 0f : CommanderLaunchService.SitePrice;
    }

    private bool TryBuildEnemyLaunchSite(FactionHQ hq)
    {
        float cost = GetEnemyLaunchSiteCost(hq, out BuildingDefinition? building, out GlobalPosition anchor);
        return cost > 0f
            && TryFindSiteNear(hq, building!, anchor, out GlobalPosition site)
            && CommanderLaunchService.TryFindPadGround(preview, hq, site, out _)
            && QueueEnemyBlueprint(hq, CommanderBuildKind.LaunchSite, building!, null, site, cost, BuildLabel(CommanderBuildKind.LaunchSite));
    }
}
