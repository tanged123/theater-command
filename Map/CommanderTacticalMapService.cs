using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace GroundControlRts;

internal sealed class CommanderTacticalMapService : ICommanderTickActive, ICommanderResetSession
{
    private const float MinimumMapSize = 240f;
    private const float PictureBrightness = 0.72f;
    private const float WordsEverySeconds = 2f;
    private const float TacticalMapMargin = 12f;

    private const float ResizeGripSize = 18f;
    private const float ToolsHeight = 26f;
    private const float ToolsInset = 8f;
    private const float ToolsGap = 3f;
    private const float HandleWidth = 22f;

    /// <summary>Height the large map leaves free for the selection, also while nothing is selected.</summary>
    private const float SelectionRoom = 190f;

    private static readonly MethodInfo? JumpCameraToMethod = AccessTools.Method(typeof(DynamicMap), "JumpCameraTo");

    /// <summary>The panels' dark, without the world showing through.</summary>
    private static readonly Color Background = new(20f / 255f, 22f / 255f, 25f / 255f, 1f);

    private readonly Vector3[] mapCorners = new Vector3[4];
    private readonly List<Text> words = new();
    private DynamicMap? activeMap;
    private bool tacticalOpen;
    private bool positionInitialized;

    /// <summary>The screen's width when the map was last placed.</summary>
    private float placedOnWidth;
    private bool dragging;
    private bool resizing;
    private float resizeRightEdge;

    // Height of the map area; mapWidth is set apart, so the box need not be square.
    private float mapSize = Mathf.Clamp(CommanderSettings.TacticalMapSize, MinimumMapSize, 2000f);
    private float mapWidth = Mathf.Clamp(CommanderSettings.TacticalMapWidth, MinimumMapSize, 4000f);
    private Vector2 dragOffset;
    private Rect mapWindowRect;
    private Vector2 dockedPosition;
    private Rect gripRect;
    private Rect toolsRect;
    private GameObject? hiddenVirtualMfd;
    private bool virtualMfdWasActive;

    /// <summary>The map fills the space between the panels (<see cref="LargeRect"/>) instead of its docked box.</summary>
    private bool large;
    private bool closeWithLarge;
    private Color? originalBackground;
    private Sprite? originalSprite;
    private Vector2Int? originalSoftness;
    private Color? originalPicture;
    private Image? picture;
    private float wordsAt;
    private int suppressExtraUiFrame = -1;
    private float lastAppliedUiScale = -1f;
    private Rect lastAppliedRect;
    private RawImage? coverageMapLayer;
    private Image? coverageOriginMarker;
    private GameObject? coverageLayerObject;

    internal CommanderTacticalMapService()
    {
        Instance = this;
    }

    internal static CommanderTacticalMapService? Instance { get; private set; }

    internal static bool AllowCommanderMapJump { get; private set; }

    internal bool IsOpen => tacticalOpen && DynamicMap.mapMaximized;

    internal bool IsLarge => IsOpen && large;

    internal bool IsFullscreenOpen => !tacticalOpen && DynamicMap.mapMaximized;

    internal bool SuppressMapFollow { get; set; }

    /// <summary>Where the map's buttons begin, in GUI units.</summary>
    internal float ToolsLeft => toolsRect.width > 0f ? toolsRect.x : mapWindowRect.xMax;

    internal bool SuppressExtraUiThisFrame => suppressExtraUiFrame == Time.frameCount;

    private static float MaximumMapWidth => Mathf.Max(MinimumMapSize, CommanderUiScale.Width - (TacticalMapMargin * 2f));

    private static float MaximumMapHeight => Mathf.Max(MinimumMapSize, CommanderUiScale.Height - (TacticalMapMargin * 2f));

