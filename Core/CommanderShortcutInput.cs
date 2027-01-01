using BepInEx.Configuration;
using NuclearOption.MissionEditorScripts;
using Rewired;
using UnityEngine;

namespace GroundControlRts;

internal static class CommanderShortcutInput
{
    /// <summary>A mod text field has the keyboard. The mod's own flag, because any live
    /// <c>InputFieldChecker</c> writes <c>InsideInputField</c> false each Update, and an IMGUI field
    /// can only set it back in OnGUI, after the hotkeys have read the frame.</summary>
    internal static bool ModTextFieldOpen { get; set; }

    /// <summary>
    /// True while the player is typing, so no keyboard hotkey fires into a chat line.
    /// <c>InputFieldChecker</c> only lives in the mission editor, so in a match chat is known by the
    /// cursor flag <c>ChatBox</c> sets while open. The chat opens in <c>MessageUI.LateUpdate</c>,
    /// after every mod hotkey has read the frame, so the frame of the game's own "Open Chat" press
    /// (T by default, which is also AIR COMMAND) counts as typing too.
    /// </summary>
    internal static bool IsTyping =>
        ModTextFieldOpen
        || InputFieldChecker.InsideInputField
        || CursorManager.GetFlag(CursorFlags.Chat)
        || (ChatBox.ChatAllowed && ReInput.isReady && ReInput.players.GetPlayer(0).GetButtonDown("Open Chat"));

    internal static bool IsDown(KeyboardShortcut shortcut)
    {
        return shortcut.MainKey != KeyCode.None
            && !BlockedByTyping(shortcut.MainKey)
            && Input.GetKeyDown(shortcut.MainKey)
            && AreModifiersPressed(shortcut);
    }

    /// <summary>What swallowed this frame's press of the key, or null when it wasn't pressed or gets through.</summary>
    internal static string? DescribeBlockedPress(KeyboardShortcut shortcut)
    {
        if (shortcut.MainKey == KeyCode.None || !Input.GetKeyDown(shortcut.MainKey) || IsDown(shortcut))
        {
            return null;
        }

        return ModTextFieldOpen ? "a text field of the command view has the keyboard"
            : InputFieldChecker.InsideInputField ? "a text field of the game or a menu has the keyboard"
            : IsTyping ? "the chat has the keyboard"
            : "its modifier key isn't held";
    }

    internal static bool IsUp(KeyboardShortcut shortcut)
    {
        return shortcut.MainKey != KeyCode.None && Input.GetKeyUp(shortcut.MainKey);
    }

    internal static bool IsPressed(KeyboardShortcut shortcut)
    {
        return shortcut.MainKey != KeyCode.None
            && !BlockedByTyping(shortcut.MainKey)
            && Input.GetKey(shortcut.MainKey)
            && AreModifiersPressed(shortcut);
    }

    /// <summary>1 while <paramref name="positive"/> is held, -1 while <paramref name="negative"/> is, 0 with both or none.</summary>
    internal static float Axis(KeyboardShortcut positive, KeyboardShortcut negative)
    {
        return (IsPressed(positive) ? 1f : 0f) - (IsPressed(negative) ? 1f : 0f);
    }

    // Mouse buttons type nothing, so clicks keep working with the chat open.
    private static bool BlockedByTyping(KeyCode key)
    {
        return (key < KeyCode.Mouse0 || key > KeyCode.Mouse6) && IsTyping;
    }

    private static bool AreModifiersPressed(KeyboardShortcut shortcut)
    {
        foreach (KeyCode modifier in shortcut.Modifiers)
        {
            if (!Input.GetKey(modifier))
            {
                return false;
            }
        }

        return true;
    }
}
