using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// The two fonts of the mod's windows, the pair NOWT's menus use. They ship inside the DLL as an asset
/// bundle (UI/Fonts), because a font made from a .ttf file at run time has no glyphs for window text.
/// </summary>
internal static class CommanderFonts
{
    private const string BundleName = "TheaterCommand.Fonts.fonts.bundle";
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
                // Never unloaded: the fonts draw new letters from the bundle's data for as long as the game runs.
                AssetBundle bundle = OpenBundle();
                wideFont = Load(bundle, "assets/michroma-regular.ttf");
                textFont = Load(bundle, "assets/theatertext.ttf");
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

    private static Font? Load(AssetBundle bundle, string file)
    {
        Font? font = bundle.LoadAsset<Font>(file);
        if (font != null && CanDraw(font))
        {
            font.hideFlags = HideFlags.HideAndDontSave;
            return font;
        }

        CommanderPlugin.Log.LogWarning($"The font {file} {(font == null ? "is missing" : "loaded without glyphs")}, using the game's fonts.");
        return null;
    }

    private static AssetBundle OpenBundle()
    {
        using Stream? data = Assembly.GetExecutingAssembly().GetManifestResourceStream(BundleName);
        if (data == null)
        {
            throw new FileNotFoundException(BundleName);
        }

        using MemoryStream copy = new();
        data.CopyTo(copy);
        AssetBundle? bundle = AssetBundle.LoadFromMemory(copy.ToArray());
        return bundle != null ? bundle : throw new InvalidDataException(BundleName);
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