    public void TickActive()
    {
        if (IsLarge && CommanderGameInput.CancelDown)
        {
            suppressExtraUiFrame = Time.frameCount;
            Shrink();
            return;
        }

        if (!tacticalOpen)
        {
            return;
        }

        if (!DynamicMap.mapMaximized || activeMap == null)
        {
            tacticalOpen = false;
            large = false;
            dragging = false;
            SuppressMapFollow = false;
            activeMap = null;
            return;
        }

        if (large)
        {
            mapWindowRect = LargeRect();
        }
        else
        {
            FollowScreen();
            ClampMapSize();
            mapWindowRect = CommanderUiTheme.ClampWindow(
                new Rect(dockedPosition.x, dockedPosition.y, mapWidth, mapSize),
                TacticalMapMargin);
            dockedPosition = mapWindowRect.position;
        }

        if (!Mathf.Approximately(lastAppliedUiScale, CommanderUiScale.Scale) || lastAppliedRect != mapWindowRect)
        {
            ApplyLayout();
        }

        HideFullMapPanels();
        SyncCoverageLayer();
        SetWords();
    }

    public void ResetSession()
    {
        RestoreScale(activeMap);
        RestoreVirtualMfd();
        tacticalOpen = false;
        large = false;
        dragging = false;
        SuppressMapFollow = false;
        activeMap = null;
        suppressExtraUiFrame = -1;
        lastAppliedUiScale = -1f;
        lastAppliedRect = default;
        CommanderMapStacks.Clear();
        DestroyCoverageLayer();
    }

    /// <summary>
    /// How far the cursor is from a map icon's centre, squared, in screen pixels, or infinity when
    /// the cursor is not on the icon's own glyph.
    /// </summary>
    /// <remarks>
    /// The mod replaces <c>DynamicMap.MapControls</c>, so it picks icons itself. It measures to the
    /// visible <c>iconImage</c> rather than the icon's root transform, and accounts for glyph size, so
    /// large icons are clickable across their whole glyph. Both callers (the map's own click and the
    /// order path's hover) share this so they agree on what is under the cursor.
    /// <para>
    /// Only a cursor on the glyph counts. Among overlapping glyphs the nearest centre wins.
    /// </para>
    /// </remarks>
    internal static float IconPickDistanceSq(MapIcon icon, Vector2 screenPoint)
    {
        Image? image = icon.iconImage;
        if (image == null
            || CommanderMapStacks.IsFolded(icon)
            || !RectTransformUtility.RectangleContainsScreenPoint(CommanderMapBlocks.AreaOf(icon) ?? image.rectTransform, screenPoint, null))
        {
            return float.PositiveInfinity;
        }

        return ((Vector2)image.transform.position - screenPoint).sqrMagnitude;
    }

    /// <summary>
    /// The map's own controls have the cursor: the map is being moved or resized, or the cursor is on the
    /// corner grip or the buttons in the top corner. They lie on the map, so without this a click on
    /// them also panned it, or gave an order.
    /// </summary>
    internal bool OwnsPointer(Vector2 screenPoint)
    {
        return IsOpen && (dragging
            || resizing
            || gripRect.Contains(CommanderUiScale.ScreenToGui(screenPoint))
            || toolsRect.Contains(CommanderUiScale.ScreenToGui(screenPoint)));
    }

    /// <summary>The map picture inside its window, in GUI units. False while the window is closed.</summary>
    internal bool TryGetOpenMapRect(out Rect rect)
    {
        rect = IsOpen ? mapWindowRect : default;
        return IsOpen;
    }

    internal bool ContainsScreenPoint(Vector2 screenPoint)
    {
        Vector2 guiPoint = CommanderUiScale.ScreenToGui(screenPoint);
        return IsOpen && mapWindowRect.Contains(guiPoint);
    }

    internal void Toggle()
    {
        if (IsOpen)
        {
            Close();
        }
        else
        {
            Open();
        }
    }

    internal bool HandleMapKey()
    {
        if (IsLarge)
        {
            Shrink();
            return true;
        }

        return Enlarge();
    }

    /// <summary>
    /// The large map: the same window over all the space the panels leave. The game's own full-screen map is
    /// never used in RTS mode, because its pilot buttons and airbase picker have no use here and it lies under
    /// every panel.
    /// </summary>
    internal bool Enlarge()
    {
        bool wasOpen = IsOpen;
        if (!wasOpen && !Open())
        {
            return false;
        }

        closeWithLarge = !wasOpen;
        large = true;
        dragging = false;
        resizing = false;
        return true;
    }

    /// <summary>Back to the docked map, or to none if the large one was opened without it.</summary>
    internal void Shrink()
    {
        if (!large)
        {
            return;
        }

        large = false;
        if (closeWithLarge)
        {
            Close();
        }
    }

