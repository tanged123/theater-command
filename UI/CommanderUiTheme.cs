using System.Collections.Generic;
using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// Central IMGUI look for every Commander surface, made to sit beside NOWT's menus: plain dark panels
/// without lines or frames, one font in normal case, white for names and values and grey for the rest.
/// What is picked or open lies on a soft light patch. Gold is for the one button that goes ahead.
/// Without its own font it falls back to the game's Barlow, at the sizes that needs.
/// </summary>
internal static class CommanderUiTheme
{
    /// <summary>How much of a window its title takes; what is in it starts below.</summary>
    internal const float TitleHeight = 46f;

    /// <summary>The room between a window's side and what is in it.</summary>
    internal const float Inside = 16f;

    /// <summary>How far a tooltip stands off the mouse: one row and a half of a list.</summary>
    private const float TooltipGap = 44f;
    private const float TooltipWidth = 360f;
    private const float MeasuredShare = 0.95f;
    private const int TooltipWindowId = 0x47435449;

    /// <summary>How see-through a panel is.</summary>
    private const float PanelAlpha = 0.93f;

    /// <summary>Every texture and the skin this theme made, destroyed on a rebuild.</summary>
    private static readonly List<Object> Owned = new();

    // Fixed text colours. The player picks the accent and the plate; text is not themable,
    // because coloured body text on a coloured plate is the first thing that stops reading.
    // They are the colours of NOWT's menus: names and values, sentences, small labels, danger.
    private static readonly Color TextColor = Color.white;
    private static readonly Color MutedText = new(0.604f, 0.620f, 0.643f, 1f);
    private static readonly Color DarkText = new(0.082f, 0.086f, 0.106f, 1f);
    private static readonly Color RedText = new(1f, 0.560f, 0.400f, 1f);

    private static Color neon;
    private static Color background;

    /// <summary>Settings > Visuals > Plain UI: opaque plates and bigger text.</summary>
    private static bool plain;

    private static bool initialized;
    private static bool dirty;
    private static GUISkin? baseSkin;
    private static Font? bodyFont;
    private static string hoverText = string.Empty;
    private static string tooltipText = string.Empty;
    private static Vector2 tooltipSize;
    private static bool ownFont;
    private static float nextFontProbe;

    private static Texture2D? windowTexture;
    private static Texture2D? panelTexture;
    private static Texture2D? insetTexture;
    private static Texture2D? fieldTexture;
    private static Texture2D? buttonTexture;
    private static Texture2D? buttonHoverTexture;
    private static Texture2D? buttonActiveTexture;
    private static Texture2D? primaryTexture;
    private static Texture2D? primaryHoverTexture;
    private static Texture2D? selectedTexture;
    private static Texture2D? dangerTexture;
    private static Texture2D? dangerHoverTexture;
    private static Texture2D? toastTexture;
    private static Texture2D? trackTexture;
    private static Texture2D? thumbTexture;
    private static Texture2D? toggleOnTexture;
    private static Texture2D? borderTexture;

    internal static GUIStyle Window { get; private set; } = null!;

    internal static GUIStyle Panel { get; private set; } = null!;

    /// <summary>The font of everything that is read, for text drawn outside the windows.</summary>
    internal static Font? TextFont => bodyFont;

    /// <summary>A recessed well: lists, readouts and previews sit in one of these.</summary>
    internal static GUIStyle Inset { get; private set; } = null!;

    internal static GUIStyle Button { get; private set; } = null!;

    internal static GUIStyle PrimaryButton { get; private set; } = null!;

    internal static GUIStyle DangerButton { get; private set; } = null!;

    internal static GUIStyle SelectedButton { get; private set; } = null!;

    /// <summary>Flat title-bar button (close, help): no plate until hovered.</summary>
    internal static GUIStyle ChromeButton { get; private set; } = null!;

    internal static GUIStyle Label { get; private set; } = null!;

    internal static GUIStyle MutedLabel { get; private set; } = null!;

    internal static GUIStyle WarningLabel { get; private set; } = null!;

    internal static GUIStyle Header { get; private set; } = null!;

    /// <summary>Small quiet caption over a part of a panel.</summary>
    internal static GUIStyle Caption { get; private set; } = null!;

    /// <summary>Large figures: funds, counts, prices.</summary>
    internal static GUIStyle Figure { get; private set; } = null!;

    internal static GUIStyle Money { get; private set; } = null!;

    /// <summary>A tab of the command bar: text alone, white while its window is open.</summary>
    internal static GUIStyle Tab { get; private set; } = null!;

    internal static GUIStyle OpenTab { get; private set; } = null!;

    internal static GUIStyle HelpButton { get; private set; } = null!;

    internal static GUIStyle Toggle { get; private set; } = null!;

    /// <summary>The refusal banner: a red plate the player cannot mistake for a status line.</summary>
    internal static GUIStyle Alert { get; private set; } = null!;

    /// <summary>Plateless label for markers drawn over the 3D scene. It carries its own dark
    /// halo instead of a background box, because a box big enough to read is a box big enough
    /// to hide whatever the marker is pointing at.</summary>
    internal static GUIStyle WorldLabel { get; private set; } = null!;

    /// <summary>Neutral dark plate for alert toasts, which tint themselves with GUI.color.</summary>
    internal static GUIStyle Toast { get; private set; } = null!;

    /// <summary>Skin installed for the OnGUI pass so scrollbars and sliders match the theme.</summary>
    internal static GUISkin Skin { get; private set; } = null!;

    internal static Color Accent => neon;

    /// <summary>For sentences and notes.</summary>
    internal static Color BodyColor { get; } = new(0.788f, 0.800f, 0.816f, 1f);

    /// <summary>For what can't be done or is being lost.</summary>
    internal static Color Danger { get; } = new(0.878f, 0.416f, 0.227f, 1f);

