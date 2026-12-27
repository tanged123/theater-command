using System;
using System.Collections.Generic;
using NuclearOption.SavedMission;
using UnityEngine;

namespace GroundControlRts;

internal sealed partial class CommanderSupplyHeliService
{
    /// <summary>Between the units of one bay in a key. No unit key contains it, and neither presets nor the network split on it.</summary>
    private const char LoadSeparator = '+';

    /// <summary>
    /// Rapid Dragon's missile pallets are units only on paper: a human's cargo drop turns them into
    /// missiles, and a run flown by this mod would drop an empty box.
    /// </summary>
    private const string MissilePalletKeyStart = "MissilePallet_";

    // The UI selects a payload: one stand-in mount for each bay and list of units. Only the original
    // bay, with those units in it, goes into the game's loadout.
    private static readonly Dictionary<(WeaponMount, string), WeaponMount> Choices = new();
    private static readonly Dictionary<WeaponMount, WeaponMount> Bays = new();

    // What each bay can take by the match's rules, banned units included: a ban can come in the middle of a match.
    private static readonly Dictionary<HardpointSet, List<WeaponMount>> BayChoices = new();
    private static bool bayChoicesWithEvents;

    internal static bool IsPayloadChoice(WeaponMount? mount)
    {
        return mount != null && Bays.ContainsKey(mount);
    }

    internal static WeaponMount OriginalBay(WeaponMount choice)
    {
        return Bays[choice];
    }

    internal static Loadout.Mount AirStore(WeaponMount? mount)
    {
        return IsPayloadChoice(mount)
            ? LoadedBay(mount!) : Loadout.Mount.FromWeaponMountSafe(mount!);
    }

    internal static string AirStoreKey(Loadout.Mount slot)
    {
        string key = slot.WeaponMount?.jsonKey ?? string.Empty;
        return slot.CargoLoad?.CarriedUnits.Count > 0
            ? key + ":" + string.Join(LoadSeparator.ToString(), slot.CargoLoad.CarriedUnits)
            : key;
    }

    internal static string ChoiceKey(WeaponMount mount)
    {
        return IsPayloadChoice(mount)
            ? Bays[mount].jsonKey + ":" + LoadKey(MountCargo[mount]) : mount.jsonKey;
    }

    internal static WeaponMount? ResolveAirStore(HardpointSet set, string key)
    {
        if (string.IsNullOrEmpty(key) || set?.weaponOptions == null)
        {
            return null;
        }

        foreach (WeaponMount mount in set.weaponOptions)
        {
            if (mount == null)
            {
                continue;
            }

            if (mount.jsonKey == key)
            {
                return mount;
            }

            if (IsRuntimeCargoMount(mount) && key.StartsWith(mount.jsonKey + ":", StringComparison.Ordinal)
                && TryReadLoad(key.Substring(mount.jsonKey.Length + 1), out List<UnitDefinition> cargo)
                && FitsBay(set, cargo))
            {
                return PayloadChoice(mount, cargo);
            }
        }

        return null;
    }

    /// <summary>
    /// Whether the game would load these units into this bay in this order. The same sums as
    /// <c>UnitCargo.TryAddUnit</c>, which skips a unit that doesn't fit without a word, so a load that
    /// passes here arrives whole.
    /// </summary>
    internal static bool FitsBay(HardpointSet set, IReadOnlyList<UnitDefinition> units)
    {
        CargoLimits limits = new(set.dimensions, set.massLimit);
        RectPacker floor = new(limits.dimensions.x, limits.dimensions.z);
        float mass = 0f;
        for (int i = 0; i < units.Count; i++)
        {
            UnitDefinition unit = units[i];
            if (!CanDeliver(unit)
                || !CargoManagerUI.AllowedAndFits(limits, mass, unit)
                || !floor.Insert(unit.width, unit.length).HasValue)
            {
                return false;
            }

            mass += unit.mass;
        }

        return true;
    }

