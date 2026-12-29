using System;
using NuclearOption.SavedMission;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// NOWT's weapon picker, the hangar's list of weapons and ready-made loadouts, opened beside the BUY panel to arm
/// the aircraft that is picked there.
/// </summary>
internal static class CommanderLoadoutPanel
{
    internal static readonly CommanderHangarPanel Panel = new(
        "NOWT.UI.LoadoutPicker",
        "Weapon picker",
        "aircraft are armed in NOWT's weapon picker.",
        "the Buy panel shows its own loadouts.");

    private static OpenCall? open;

    private delegate bool OpenCall(
        AircraftDefinition aircraft,
        FactionHQ side,
        Airbase? from,
        Loadout start,
        float fuel,
        Rect room,
        Func<int, WeaponMount, string?> refuse,
        Func<Loadout, float> price,
        Action<Loadout, float, string> changed,
        Action closed);

    /// <summary>Shows the picker in <paramref name="room"/> (GUI units). False when NOWT can't.</summary>
    internal static bool Open(
        AircraftDefinition aircraft,
        FactionHQ side,
        Airbase? from,
        Loadout start,
        float fuel,
        Rect room,
        Func<int, WeaponMount, string?> refuse,
        Func<Loadout, float> price,
        Action<Loadout, string> changed,
        Action closed)
    {
        open ??= Panel.Find<OpenCall>("Open");
        OpenCall? call = Panel.Works ? open : null;
        return call != null && Panel.Ask(() => call(
            aircraft,
            side,
            from,
            start,
            fuel,
            CommanderHangarPanel.ToPixels(room),
            refuse,
            price,
            (loadout, _, name) => changed(loadout, name),
            closed));
    }

    /// <summary>Gives one loadout saved in this mod to NOWT's list, which the hangar and the picker share.</summary>
    /// <returns>1 when it was saved, 0 when the aircraft has one of that name, -1 when it can't be read.</returns>
    internal static int Adopt(string aircraftKey, string name, string[] weaponKeys)
    {
        Func<string, string, string[], int>? adopt = Panel.Find<Func<string, string, string[], int>>("Adopt");
        return adopt == null ? -1 : Panel.Ask(() => adopt(aircraftKey, name, weaponKeys));
    }
}