    internal bool Open()
    {
        DynamicMap? dynamicMap = SceneSingleton<DynamicMap>.i;
        if (dynamicMap == null)
        {
            return false;
        }

        DynamicMap.AllowedToOpen = true;
        if (!DynamicMap.mapMaximized)
        {
            dynamicMap.Maximize();
        }

        activeMap = dynamicMap;
        tacticalOpen = true;
        large = false;
        EnsureInitialPosition();
        ApplyLayout();
        wordsAt = 0f;
        SetWords();
        HideFullMapPanels();
        SyncCoverageLayer();
        return true;
    }

    /// <summary>
    /// Opens the mod's own map for a placement click — an air mission area, a naval rally point —
    /// and answers whether this call is the one that opened it, so the caller knows whether to put
    /// it away again. The compact RTS map is the only map the mod ever asks the player to work on:
    /// swapping to the fullscreen game map mid-order and back was the whole complaint.
    /// </summary>
    internal bool OpenForPlacement()
    {
        return !IsOpen && Open();
    }

    internal void HideCoverageLayer()
    {
        if (coverageLayerObject != null)
        {
            coverageLayerObject.SetActive(false);
        }
    }

    internal void Close()
    {
        DynamicMap? dynamicMap = activeMap ?? SceneSingleton<DynamicMap>.i;
        RestoreScale(dynamicMap);
        RestoreVirtualMfd();
        if (dynamicMap != null && DynamicMap.mapMaximized)
        {
            dynamicMap.Minimize();
        }

        CommanderMapStacks.Clear();
        tacticalOpen = false;
        large = false;
        dragging = false;
        resizing = false;
        SuppressMapFollow = false;
        activeMap = null;
        HideCoverageLayer();
    }

    internal void DrawControls()
    {
        CommanderUiTheme.Ensure();
        if (!IsOpen)
        {
            return;
        }

        DrawTools();
        if (!IsOpen)
        {
            return;
        }

        Rect mapRect = mapWindowRect;
        if (CommanderSettings.MapAllRoutes && CommanderMapRouteRenderer.NothingMoves)
        {
            CommanderUiTheme.DrawNote(new Vector2(mapRect.x + 10f, mapRect.yMax - 38f), "None of your units is on the move.", CommanderUiTheme.BodyColor);
        }

        if (large)
        {
            gripRect = default;
            return;
        }

        gripRect = new Rect(mapRect.x, mapRect.yMax - ResizeGripSize, ResizeGripSize, ResizeGripSize);
        HandleResize(gripRect);
    }

    internal void ResetLayoutPosition()
    {
        positionInitialized = false;
        if (IsOpen)
        {
            EnsureInitialPosition();
            ApplyLayout();
        }
    }

    /// <summary>Shows a place in the middle of the map, if the map is open.</summary>
    internal void CenterOn(GlobalPosition place)
    {
        if (IsOpen && activeMap != null)
        {
            CommanderTacticalMapPatches.CommanderTacticalMapControlsPatch.CenterOn(activeMap, place);
        }
    }

    internal bool JumpCameraToPosition(GlobalPosition position)
    {
        DynamicMap? dynamicMap = activeMap ?? SceneSingleton<DynamicMap>.i;
        if (dynamicMap == null || JumpCameraToMethod == null)
        {
            return false;
        }

        // It would only pull the camera back.
        CommanderCameraFollowService.Instance?.StopFollowing();
        Transform camera = SceneSingleton<CameraStateManager>.i.transform;
        float heightBefore = camera.position.y
            - CommanderCameraPatches.CommanderFreeCameraInputPatch.GroundHeightBelow(camera.position);
        AllowCommanderMapJump = true;
        try
        {
            JumpCameraToMethod.Invoke(dynamicMap, new object[] { position });

            // The base jump leaves the camera at a fixed height looking 30 degrees down. Back it
            // off along that same line until it sits at the player's height, so the clicked
            // point stays in the middle of the screen.
            float height = CommanderSettings.MapJumpKeepHeight ? heightBefore : CommanderSettings.MapJumpHeight;
            Vector3 focus = position.ToLocalPosition();
            focus.y = CommanderCameraPatches.CommanderFreeCameraInputPatch.GroundHeightBelow(focus);
            camera.position = focus - (camera.forward * (Mathf.Max(height, 20f) / Mathf.Max(-camera.forward.y, 0.1f)));
            return true;
        }
        finally
        {
            AllowCommanderMapJump = false;
        }
    }