    /// <summary>For what is done or can go ahead.</summary>
    internal static Color Done { get; } = new(0.561f, 1f, 0.643f, 1f);

    internal static Color Friendly => GameAssets.i != null ? GameAssets.i.HUDFriendly : Accent;

    internal static Texture2D BorderTexture
    {
        get
        {
            Ensure();
            return borderTexture!;
        }
    }

    /// <summary>
    /// A colour as text has to be told it. The game draws in linear light and Unity's window text skips the
    /// conversion that its plates and lines get, so a grey letter came out at half its brightness. Use it
    /// for every text colour: a style's, <c>GUI.contentColor</c>, and <c>GUI.color</c> around a label.
    /// </summary>
    internal static Color Ink(Color color)
    {
        return QualitySettings.activeColorSpace == ColorSpace.Linear ? color.gamma : color;
    }

    /// <summary>Rebuild the theme from Settings > Visuals on the next draw pass.</summary>
    internal static void Refresh()
    {
        dirty = true;
    }

    internal static void Ensure()
    {
        // The game's fonts load with its menus, which can be after the first draw: keep looking,
        // once a second, and rebuild when they turn up.
        if ((bodyFont == null) && Time.realtimeSinceStartup >= nextFontProbe)
        {
            nextFontProbe = Time.realtimeSinceStartup + 1f;
            if (FindFont())
            {
                dirty = true;
            }
        }

        // A rebuild destroys the old skin, so it waits for a moment the skin is not installed:
        // the mode controller calls Ensure before it installs it, every frame.
        if (initialized && !(dirty && GUI.skin != Skin))
        {
            return;
        }

        baseSkin ??= GUI.skin;
        for (int i = 0; i < Owned.Count; i++)
        {
            Object.Destroy(Owned[i]);
        }

        Owned.Clear();
        initialized = true;
        dirty = false;

        plain = CommanderSettings.PlainUi;
        neon = Opaque(CommanderSettings.AccentColor);
        background = Opaque(CommanderSettings.BackgroundColor);

        windowTexture = MakePlate(Alpha(background, PanelAlpha));
        panelTexture = windowTexture;
        toastTexture = MakePlate(Alpha(Lift(background, 0.05f), 0.98f));
        insetTexture = MakePlate(Light(0.05f));
        fieldTexture = MakePlate(Light(0.09f));
        buttonTexture = MakePlate(Light(0.11f));
        buttonHoverTexture = MakePlate(Light(0.19f));
        buttonActiveTexture = MakePlate(Light(0.26f));
        selectedTexture = MakePlate(Light(0.24f));
        primaryTexture = MakePlate(neon);
        primaryHoverTexture = MakePlate(Color.Lerp(neon, Color.white, 0.3f));
        dangerTexture = MakePlate(new Color(RedText.r, RedText.g, RedText.b, plain ? 0.3f : 0.14f));
        dangerHoverTexture = MakePlate(new Color(RedText.r, RedText.g, RedText.b, 0.4f));
        trackTexture = MakePlate(Light(0.13f));
        thumbTexture = MakePlate(Light(0.35f));
        toggleOnTexture = MakePlate(TextColor);
        borderTexture = MakePlate(neon);

        // Plain text is one size up; more than that overflows the fixed-height rows. The mod's own font
        // is narrow, so it is drawn larger in the same room than the game's.
        int bump = plain ? 1 : 0;
        int text = (ownFont ? 16 : 13) + bump;
        int heading = (ownFont ? 19 : 15) + bump;
        int caption = (ownFont ? 15 : 12) + bump;
        Color muted = plain ? Color.Lerp(MutedText, TextColor, 0.5f) : MutedText;
        Color sentence = plain ? TextColor : BodyColor;

        Label = new GUIStyle(baseSkin.label)
        {
            font = bodyFont,
            fontSize = text,
            normal = { textColor = Ink(TextColor) },
            wordWrap = true,
            alignment = TextAnchor.MiddleLeft,
        };

        // Barlow drops its word spaces below 13 px ("Clickavehicle"), so nothing reads smaller.
        MutedLabel = new GUIStyle(Label)
        {
            fontSize = text,
            normal = { textColor = Ink(sentence) },
        };
        WarningLabel = new GUIStyle(Label)
        {
            fontSize = text,
            normal = { textColor = Ink(new Color(1f, 0.74f, 0.32f, 1f)) },
        };
        Header = new GUIStyle(Label)
        {
            fontSize = heading,
        };
        Caption = new GUIStyle(Header)
        {
            fontSize = caption,
            wordWrap = false,
            normal = { textColor = Ink(muted) },
        };
        Figure = new GUIStyle(Header)
        {
            fontSize = (ownFont ? 20 : 17) + bump,
            wordWrap = false,
        };
        Window = new GUIStyle(baseSkin.window)
        {
            font = bodyFont,
            normal = { background = windowTexture, textColor = Ink(Color.white) },
            onNormal = { background = windowTexture, textColor = Ink(Color.white) },
            contentOffset = Vector2.zero,
            border = NoBorder(),
            overflow = NoBorder(),
            padding = new RectOffset((int)Inside, 10, 11, 10),
            fontSize = heading,
            fontStyle = FontStyle.Normal,
            alignment = TextAnchor.UpperLeft,
        };
        Panel = new GUIStyle(baseSkin.box)
        {
            font = bodyFont,
            normal = { background = panelTexture, textColor = Ink(TextColor) },
            border = NoBorder(),
            padding = new RectOffset(8, 8, 8, 8),
        };
        Inset = new GUIStyle(Panel)
        {
            normal = { background = insetTexture, textColor = Ink(TextColor) },
        };
        Button = new GUIStyle(baseSkin.button)
        {
            font = bodyFont,
            normal = { background = buttonTexture, textColor = Ink(TextColor) },
            hover = { background = buttonHoverTexture, textColor = Ink(Color.white) },
            active = { background = buttonActiveTexture, textColor = Ink(Color.white) },
            focused = { background = buttonTexture, textColor = Ink(TextColor) },
            border = NoBorder(),
            padding = new RectOffset(8, 8, 4, 4),
            fontSize = text,
            alignment = TextAnchor.MiddleCenter,
            wordWrap = true,
        };
        PrimaryButton = new GUIStyle(Button)
        {
            normal = { background = primaryTexture, textColor = Ink(DarkText) },
            hover = { background = primaryHoverTexture, textColor = Ink(DarkText) },
            focused = { background = primaryTexture, textColor = Ink(DarkText) },
        };
        DangerButton = new GUIStyle(Button)
        {
            normal = { background = dangerTexture, textColor = Ink(RedText) },
            hover = { background = dangerHoverTexture, textColor = Ink(Color.white) },
            active = { background = dangerHoverTexture, textColor = Ink(Color.white) },
            focused = { background = dangerTexture, textColor = Ink(RedText) },
        };
        SelectedButton = new GUIStyle(Button)
        {
            normal = { background = selectedTexture, textColor = Ink(Color.white) },
            hover = { background = selectedTexture, textColor = Ink(Color.white) },
            focused = { background = selectedTexture, textColor = Ink(Color.white) },
        };
        ChromeButton = new GUIStyle(Button)
        {
            normal = { background = null, textColor = Ink(muted) },
            hover = { background = null, textColor = Ink(Color.white) },
            active = { background = null, textColor = Ink(Color.white) },
            focused = { background = null, textColor = Ink(muted) },
            fontSize = text + 1,
            padding = new RectOffset(0, 0, 0, 0),
        };
        Toast = new GUIStyle(Button)
        {
            normal = { background = toastTexture, textColor = Ink(Color.white) },
            hover = { background = toastTexture, textColor = Ink(Color.white) },
            active = { background = toastTexture, textColor = Ink(Color.white) },
            focused = { background = toastTexture, textColor = Ink(Color.white) },
            border = NoBorder(),
            padding = new RectOffset(10, 10, 4, 4),
            alignment = TextAnchor.MiddleLeft,
        };
        Alert = new GUIStyle(Label)
        {
            normal = { background = dangerTexture, textColor = Ink(new Color(1f, 0.82f, 0.80f, 1f)) },
            border = NoBorder(),
            padding = new RectOffset(16, 16, 9, 9),
            fontSize = 17 + bump,
            alignment = TextAnchor.MiddleCenter,
        };
        HelpButton = new GUIStyle(ChromeButton);
        Tab = new GUIStyle(ChromeButton)
        {
            active = { background = null, textColor = Ink(Color.white) },
            wordWrap = false,
        };
        OpenTab = new GUIStyle(Tab)
        {
            normal = { background = null, textColor = Ink(Color.white) },
            hover = { background = null, textColor = Ink(Color.white) },
            focused = { background = null, textColor = Ink(Color.white) },
        };

        // No plate of its own: Check draws the box, centred on the row, and this is the label.
        Toggle = new GUIStyle(baseSkin.toggle)
        {
            font = bodyFont,
            normal = { background = null, textColor = Ink(sentence) },
            hover = { background = null, textColor = Ink(Color.white) },
            active = { background = null, textColor = Ink(TextColor) },
            onNormal = { background = null, textColor = Ink(TextColor) },
            onHover = { background = null, textColor = Ink(Color.white) },
            onActive = { background = null, textColor = Ink(TextColor) },
            border = new RectOffset(0, 0, 0, 0),
            overflow = new RectOffset(0, 0, 0, 0),
            padding = new RectOffset(30, 6, 2, 2),
            contentOffset = Vector2.zero,
            alignment = TextAnchor.MiddleLeft,
            fontSize = text,
            wordWrap = true,
        };
        WorldLabel = new GUIStyle(baseSkin.label)
        {
            font = bodyFont,
            fontSize = (ownFont ? 15 : 11) + bump,
            alignment = TextAnchor.MiddleCenter,
            wordWrap = false,
            padding = new RectOffset(0, 0, 0, 0),
            normal = { background = null, textColor = Ink(Color.white) },
        };
        Money = new GUIStyle(Label)
        {
            fontSize = (ownFont ? 17 : 15) + bump,
            alignment = TextAnchor.MiddleCenter,
            wordWrap = false,
            padding = new RectOffset(4, 4, 0, 0),
            clipping = TextClipping.Overflow,
        };

        BuildSkin();
        Owned.Add(Skin);
    }

