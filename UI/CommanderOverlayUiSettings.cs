using System.Collections.Generic;
using System.Globalization;
using BepInEx.Configuration;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// The SETTINGS window: how the command view plays, moves and looks, every key with what it does,
/// and a page of help. What changes the match itself is chosen before the mission starts, on the
/// mission's own settings page (see <c>CommanderMissionSettingsPatches</c>).
/// </summary>
internal sealed partial class CommanderOverlayUi
{
    private const float SettingsWidth = 560f;
    private const float SettingsHeight = 640f;
    private const float SettingsRow = 32f;
    private const float SettingsLabelWidth = 210f;
    private const float KeyCapWidth = 130f;

    private static readonly string[] SettingsPages = { "GAME", "CAMERA", "SCREEN", "KEYS", "HELP" };
    private static readonly string[] RepairModes = { "MOST NEEDED", "NEAREST", "OFF" };
    private static readonly string[] AfterBuild = { "RETURN", "STAY" };
    private static readonly string[] Difficulties = { "NORMAL", "CHALLENGING" };
    private static readonly string[] NightTints = { "GREEN", "WHITE", "COLOUR" };

    /// <summary>What each page needed last time, so its scroll bar only shows when it is too tall.</summary>
    private readonly float[] settingsPageHeights = new float[SettingsPages.Length];

    private enum SettingsPage
    {
        Game,
        Camera,
        Screen,
        Keys,
        Help,
    }

    private static float DrawGamePage(float width)
    {
        float y = SettingsSection(0f, width, "THIS MATCH");
        GUI.Label(new Rect(6f, y, SettingsLabelWidth, SettingsRow), "Game speed", CommanderUiTheme.Label);
        DrawSpeedButtons(SettingsLabelWidth, y + 2f, 28f);
        y += SettingsRow + 4f;
        CommanderSettings.EnemyDifficulty = SettingsChoice(
            ref y,
            width,
            "Enemy commander",
            "Challenging has the same money, but buys what counters your army and attacks in one massed push.",
            Difficulties,
            CommanderSettings.EnemyDifficulty);

        y = SettingsSection(y + 10f, width, "YOUR UNITS");
        CommanderSettings.RetargetAfterKill = SettingsCheck(ref y, width, CommanderSettings.RetargetAfterKill, "Look for the next target after a kill", "Off: they hold where they stand.");
        CommanderSettings.AttackMoveRoutes = SettingsCheck(ref y, width, CommanderSettings.AttackMoveRoutes, "Fight enemies they pass on the way", "Only units that are free to fire.");
        CommanderSettings.AutoRetreatDamaged = SettingsCheck(ref y, width, CommanderSettings.AutoRetreatDamaged, $"Drive back for repairs below {CommanderSettings.RetreatConditionPercent:0}%", string.Empty);

        y = SettingsSection(y + 10f, width, "BUILDERS");
        CommanderSettings.BuilderRepairMode = SettingsChoice(ref y, width, "Repair", "What a builder repairs when it has nothing to build. Each builder has its own switch too.", RepairModes, CommanderSettings.BuilderRepairMode);
        CommanderSettings.BuilderStayAfterBuild = SettingsChoice(ref y, width, "After building", "Drive back to where they came from, or wait at the new building.", AfterBuild, CommanderSettings.BuilderStayAfterBuild ? 1 : 0) == 1;

        y = SettingsSection(y + 10f, width, "MESSAGES");
        CommanderSettings.CombatAlerts = SettingsCheck(ref y, width, CommanderSettings.CombatAlerts, "Alert when units are attacked or lost", string.Empty);
        CommanderSettings.OrderSounds = SettingsCheck(ref y, width, CommanderSettings.OrderSounds, "Sound when an order is taken or refused", string.Empty);
        return y;
    }