    /// <summary>Projects a world coordinate onto the map canvas in screen pixels.</summary>
    internal bool TryWorldToMapScreen(GlobalPosition position, out Vector2 screenPosition)
    {
        screenPosition = default;
        DynamicMap? map = activeMap ?? SceneSingleton<DynamicMap>.i;
        if (map == null || !DynamicMap.mapMaximized || map.mapImage == null || map.mapDimension <= 0f)
        {
            return false;
        }

        // Inverse of DynamicMap.GetCursorCoordinates.
        float pixelsPerMeter = 900f * map.mapImage.transform.lossyScale.x / map.mapDimension;
        Vector3 origin = map.mapImage.transform.position;
        Vector3 offset = position.AsVector3();
        screenPosition = new Vector2(
            origin.x + (offset.x * pixelsPerMeter),
            origin.y + (offset.z * pixelsPerMeter));
        return RectTransformUtility.RectangleContainsScreenPoint(map.mapBackground.rectTransform, screenPosition, null);
    }

    /// <summary>A button in the map's corner, and where the next one goes. One that is off has dimmer words.</summary>
    private static bool Tool(ref float x, float y, float width, string label, string tip, bool? on = null)
    {
        Rect rect = new(x, y, width, ToolsHeight);
        x = rect.xMax + ToolsGap;
        CommanderUiTheme.DrawFlat(rect, Background);
        Color previous = GUI.contentColor;
        if (on == false)
        {
            GUI.contentColor = CommanderUiTheme.Ink(CommanderUiTheme.BodyColor);
        }

        bool pressed = CommanderUiTheme.Press(rect, new GUIContent(label, tip), on == true ? CommanderUiTheme.SelectedButton : CommanderUiTheme.Button);
        GUI.contentColor = previous;
        return pressed;
    }

    /// <summary>Six dots that say the map can be moved by them.</summary>
    private static void DrawHandle(Rect rect)
    {
        CommanderUiTheme.DrawFlat(rect, Background);
        CommanderUiTheme.DrawPatch(rect, 0.11f);
        GUI.Label(rect, new GUIContent(string.Empty, "Drag to move the map."), GUIStyle.none);
        Color dots = new(1f, 1f, 1f, rect.Contains(Event.current.mousePosition) ? 0.7f : 0.35f);
        for (int i = 0; i < 6; i++)
        {
            CommanderUiTheme.DrawFlat(new Rect(rect.center.x - 3f + ((i % 2) * 5f), rect.center.y - 6f + ((i / 2) * 5f), 2f, 2f), dots);
        }
    }

    private static void HideFullMapPanels()
    {
        GameplayUI? gameplayUi = SceneSingleton<GameplayUI>.i;
        gameplayUi?.HideSelectAirbase();
        gameplayUi?.HideSpectatorPanel();
        Instance?.HideVirtualMfd();
    }

    /// <summary>
    /// Between the open side panel and the alerts, and above the selection. The room for a usual selection is
    /// always kept, so picking a unit on the map doesn't move the map under the cursor.
    /// </summary>
    private static Rect LargeRect()
    {
        CommanderOverlayUi? overlay = CommanderOverlayUi.Instance;
        float margin = CommanderPanelLayout.Margin;
        float side = overlay?.SidePanelRight ?? 0f;
        float left = side > 0f ? side + margin : CommanderPanelLayout.Edge;
        float right = CommanderUiScale.Width - CommanderPanelLayout.Edge - margin - CommanderPanelLayout.RightColumnWidth;
        float bottom = CommanderPanelLayout.Bottom - Mathf.Max(SelectionRoom, overlay?.SelectionHeight ?? 0f) - margin;
        return new Rect(
            left,
            CommanderPanelLayout.Top,
            Mathf.Max(MinimumMapSize, right - left),
            Mathf.Max(MinimumMapSize, bottom - CommanderPanelLayout.Top));
    }