    /// <summary>
    /// Whether a transport the mod flies can put this unit on the ground: vehicles and containers
    /// roll off the ramp or fall under a parachute. The game also fits small boats into a hold.
    /// </summary>
    internal static bool CanDeliver(UnitDefinition? unit)
    {
        return !CommanderUnitBanService.IsBanned(unit) && CanUnload(unit);
    }

    /// <summary>The same bay with one unit more, or null when it doesn't fit beside what is aboard.</summary>
    internal static WeaponMount? WithOneMore(HardpointSet set, WeaponMount? load, WeaponMount added)
    {
        // Another kind of bay on the same hardpoint is a different load, not room for more.
        List<UnitDefinition> units = new();
        if (load != null && Bays[load] == Bays[added])
        {
            units.AddRange(MountCargo[load]);
        }

        units.AddRange(MountCargo[added]);
        return FitsBay(set, units) ? PayloadChoice(Bays[added], units) : null;
    }

    /// <summary>As many of this load's units as the bay holds, up to <paramref name="limit"/> times.</summary>
    internal static WeaponMount FillBay(HardpointSet set, WeaponMount load, int limit)
    {
        WeaponMount filled = load;
        for (int i = 1; i < limit; i++)
        {
            WeaponMount? more = WithOneMore(set, filled, load);
            if (more == null)
            {
                break;
            }

            filled = more;
        }

        return filled;
    }

    /// <summary>Mass aboard and the most this bay carries, in kilograms.</summary>
    internal static (float Mass, float Limit) GetBayMass(HardpointSet set, WeaponMount? load)
    {
        float mass = 0f;
        if (load != null)
        {
            foreach (UnitDefinition unit in GetMountCargo(load))
            {
                mass += unit.mass;
            }
        }

        return (mass, set.massLimit);
    }

    internal static List<WeaponMount> GetCargoMounts(HardpointSet? set)
    {
        if (set?.weaponOptions == null)
        {
            return new List<WeaponMount>();
        }

        if (bayChoicesWithEvents != MissionManager.AllowEventContent)
        {
            bayChoicesWithEvents = MissionManager.AllowEventContent;
            BayChoices.Clear();
        }

        if (!BayChoices.TryGetValue(set, out List<WeaponMount>? all))
        {
            BayChoices[set] = all = FindCargoMounts(set);
        }

        return all.FindAll(static choice => !Array.Exists(MountCargo[choice], CommanderUnitBanService.IsBanned));
    }

    /// <summary>Works out the bays of every aircraft, one at a time, so that Buy opens without a pause.</summary>
    internal static IEnumerable<bool> PrepareCargoMounts()
    {
        foreach (AircraftDefinition definition in CommanderDefinitions.All<AircraftDefinition>())
        {
            Aircraft? aircraft = definition != null && definition.unitPrefab != null ? definition.unitPrefab.GetComponent<Aircraft>() : null;
            HardpointSet[]? sets = aircraft != null && aircraft.weaponManager != null ? aircraft.weaponManager.hardpointSets : null;
            for (int i = 0; i < (sets?.Length ?? 0); i++)
            {
                GetCargoMounts(sets![i]);
                yield return true;
            }
        }
    }

    /// <summary>Whether everything in the bay falls under a parachute.</summary>
    internal static bool CargoMountSupportsAirdrop(WeaponMount mount)
    {
        UnitDefinition[] cargo = GetMountCargo(mount);
        return cargo.Length > 0 && Array.TrueForAll(cargo, HasParachute);
    }

    /// <summary>The game's own answer, except that it says yes for every container, also one without a parachute.</summary>
    internal static bool HasParachute(UnitDefinition unit)
    {
        return unit.IsAirdroppable
            && (unit.unitPrefab.GetComponent<Unit>() is not Container container || (ContainerParachuteField?.GetValue(container) as GameObject) != null);
    }