    /// <summary>Draws the letters of every text style into the fonts' pictures, one style at a time.</summary>
    internal static IEnumerable<bool> PrepareLetters()
    {
        if (!initialized)
        {
            yield break;
        }

        System.Text.StringBuilder letters = new();
        for (char letter = ' '; letter <= '~'; letter++)
        {
            letters.Append(letter);
        }

        string text = letters.ToString();
        foreach (GUIStyle style in new[] { Label, Header, Caption, Figure, Money, WorldLabel })
        {
            if (style.font != null && style.font.dynamic)
            {
                style.font.RequestCharactersInTexture(text, style.fontSize, style.fontStyle);
                yield return true;
            }
        }
    }

    /// <summary>Keeps a window on screen and below the command bar along the top edge.</summary>
    internal static Rect ClampWindow(Rect rect, float margin = 12f)
    {
        float top = CommanderPanelLayout.Top + 2f;
        rect.width = Mathf.Min(rect.width, Mathf.Max(160f, CommanderUiScale.Width - (margin * 2f)));
        rect.height = Mathf.Min(rect.height, Mathf.Max(120f, CommanderPanelLayout.Bottom - top));
        rect.x = Mathf.Clamp(rect.x, margin, Mathf.Max(margin, CommanderUiScale.Width - rect.width - margin));
        rect.y = Mathf.Clamp(rect.y, top, Mathf.Max(top, CommanderPanelLayout.Bottom - rect.height));
        return rect;
    }

