using System.Diagnostics.CodeAnalysis;
using BepInEx;
using HarmonyLib;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// The BepInEx entry point: installs the Harmony patches, runs the load-time self-checks and adds
/// the <see cref="CommanderModeController"/> that is the RTS mode itself.
/// </summary>
[BepInPlugin(PluginInfo.Guid, PluginInfo.Name, PluginInfo.Version)]
[BepInIncompatibility(PluginInfo.OriginalGuid)]
[BepInDependency(CommanderFactionsBridge.PluginId, BepInDependency.DependencyFlags.SoftDependency)]
[SuppressMessage("Usage", "CA2243:Attribute string literals should parse correctly", Justification = "A BepInEx plugin GUID is a reverse-DNS name, not a System.Guid; changing it renames the player's config file.")]
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "Unity owns a plugin's lifetime; OnDestroy unpatches Harmony.")]
public sealed class CommanderPlugin : BaseUnityPlugin
{
    private Harmony? harmony;
    private CommanderModeController? modeController;
    private CommanderLog? log;

    internal static CommanderPlugin? Instance { get; private set; }

    internal static CommanderLog Log => Instance!.log ??= new CommanderLog(Instance.Logger);

    internal bool IsCommanderModeActive => modeController != null && modeController.IsActive;

    /// <inheritdoc cref="CommanderModeController.PlaceMarkers"/>
    internal void PlaceMarkers()
    {
        modeController?.PlaceMarkers();
    }

    /// <inheritdoc cref="CommanderModeController.GroupMapMarks"/>
    internal void GroupMapMarks(DynamicMap map)
    {
        modeController?.GroupMapMarks(map);
    }

    /// <summary>Overwatch's radio and names go on while the player commands without an aircraft.</summary>
    internal void KeepOverwatchOnAir()
    {
        if (harmony != null)
        {
            CommanderOverwatch.KeepOnAir(harmony);
        }
    }

    internal void EndCommanderModeForLocalAircraft(Aircraft aircraft)
    {
        modeController?.EndForLocalAircraftSpawn(aircraft);
    }

    private void Awake()
    {
        Instance = this;
        CommanderSettings.Initialize(Config);
        if (!CommanderSettings.ModEnabled)
        {
            Log.LogInfo($"{PluginInfo.Name} {PluginInfo.Version} is disabled in configuration. No patches were installed.");
            return;
        }

        CommanderSymbols.LoadAll();
        harmony = new Harmony(PluginInfo.Guid);
        harmony.PatchAll();

        CommanderNetwork.Initialize();
        CommanderPriceProfile.Initialize();
        CommanderMissionInstaller.InstallShippedMissions();
        CommanderServiceRegistryCheck.Run();
        CommanderScheduler.SelfCheck();
        CommanderOverwatch.SelfCheck();
        CommanderAlertBook.SelfCheck();
        CommanderContactMemory.SelfCheck();
        CommanderMarkDistance.SelfCheck();
        CommanderMarkCamera.SelfCheck();
        CommanderBlockRow.SelfCheck();
        CommanderSiteNames.SelfCheck();
        CommanderNetwork.SelfCheck();
        CommanderEnemyCommanderService.SelfCheck();
        CommanderEconomyService.SelfCheck();
        CommanderPriceProfile.SelfCheck();
        CommanderCaptureService.SelfCheck();
        CommanderBuildPreview.SelfCheck();
        CommanderCameraTuning.SelfCheck();
        CommanderSupplyStoreService.SelfCheck();
        CommanderSupply.SelfCheck();
        CommanderAirCommandService.SelfCheck();
        CommanderTerrainRouteService.SelfCheck();
        CommanderRepairRatePatches.SelfCheck();
        CommanderDraftService.SelfCheck();
        CommanderUnitBanService.SelfCheck();
        CommanderPingService.SelfCheck();
        CommanderFactionsBridge.Hook();
        CommanderMapSettings.SelfCheck();
        CommanderMissionUnits.SelfCheck();
        CommanderPhysicsSteps.SelfCheck();
        CommanderScreenCover.SelfCheck();
        modeController = gameObject.AddComponent<CommanderModeController>();
        Log.LogInfo($"{PluginInfo.Name} {PluginInfo.Version} loaded.");
    }

    private void OnDestroy()
    {
        if (harmony != null)
        {
            harmony.UnpatchSelf();
            harmony = null;
        }

        Instance = null;
    }
}