    /// <summary>
    /// Why this transport may not load the unit: null when it isn't cargo at all, empty when it may.
    /// </summary>
    internal static string? RefuseCargo(CargoAircraftOption aircraft, UnitDefinition unit)
    {
        return !CanDeliver(unit) ? null
            : !aircraft.Rotary && !HasParachute(unit) ? "No parachute"
            : string.Empty;
    }

    /// <summary>The bays as they are loaded now, as a loadout with nothing else in it.</summary>
    internal static Loadout GetLoads(CargoAircraftOption aircraft)
    {
        Loadout loadout = CreateEmptyLoadout(aircraft.HardpointSets.Length);
        foreach (CargoSlotOption slot in aircraft.CargoSlots)
        {
            if (slot.SelectedMount != null)
            {
                loadout.mounts[slot.HardpointIndex] = AirStore(slot.SelectedMount);
            }
        }

        return loadout;
    }

    /// <summary>How many units are aboard, what they weigh, and which they are.</summary>
    internal static (int Loads, float Mass, string Text) DescribeLoads(CargoAircraftOption aircraft)
    {
        List<UnitDefinition> units = new();
        foreach (CargoSlotOption slot in aircraft.CargoSlots)
        {
            if (slot.SelectedMount != null)
            {
                units.AddRange(GetMountCargo(slot.SelectedMount));
            }
        }

        float mass = 0f;
        foreach (UnitDefinition unit in units)
        {
            mass += unit.mass;
        }

        return (units.Count, mass, DescribeLoad(units));
    }

    /// <summary>Whether a transport could put this unit down, bans aside.</summary>
    private static bool CanUnload(UnitDefinition? unit)
    {
        return unit?.unitPrefab != null
            && !unit.jsonKey.StartsWith(MissilePalletKeyStart, StringComparison.Ordinal)
            && unit.unitPrefab.GetComponent<Unit>() is GroundVehicle or Container;
    }

    private static List<WeaponMount> FindCargoMounts(HardpointSet set)
    {
        List<WeaponMount> result = new();
        CargoLimits limits = new(set.dimensions, set.massLimit);
        for (int i = 0; i < set.weaponOptions.Count; i++)
        {
            WeaponMount? mount = set.weaponOptions[i];
            if (!IsRuntimeCargoMount(mount))
            {
                continue;
            }

            foreach (UnitDefinition cargo in Encyclopedia.Lookup.Values)
            {
                // Whether it fits is a few comparisons, so it is asked before what the unit is.
                if (cargo == null || !CargoManagerUI.AllowedAndFits(limits, 0f, cargo) || !CanUnload(cargo))
                {
                    continue;
                }

                WeaponMount choice = PayloadChoice(mount!, new[] { cargo });
                if (!result.Contains(choice))
                {
                    result.Add(choice);
                }
            }
        }

        result.Sort(CompareLoads);
        return result;
    }

    private static CargoAircraftOption? CreateAircraftOption(AircraftDefinition? definition)
    {
        if (definition?.unitPrefab == null || definition.aircraftParameters == null)
        {
            return null;
        }

        Aircraft? aircraft = definition.unitPrefab.GetComponent<Aircraft>();
        if (aircraft == null || aircraft.weaponManager == null)
        {
            return null;
        }

        // Any airframe the base game will fly on AI and that carries a cargo mount, not helicopters
        // only. A fixed-wing transport — including one a mod added, since the roster comes from
        // Resources rather than a name table — delivers by airdrop instead of by landing, which is
        // what CommanderSupplyHeliLz.cs flies for it. VTOLs are still out: Pilot has no AI state
        // for them at all, so one would drop out of the sky the moment it spawned.
        bool rotary = HasHeloPilot(aircraft);
        if (!rotary && !CommanderAirCommandService.CanAiFly(definition))
        {
            return null;
        }

        HardpointSet[] hardpointSets = aircraft.weaponManager.hardpointSets;
        if (hardpointSets == null || hardpointSets.Length == 0)
        {
            return null;
        }

        Loadout baseline = FindBaselineLoadout(definition, hardpointSets.Length);
        List<CargoSlotOption> cargoSlots = new();

        for (int setIndex = 0; setIndex < hardpointSets.Length; setIndex++)
        {
            HardpointSet? hardpointSet = hardpointSets[setIndex];
            List<WeaponMount> mounts = GetCargoMounts(hardpointSet);
            if (mounts.Count == 0)
            {
                continue;
            }

            string slotLabel = !string.IsNullOrWhiteSpace(hardpointSet!.name)
                ? hardpointSet.name
                : $"Cargo {setIndex + 1}";
            bool combinedBay = IsCombinedCargoBay(hardpointSets, setIndex, slotLabel);
            cargoSlots.Add(new CargoSlotOption(setIndex, slotLabel, mounts, combinedBay));
        }

        if (cargoSlots.Count == 0)
        {
            return null;
        }

        return new CargoAircraftOption(
            definition,
            GetAircraftLabel(definition),
            cargoSlots,
            baseline,
            hardpointSets,
            rotary);
    }