    /// <summary>A quiet caption over a part of a panel. Returns the y under it.</summary>
    internal static float DrawSection(Rect rect, string title)
    {
        Ensure();
        GUI.Label(new Rect(rect.x, rect.y, rect.width, 22f), title, Caption);
        return rect.y + 25f;
    }

    /// <summary>Horizontal fill bar, for condition, ammunition, stock and progress.</summary>
    internal static void DrawBar(Rect rect, float fraction, Color fill)
    {
        Ensure();
        Color previous = GUI.color;
        GUI.color = Light(0.14f);
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = fill;
        GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width * Mathf.Clamp01(fraction), rect.height), Texture2D.whiteTexture);
        GUI.color = previous;
    }

    /// <summary>The colour a 0-1 health-style fraction reads as: green, amber, red.</summary>
    internal static Color StatusColor(float fraction)
    {
        return fraction > 0.6f ? new Color(0.36f, 0.76f, 0.52f, 1f)
            : fraction > 0.3f ? new Color(0.92f, 0.70f, 0.28f, 1f)
            : new Color(0.88f, 0.32f, 0.30f, 1f);
    }

    /// <summary>The colour of a line in the alerts and the battle log: red is bad, green is good, gold asks for something.</summary>
    internal static Color EventColor(CommanderAlertService.LogKind kind)
    {
        return kind switch
        {
            CommanderAlertService.LogKind.Attack or CommanderAlertService.LogKind.Loss or CommanderAlertService.LogKind.Setback => Danger,
            CommanderAlertService.LogKind.Kill or CommanderAlertService.LogKind.Gain => Done,
            CommanderAlertService.LogKind.Supply => neon,
            _ => TextColor,
        };
    }

    internal static void DrawFrame(Rect rect, float thickness = 2f)
    {
        Ensure();
        GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width, thickness), borderTexture!);
        GUI.DrawTexture(new Rect(rect.x, rect.yMax - thickness, rect.width, thickness), borderTexture!);
        GUI.DrawTexture(new Rect(rect.x, rect.y, thickness, rect.height), borderTexture!);
        GUI.DrawTexture(new Rect(rect.xMax - thickness, rect.y, thickness, rect.height), borderTexture!);
    }

    /// <summary>
    /// A check box: <see cref="Toggle"/> for the label and the click, and a box drawn at the row's
    /// vertical centre, with a white middle when on. IMGUI's own toggle stretches its background
    /// over the whole row, which read as a text field rather than a switch.
    /// </summary>
    internal static bool Check(Rect rect, bool value, string text, GUIStyle style)
    {
        return Check(rect, value, new GUIContent(text), style);
    }

    internal static bool Check(Rect rect, bool value, GUIContent content, GUIStyle style)
    {
        Ensure();
        bool result = GUI.Toggle(rect, value, content, style);
        if (Event.current.type == EventType.Repaint)
        {
            float size = plain ? 18f : 16f;
            Rect box = new(rect.x + 6f, Mathf.Round(rect.center.y - (size * 0.5f)), size, size);
            bool hovered = GUI.enabled && rect.Contains(Event.current.mousePosition);
            Color previous = GUI.color;
            GUI.color = Light(hovered ? 0.28f : 0.18f);
            GUI.DrawTexture(box, Texture2D.whiteTexture);
            if (result)
            {
                GUI.color = TextColor;
                GUI.DrawTexture(new Rect(box.x + 4f, box.y + 4f, box.width - 8f, box.height - 8f), Texture2D.whiteTexture);
            }

            GUI.color = previous;
        }

        return result;
    }

    /// <summary>A soft light patch, for what is one thing within a panel.</summary>
    internal static void DrawPatch(Rect rect, float strength = 0.05f)
    {
        DrawFlat(rect, Light(strength));
    }

    /// <summary>A gold line, for what is on or being dragged.</summary>
    internal static void DrawAccentLine(Rect rect)
    {
        DrawFlat(rect, neon);
    }

    /// <summary>A light grey line, for marks that must be found but say nothing.</summary>
    internal static void DrawQuietLine(Rect rect)
    {
        DrawFlat(rect, Lift(background, 0.35f));
    }

    /// <summary>The background of one line in a list: a soft patch when picked, a fainter one under the mouse.</summary>
    internal static void DrawListRow(Rect rect, bool picked, bool hovered)
    {
        if (picked)
        {
            DrawPatch(rect, 0.14f);
        }
        else if (hovered && GUI.enabled)
        {
            DrawPatch(rect, 0.06f);
        }
    }

    /// <summary>The mark before a group's name: a minus while its lines show, a plus while they are folded.</summary>
    internal static void DrawFoldMark(Rect rect, bool open)
    {
        Color grey = Lift(background, 0.5f);
        DrawFlat(new Rect(rect.x, Mathf.Round(rect.center.y), 9f, 1f), grey);
        if (!open)
        {
            DrawFlat(new Rect(rect.x + 4f, Mathf.Round(rect.center.y) - 4f, 1f, 9f), grey);
        }
    }

    /// <summary>A dark strip along the top or bottom of the screen.</summary>
    internal static void DrawStrip(Rect rect)
    {
        DrawFlat(rect, Alpha(background, PanelAlpha));
    }

    /// <summary>Straight line between two GUI-space points, used for order routes.</summary>
    internal static void DrawLine(Vector2 from, Vector2 to, Color color, float thickness = 2f)
    {
        Ensure();
        Vector2 delta = to - from;
        float length = delta.magnitude;
        if (length < 0.5f)
        {
            return;
        }

        Matrix4x4 previousMatrix = GUI.matrix;
        Color previousColor = GUI.color;
        GUI.color = color;

        // Rotate about `from` in GUI space. GUIUtility.RotateAroundPivot composes the pivot the
        // other way round - outside the UI scale matrix - so it swung every line away from its
        // own start point by however far the UI scale moved that point.
        float angle = Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg;
        GUI.matrix = previousMatrix
            * Matrix4x4.TRS(from, Quaternion.Euler(0f, 0f, angle), Vector3.one)
            * Matrix4x4.TRS(-(Vector3)from, Quaternion.identity, Vector3.one);

        // White, not the border slice: GUI.color multiplies, so drawing an orange attack route on
        // a green texture produced muddy olive lines instead of orange.
        GUI.DrawTexture(new Rect(from.x, from.y - (thickness * 0.5f), length, thickness), Texture2D.whiteTexture);
        GUI.matrix = previousMatrix;
        GUI.color = previousColor;
    }

    /// <summary>
    /// Marks a point in the 3D scene: four corner brackets around it with the label floating
    /// above them. The middle stays empty on purpose - the old filled plate sat right on top
    /// of the target it was marking, so an ordered attack hid the enemy behind a black box.
    /// Pass an empty label for a bare bracket.
    /// </summary>
    internal static void DrawWorldMarker(Vector2 point, string label, Color color, float size, string? below = null)
    {
        Ensure();
        float half = size * 0.5f;
        float arm = Mathf.Max(3f, size * 0.34f);
        float thickness = size >= 34f ? 2f : 1f;
        float left = point.x - half;
        float right = point.x + half;
        float top = point.y - half;
        float bottom = point.y + half;

        Color previous = GUI.color;
        GUI.color = color;

        // Top-left, top-right, bottom-left, bottom-right: one horizontal arm and one vertical
        // arm each, nothing across the middle.
        Bar(left, top, arm, thickness);
        Bar(left, top, thickness, arm);
        Bar(right - arm, top, arm, thickness);
        Bar(right - thickness, top, thickness, arm);
        Bar(left, bottom - thickness, arm, thickness);
        Bar(left, bottom - arm, thickness, arm);
        Bar(right - arm, bottom - thickness, arm, thickness);
        Bar(right - thickness, bottom - arm, thickness, arm);
        GUI.color = previous;

        Vector2 anchor = new(point.x, top - 2f);
        if (CommanderTacticalMapService.Instance?.TryGetOpenMapRect(out Rect map) == true && map.Contains(point))
        {
            label = ShortenLabel(label, map.width - 8f, WorldLabel);
            Vector2 text = WorldLabel.CalcSize(new GUIContent(label));
            anchor.x = Mathf.Clamp(anchor.x, map.x + 4f + (text.x * 0.5f), map.xMax - 4f - (text.x * 0.5f));
            anchor.y = Mathf.Max(anchor.y, map.y + text.y);
        }

        DrawWorldLabel(anchor, label, color);
        if (!string.IsNullOrEmpty(below))
        {
            DrawWorldLabel(new Vector2(point.x, bottom + 2f + WorldLabel.CalcSize(new GUIContent(below)).y), below!, color);
        }
    }

    /// <summary>Label with a dark halo, bottom-centred on <paramref name="anchor"/>.</summary>
    internal static void DrawWorldLabel(Vector2 anchor, string label, Color color)
    {
        if (string.IsNullOrEmpty(label))
        {
            return;
        }

        Ensure();
        Vector2 size = WorldLabel.CalcSize(new GUIContent(label));
        Rect rect = new(anchor.x - (size.x * 0.5f), anchor.y - size.y, size.x, size.y);
        Color previous = GUI.color;

        // A soft shadow instead of a plate: legible over sky, terrain or a unit, and it hides nothing. The copies
        // are half clear, so they darken what is behind the words without drawing a hard edge round them.
        GUI.color = new Color(0f, 0f, 0f, (plain ? 1f : 0.45f) * color.a);
        GUI.Label(new Rect(rect.x - 1f, rect.y, rect.width, rect.height), label, WorldLabel);
        GUI.Label(new Rect(rect.x + 1f, rect.y, rect.width, rect.height), label, WorldLabel);
        GUI.Label(new Rect(rect.x, rect.y + 1f, rect.width, rect.height), label, WorldLabel);
        GUI.Label(new Rect(rect.x, rect.y + 2f, rect.width, rect.height), label, WorldLabel);
        GUI.color = Ink(color);
        GUI.Label(rect, label, WorldLabel);
        GUI.color = previous;
    }

    /// <summary>A small plate with one line beside the mouse, for what is being placed.</summary>
    internal static void DrawCursorNote(string text, Color color)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        DrawNote(CommanderUiScale.ScreenToGui(Input.mousePosition) + new Vector2(22f, 18f), text, color);
    }

    /// <summary>A small plate with one line at <paramref name="at"/>, kept on the screen.</summary>
    internal static void DrawNote(Vector2 at, string text, Color color)
    {
        Ensure();
        Vector2 size = Label.CalcSize(new GUIContent(text));
        Rect plate = new(at.x, at.y, size.x + 24f, 32f);
        plate.x = Mathf.Min(plate.x, CommanderUiScale.Width - plate.width - 4f);
        plate.y = Mathf.Min(plate.y, CommanderUiScale.Height - plate.height - 4f);
        DrawFlat(plate, Alpha(background, PanelAlpha));
        Color previous = GUI.contentColor;
        GUI.contentColor = Ink(color);
        FitLineLabel(new Rect(plate.x + 12f, plate.y, plate.width - 20f, plate.height), text, Label);
        GUI.contentColor = previous;
    }

    /// <summary>The cross at the end of a window's title. True when it was pressed.</summary>
    internal static bool CloseButton(float windowWidth, string tooltip = "")
    {
        return Press(new Rect(windowWidth - 38f, 10f, 26f, 26f), new GUIContent("X", tooltip), ChromeButton);
    }

    internal static bool DrawHelpButton(float windowWidth, ref bool visible)
    {
        Ensure();
        if (GUI.Button(new Rect(windowWidth - 68f, 10f, 26f, 26f), "?", visible ? OpenTab : HelpButton))
        {
            visible = !visible;
        }

        DrawZoomButtons(windowWidth - 68f);
        return visible;
    }

    /// <summary>The - and + title-bar buttons, ending left of <paramref name="right"/> (the next button's x).</summary>
    internal static void DrawZoomButtons(float right)
    {
        Ensure();
        int id = CommanderWindowScale.Current;
        if (id == 0)
        {
            return;
        }

        if (GUI.Button(new Rect(right - 56f, 10f, 26f, 26f), new GUIContent("-", "Zoom this window out."), HelpButton))
        {
            CommanderWindowScale.Step(id, -0.1f);
        }

        if (GUI.Button(new Rect(right - 28f, 10f, 26f, 26f), new GUIContent("+", "Zoom this window in."), HelpButton))
        {
            CommanderWindowScale.Step(id, 0.1f);
        }
    }

    /// <summary>
    /// The <c>?</c> text. The box grows to fit the text rather than clipping it, and returns the
    /// height it took so a window can lay its content out below it.
    /// </summary>
    internal static float DrawHelpOverlay(Rect rect, string text)
    {
        Ensure();
        rect.height = Mathf.Max(rect.height, TextHeight(Label, text, rect.width - 20f) + 16f);
        GUI.Box(rect, string.Empty, Inset);
        GUI.Label(new Rect(rect.x + 10f, rect.y + 8f, rect.width - 20f, rect.height - 16f), text, Label);
        return rect.height;
    }

    /// <summary>
    /// The height a row has to be for every line of <paramref name="text"/> to read. A row too
    /// short for its own text does not clip it: the wrapped lines are centred on the row and each
    /// of them loses half its height, which is what "only half of each line is visible" looks
    /// like. Rows that can grow call this; rows wedged between other controls use
    /// <see cref="FitLabel"/> or <see cref="FitButton"/> instead.
    /// </summary>
    internal static float RowHeight(GUIStyle style, float width, string text, float minimum)
    {
        Ensure();
        return Mathf.Max(minimum, TextHeight(style, text, width));
    }

    /// <summary>
    /// The height <paramref name="text"/> needs when drawn <paramref name="width"/> wide. The interface is drawn
    /// scaled to the screen, and its letters can then come out a little wider than CalcHeight counts
    /// with. A line that only just fits when measured breaks when drawn, and the box is a line too short. So this
    /// measures with a little less width than there is.
    /// </summary>
    internal static float TextHeight(GUIStyle style, string text, float width)
    {
        return style.CalcHeight(new GUIContent(text), width * MeasuredShare);
    }

    /// <summary>Label at the largest font size whose text still fits <paramref name="rect"/>.</summary>
    internal static void FitLabel(Rect rect, string text, GUIStyle style)
    {
        int restore = Shrink(style, rect, new GUIContent(text));
        GUI.Label(rect, text, style);
        style.fontSize = restore;
    }

    /// <summary><see cref="FitLabel"/> held to one line: shrinks to fit the width, never wraps.</summary>
    internal static void FitLineLabel(Rect rect, string text, GUIStyle style)
    {
        Ensure();
        int restore = style.fontSize;
        bool wrap = style.wordWrap;
        style.wordWrap = false;
        GUIContent content = new(text);
        while (style.fontSize > 9 && style.CalcSize(content).x > rect.width)
        {
            style.fontSize--;
        }

        GUI.Label(rect, content, style);
        style.fontSize = restore;
        style.wordWrap = wrap;
    }

    /// <summary>One line that gets smaller down to <paramref name="smallest"/> and is cut short with dots if it still doesn't fit.</summary>
    internal static void FitClipLabel(Rect rect, string text, GUIStyle style, int smallest)
    {
        Ensure();
        int restore = style.fontSize;
        while (style.fontSize > smallest && style.CalcSize(new GUIContent(text)).x > rect.width)
        {
            style.fontSize--;
        }

        ClipLineLabel(rect, text, style);
        style.fontSize = restore;
    }

    /// <summary>One line at its full size, cut short with dots where it does not fit: for lists, where a shrunk line is unreadable.</summary>
    internal static void ClipLineLabel(Rect rect, string text, GUIStyle style)
    {
        Ensure();
        bool wrap = style.wordWrap;
        style.wordWrap = false;
        GUI.Label(rect, ShortenLabel(text, rect.width, style), style);
        style.wordWrap = wrap;
    }

    /// <summary>Button at the largest font size whose label still fits <paramref name="rect"/>, on more lines than one if need be.</summary>
    internal static bool FitButton(Rect rect, GUIContent content, GUIStyle style)
    {
        int restore = Shrink(style, rect, content);
        bool clicked = GUI.Button(rect, content, style);
        style.fontSize = restore;
        return clicked;
    }

    /// <summary>
    /// A button with one line of words, which get smaller where they are too long for it. The one that
    /// goes ahead, in <see cref="PrimaryButton"/>, says it in capitals.
    /// </summary>
    internal static bool Press(Rect rect, GUIContent content, GUIStyle style)
    {
        Ensure();
        if (style == PrimaryButton && !GUI.enabled)
        {
            // One that can't be pressed isn't what the player should do next, so it doesn't stand out.
            style = Button;
        }

        if (Event.current.type != EventType.Repaint || string.IsNullOrEmpty(content.text) || content.text.IndexOf('\n') >= 0)
        {
            return GUI.Button(rect, content, style);
        }

        if (style == PrimaryButton)
        {
            content = new GUIContent(Capitals(content.text), content.tooltip);
        }

        int size = style.fontSize;
        bool wrap = style.wordWrap;
        RectOffset padding = style.padding;
        style.wordWrap = false;
        while (style.fontSize > 9 && style.CalcSize(content).x - padding.horizontal > rect.width - 6f)
        {
            style.fontSize--;
        }

        bool clicked = GUI.Button(rect, content, style);
        style.fontSize = size;
        style.wordWrap = wrap;
        return clicked;
    }

    /// <summary>A tab inside a panel: a plain word, white while it is the open one.</summary>
    internal static bool PressTab(Rect rect, GUIContent content, bool open)
    {
        return Press(rect, content, open ? OpenTab : Tab);
    }

    internal static bool PressTab(Rect rect, string text, bool open)
    {
        return PressTab(rect, new GUIContent(text), open);
    }

    /// <summary>How wide a tab with this word is.</summary>
    internal static float TabWidth(string label)
    {
        Ensure();
        GUIStyle style = OpenTab;
        return Mathf.Ceil(style.CalcSize(new GUIContent(label)).x - style.padding.horizontal) + 6f;
    }

    /// <summary>A tab as wide as its word, at <paramref name="x"/>, which moves on to where the next one goes.</summary>
    internal static bool PressTabAt(ref float x, float y, float height, GUIContent content, bool open)
    {
        Ensure();
        GUIStyle style = open ? OpenTab : Tab;
        float width = Mathf.Ceil(style.CalcSize(new GUIContent(content.text)).x - style.padding.horizontal) + 6f;
        Rect rect = new(x - 3f, y, width, height);
        x += width + 18f;
        return PressTab(rect, content, open);
    }

    internal static bool Press(Rect rect, string text, GUIStyle style)
    {
        return Press(rect, new GUIContent(text), style);
    }

    /// <summary>
    /// Clears the hover text before a window or the whole view draws. IMGUI keeps the last hovered
    /// control's text, so a button that vanished under the mouse left its tooltip on screen.
    /// </summary>
    internal static void ForgetTooltip()
    {
        if (Event.current.type == EventType.Repaint)
        {
            GUI.tooltip = string.Empty;
        }
    }

    /// <summary>Starts a new look for what is under the mouse. Once per pass, before anything is drawn.</summary>
    internal static void BeginTooltips()
    {
        ForgetTooltip();
        if (Event.current.type == EventType.Repaint)
        {
            hoverText = string.Empty;
        }
    }

    /// <summary>
    /// Notes the hover text of the control under the mouse, for <see cref="DrawTooltip"/>. Every window calls it
    /// last, after its controls: IMGUI only knows the text once the hovered control has been drawn.
    /// </summary>
    internal static void KeepTooltip()
    {
        if (Event.current.type == EventType.Repaint && !string.IsNullOrEmpty(GUI.tooltip))
        {
            hoverText = GUI.tooltip;
        }
    }

    /// <summary>
    /// The hover text beside the cursor, over everything else. IMGUI draws every window above what is outside
    /// one, and nothing inside a window can leave it, so the text is a window of its own that stays in front. It
    /// shows what the pass before found, because windows are drawn after this.
    /// </summary>
    internal static void DrawTooltip()
    {
        if (Event.current.type == EventType.Layout)
        {
            tooltipText = hoverText;
        }

        if (tooltipText.Length == 0)
        {
            return;
        }

        Ensure();
        float oneLine = Label.CalcSize(new GUIContent(tooltipText)).x / MeasuredShare;
        float width = Mathf.Min(TooltipWidth, oneLine + 24f);
        float height = TextHeight(Label, tooltipText, width - 20f) + 14f;
        tooltipSize = new Vector2(width, height);
        Vector2 mouse = Event.current.mousePosition;

        // Clear of the row under the mouse and the ones beside it: below them, or above where there is no room.
        // Never under the mouse itself, or it would take the click.
        float y = mouse.y + TooltipGap;
        if (y + height > CommanderUiScale.Height - 8f)
        {
            y = Mathf.Max(8f, mouse.y - TooltipGap - height);
        }

        float x = Mathf.Clamp(mouse.x + 14f, 8f, Mathf.Max(8f, CommanderUiScale.Width - width - 8f));
        GUI.Window(TooltipWindowId, new Rect(x, y, width, height), DrawTooltipText, string.Empty, Toast);
        GUI.BringWindowToFront(TooltipWindowId);
    }

    internal static void DrawFlat(Rect rect, Color colour)
    {
        Ensure();
        Color previous = GUI.color;
        GUI.color = colour;
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = previous;
    }

    private static void DrawTooltipText(int id)
    {
        GUI.Label(new Rect(10f, 7f, tooltipSize.x - 20f, tooltipSize.y - 14f), tooltipText, Label);
    }

    /// <summary>A label cut short with dots until it is at most <paramref name="width"/> wide.</summary>
    private static string ShortenLabel(string label, float width, GUIStyle style)
    {
        string fitted = label;
        for (int length = label.Length - 1; length > 0 && style.CalcSize(new GUIContent(fitted)).x > width; length--)
        {
            fitted = label.Substring(0, length).TrimEnd() + "...";
        }

        return fitted;
    }

    /// <summary>The words in capitals. Prices stay as they are: "$300.0M" is another way to write a sum.</summary>
    private static string Capitals(string text)
    {
        if (text.IndexOf('$') < 0)
        {
            return text.ToUpperInvariant();
        }

        string[] words = text.Split(' ');
        for (int i = 0; i < words.Length; i++)
        {
            words[i] = words[i].IndexOf('$') >= 0 ? words[i] : words[i].ToUpperInvariant();
        }

        return string.Join(" ", words);
    }

    /// <summary>
    /// Drops <paramref name="style"/>'s font size a point at a time until <paramref name="content"/>
    /// fits, and returns the size the caller has to put back. The shared style is mutated for the
    /// one draw call that follows it: IMGUI is single threaded, and CalcHeight is the only way to
    /// ask whether a string fits a rect.
    /// </summary>
    private static int Shrink(GUIStyle style, Rect rect, GUIContent content)
    {
        Ensure();
        int restore = style.fontSize;
        while (style.fontSize > 9 && TextHeight(style, content.text, rect.width) > rect.height)
        {
            style.fontSize--;
        }

        return restore;
    }

    /// <summary>Copy of the active skin with themed scrollbars and sliders, installed during OnGUI.</summary>
    private static void BuildSkin()
    {
        Skin = Object.Instantiate(baseSkin!);
        Skin.hideFlags = HideFlags.HideAndDontSave;
        Skin.font = bodyFont;
        Skin.label = Label;
        Skin.box = Panel;
        Skin.button = Button;
        Skin.window = Window;
        Skin.toggle = Toggle;
        Skin.textField = new GUIStyle(Skin.textField)
        {
            font = bodyFont,
            fontSize = Label.fontSize,
            normal = { background = fieldTexture, textColor = Ink(TextColor) },
            hover = { background = fieldTexture, textColor = Ink(TextColor) },
            focused = { background = fieldTexture, textColor = Ink(Color.white) },
            border = NoBorder(),
            alignment = TextAnchor.MiddleLeft,
            padding = new RectOffset(12, 12, 2, 2),
        };

        GUIStyle track = new(Skin.verticalScrollbar)
        {
            normal = { background = trackTexture },
            border = NoBorder(),
            fixedWidth = plain ? 10f : 6f,
        };
        GUIStyle thumb = new(Skin.verticalScrollbarThumb)
        {
            normal = { background = thumbTexture },
            hover = { background = thumbTexture },
            active = { background = thumbTexture },
            border = NoBorder(),
            fixedWidth = plain ? 10f : 6f,
        };
        Skin.verticalScrollbar = track;
        Skin.verticalScrollbarThumb = thumb;
        Skin.horizontalScrollbar = new GUIStyle(track) { fixedWidth = 0f, fixedHeight = plain ? 10f : 6f };
        Skin.horizontalScrollbarThumb = new GUIStyle(thumb) { fixedWidth = 0f, fixedHeight = plain ? 10f : 6f };

        // No arrow buttons: modern rail look, and the thumb gets the whole track.
        Skin.verticalScrollbarUpButton = Blank();
        Skin.verticalScrollbarDownButton = Blank();
        Skin.horizontalScrollbarLeftButton = Blank();
        Skin.horizontalScrollbarRightButton = Blank();

        Skin.horizontalSlider = new GUIStyle(Skin.horizontalSlider)
        {
            normal = { background = trackTexture },
            border = NoBorder(),
            fixedHeight = plain ? 8f : 4f,
        };
        Skin.horizontalSliderThumb = new GUIStyle(Skin.horizontalSliderThumb)
        {
            normal = { background = toggleOnTexture },
            hover = { background = toggleOnTexture },
            active = { background = toggleOnTexture },
            border = NoBorder(),
            fixedWidth = plain ? 14f : 10f,
            fixedHeight = plain ? 20f : 16f,
        };
    }

    private static bool FindFont()
    {
        if (!ownFont && CommanderFonts.TryLoad(out Font? own))
        {
            ownFont = true;
            bodyFont = own;
            return true;
        }

        if (ownFont)
        {
            return false;
        }

        Font[] fonts = Resources.FindObjectsOfTypeAll<Font>();
        for (int i = 0; i < fonts.Length; i++)
        {
            // The game's menu font: its HUD font is as wide as a typewriter's.
            if (fonts[i] != null && fonts[i].name == "Barlow-Medium")
            {
                bodyFont = fonts[i];
            }
        }

        return bodyFont != null;
    }

    private static RectOffset NoBorder()
    {
        return new RectOffset(0, 0, 0, 0);
    }

    private static Color Opaque(Color color)
    {
        color.a = 1f;
        return color;
    }

    /// <summary>Plate translucency, which plain mode drops: the scene behind a plate is noise.</summary>
    private static Color Alpha(Color color, float alpha)
    {
        color.a = plain ? 1f : alpha;
        return color;
    }

    private static Color Lift(Color color, float amount)
    {
        return new Color(
            Mathf.Clamp01(color.r + amount),
            Mathf.Clamp01(color.g + amount),
            Mathf.Clamp01(color.b + amount),
            1f);
    }

    /// <summary>White laid over a panel, <paramref name="strength"/> of it; stronger in plain mode.</summary>
    private static Color Light(float strength)
    {
        return new Color(1f, 1f, 1f, plain ? Mathf.Min(1f, strength * 1.6f) : strength);
    }

    private static GUIStyle Blank()
    {
        return new GUIStyle { fixedWidth = 0f, fixedHeight = 0f };
    }

    private static void Bar(float x, float y, float width, float height)
    {
        GUI.DrawTexture(new Rect(x, y, width, height), Texture2D.whiteTexture);
    }

    /// <summary>A plate of one colour, without an edge.</summary>
    private static Texture2D MakePlate(Color fill)
    {
        const int size = 4;
        Texture2D texture = NewTexture(size, size);
        for (int i = 0; i < size * size; i++)
        {
            texture.SetPixel(i % size, i / size, fill);
        }

        return Finish(texture);
    }

    private static Texture2D NewTexture(int width, int height)
    {
        return new Texture2D(width, height, TextureFormat.RGBA32, mipChain: false)
        {
            hideFlags = HideFlags.HideAndDontSave,
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Point,
        };
    }

    private static Texture2D Finish(Texture2D texture)
    {
        texture.Apply(updateMipmaps: false, makeNoLongerReadable: true);
        Owned.Add(texture);
        return texture;
    }
}
