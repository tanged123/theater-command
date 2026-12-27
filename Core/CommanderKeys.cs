using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// Every key the mod answers to, in the order Settings lists them. The page that explains the keys
/// is the page that changes them, so a new key needs one row here and nothing else.
/// </summary>
internal static class CommanderKeys
{
    internal static IReadOnlyList<Row> Rows { get; } = new[]
    {
        Row.Section("ORDERS"),
        new Row("Select, place", "Drag for a box. Twice on a unit takes all of its type on screen.", KeyCode.Mouse0, () => CommanderSettings.PrimaryAction, value => CommanderSettings.PrimaryAction = value),
        new Row("Move, attack, capture", "Hold it for the other orders.", KeyCode.Mouse1, () => CommanderSettings.SecondaryAction, value => CommanderSettings.SecondaryAction = value),
        new Row("Add", "Hold: adds to the selection, to a route, or places another one. The camera moves faster.", KeyCode.LeftShift, () => CommanderSettings.AddModifier, value => CommanderSettings.AddModifier = value),
        new Row("Whole group", "Hold: with a number stores a group, with a click takes every unit of that type, with a drag boxes units on the map.", KeyCode.LeftControl, () => CommanderSettings.GroupModifier, value => CommanderSettings.GroupModifier = value),
        new Row("Stop and hold", "The selection drops its orders.", KeyCode.X, () => CommanderSettings.StopOrder, value => CommanderSettings.StopOrder = value),
        new Row("Next idle unit", string.Empty, KeyCode.Period, () => CommanderSettings.CycleIdleUnit, value => CommanderSettings.CycleIdleUnit = value),
        new Row("Ping", "Your team sees it, in the cockpit too. Hold for more kinds.", KeyCode.P, () => CommanderSettings.PingKey, value => CommanderSettings.PingKey = value),
        Row.Fixed("Groups", "Selects a group. Forces shows them all.", "1 - 9"),

        Row.Section("WINDOWS"),
        new Row("Build", string.Empty, KeyCode.B, () => CommanderSettings.OpenBuild, value => CommanderSettings.OpenBuild = value),
        new Row("Research", string.Empty, KeyCode.R, () => CommanderSettings.OpenResearch, value => CommanderSettings.OpenResearch = value),
        new Row("Buy", "Land, air and sea.", KeyCode.G, () => CommanderSettings.OpenGroundUnits, value => CommanderSettings.OpenGroundUnits = value),
        new Row("Forces", string.Empty, KeyCode.O, () => CommanderSettings.OpenOrderOfBattle, value => CommanderSettings.OpenOrderOfBattle = value),
        new Row("Small map", "The game's own map key opens the full one.", KeyCode.J, () => CommanderSettings.ToggleTacticalMap, value => CommanderSettings.ToggleTacticalMap = value),
        new Row("Hide panels", "Again hides everything, once more brings it back.", KeyCode.H, () => CommanderSettings.ToggleUi, value => CommanderSettings.ToggleUi = value),
        new Row("Command view", "In and out, from the cockpit too. Your aircraft holds its course.", KeyCode.F5, () => CommanderSettings.ToggleCommander, value => CommanderSettings.ToggleCommander = value),

        Row.Section("BUILDING"),
        new Row("Turn", "While placing. Hold to keep turning; with Add it turns the other way.", KeyCode.R, () => CommanderSettings.RotateBuilding, value => CommanderSettings.RotateBuilding = value),
        new Row("Take back", "Over a building that isn't finished. Refunds it in full.", KeyCode.Delete, () => CommanderSettings.CancelBlueprint, value => CommanderSettings.CancelBlueprint = value),

        Row.Section("CAMERA"),
        new Row("Forward", "Closer, while the camera follows a unit.", KeyCode.W, () => CommanderSettings.CameraForward, value => CommanderSettings.CameraForward = value),
        new Row("Back", "Farther off, while following.", KeyCode.S, () => CommanderSettings.CameraBackward, value => CommanderSettings.CameraBackward = value),
        new Row("Left", "Around the unit, while following.", KeyCode.A, () => CommanderSettings.CameraLeft, value => CommanderSettings.CameraLeft = value),
        new Row("Right", "Around the unit, while following.", KeyCode.D, () => CommanderSettings.CameraRight, value => CommanderSettings.CameraRight = value),
        new Row("Up", string.Empty, KeyCode.Q, () => CommanderSettings.CameraUp, value => CommanderSettings.CameraUp = value),
        new Row("Down", string.Empty, KeyCode.E, () => CommanderSettings.CameraDown, value => CommanderSettings.CameraDown = value),
        new Row("Look around", "Hold and move the mouse, or drag with the right button. The speed is the game's view sensitivity.", KeyCode.Mouse2, () => CommanderSettings.CameraFreeLook, value => CommanderSettings.CameraFreeLook = value),
        new Row("Go to the selection", "Hold to follow it, tap again to let go. Twice on a unit on the map or in a list follows it too.", KeyCode.Space, () => CommanderSettings.CameraCenterFollow, value => CommanderSettings.CameraCenterFollow = value),
        new Row("Next base", string.Empty, KeyCode.Home, () => CommanderSettings.CycleBase, value => CommanderSettings.CycleBase = value),
        Row.Fixed("Zoom", "Toward the cursor, or the unit while following.", "Wheel"),
        Row.Fixed("Saved views", "With Whole group it saves the view.", "F1 - F4"),

        Row.Section("GAME SPEED"),
        new Row("Normal", "Only the host can change the speed.", KeyCode.Keypad1, () => CommanderSettings.GameSpeed1, value => CommanderSettings.GameSpeed1 = value),
        new Row("Twice as fast", string.Empty, KeyCode.Keypad2, () => CommanderSettings.GameSpeed2, value => CommanderSettings.GameSpeed2 = value),
        new Row("Four times as fast", string.Empty, KeyCode.Keypad4, () => CommanderSettings.GameSpeed4, value => CommanderSettings.GameSpeed4 = value),
    };

