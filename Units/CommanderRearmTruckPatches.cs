using HarmonyLib;

namespace GroundControlRts;

/// <summary>
/// A human side's munitions truck goes where it is ordered and stays there
/// (<see cref="CommanderRepairService.TamedTrucks"/>): no rearm mission, no drive back to restock.
/// Units still rearm from it by the base game's own request polling.
/// A truck the mission keeps (<see cref="CommanderMissionUnits"/>) never starts on such work, on either side: the
/// game's first step stops it, or sends it to a random spot near its spawn, and its waypoint is lost.
/// </summary>
[HarmonyPatch]
internal static class CommanderRearmTruckPatches
{
    [HarmonyPatch(typeof(RearmVehicleAI), nameof(RearmVehicleAI.AssignMission))]
    [HarmonyPatch(typeof(RearmVehicleAI), "RearmVehicleAI_OnRearmProcessed")]
    [HarmonyPrefix]
    internal static bool HoldTamedTruckPrefix(RearmVehicleAI __instance)
    {
        return (CommanderRepairService.TamedTrucks.Count == 0 || !CommanderRepairService.TamedTrucks.Contains(__instance))
            && !CommanderMissionUnits.Keeps(__instance.GetComponent<Unit>());
    }

    [HarmonyPatch(typeof(RearmVehicleAI), "RearmVehicleAI_OnInitialize")]
    [HarmonyPrefix]
    internal static bool KeepOnRoutePrefix(GroundVehicle ___vehicle, Rearmer ___rearmer)
    {
        // The mission's own trucks appear while the map loads, maybe before this frame's look at its tags.
        CommanderFeatureGate.RefreshMission();
        if (!CommanderMissionUnits.Keeps(___vehicle))
        {
            return true;
        }

        ___rearmer.AvailableForMission = false;
        return false;
    }
}
