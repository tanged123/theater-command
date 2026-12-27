using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// NOWT's hangar panels beside the BUY panel: the cargo panel for a transport and the weapon picker for a flight.
/// One is open at a time.
/// </summary>
internal sealed partial class CommanderAirCommandUi
{
    private const float LoadoutBoxHeight = 128f;

    /// <summary>The panel of NOWT that is open beside this one.</summary>
    private CommanderHangarPanel? hangarPanel;

    /// <summary>The panel needs the map's place, so the map stays closed until the panel is.</summary>
    private bool hangarPanelOverMap;

    /// <summary>The airfield the weapon picker was opened for: its stock and clearance decide what it offers.</summary>
    private Airbase? pickerAirbase;

    /// <summary>The weapon picker could not be shown, so the panel's own loadouts are, until it is closed.</summary>
    private bool ownLoadouts;

    /// <summary>Whether the point is on NOWT's panel, where a click gives no order.</summary>
    private bool IsOnHangarPanel(Vector2 guiPoint)
    {
        return hangarPanel != null && hangarPanel.Area.Contains(guiPoint);
    }

    /// <summary>The free part of the screen beside the BUY panel, down to the selection.</summary>
    private Rect RoomBeside(bool overMap)
    {
        const float margin = CommanderPanelLayout.Margin;
        float left = Area.xMax + margin;
        float right = CommanderUiScale.Width - margin;
        if (!overMap
            && CommanderTacticalMapService.Instance?.TryGetOpenMapRect(out Rect map) == true
            && map.xMax > left)
        {
            right = Mathf.Min(right, map.x - margin);
        }

        float selection = CommanderOverlayUi.Instance?.SelectionHeight ?? 0f;
        float bottom = CommanderPanelLayout.Bottom - (selection > 0f ? selection + margin : 0f);
        return new Rect(left, CommanderPanelLayout.Top, Mathf.Max(0f, right - left), Mathf.Max(0f, bottom - CommanderPanelLayout.Top));
    }

    /// <summary>Opens a panel beside this one, in the map's place when there is no other.</summary>
    /// <returns>False when NOWT can't show it.</returns>
    private bool OpenHangarPanel(CommanderHangarPanel panel, System.Func<Rect, bool> open)
    {
        CloseHangarPanel();
        if (open(RoomBeside(overMap: false)))
        {
            hangarPanel = panel;
            return true;
        }

        if (CommanderTacticalMapService.Instance?.IsOpen != true || !open(RoomBeside(overMap: true)))
        {
            return false;
        }

        hangarPanel = panel;
        hangarPanelOverMap = true;
        CommanderTacticalMapService.Instance.Close();
        return true;
    }

    private void OpenWeaponPicker()
    {
        CommanderAirCommandService.AirMissionOption? option = service.SelectedOption;
        FactionHQ? hq = CommanderGameAccess.GetLocalHq();
        if (option == null || hq == null)
        {
            return;
        }

        service.HandOverPresets();
        AircraftDefinition definition = option.Definition;
        Airbase? airbase = service.SelectedAirbase?.Airbase;
        ownLoadouts = !OpenHangarPanel(
            CommanderLoadoutPanel.Panel,
            room => CommanderLoadoutPanel.Open(
                definition,
                hq,
                airbase,
                option.BuildLoadout(),
                CommanderAirCommandService.GetSafeFuelLevel(airbase, definition),
                room,
                (set, mount) => CommanderAirCommandService.RefuseWeapon(option, airbase, hq, set, mount),
                loadout => CommanderAirCommandService.GetMunitionsCost(definition, loadout, hq),
                (loadout, name) => service.TakeHangarLoadout(definition, loadout, name),
                ForgetHangarPanel));
        pickerAirbase = airbase;
    }

    private void ForgetHangarPanel()
    {
        hangarPanel = null;
        hangarPanelOverMap = false;
        pickerAirbase = null;
    }

    private void CloseHangarPanel()
    {
        cargoListSlot = -1;
        hangarPanel?.Close();
        ForgetHangarPanel();
    }

    /// <summary>Keeps NOWT's panel beside this one, and forgets it once it has closed itself.</summary>
    private void TickHangarPanel()
    {
        CommanderHangarPanel? panel = hangarPanel;
        if (panel == null)
        {
            return;
        }

        if (hangarPanelOverMap && CommanderTacticalMapService.Instance?.IsOpen == true)
        {
            // The player opened the map again, and it would cover the panel.
            CloseHangarPanel();
            return;
        }

        if (ReferenceEquals(panel, CommanderLoadoutPanel.Panel) && !ReferenceEquals(pickerAirbase, service.SelectedAirbase?.Airbase))
        {
            // Another airfield has other weapons.
            OpenWeaponPicker();
            return;
        }

        panel.Move(RoomBeside(hangarPanelOverMap));
        if (!panel.IsOpen)
        {
            ForgetHangarPanel();
        }
    }

    /// <summary>What the aircraft will carry, and the way into the weapon picker.</summary>
    /// <returns>The y under it.</returns>
    private float DrawLoadoutBox(Rect rect)
    {
        GUI.Label(new Rect(rect.x, rect.y, rect.width, 18f), "LOADOUT", CommanderUiTheme.Caption);
        Rect box = new(rect.x, rect.y + 20f, rect.width, LoadoutBoxHeight);
        if (Event.current.type == EventType.Repaint)
        {
            CommanderUiTheme.DrawListRow(box, true, hovered: false);
            CommanderUiTheme.DrawOutline(box);
        }

        (string name, string weapons) = service.DescribeChosenLoadout();
        bool empty = weapons == "empty";
        CommanderUiTheme.FitLineLabel(new Rect(box.x + 12f, box.y + 8f, box.width - 136f, 28f), empty ? "Empty" : name.Length > 0 ? name : "Own choice", CommanderUiTheme.Label);
        GUI.Label(new Rect(box.x + 12f, box.y + 42f, box.width - 24f, box.height - 48f), empty ? "Pick what it carries." : weapons, CommanderUiTheme.MutedLabel);
        if (CommanderUiTheme.Press(new Rect(box.xMax - 116f, box.y + 8f, 106f, 30f), hangarPanel != null ? "CLOSE" : "CHANGE", CommanderUiTheme.SelectedButton))
        {
            if (hangarPanel != null)
            {
                CloseHangarPanel();
            }
            else
            {
                OpenWeaponPicker();
            }
        }

        return box.yMax + 8f;
    }
}