    private static float DrawCameraPage(float width)
    {
        float y = SettingsSection(0f, width, "MOVEMENT");
        CommanderSettings.CameraPanSpeed = SettingsSlider(ref y, width, "Speed", CommanderSettings.CameraPanSpeed, 50f, 1200f, "0", " m/s");
        CommanderSettings.CameraZoomSpeed = SettingsSlider(ref y, width, "Zoom", CommanderSettings.CameraZoomSpeed, 0.2f, 3f, "0.0", "x");
        CommanderSettings.CameraSmoothing = SettingsSlider(ref y, width, "Smoothing", CommanderSettings.CameraSmoothing, 0f, 0.4f, "0.00", " s");
        CommanderSettings.CameraHeightScaledSpeed = SettingsCheck(ref y, width, CommanderSettings.CameraHeightScaledSpeed, "Faster the higher it is", string.Empty);
        CommanderSettings.CameraEdgeScroll = SettingsCheck(ref y, width, CommanderSettings.CameraEdgeScroll, "Move when the mouse touches the edge of the screen", string.Empty);

        y = SettingsSection(y + 10f, width, "SELECTION");
        CommanderSettings.AutoFollowSelection = SettingsCheck(ref y, width, CommanderSettings.AutoFollowSelection, "Follow the selected unit", string.Empty);
        CommanderSettings.AutoFrameSelection = SettingsCheck(ref y, width, CommanderSettings.AutoFrameSelection, "Go to a selected unit that is off the screen", string.Empty);

        y = SettingsSection(y + 10f, width, "MAP");
        CommanderSettings.MapDragSpeed = SettingsSlider(ref y, width, "Dragging", CommanderSettings.MapDragSpeed, 0.25f, 4f, "0.0", "x");
        CommanderSettings.MapZoomSpeed = SettingsSlider(ref y, width, "Zoom", CommanderSettings.MapZoomSpeed, 0.25f, 4f, "0.0", "x");
        CommanderSettings.MapJumpKeepHeight = SettingsCheck(ref y, width, CommanderSettings.MapJumpKeepHeight, "Keep the height when jumping to a place", $"Off: it lands {CommanderSettings.MapJumpHeight:0} m up.");
        return y;
    }

    /// <summary>A heading with a line under it. Returns where the first row goes.</summary>
    private static float SettingsSection(float y, float width, string title)
    {
        GUI.Label(new Rect(6f, y, width - 12f, 24f), title, CommanderUiTheme.Caption);
        CommanderUiTheme.DrawQuietLine(new Rect(0f, y + 25f, width, 1f));
        return y + 32f;
    }

    private static bool SettingsCheck(ref float y, float width, bool value, string label, string tooltip)
    {
        bool result = CommanderUiTheme.Check(new Rect(0f, y, width, SettingsRow - 2f), value, new GUIContent(label, tooltip), CommanderUiTheme.Toggle);
        y += SettingsRow;
        return result;
    }

    /// <summary>A row of buttons of which one is picked.</summary>
    private static int SettingsChoice(ref float y, float width, string label, string tooltip, string[] options, int value)
    {
        GUI.Label(new Rect(6f, y, SettingsLabelWidth - 10f, SettingsRow), new GUIContent(label, tooltip), CommanderUiTheme.Label);
        float optionWidth = (width - SettingsLabelWidth) / options.Length;
        for (int i = 0; i < options.Length; i++)
        {
            Rect rect = new(SettingsLabelWidth + (i * optionWidth), y + 2f, optionWidth - 4f, 28f);
            if (CommanderUiTheme.FitWordButton(rect, new GUIContent(options[i], tooltip), i == value ? CommanderUiTheme.SelectedButton : CommanderUiTheme.Button))
            {
                value = i;
            }
        }

        y += SettingsRow + 4f;
        return value;
    }

    /// <summary>A slider between its name and the value it is about to write.</summary>
    private static float SettingsSlider(ref float y, float width, string label, float value, float min, float max, string format, string suffix)
    {
        const float valueWidth = 76f;
        GUI.Label(new Rect(6f, y, SettingsLabelWidth - 10f, SettingsRow), label, CommanderUiTheme.Label);
        float slid = GUI.HorizontalSlider(new Rect(SettingsLabelWidth, y + 10f, width - SettingsLabelWidth - valueWidth - 12f, 16f), value, min, max);
        GUI.Label(new Rect(width - valueWidth, y, valueWidth, SettingsRow), slid.ToString(format, CultureInfo.CurrentCulture) + suffix, CommanderUiTheme.Label);
        y += SettingsRow;
        return Mathf.Clamp(slid, min, max);
    }