    private static bool IsCombinedCargoBay(HardpointSet[] sets, int setIndex, string label)
    {
        if (label.IndexOf("combined", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return true;
        }

        int cargoConflicts = 0;
        for (int i = 0; i < sets.Length; i++)
        {
            if (i != setIndex && sets[i]?.weaponOptions?.Exists(IsRuntimeCargoMount) == true && SetsConflict(sets, setIndex, i))
            {
                cargoConflicts++;
            }
        }

        return cargoConflicts >= 2;
    }

    private static Loadout FindBaselineLoadout(AircraftDefinition definition, int hardpointCount)
    {
        StandardLoadout[]? standardLoadouts = definition.aircraftParameters.StandardLoadouts;
        if (standardLoadouts != null)
        {
            for (int i = 0; i < standardLoadouts.Length; i++)
            {
                Loadout? loadout = standardLoadouts[i]?.loadout;
                if (loadout?.mounts?.Count == hardpointCount)
                {
                    return CloneLoadout(loadout);
                }
            }
        }

        Loadout empty = new();
        for (int i = 0; i < hardpointCount; i++)
        {
            empty.mounts.Add(NuclearOption.SavedMission.Loadout.Mount.FromWeaponMountSafe(null!));
        }

        return empty;
    }

    private static Loadout BuildSelectedCargoLoadout(
        CargoAircraftOption aircraft,
        Airbase airbase,
        FactionHQ hq,
        bool includeEcm,
        bool includeCountermeasures,
        bool fillRemaining,
        out int cargoCount,
        out string cargoLabel,
        out string supportSummary)
    {
        Loadout loadout = CreateEmptyLoadout(aircraft.HardpointSets.Length);
        List<string> labels = new();
        cargoCount = 0;
        for (int i = 0; i < aircraft.CargoSlots.Count; i++)
        {
            CargoSlotOption slot = aircraft.CargoSlots[i];
            WeaponMount? mount = slot.SelectedMount;
            if (mount == null)
            {
                continue;
            }

            PlaceCargoAndClearNonCargo(loadout, aircraft.HardpointSets, slot.HardpointIndex, mount);
            cargoCount += Mathf.Max(aircraft.HardpointSets[slot.HardpointIndex].hardpoints?.Count ?? 0, 1) * GetMountCargo(mount).Length;
            labels.Add(GetCargoLabel(mount, string.Empty));
        }

        cargoLabel = labels.Count == 1 ? labels[0] : $"{cargoCount} cargo loads";

        bool ecmAdded = !includeEcm || LoadoutContains(loadout, mount => mount.info?.jammer == true);
        bool countermeasureAdded = !includeCountermeasures || LoadoutContains(loadout, mount => mount.countermeasure);
        if (!ecmAdded)
        {
            ecmAdded = TryAddSupportMount(loadout, aircraft.HardpointSets, airbase, hq, mount => mount.info?.jammer == true);
        }

        if (!countermeasureAdded)
        {
            countermeasureAdded = TryAddSupportMount(loadout, aircraft.HardpointSets, airbase, hq, mount => mount.countermeasure);
        }

        if (fillRemaining)
        {
            FillRemainingMounts(loadout, aircraft.HardpointSets, airbase, hq);
        }

        supportSummary = $"ECM={(includeEcm ? (ecmAdded ? "added" : "unavailable") : "off")}, CM={(includeCountermeasures ? (countermeasureAdded ? "added" : "unavailable") : "off")}, fillRest={fillRemaining}";
        return loadout;
    }

    private static Loadout CreateEmptyLoadout(int hardpointCount)
    {
        Loadout loadout = new();
        for (int i = 0; i < hardpointCount; i++)
        {
            loadout.mounts.Add(NuclearOption.SavedMission.Loadout.Mount.FromWeaponMountSafe(null!));
        }

        return loadout;
    }

    private static bool LoadoutContains(Loadout loadout, Predicate<WeaponMount> predicate)
    {
        for (int i = 0; i < loadout.mounts.Count; i++)
        {
            WeaponMount? mount = loadout.mounts[i].WeaponMount;
            if (mount != null && predicate(mount))
            {
                return true;
            }
        }

        return false;
    }

    private static bool TryAddSupportMount(
        Loadout loadout,
        HardpointSet[] sets,
        Airbase airbase,
        FactionHQ hq,
        Predicate<WeaponMount> predicate)
    {
        List<(int Index, WeaponMount Mount)> candidates = new();
        List<WeaponMount> available = new();
        for (int i = 0; i < sets.Length; i++)
        {
            if (loadout.mounts[i].WeaponMount != null || SlotBlocked(loadout, sets, i))
            {
                continue;
            }

            WeaponChecker.GetAvailableWeaponsNonAlloc(null, sets[i], airbase, hq, allowEmpty: false, available);
            for (int mountIndex = 0; mountIndex < available.Count; mountIndex++)
            {
                WeaponMount mount = available[mountIndex];
                if (!IsRuntimeCargoMount(mount) && predicate(mount))
                {
                    candidates.Add((i, mount));
                }
            }
        }

        if (candidates.Count == 0)
        {
            return false;
        }

        (int selectedIndex, WeaponMount selectedMount) = candidates[UnityEngine.Random.Range(0, candidates.Count)];
        loadout.mounts[selectedIndex] = NuclearOption.SavedMission.Loadout.Mount.FromWeaponMountSafe(selectedMount);
        return true;
    }

    private static void FillRemainingMounts(Loadout loadout, HardpointSet[] sets, Airbase airbase, FactionHQ hq)
    {
        List<WeaponMount> available = new();
        for (int i = 0; i < sets.Length; i++)
        {
            if (loadout.mounts[i].WeaponMount != null || SlotBlocked(loadout, sets, i))
            {
                continue;
            }

            WeaponChecker.GetAvailableWeaponsNonAlloc(null, sets[i], airbase, hq, allowEmpty: false, available);
            for (int candidateIndex = available.Count - 1; candidateIndex >= 0; candidateIndex--)
            {
                WeaponMount candidate = available[candidateIndex];
                if (IsRuntimeCargoMount(candidate) || candidate.Troops || candidate.info?.troops == true)
                {
                    available.RemoveAt(candidateIndex);
                }
            }

            if (available.Count > 0)
            {
                loadout.mounts[i] = NuclearOption.SavedMission.Loadout.Mount.FromWeaponMountSafe(available[UnityEngine.Random.Range(0, available.Count)]);
            }
        }
    }

    private static bool SlotBlocked(Loadout loadout, HardpointSet[] sets, int slotIndex)
    {
        for (int i = 0; i < loadout.mounts.Count; i++)
        {
            if (loadout.mounts[i].WeaponMount != null && i != slotIndex && SetsConflict(sets, slotIndex, i))
            {
                return true;
            }
        }

        return false;
    }

    private static void PlaceCargoAndClearNonCargo(
        Loadout loadout,
        HardpointSet[] sets,
        int selectedIndex,
        WeaponMount cargoMount)
    {
        for (int i = 0; i < loadout.mounts.Count; i++)
        {
            if (i != selectedIndex
                && loadout.mounts[i].WeaponMount != null
                && !IsRuntimeCargoMount(loadout.mounts[i].WeaponMount)
                && SetsConflict(sets, selectedIndex, i))
            {
                loadout.mounts[i] = NuclearOption.SavedMission.Loadout.Mount.FromWeaponMountSafe(null!);
            }
        }

        loadout.mounts[selectedIndex] = LoadedBay(cargoMount);
    }

    private static bool SetsConflict(HardpointSet[] sets, int first, int second)
    {
        return ContainsIndex(sets[first].precludingHardpointSets, second)
            || ContainsIndex(sets[second].precludingHardpointSets, first);
    }

    private static bool ContainsIndex(List<byte>? indices, int index)
    {
        return indices != null && index <= byte.MaxValue && indices.Contains((byte)index);
    }

    private static Loadout.Mount LoadedBay(WeaponMount choice)
    {
        return new Loadout.Mount(Bays[choice], new CargoLoad(new List<UnitDefinition>(MountCargo[choice])));
    }

    private static string LoadKey(IReadOnlyList<UnitDefinition> cargo)
    {
        string[] keys = new string[cargo.Count];
        for (int i = 0; i < keys.Length; i++)
        {
            keys[i] = cargo[i].jsonKey;
        }

        return string.Join(LoadSeparator.ToString(), keys);
    }

    private static bool TryReadLoad(string text, out List<UnitDefinition> cargo)
    {
        cargo = new List<UnitDefinition>();
        foreach (string key in text.Split(LoadSeparator))
        {
            if (!Encyclopedia.Lookup.TryGetValue(key, out UnitDefinition? unit) || unit == null)
            {
                return false;
            }

            cargo.Add(unit);
        }

        return true;
    }

    /// <summary>"LCV25 AA", or "3x LCV25 AA, M12 Jackknife" for a bay with more in it.</summary>
    private static string DescribeLoad(IReadOnlyList<UnitDefinition> cargo)
    {
        List<string> parts = new();
        List<UnitDefinition> named = new();
        for (int i = 0; i < cargo.Count; i++)
        {
            UnitDefinition unit = cargo[i];
            if (named.Contains(unit))
            {
                continue;
            }

            named.Add(unit);
            int count = 0;
            for (int j = i; j < cargo.Count; j++)
            {
                count += cargo[j] == unit ? 1 : 0;
            }

            parts.Add(count > 1 ? $"{count}x {unit.unitName}" : unit.unitName);
        }

        return string.Join(", ", parts);
    }

    /// <summary>Supplies first, then vehicles by kind, each by name.</summary>
    private static int CompareLoads(WeaponMount left, WeaponMount right)
    {
        UnitDefinition a = MountCargo[left][0];
        UnitDefinition b = MountCargo[right][0];
        int kind = LoadKind(a).CompareTo(LoadKind(b));
        return kind != 0 ? kind : string.Compare(a.unitName, b.unitName, StringComparison.OrdinalIgnoreCase);
    }

    private static int LoadKind(UnitDefinition unit)
    {
        return unit is VehicleDefinition vehicle ? 1 + (int)vehicle.vehicleType : 0;
    }

    private static WeaponMount PayloadChoice(WeaponMount mount, IReadOnlyList<UnitDefinition> cargo)
    {
        string key = LoadKey(cargo);
        if (!Choices.TryGetValue((mount, key), out WeaponMount? choice) || choice == null)
        {
            UnitDefinition[] units = new UnitDefinition[cargo.Count];
            for (int i = 0; i < units.Length; i++)
            {
                units[i] = cargo[i];
            }

            choice = UnityEngine.Object.Instantiate(mount);
            choice.hideFlags = HideFlags.HideAndDontSave;
            choice.mountName = DescribeLoad(units);
            Choices[(mount, key)] = choice;
            Bays[choice] = mount;
            MountCargo[choice] = units;
        }

        return choice;
    }

    private static bool IsRuntimeCargoMount(WeaponMount? mount)
    {
        return mount != null && mount.Cargo && mount.info != null && mount.info.cargo;
    }

    private static bool HasHeloPilot(Aircraft aircraft)
    {
        return CommanderAirCommandService.HasRotaryPilot(aircraft);
    }

    private static string GetAircraftLabel(AircraftDefinition definition)
    {
        if (!string.IsNullOrWhiteSpace(definition.unitName))
        {
            return definition.unitName;
        }

        return !string.IsNullOrWhiteSpace(definition.code) ? definition.code : definition.name;
    }

    private static string GetCargoLabel(WeaponMount mount, string loadoutName)
    {
        if (MountCargo.TryGetValue(mount, out UnitDefinition[]? payload))
        {
            return DescribeLoad(payload);
        }

        if (mount.info.rearmGround)
        {
            return "Ground supplies";
        }

        if (mount.info.rearmShip)
        {
            return "Naval supplies";
        }

        if (mount.prefab != null)
        {
            Unit[] cargoUnits = mount.prefab.GetComponentsInChildren<Unit>(true);
            for (int i = 0; i < cargoUnits.Length; i++)
            {
                Unit cargoUnit = cargoUnits[i];
                if (cargoUnit?.definition != null && !string.IsNullOrWhiteSpace(cargoUnit.definition.unitName))
                {
                    return cargoUnit.definition.unitName;
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(mount.mountName))
        {
            return mount.mountName;
        }

        if (!string.IsNullOrWhiteSpace(mount.info.weaponName))
        {
            return mount.info.weaponName;
        }

        return string.IsNullOrWhiteSpace(loadoutName) ? mount.name : loadoutName;
    }

    internal sealed class CargoAircraftOption
    {
        internal CargoAircraftOption(
            AircraftDefinition definition,
            string label,
            List<CargoSlotOption> cargoSlots,
            Loadout baselineLoadout,
            HardpointSet[] hardpointSets,
            bool rotary)
        {
            Definition = definition;
            Label = label;
            CargoSlots = cargoSlots;
            BaselineLoadout = baselineLoadout;
            HardpointSets = hardpointSets;
            Rotary = rotary;
        }

        internal AircraftDefinition Definition { get; }

        internal string Label { get; }

        internal List<CargoSlotOption> CargoSlots { get; }

        internal Loadout BaselineLoadout { get; }

        internal HardpointSet[] HardpointSets { get; }

        /// <summary>Helicopters and tiltwings land at the LZ; anything else can only drop on it.</summary>
        internal bool Rotary { get; }
    }

    internal sealed class CargoSlotOption
    {
        internal CargoSlotOption(int hardpointIndex, string label, List<WeaponMount> mounts, bool combinedBay)
        {
            HardpointIndex = hardpointIndex;
            Label = label;
            Mounts = mounts;
            IsCombinedBay = combinedBay;
        }

        internal int HardpointIndex { get; }

        internal string Label { get; }

        internal List<WeaponMount> Mounts { get; }

        internal bool IsCombinedBay { get; }

        /// <summary>What this bay carries: one of <see cref="Mounts"/>, or a load built up from several.</summary>
        internal WeaponMount? SelectedMount { get; private set; }

        internal void Select(int index)
        {
            SelectedMount = index >= 0 && index < Mounts.Count ? Mounts[index] : null;
        }

        internal void Load(WeaponMount? load)
        {
            SelectedMount = load;
        }

        internal void Clear()
        {
            SelectedMount = null;
        }
    }

    internal sealed class AirbaseOption
    {
        internal AirbaseOption(Airbase airbase, string label, float distance, bool ready)
        {
            Airbase = airbase;
            Label = label;
            Distance = distance;
            Ready = ready;
        }

        internal Airbase Airbase { get; }

        internal string Label { get; }

        internal float Distance { get; }

        internal bool Ready { get; }
    }
}
