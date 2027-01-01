using System;
using NuclearOption.SavedMission;
using UnityEngine;

namespace GroundControlRts;

/// <summary>NOWT's cargo panel, the one from its hangar, opened beside the BUY panel to load a transport.</summary>
internal static class CommanderCargoPanel
{
    internal static readonly CommanderHangarPanel Panel = new(
        "NOWT.UI.CargoPicker",
        "Cargo panel",
        "transports are loaded in NOWT's cargo panel.",
        "the Buy panel shows its own list of loads.");

    private static OpenCall? open;

    private delegate bool OpenCall(
        AircraftDefinition aircraft,
        FactionHQ side,
        Airbase? from,
        Loadout start,
        Rect room,
        Func<int, UnitDefinition, string?> refuse,
        Func<UnitDefinition, float> price,
        Action<Loadout> changed,
        Action closed);

    /// <summary>Shows the panel in <paramref name="room"/> (GUI units). False when NOWT can't.</summary>
    internal static bool Open(
        AircraftDefinition aircraft,
        FactionHQ side,
        Airbase? from,
        Loadout start,
        Rect room,
        Func<int, UnitDefinition, string?> refuse,
        Func<UnitDefinition, float> price,
        Action<Loadout> changed,
        Action closed)
    {
        open ??= Panel.Find<OpenCall>("Open");
        OpenCall? call = Panel.Works ? open : null;
        return call != null && Panel.Ask(() => call(aircraft, side, from, start, CommanderHangarPanel.ToPixels(room), refuse, price, changed, closed));
    }
}