    private static float HelpText(float y, float width, string title, string text)
    {
        y = SettingsSection(y, width, title);
        float height = CommanderUiTheme.RowHeight(CommanderUiTheme.Label, width - 12f, text, 24f);
        GUI.Label(new Rect(6f, y, width - 12f, height), text, CommanderUiTheme.Label);
        return y + height + 14f;
    }

    /// <summary>As tall as the open page; a page that hasn't been drawn yet gets the full height for a frame.</summary>
    private float SettingsWantedHeight()
    {
        float page = settingsPageHeights[(int)settingsPage];
        return Mathf.Min(page > 0f ? page + 92f : SettingsHeight, Mathf.Min(SettingsHeight, CommanderUiScale.Height - 24f));
    }

    private void DrawSettingsWindowIfVisible()
    {
        if (settingsVisible)
        {
            settingsWindowRect = CommanderWindowScale.Window(SettingsWindowId, settingsWindowRect, DrawSettingsWindow, "SETTINGS");
        }
    }

    private void ToggleSettings(SettingsPage page)
    {
        settingsVisible = !settingsVisible || settingsPage != page;
        OpenSettingsPage(page);
    }

    private void OpenSettingsPage(SettingsPage page)
    {
        settingsPage = page;
        settingsScroll = Vector2.zero;
        capturing = null;
        advancedUnlockConfirmation = false;
    }

    private void DrawSettingsWindow(int windowId)
    {
        if (CommanderUiTheme.Press(new Rect(settingsWindowRect.width - 34f, 3f, 26f, 22f), "X", CommanderUiTheme.ChromeButton))
        {
            settingsVisible = false;
            capturing = null;
        }

        const float inset = 14f;
        float tabWidth = (settingsWindowRect.width - (inset * 2f)) / SettingsPages.Length;
        for (int i = 0; i < SettingsPages.Length; i++)
        {
            Rect tab = new(inset + (i * tabWidth), 36f, tabWidth - 8f, 32f);
            if (CommanderUiTheme.PressTab(tab, SettingsPages[i], (int)settingsPage == i) && (int)settingsPage != i)
            {
                OpenSettingsPage((SettingsPage)i);
            }
        }

        Rect view = new(inset, 80f, settingsWindowRect.width - (inset * 2f), settingsWindowRect.height - 92f);
        float height = settingsPageHeights[(int)settingsPage];
        float width = view.width - (height > view.height ? 18f : 0f);
        SettingsPage drawn = settingsPage;
        settingsScroll = GUI.BeginScrollView(view, settingsScroll, new Rect(0f, 0f, width, Mathf.Max(height, view.height)));
        settingsPageHeights[(int)drawn] = drawn switch
        {
            SettingsPage.Game => DrawGamePage(width),
            SettingsPage.Camera => DrawCameraPage(width),
            SettingsPage.Screen => DrawScreenPage(width),
            SettingsPage.Keys => DrawKeysPage(width),
            _ => DrawHelpPage(width),
        };
        GUI.EndScrollView();

        CommanderUiTheme.DrawTooltip(new Rect(0f, 0f, settingsWindowRect.width, settingsWindowRect.height));
        GUI.DragWindow(new Rect(0f, 0f, settingsWindowRect.width - 40f, 28f));
    }