    private void RestoreScale(DynamicMap? dynamicMap)
    {
        if (dynamicMap == null)
        {
            return;
        }

        RectTransform rectTransform = dynamicMap.GetComponent<RectTransform>();
        rectTransform.localScale = Vector3.one;
        if (originalBackground is Color color && dynamicMap.mapBackground != null)
        {
            dynamicMap.mapBackground.color = color;
            dynamicMap.mapBackground.sprite = originalSprite;
        }

        originalBackground = null;
        originalSprite = null;
        if (originalPicture is Color bright && picture != null)
        {
            picture.color = bright;
        }

        originalPicture = null;
        picture = null;
        if (originalSoftness is Vector2Int softness && dynamicMap.TryGetComponent(out RectMask2D mask))
        {
            mask.softness = softness;
        }

        originalSoftness = null;
        if (DynamicMap.mapMaximized && dynamicMap.mapBackground != null)
        {
            // Back to the square Maximize() sets, for the fullscreen map.
            rectTransform.sizeDelta = Vector2.one * dynamicMap.mapScaleMaximized;
            dynamicMap.mapBackground.rectTransform.sizeDelta = rectTransform.sizeDelta + new Vector2(20f, 20f);
        }
    }

    private void ClampMapSize()
    {
        mapWidth = Mathf.Clamp(mapWidth, MinimumMapSize, MaximumMapWidth);
        mapSize = Mathf.Clamp(mapSize, MinimumMapSize, MaximumMapHeight);
    }

    private void EnsureInitialPosition()
    {
        if (positionInitialized)
        {
            return;
        }

        if (Mathf.Approximately(mapSize, CommanderSettings.FirstMapSize) && Mathf.Approximately(mapWidth, CommanderSettings.FirstMapSize))
        {
            // The player hasn't resized it, so it takes the width of its column.
            mapSize = CommanderPanelLayout.RightColumnWidth;
            mapWidth = mapSize;
        }

        ClampMapSize();
        mapWindowRect = new Rect(
            CommanderUiScale.Width - CommanderPanelLayout.Edge - mapWidth,
            CommanderPanelLayout.Top,
            mapWidth,
            mapSize);
        dockedPosition = mapWindowRect.position;
        placedOnWidth = CommanderUiScale.Width;
        positionInitialized = true;
    }

    /// <summary>
    /// After the screen's width changed: a map as wide as its column takes the new column's width, and
    /// the map stays as far from the edge of the screen as it was.
    /// </summary>
    private void FollowScreen()
    {
        if (Mathf.Approximately(placedOnWidth, CommanderUiScale.Width))
        {
            return;
        }

        float column = CommanderPanelLayout.RightColumnWidthOn(placedOnWidth);
        bool atEdge = Mathf.Approximately(dockedPosition.x + mapWidth, placedOnWidth - CommanderPanelLayout.EdgeOn(placedOnWidth));
        dockedPosition.x = CommanderPanelLayout.FollowScreen(dockedPosition.x, mapWidth, placedOnWidth);
        if (Mathf.Approximately(mapSize, column) && Mathf.Approximately(mapWidth, column))
        {
            mapSize = CommanderPanelLayout.RightColumnWidth;
            mapWidth = mapSize;
            dockedPosition.x += column - mapWidth;
        }

        if (atEdge)
        {
            dockedPosition.x = CommanderUiScale.Width - CommanderPanelLayout.Edge - mapWidth;
        }

        placedOnWidth = CommanderUiScale.Width;
    }

