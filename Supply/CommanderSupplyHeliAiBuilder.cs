using System;
using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

/// <summary>The door the enemy commander's builder and squad deliveries need into the SUPPLY RUN window.</summary>
internal sealed partial class CommanderSupplyHeliService
{
    /// <summary>
    /// An AI faction's builder delivery: a rotary airframe with a Jackknife in its bay, launched off <paramref name="destination"/> when
    /// that field can fly it, the cheapest that has room for one, lands at <paramref name="lz"/> and unloads it, the same landing run the
    /// SUPPLY RUN window sends, more reliable than slinging a builder. Run as that faction, so the options, the price and
    /// the spawn are its own; the player's own selection in the window is put back afterwards.
    /// Null when no airframe on its fields carries a Jackknife, else what the window would have said.
    /// </summary>
    internal string? LaunchAiBuilderRun(FactionHQ hq, Airbase destination, GlobalPosition lz)
    {
        return LaunchAiRun(hq, destination, lz, SelectJackknifeCargo, cheapestFirst: true);
    }

    /// <summary>
    /// An AI faction's squads of soldiers, flown to <paramref name="lz"/> and landed there, up to
    /// <paramref name="most"/> of one kind for no more than <paramref name="budget"/>. Otherwise like
    /// <see cref="LaunchAiBuilderRun"/>.
    /// </summary>
    internal string? LaunchAiSquadRun(FactionHQ hq, Airbase destination, GlobalPosition lz, float budget, int most)
    {
        return LaunchAiRun(hq, destination, lz, option => SelectSquadCargo(option, hq, budget, most), cheapestFirst: false);
    }

    /// <summary>One Jackknife in the first bay that offers one, every other bay empty.</summary>
    private static bool SelectJackknifeCargo(CargoAircraftOption option)
    {
        bool picked = false;
        foreach (CargoSlotOption slot in option.CargoSlots)
        {
            int index = picked ? -1 : slot.Mounts.FindIndex(IsJacknifeCargo);
            slot.Select(index);
            picked |= index >= 0;
        }

        return picked;
    }

    /// <summary>Squads of one kind in the first bay that takes any, every other bay empty: the kind that takes a base
    /// fastest for its price, with some chance so that it isn't always the same.</summary>
    private static bool SelectSquadCargo(CargoAircraftOption option, FactionHQ hq, float budget, int most)
    {
        bool picked = false;
        foreach (CargoSlotOption slot in option.CargoSlots)
        {
            WeaponMount? best = null;
            float bestScore = 0f;
            for (int i = 0; i < slot.Mounts.Count && !picked; i++)
            {
                UnitDefinition[] cargo = GetMountCargo(slot.Mounts[i]);
                if (cargo.Length != 1 || !CommanderInfantry.IsSquad(cargo[0]) || CommanderEconomyService.IsResearchLocked(hq, cargo[0]))
                {
                    continue;
                }

                float price = GetMountCargoCost(slot.Mounts[i]);
                float score = cargo[0].captureStrength * cargo[0].captureStrength / Mathf.Max(1f, price) * UnityEngine.Random.Range(0.6f, 1.4f);
                if (price <= budget && score > bestScore)
                {
                    bestScore = score;
                    best = slot.Mounts[i];
                }
            }

            if (best != null)
            {
                int affordable = Mathf.Max(1, Mathf.FloorToInt(budget / Mathf.Max(0.1f, GetMountCargoCost(best))));
                best = FillBay(option.HardpointSets[slot.HardpointIndex], best, Mathf.Min(most, affordable));
                picked = true;
            }

            slot.Load(best);
        }

        return picked;
    }

    private static void ClearCargoSelection(CargoAircraftOption option)
    {
        foreach (CargoSlotOption slot in option.CargoSlots)
        {
            slot.Clear();
        }
    }

    /// <summary>One flight with the first helicopter that <paramref name="load"/> finds a load for.</summary>
    private string? LaunchAiRun(FactionHQ hq, Airbase destination, GlobalPosition lz, Func<CargoAircraftOption, bool> load, bool cheapestFirst)
    {
        string? result = null;

        // The refresh below builds every option anew, which would empty the bays the player is loading.
        List<CargoAircraftOption> keptOptions = new(aircraftOptions);
        int keptAircraft = SelectedAircraftIndex;
        Airbase? keptAirbase = SelectedAirbase;
        string keptStatus = statusText;
        bool keptAirdrop = airdropDelivery;
        CommanderNetwork.RunAs(hq, () =>
        {
            RefreshOptions();
            List<CargoAircraftOption> candidates = new(aircraftOptions);
            if (cheapestFirst)
            {
                candidates.Sort((a, b) => a.Definition.value.CompareTo(b.Definition.value));
            }

            foreach (CargoAircraftOption option in candidates)
            {
                if (result != null)
                {
                    break;
                }

                if (!option.Rotary || !load(option))
                {
                    continue;
                }

                SelectAircraft(aircraftOptions.IndexOf(option));
                Airbase? field = null;
                float nearest = float.MaxValue;
                foreach (AirbaseOption airbase in airbaseOptions)
                {
                    float distance = airbase.Ready
                        ? FastMath.Distance(airbase.Airbase.center.GlobalPosition(), destination.center.GlobalPosition())
                        : float.MaxValue;
                    if (distance < nearest)
                    {
                        nearest = distance;
                        field = airbase.Airbase;
                    }
                }

                if (field == null)
                {
                    ClearCargoSelection(option);
                    continue;
                }

                SelectedAirbase = field;
                result = LaunchSelectedLandingRun(lz);
                ClearCargoSelection(option);
            }
        });

        aircraftOptions.Clear();
        aircraftOptions.AddRange(keptOptions);
        SelectAircraft(keptAircraft);
        SelectedAirbase = keptAirbase;
        statusText = keptStatus;
        airdropDelivery = keptAirdrop;
        return result;
    }

    /// <summary>The selected airframe, cargo and field flown as a landing run onto one point, the
    /// click on the map the window waits for answered at once.</summary>
    private string LaunchSelectedLandingRun(GlobalPosition target)
    {
        airdropDelivery = false;
        BeginSelectedCargoRun();
        PendingTargetSelection? selection = pendingTargetSelection;
        if (selection == null)
        {
            return statusText;
        }

        pendingTargetSelection = null;
        selection.Targets.Add(target);
        SpawnCargoRun(
            selection.Aircraft,
            selection.Loadout,
            selection.CargoLabel,
            selection.Airbase,
            selection.HighTerrainClearance,
            selection.TerrainClearanceMeters,
            selection.Airdrop,
            selection.SupportSummary,
            selection.UseOtherAirfields,
            selection.Targets,
            selection.FollowRoads);
        return "launched with " + selection.CargoLabel;
    }
}