    private float DrawScreenPage(float width)
    {
        float y = SettingsSection(0f, width, "SIZE");

        // Applied on release: rescaling mid-drag would move the slider out from under the cursor.
        float shown = pendingUiScale > 0f ? pendingUiScale : CommanderSettings.UiScale;
        float slid = Mathf.Round(SettingsSlider(ref y, width, "Panels and text", shown, 0.5f, 2f, "0.00", "x") * 20f) / 20f;
        if (!Mathf.Approximately(slid, shown))
        {
            pendingUiScale = slid;
        }

        if (pendingUiScale > 0f && !Input.GetMouseButton(0))
        {
            CommanderSettings.UiScale = pendingUiScale;
            pendingUiScale = -1f;
        }

        bool plain = SettingsCheck(ref y, width, CommanderSettings.PlainUi, "High contrast", "Solid panels, brighter and larger text.");
        if (plain != CommanderSettings.PlainUi)
        {
            CommanderSettings.PlainUi = plain;
            CommanderUiTheme.Refresh();
        }

        y = SettingsSection(y + 10f, width, "SHOWN");
        CommanderSettings.ShowWorldMarkers = SettingsCheck(ref y, width, CommanderSettings.ShowWorldMarkers, "Markers over units, bases and orders", string.Empty);
        CommanderSettings.AlertWindow = SettingsCheck(ref y, width, CommanderSettings.AlertWindow, "List of alerts", string.Empty);
        CommanderSettings.CockpitMarkers = SettingsCheck(ref y, width, CommanderSettings.CockpitMarkers, "Pings, targets and contested bases while flying", string.Empty);

        y = SettingsSection(y + 10f, width, "NIGHT VISION");
        CommanderSettings.EnhanceNightVision = SettingsCheck(ref y, width, CommanderSettings.EnhanceNightVision, "Brighter, with less glare from fires and lamps", string.Empty);
        bool enabled = GUI.enabled;
        GUI.enabled = enabled && CommanderSettings.EnhanceNightVision;
        CommanderSettings.NightVisionGain = SettingsSlider(ref y, width, "Brightness", CommanderSettings.NightVisionGain, 0f, 6f, "0.0", string.Empty);
        CommanderSettings.NightVisionTint = SettingsChoice(ref y, width, "Picture", string.Empty, NightTints, CommanderSettings.NightVisionTint);
        GUI.enabled = enabled;

        y += 10f;
        if (CommanderUiTheme.Press(new Rect(0f, y, 260f, 32f), new GUIContent("RESET WINDOWS", "Puts every window back where it started, at its first size."), CommanderUiTheme.Button))
        {
            ResetUiLayout();
        }

        return y + 40f;
    }

    /// <summary>Every key with what it does. A click on a key changes it.</summary>
    private float DrawKeysPage(float width)
    {
        const string intro = "Click a key to change it. They work in the command view only.";
        float y = 0f;
        GUI.Label(new Rect(6f, y, width - 12f, 24f), intro, CommanderUiTheme.MutedLabel);
        y += 32f;
        IReadOnlyList<CommanderKeys.Row> rows = CommanderKeys.Rows;
        for (int i = 0; i < rows.Count; i++)
        {
            CommanderKeys.Row row = rows[i];
            y = row.IsSection ? SettingsSection(i == 0 ? y : y + 10f, width, row.Name) : DrawKeyRow(row, y, width);
        }

        y += 12f;
        if (CommanderUiTheme.Press(new Rect(0f, y, 260f, 32f), "RESET KEYS", CommanderUiTheme.Button))
        {
            CommanderKeys.ResetAll();
            capturing = null;
        }

        return y + 40f;
    }

    private float DrawKeyRow(CommanderKeys.Row row, float y, float width)
    {
        const float nameWidth = 170f;
        float noteX = nameWidth + KeyCapWidth + 14f;
        float height = Mathf.Max(SettingsRow, CommanderUiTheme.RowHeight(CommanderUiTheme.MutedLabel, width - noteX, row.Note, SettingsRow - 4f) + 4f);
        GUI.Label(new Rect(6f, y, nameWidth - 6f, SettingsRow - 2f), row.Name, CommanderUiTheme.Label);
        Rect cap = new(nameWidth, y + 2f, KeyCapWidth, 26f);
        if (row.Get == null || row.Set == null)
        {
            GUI.Label(new Rect(cap.x + 8f, cap.y, cap.width - 8f, cap.height), row.FixedKeys?.ToUpperInvariant(), CommanderUiTheme.Caption);
        }
        else if (ReferenceEquals(capturing, row))
        {
            // Drawn first, so a click on NONE is that button's and never becomes the new key.
            if (CommanderUiTheme.Press(new Rect(cap.xMax + 10f, cap.y, 80f, cap.height), new GUIContent("NONE", "No key does this."), CommanderUiTheme.Button))
            {
                row.Set(new KeyboardShortcut(KeyCode.None));
                capturing = null;
            }

            GUI.Label(new Rect(cap.xMax + 100f, y, width - cap.xMax - 100f, SettingsRow - 2f), "Esc keeps the old one.", CommanderUiTheme.MutedLabel);
            GUI.Box(cap, "PRESS A KEY", CommanderUiTheme.SelectedButton);
            CaptureKey(row);
            return y + height;
        }
        else if (CommanderUiTheme.FitWordButton(cap, new GUIContent(CommanderKeys.Name(row.Get()).ToUpperInvariant()), CommanderUiTheme.Button))
        {
            capturing = row;
        }

        GUI.Label(new Rect(noteX, y + 1f, width - noteX, height - 4f), row.Note, CommanderUiTheme.MutedLabel);
        return y + height;
    }