    private void SyncCoverageLayer()
    {
        CommanderSamSiteAnalyzerService? analyzer = CommanderSamSiteAnalyzerService.Instance;
        Texture2D? texture = analyzer?.CoverageOverlayTexture;
        if (activeMap == null
            || analyzer?.CoverageOverlayEnabled != true
            || texture == null)
        {
            HideCoverageLayer();
            return;
        }

        EnsureCoverageLayer(activeMap);
        if (coverageMapLayer == null || coverageOriginMarker == null || coverageLayerObject == null)
        {
            return;
        }

        bool textureChanged = coverageMapLayer.texture != texture;
        if (textureChanged)
        {
            coverageMapLayer.texture = texture;
        }

        GlobalPosition origin = analyzer.CoverageOverlayOrigin;
        Vector2 mapSize = NetworkSceneSingleton<LevelInfo>.i?.LoadedMapSettings?.MapSize
            ?? new Vector2(81920f, 81920f);
        Vector2 anchor = new(
            Mathf.Clamp01((origin.x / Mathf.Max(mapSize.x, 1f)) + 0.5f),
            Mathf.Clamp01((origin.z / Mathf.Max(mapSize.y, 1f)) + 0.5f));
        RectTransform markerTransform = coverageOriginMarker.rectTransform;
        markerTransform.anchorMin = anchor;
        markerTransform.anchorMax = anchor;
        markerTransform.anchoredPosition = Vector2.zero;
        bool wasHidden = !coverageLayerObject.activeSelf;
        coverageLayerObject.SetActive(true);
        if (textureChanged || wasHidden)
        {
            coverageMapLayer.SetAllDirty();
        }
    }

    private void EnsureCoverageLayer(DynamicMap dynamicMap)
    {
        Transform parent = dynamicMap.mapImage.transform;
        if (coverageLayerObject != null && coverageLayerObject.transform.parent == parent)
        {
            return;
        }

        DestroyCoverageLayer();
        coverageLayerObject = new GameObject(
            "GroundControl SAM Coverage",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(RawImage));
        RectTransform layerTransform = coverageLayerObject.GetComponent<RectTransform>();
        layerTransform.SetParent(parent, false);
        layerTransform.anchorMin = Vector2.zero;
        layerTransform.anchorMax = Vector2.one;
        layerTransform.offsetMin = Vector2.zero;
        layerTransform.offsetMax = Vector2.zero;
        layerTransform.localRotation = Quaternion.identity;
        layerTransform.localScale = Vector3.one;
        coverageMapLayer = coverageLayerObject.GetComponent<RawImage>();
        coverageMapLayer.raycastTarget = false;
        coverageMapLayer.color = Color.white;

        GameObject markerObject = new(
            "GroundControl SAM Coverage Origin",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(Image));
        RectTransform markerTransform = markerObject.GetComponent<RectTransform>();
        markerTransform.SetParent(layerTransform, false);
        markerTransform.sizeDelta = new Vector2(6f, 6f);
        coverageOriginMarker = markerObject.GetComponent<Image>();
        coverageOriginMarker.raycastTarget = false;
        coverageOriginMarker.color = new Color(0.15f, 0.9f, 1f, 0.95f);
    }

    private void DestroyCoverageLayer()
    {
        if (coverageLayerObject != null)
        {
            Object.Destroy(coverageLayerObject);
        }

        coverageLayerObject = null;
        coverageMapLayer = null;
        coverageOriginMarker = null;
    }

    /// <summary>
    /// The names and grid numbers the game writes on the map, in the windows' font. The game adds a name with each new
    /// objective, so this looks again now and then. They keep that font on the game's own map afterwards: one look for every map.
    /// </summary>
    private void SetWords()
    {
        Font? font = CommanderUiTheme.TextFont;
        if (activeMap == null || font == null || Time.unscaledTime < wordsAt)
        {
            return;
        }

        wordsAt = Time.unscaledTime + WordsEverySeconds;
        activeMap.GetComponentsInChildren(true, words);
        for (int i = 0; i < words.Count; i++)
        {
            if (words[i].font != font)
            {
                words[i].font = font;
            }
        }

        words.Clear();
    }

