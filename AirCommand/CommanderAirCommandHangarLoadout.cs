using System.Collections.Generic;
using NuclearOption.SavedMission;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// The loadout chosen in NOWT's weapon picker: what the picker may offer, and the choice kept while the window
/// rebuilds its lists.
/// </summary>
internal sealed partial class CommanderAirCommandService
{
    /// <summary>What the picker last gave, and for which aircraft. It outlives a change of task or airfield.</summary>
    private LoadoutPreset? hangarLoadout;
    private AircraftDefinition? hangarLoadoutFor;

    /// <summary>Why the picker may not hang this weapon there: empty when it may, null to leave it out.</summary>
    /// <returns>A few words for the picker's list.</returns>
    internal static string? RefuseWeapon(AirMissionOption option, Airbase? airbase, FactionHQ hq, int setIndex, WeaponMount mount)
    {
        if (setIndex < 0 || setIndex >= option.HardpointSets.Length || IsCargoMount(mount))
        {
            return null;
        }

        HardpointSet set = option.HardpointSets[setIndex];
        if (!WeaponChecker.MountAllowedHardpoint(mount, set))
        {
            return null;
        }

        if (!WeaponChecker.MountAllowedHQ(mount, hq))
        {
            return "Not for your side";
        }

        if (airbase == null)
        {
            return string.Empty;
        }

        if (!WeaponChecker.MountAllowedAirbase(mount, airbase))
        {
            return "Not at this airfield";
        }

        if (WeaponChecker.MountAllowedNuclear(mount, set, airbase, null!, hq))
        {
            return string.Empty;
        }

        int needed = set.hardpoints.Count * mount.ammo;
        return airbase.GetWarheads() < needed ? $"Needs {needed} warheads" : "Not cleared yet";
    }

    /// <summary>The name and the weapons of what the picked aircraft will carry.</summary>
    /// <returns>An empty name when the loadout has none.</returns>
    internal (string Name, string Weapons) DescribeChosenLoadout()
    {
        AirMissionOption? option = SelectedOption;
        return option?.Preset == null
            ? (string.Empty, DescribeCurrentLoadout())
            : (option.Preset.Name, option.Preset.Describe(option.HardpointSets));
    }

    /// <summary>Takes a loadout from the picker, unless another aircraft was picked meanwhile.</summary>
    internal void TakeHangarLoadout(AircraftDefinition definition, Loadout loadout, string name)
    {
        AirMissionOption? option = SelectedOption;
        if (option == null || !ReferenceEquals(option.Definition, definition))
        {
            return;
        }

        hangarLoadout = LoadoutPreset.FromLoadout(name, loadout, option.HardpointSets, custom: false);
        hangarLoadoutFor = definition;
        _ = WearHangarLoadout(option);
    }

    /// <summary>Gives the loadouts saved in this window to NOWT's list, once.</summary>
    internal void HandOverPresets()
    {
        if (CommanderSettings.AirLoadoutPresetsHandedOver || !CommanderLoadoutPanel.Panel.Works)
        {
            return;
        }

        CommanderSettings.AirLoadoutPresetsHandedOver = true;
        LoadCustomPresets();
        if (customPresets.Count == 0)
        {
            return;
        }

        Dictionary<string, string> keys = new();
        foreach (AircraftDefinition aircraft in Encyclopedia.i.aircraft)
        {
            if (aircraft != null)
            {
                keys[GetDefinitionKey(aircraft)] = aircraft.jsonKey;
            }
        }

        int taken = 0;
        foreach (LoadoutPreset preset in customPresets)
        {
            if (keys.TryGetValue(preset.DefinitionKey, out string key)
                && CommanderLoadoutPanel.Adopt(key, preset.Name, preset.MountKeys.ToArray()) == 1)
            {
                taken++;
            }
        }

        CommanderPlugin.Log.LogInfo($"Weapon picker: {taken} of {customPresets.Count} saved loadouts are now in NOWT's list.");
    }

    /// <summary>Puts the picker's loadout back on after the lists were rebuilt.</summary>
    /// <returns>False when there is none for this aircraft.</returns>
    private bool WearHangarLoadout(AirMissionOption option)
    {
        if (hangarLoadout == null || !ReferenceEquals(hangarLoadoutFor, option.Definition))
        {
            return false;
        }

        AdvancedLoadout = false;
        SelectedPresetIndex = -1;
        option.Preset = hangarLoadout;
        nextMunitionsCostAt = 0f;
        nextLaunchWarningAt = 0f;
        return true;
    }

    private void ForgetHangarLoadout()
    {
        hangarLoadout = null;
        hangarLoadoutFor = null;
    }
}