    private void CaptureKey(CommanderKeys.Row row)
    {
        Event current = Event.current;
        KeyCode key;
        if (current.type == EventType.KeyDown && current.keyCode != KeyCode.None)
        {
            key = current.keyCode;
        }
        else if (current.type == EventType.MouseDown)
        {
            key = (KeyCode)((int)KeyCode.Mouse0 + current.button);
        }
        else
        {
            return;
        }

        if (key != KeyCode.Escape)
        {
            row.Set?.Invoke(new KeyboardShortcut(key));
        }

        capturing = null;
        current.Use();
    }

    private float DrawHelpPage(float width)
    {
        float y = CommanderFeatureGate.AdvancedFeaturesEnabled ? 0f : DrawUnlockSection(width);
        y = HelpText(
            y,
            width,
            "THE IDEA",
            "Both sides start with bases and money. Take more bases, build an economy, buy an army and break the other side. You command from above, and you can still fly yourself: leave the command view and pick an aircraft.");
        y = HelpText(
            y,
            width,
            "MONEY",
            "Income comes from bases and from buildings such as mines and factories. The gold line under your income at the top fills up until the next payment. Most things you buy also need fuel and ammunition from the base they come from; Forces shows what each base has left.");
        y = HelpText(
            y,
            width,
            "ORDERS",
            "Select units with a click or a box. The right mouse button sends them: to a place, at an enemy, or to take a base. Hold it to see the other orders for that spot. Only units that carry troops can take a base.");
        y = HelpText(
            y,
            width,
            "SUPPLY",
            "Units run out of ammunition. Trucks and helicopters bring more on their own while their base has some. Forces marks who is running low.");
        return HelpText(
            y,
            width,
            "AIR DEFENCE",
            "A radar-guided launcher needs its fire control vehicle and a radar within 300 m, or it never fires. Its selection box says what is missing.");
    }

    /// <summary>In a mission that is not made for commanding, building and buying are off until the host turns them on.</summary>
    private float DrawUnlockSection(float width)
    {
        float y = SettingsSection(0f, width, "BUILDING AND BUYING ARE OFF");
        const string text = "This mission isn't made for commanding, so you can only give orders. You can turn the rest on, but it was made for large missions such as Escalation and Terminal Control and may break this one.";
        float height = CommanderUiTheme.RowHeight(CommanderUiTheme.Label, width - 12f, text, 24f);
        GUI.Label(new Rect(6f, y, width - 12f, height), text, CommanderUiTheme.Label);
        y += height + 8f;
        if (CommanderNetwork.IsGuest)
        {
            GUI.Label(new Rect(6f, y, width - 12f, SettingsRow), "Only the host can turn it on, for everyone.", CommanderUiTheme.MutedLabel);
        }
        else if (CommanderUiTheme.Press(new Rect(0f, y, 260f, 32f), advancedUnlockConfirmation ? "YES, TURN IT ON" : "TURN IT ON", CommanderUiTheme.DangerButton))
        {
            if (advancedUnlockConfirmation)
            {
                unlockAdvancedFeatures();
            }

            advancedUnlockConfirmation = !advancedUnlockConfirmation;
        }

        return y + 50f;
    }

    private void ResetUiLayout()
    {
        positionsInitialized = false;
        CommanderWindowScale.ResetExtents();
        airCommandUi.ResetPosition();
        navalPurchaseUi.ResetPosition();
        economyUi.ResetPosition();
        researchUi.ResetPosition();
        depotUi.ResetPosition();
        forcesUi.ResetPosition();
        CommanderAlertUi.Instance?.ResetPosition();
        CommanderTacticalMapService.Instance?.ResetLayoutPosition();
    }
}