    private void ApplyLayout()
    {
        if (activeMap == null)
        {
            return;
        }

        Rect mapRect = mapWindowRect;
        RectTransform rectTransform = activeMap.GetComponent<RectTransform>();
        rectTransform.localScale = Vector3.one;
        if (activeMap.mapBackground != null)
        {
            // The game's square viewport, stretched along the box's longer side. The map content
            // keeps the scale the shorter side gives it, so a wider (or taller) box shows more of
            // the map that way instead of zooming in.
            // The game cuts the map off 10 units inside its background. Here both end at the box, or
            // the map would be smaller than the window its buttons and the panels beside it go by.
            float side = activeMap.mapScaleMaximized;
            float shorter = Mathf.Min(mapRect.width, mapRect.height);
            rectTransform.sizeDelta = new Vector2(side * mapRect.width / shorter, side * mapRect.height / shorter);
            activeMap.mapBackground.rectTransform.sizeDelta = rectTransform.sizeDelta;

            // Solid, or the marks of the world behind the map read as marks on it, and as dark as the panels.
            // The game's picture for it fades out at its sides, which left the lines on the map ending in the open.
            if (originalBackground == null)
            {
                originalBackground = activeMap.mapBackground.color;
                originalSprite = activeMap.mapBackground.sprite;
            }

            activeMap.mapBackground.color = Background;
            activeMap.mapBackground.sprite = null;
        }

        if (originalSoftness == null && activeMap.TryGetComponent(out RectMask2D mask))
        {
            // The game fades the map out at its edges, which reads as a smear beside the panels.
            originalSoftness = mask.softness;
            mask.softness = Vector2Int.zero;
        }

        if (picture == null && activeMap.mapImage != null && activeMap.mapImage.TryGetComponent(out picture))
        {
            // The land a little darker, so the marks on it stand out.
            Color bright = picture.color;
            originalPicture = bright;
            picture.color = new Color(bright.r * PictureBrightness, bright.g * PictureBrightness, bright.b * PictureBrightness, bright.a);
        }

        rectTransform.GetWorldCorners(mapCorners);
        Vector2 bottomLeft = RectTransformUtility.WorldToScreenPoint(null, mapCorners[0]);
        Vector2 bottomRight = RectTransformUtility.WorldToScreenPoint(null, mapCorners[3]);
        float sourcePixelSize = Mathf.Max(Vector2.Distance(bottomLeft, bottomRight), 1f);
        float scale = mapRect.width * CommanderUiScale.Scale / sourcePixelSize;
        rectTransform.localScale = Vector3.one * scale;
        Vector2 screenCenter = CommanderUiScale.GuiToScreen(mapRect.center);
        rectTransform.position = new Vector3(
            screenCenter.x,
            screenCenter.y,
            rectTransform.position.z);
        lastAppliedUiScale = CommanderUiScale.Scale;
        lastAppliedRect = mapWindowRect;
    }

    /// <summary>
    /// The map's own buttons, inside its top right corner and below the numbers of the grid: first what
    /// the map shows, then, a little apart, what happens to its window.
    /// </summary>
    private void DrawTools()
    {
        string sizeLabel = large ? "Shrink" : "Enlarge";
        float words = CommanderUiTheme.TabWidth("Radar") + CommanderUiTheme.TabWidth("Routes") + CommanderUiTheme.TabWidth(sizeLabel);
        float rest = (ToolsGap * 4f) + (large ? 0f : HandleWidth + ToolsHeight + (ToolsGap * 2f));

        // Less room around the words on a narrow map.
        float pad = Mathf.Clamp((mapWindowRect.width - (ToolsInset * 2f) - rest - words) / 3f, 2f, 16f);
        float width = words + (pad * 3f) + rest;
        toolsRect = new Rect(mapWindowRect.xMax - ToolsInset - width, mapWindowRect.y + CommanderMapGridLabelsPatches.RowHeight, width, ToolsHeight);
        float x = toolsRect.x + (large ? 0f : HandleWidth + ToolsGap);

        // Radar warning rings round every aircraft you command, on this map (CommanderRadarExposure).
        bool radarRings = CommanderSettings.RadarExposureRings;
        if (Tool(ref x, toolsRect.y, CommanderUiTheme.TabWidth("Radar") + pad, "Radar", "Rings around your aircraft show where enemy radars can see them.", radarRings))
        {
            CommanderSettings.RadarExposureRings = !radarRings;
        }

        // Every route you own, not just the selection's (CommanderMapRouteRenderer).
        bool allRoutes = CommanderSettings.MapAllRoutes;
        if (Tool(ref x, toolsRect.y, CommanderUiTheme.TabWidth("Routes") + pad, "Routes", "Shows where all your units are going, one line per group, not only the selected ones.", allRoutes))
        {
            CommanderSettings.MapAllRoutes = !allRoutes;
        }

        x += ToolsGap * 2f;
        if (Tool(ref x, toolsRect.y, CommanderUiTheme.TabWidth(sizeLabel) + pad, sizeLabel, large ? "Back to the small map." : "Fills the space between the panels with the map."))
        {
            _ = HandleMapKey();
            return;
        }

        if (!large && Tool(ref x, toolsRect.y, ToolsHeight, "X", "Closes the map."))
        {
            Close();
            return;
        }

        if (!large)
        {
            Rect grab = new(toolsRect.x, toolsRect.y, HandleWidth, ToolsHeight);
            DrawHandle(grab);
            HandleDrag(grab);
        }

        CommanderUiTheme.KeepTooltip();
    }