    /// <summary>A key as it is printed on a keyboard, for a cap or a sentence.</summary>
    internal static string Name(KeyCode key)
    {
        string name = key.ToString();
        return key switch
        {
            KeyCode.None => "None",
            KeyCode.LeftControl or KeyCode.RightControl => "Ctrl",
            KeyCode.LeftShift or KeyCode.RightShift => "Shift",
            KeyCode.LeftAlt or KeyCode.RightAlt => "Alt",
            KeyCode.Mouse0 => "Left mouse",
            KeyCode.Mouse1 => "Right mouse",
            KeyCode.Mouse2 => "Middle mouse",
            KeyCode.Period => ".",
            KeyCode.Comma => ",",
            _ when name.StartsWith("Alpha", StringComparison.Ordinal) => name.Substring(5),
            _ when name.StartsWith("Keypad", StringComparison.Ordinal) => "Num " + name.Substring(6),
            _ => name,
        };
    }

    internal static string Name(KeyboardShortcut shortcut)
    {
        string name = string.Empty;
        foreach (KeyCode modifier in shortcut.Modifiers)
        {
            name += Name(modifier) + " + ";
        }

        return name + Name(shortcut.MainKey);
    }

    internal static void ResetAll()
    {
        foreach (Row row in Rows)
        {
            row.Set?.Invoke(new KeyboardShortcut(row.Default));
        }
    }

    /// <summary>One line of the list: a heading, a key the player may change, or one that is fixed.</summary>
    internal sealed class Row
    {
        internal Row(string name, string note, KeyCode defaultKey, Func<KeyboardShortcut> get, Action<KeyboardShortcut> set)
        {
            Name = name;
            Note = note;
            Default = defaultKey;
            Get = get;
            Set = set;
        }

        private Row(string name, string note, string? fixedKeys)
        {
            Name = name;
            Note = note;
            FixedKeys = fixedKeys;
        }

        internal string Name { get; }

        internal string Note { get; }

        internal KeyCode Default { get; }

        internal Func<KeyboardShortcut>? Get { get; }

        internal Action<KeyboardShortcut>? Set { get; }

        internal string? FixedKeys { get; }

        internal bool IsSection => Set == null && FixedKeys == null;

        internal static Row Section(string name)
        {
            return new Row(name, string.Empty, null);
        }

        internal static Row Fixed(string name, string note, string keys)
        {
            return new Row(name, note, keys);
        }
    }
}
