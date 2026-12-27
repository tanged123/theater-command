using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Reflection;
using BepInEx;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// The two fonts of the mod's windows, the pair NOWT's menus use. They ship inside the DLL
/// (UI/Fonts), are written to BepInEx/cache once, and are loaded from there.
/// </summary>
internal static class CommanderFonts
{
    private const string Probe = "ABMgi0$";

    private static bool tried;
    private static Font? wideFont;
    private static Font? textFont;

    /// <summary>Both fonts, or false when either one can't draw: the caller then uses the game's.</summary>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A missing font must not take the windows down with it; the game's fonts stand in.")]
    internal static bool TryLoad(out Font? wide, out Font? text)
    {
        if (!tried)
        {
            tried = true;
            try
            {
                wideFont = Load("Michroma-Regular.ttf");
                textFont = Load("TheaterText.ttf");
            }
            catch (Exception exception)
            {
                CommanderPlugin.Log.LogWarning($"The windows' own fonts did not load, using the game's: {exception.Message}");
            }

            if (wideFont != null && textFont != null)
            {
                CommanderPlugin.Log.LogInfo("The windows' own fonts are loaded.");
            }
        }

        wide = wideFont;
        text = textFont;
        return wide != null && text != null;
    }

    private static Font? Load(string file)
    {
        using Stream? data = Assembly.GetExecutingAssembly().GetManifestResourceStream("TheaterCommand.Fonts." + file);
        if (data == null)
        {
            throw new FileNotFoundException(file);
        }

        string folder = Path.Combine(Paths.CachePath, "TheaterCommand-fonts");
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, file);
        if (!File.Exists(path) || new FileInfo(path).Length != data.Length)
        {
            using FileStream copy = File.Create(path);
            data.CopyTo(copy);
        }

        // Unity reads the file itself when the name is a path.
        Font font = new(path) { hideFlags = HideFlags.HideAndDontSave };
        if (CanDraw(font))
        {
            return font;
        }

        CommanderPlugin.Log.LogWarning($"The font {file} loaded without glyphs, using the game's fonts.");
        UnityEngine.Object.Destroy(font);
        return null;
    }

    private static bool CanDraw(Font font)
    {
        const int size = 15;
        font.RequestCharactersInTexture(Probe, size);
        foreach (char letter in Probe)
        {
            if (!font.GetCharacterInfo(letter, out CharacterInfo info, size) || info.advance <= 0 || info.glyphWidth <= 0)
            {
                return false;
            }
        }

        return true;
    }
}