    private void HandleDrag(Rect dragRect)
    {
        Event current = Event.current;
        if (current.type == EventType.MouseDown && current.button == 0 && dragRect.Contains(current.mousePosition))
        {
            dragging = true;
            dragOffset = current.mousePosition - mapWindowRect.position;
            current.Use();
        }
        else if (current.type == EventType.MouseDrag && dragging)
        {
            mapWindowRect.position = current.mousePosition - dragOffset;
            mapWindowRect = CommanderUiTheme.ClampWindow(mapWindowRect, TacticalMapMargin);
            dockedPosition = mapWindowRect.position;
            ApplyLayout();
            current.Use();
        }
        else if (dragging && !Input.GetMouseButton(0))
        {
            dragging = false;
        }
    }

    /// <summary>Corner grip that scales the compact tactical map.</summary>
    private void HandleResize(Rect gripRect)
    {
        // Shown only under the mouse, like the other windows' grips.
        if (resizing || gripRect.Contains(Event.current.mousePosition))
        {
            CommanderUiTheme.DrawPatch(gripRect, 0.3f);
        }

        Event current = Event.current;
        if (current.type == EventType.MouseDown && current.button == 0 && gripRect.Contains(current.mousePosition))
        {
            resizing = true;
            resizeRightEdge = mapWindowRect.xMax;
            current.Use();
        }
        else if (current.type == EventType.MouseDrag && resizing)
        {
            // The grip is on the left, so the right side stays put and the map grows toward the
            // cursor; it stops at the screen edge, or the clamp would slide the map off the grip.
            // Width and height follow the cursor apart, so the box takes any shape.
            float widest = Mathf.Max(MinimumMapSize, Mathf.Min(MaximumMapWidth, resizeRightEdge - TacticalMapMargin));
            float tallest = Mathf.Max(
                MinimumMapSize,
                Mathf.Min(MaximumMapHeight, CommanderUiScale.Height - TacticalMapMargin - mapWindowRect.y));
            mapWidth = Mathf.Clamp(resizeRightEdge - current.mousePosition.x, MinimumMapSize, widest);
            mapSize = Mathf.Clamp(current.mousePosition.y - mapWindowRect.y, MinimumMapSize, tallest);
            mapWindowRect.x = resizeRightEdge - mapWidth;
            mapWindowRect.width = mapWidth;
            mapWindowRect.height = mapSize;
            mapWindowRect = CommanderUiTheme.ClampWindow(mapWindowRect, TacticalMapMargin);
            dockedPosition = mapWindowRect.position;
            ApplyLayout();
            current.Use();
        }
        else if (resizing && !Input.GetMouseButton(0))
        {
            // Also when the release went to another control and this never saw a MouseUp.
            resizing = false;
            CommanderSettings.TacticalMapSize = mapSize;
            CommanderSettings.TacticalMapWidth = mapWidth;
        }
    }

    private void HideVirtualMfd()
    {
        GameObject? virtualMfd = SceneSingleton<MapOptions>.i?.screen?.virtualMFD?.gameObject;
        if (virtualMfd == null)
        {
            return;
        }

        if (hiddenVirtualMfd != virtualMfd)
        {
            RestoreVirtualMfd();
            hiddenVirtualMfd = virtualMfd;
            virtualMfdWasActive = virtualMfd.activeSelf;
        }

        virtualMfd.SetActive(false);
    }

    private void RestoreVirtualMfd()
    {
        if (hiddenVirtualMfd != null)
        {
            hiddenVirtualMfd.SetActive(virtualMfdWasActive);
        }

        hiddenVirtualMfd = null;
        virtualMfdWasActive = false;
    }
}
