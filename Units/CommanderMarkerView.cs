using UnityEngine;
using UnityEngine.UI;

namespace GroundControlRts;

/// <summary>
/// The mark of one unit over the world. A unit with a map symbol shows that one, at the same size at any distance, and
/// shares it with units beside it. Everything else keeps the game's frame.
/// </summary>
internal sealed class CommanderMarkerView
{
    /// <summary>How wide a symbol is on a screen 1080 pixels high.</summary>
    internal const float SymbolPixels = 40f;

    private const float SelectedScale = 1.2f;

    /// <summary>How long a mark takes from nothing to full strength when its unit comes into sight.</summary>
    private const float FadeInSeconds = 0.5f;

    private static bool statusSpritesLoaded;
    private static Sprite? ammoStatusSprite;
    private static Sprite? reconStatusSprite;
    private static Material? ammoStatusMaterial;
    private static Material? reconStatusMaterial;
    private static Color ammoStatusColor = Color.white;
    private static Color reconStatusColor = Color.white;

    private readonly Unit unit;
    private readonly Image image;
    private readonly RectTransform rectTransform;
    private readonly Sprite? sprite;
    private readonly Color color;
    private readonly Color selectedColor;
    private readonly float baseScale;
    private readonly bool depotMarker;
    private readonly bool friendly;
    private readonly TrackingInfo? trackingInfo;
    private readonly bool symbol;
    private Text? badge;
    private float heading;
    private Vector2 sum;
    private int together;
    private float strongest;
    private float shownStrength;
    private bool lost;
    private Image? ammoStatusImage;
    private Image? reconStatusImage;
    private bool visible;

    internal CommanderMarkerView(Unit unit, Image image, FactionHQ localHq)
    {
        this.unit = unit;
        this.image = image;
        rectTransform = (RectTransform)image.transform;
        friendly = CommanderGameAccess.IsFriendlyUnit(unit, localHq);
        trackingInfo = friendly ? null : localHq.GetTrackingData(unit.persistentID);
        depotMarker = CommanderGameAccess.HasFriendlyDepot(unit, unit.NetworkHQ);
        Sprite? own = depotMarker ? null : CommanderMarkSymbol.Of(unit);
        symbol = own != null;
        if (symbol)
        {
            sprite = own;
            color = CommanderMarkSymbol.ColorOf(unit, friendly, selected: false);
            selectedColor = CommanderMarkSymbol.ColorOf(unit, friendly, selected: true);

            // The game's marks use a material that only adds light, which would hide the dark edge.
            image.material = null;
            image.type = Image.Type.Simple;
            image.preserveAspect = true;
            rectTransform.sizeDelta = new Vector2(SymbolPixels, SymbolPixels);
            Mark = new CommanderMarkLayout.Mark { Side = unit.NetworkHQ, Kind = sprite };
        }
        else
        {
            sprite = friendly ? CommanderGameAccess.GetFriendlySprite(unit) : CommanderGameAccess.GetHostileSprite(unit);
            color = friendly ? CommanderGameAccess.GetFriendlyColor() : CommanderGameAccess.GetHostileColor(unit);
            selectedColor = friendly ? CommanderGameAccess.GetSelectedFriendlyColor() : CommanderGameAccess.GetSelectedHostileColor(unit);
        }

        baseScale = CommanderGameAccess.GetBaseScale(unit) * (depotMarker ? 1.25f : 1f);

        this.image.sprite = sprite;
        this.image.color = depotMarker ? Color.Lerp(color, Color.white, 0.25f) : color;
        this.image.raycastTarget = false;
        this.image.enabled = false;
    }

    /// <summary>Its part in the groups; null for a mark that keeps the game's frame.</summary>
    internal CommanderMarkLayout.Mark? Mark { get; }

    /// <summary>The unit's own place is on the screen, whether it is drawn there or in its group's mark.</summary>
    internal bool OnScreen { get; private set; }

    /// <summary>Where the unit is on the screen.</summary>
    internal Vector2 Place { get; private set; }

    private bool Selected { get; set; }

    private float Alpha { get; set; }

    private bool FoundAgain { get; set; }

    /// <summary>Finds a symbol's place on the screen. Drawn by <see cref="Draw"/>, once every unit has its place.</summary>
    internal void Locate(Camera camera, bool selected)
    {
        Selected = selected;
        Alpha = FollowStrength();
        GlobalPosition position = friendly || trackingInfo == null ? unit.GlobalPosition() : trackingInfo.GetPosition();
        OnScreen = Alpha > 0f && CommanderGameAccess.TryGetWorldMarkerState(position, camera, out Vector3 place, out _) && Remember(place);
        sum = default;
        together = 0;
        strongest = 0f;

        // A lost aircraft keeps the heading it was last seen with.
        if (OnScreen && !lost && unit is Aircraft && unit.definition.mapOrient)
        {
            TurnAlong(camera, position);
        }
    }

    /// <summary>True once after a unit that was lost comes into sight again. Before 0.36.8 each of these was a mark popping up.</summary>
    internal bool TakeFoundAgain()
    {
        bool found = FoundAgain;
        FoundAgain = false;
        return found;
    }

    /// <summary>Counts a unit into the group that this mark stands for.</summary>
    internal void Add(CommanderMarkerView member)
    {
        sum += member.Place;
        together++;
        strongest = Mathf.Max(strongest, member.Alpha);
    }

    /// <summary>Draws a symbol at the middle of its group, or hides it when it is off the screen or another one stands for it.</summary>
    /// <param name="lead">The mark that stands for this unit, itself when it is that one.</param>
    /// <param name="scale">Screen pixels to the pixels of a screen 1080 high, in the marks' own units.</param>
    internal void Draw(CommanderMarkerView lead, float scale)
    {
        visible = OnScreen;
        bool drawn = OnScreen && ReferenceEquals(lead, this);
        image.enabled = drawn;
        if (!drawn)
        {
            SetStatusImagesEnabled(false);
            ShowCount(1);
            Place = OnScreen ? lead.GroupPlace() : Place;
            return;
        }

        Place = GroupPlace();
        rectTransform.position = Place;
        rectTransform.localScale = Vector3.one * (scale * (Selected ? SelectedScale : 1f));
        rectTransform.localRotation = Quaternion.Euler(0f, 0f, heading);
        Color drawnColor = Selected ? selectedColor : color;
        drawnColor.a *= strongest;
        image.color = drawnColor;
        ShowCount(together);
        CommanderAceMark.Show(rectTransform, SymbolPixels, unit is Aircraft aircraft && CommanderAces.IsAce(aircraft));
        if (friendly && together == 1)
        {
            UpdateFireControlStatus();
        }
        else
        {
            SetStatusImagesEnabled(false);
        }
    }

    /// <summary>Places and draws a mark that keeps the game's frame.</summary>
    internal void Update(Camera camera, bool selected)
    {
        float alpha = FollowStrength();
        GlobalPosition markerPosition = friendly || trackingInfo == null ? unit.GlobalPosition() : trackingInfo.GetPosition();
        if (sprite == null || alpha <= 0f || !CommanderGameAccess.TryGetWorldMarkerState(markerPosition, camera, out Vector3 screenPosition, out float distanceScale))
        {
            image.enabled = false;
            SetStatusImagesEnabled(false);
            visible = false;
            return;
        }

        rectTransform.position = screenPosition;
        rectTransform.localScale = Vector3.one * (baseScale * distanceScale);
        image.sprite = sprite;
        Color markerColor = selected ? selectedColor : (depotMarker ? Color.Lerp(color, Color.white, 0.25f) : color);
        markerColor.a *= alpha;
        image.color = markerColor;
        image.enabled = true;
        if (friendly)
        {
            UpdateFireControlStatus();
        }
        else
        {
            SetStatusImagesEnabled(false);
        }

        visible = true;
    }

    internal bool TryHit(Vector2 screenPosition, out float hitDistance)
    {
        hitDistance = float.MaxValue;
        if (!visible || !image.enabled)
        {
            return false;
        }

        if (!RectTransformUtility.RectangleContainsScreenPoint(rectTransform, screenPosition, null))
        {
            return false;
        }

        hitDistance = Vector2.Distance(screenPosition, rectTransform.position);
        return true;
    }

    internal bool TryGetScreenPosition(out Vector2 screenPosition)
    {
        screenPosition = default;
        if (symbol)
        {
            // Of its group's mark, so that a box around the mark takes every unit in it.
            screenPosition = Place;
            return visible;
        }

        if (!visible || !image.enabled)
        {
            return false;
        }

        screenPosition = rectTransform.position;
        return true;
    }

    internal bool IsFriendlyMarker()
    {
        return friendly;
    }

    internal void Dispose()
    {
        if (image != null)
        {
            Object.Destroy(image.gameObject);
        }
    }

    private static void EnsureStatusSprites()
    {
        if (statusSpritesLoaded)
        {
            return;
        }

        statusSpritesLoaded = true;
        Image[] images = Resources.FindObjectsOfTypeAll<Image>();
        for (int i = 0; i < images.Length; i++)
        {
            Image candidateImage = images[i];
            Sprite candidateSprite = candidateImage.sprite;
            if (candidateSprite == null)
            {
                continue;
            }

            if (ammoStatusSprite == null && candidateSprite.name == "hudIcon_ammo_friendly")
            {
                ammoStatusSprite = candidateSprite;
                ammoStatusMaterial = candidateImage.material;
                ammoStatusColor = candidateImage.color;
            }
            else if (reconStatusSprite == null && candidateSprite.name == "hudIcon_recon_friendly")
            {
                reconStatusSprite = candidateSprite;
                reconStatusMaterial = candidateImage.material;
                reconStatusColor = candidateImage.color;
            }

            if (ammoStatusSprite != null && reconStatusSprite != null)
            {
                return;
            }
        }

        Sprite[] sprites = Resources.FindObjectsOfTypeAll<Sprite>();
        for (int i = 0; i < sprites.Length; i++)
        {
            Sprite candidate = sprites[i];
            if (ammoStatusSprite == null && candidate.name == "hudIcon_ammo_friendly")
            {
                ammoStatusSprite = candidate;
            }
            else if (reconStatusSprite == null && candidate.name == "hudIcon_recon_friendly")
            {
                reconStatusSprite = candidate;
            }

            if (ammoStatusSprite != null && reconStatusSprite != null)
            {
                break;
            }
        }
    }

    private Vector2 GroupPlace()
    {
        return together > 0 ? sum * (1f / together) : Place;
    }

    private bool Remember(Vector2 place)
    {
        Place = place;
        return true;
    }

    /// <summary>Turns the symbol of an aircraft to where its nose points on the screen. Head on it keeps its last turn.</summary>
    private void TurnAlong(Camera camera, GlobalPosition position)
    {
        Vector3 from = position.ToLocalPosition();
        float ahead = Mathf.Max(20f, Vector3.Distance(camera.transform.position, from) * 0.02f);
        Vector3 nose = camera.WorldToScreenPoint(from + (unit.transform.forward * ahead));
        Vector2 along = (Vector2)nose - Place;
        if (nose.z > 0f && along.sqrMagnitude > 4f)
        {
            heading = (Mathf.Atan2(along.y, along.x) * Mathf.Rad2Deg) - 90f;
        }
    }

    private void ShowCount(int count)
    {
        if (count > 1)
        {
            badge ??= CommanderMarkBadge.For(rectTransform, SymbolPixels);
            CommanderMarkBadge.Show(badge, rectTransform, SymbolPixels, count);
        }
        else if (badge != null && badge.gameObject.activeSelf)
        {
            badge.gameObject.SetActive(false);
        }
    }

    /// <summary>The strength to draw with now. An enemy's rises over a moment instead of jumping, and falls as the contact ages.</summary>
    private float FollowStrength()
    {
        if (friendly)
        {
            return 1f;
        }

        if (trackingInfo == null)
        {
            return 0f;
        }

        float age = Time.timeSinceLevelLoad - trackingInfo.lastSpottedTime;
        bool nowLost = age > CommanderContactMemory.LostSeconds;
        FoundAgain |= lost && !nowLost;
        lost = nowLost;
        float wanted = CommanderContactMemory.StrengthOf(unit, age);
        shownStrength = Mathf.Min(wanted, shownStrength + (Time.unscaledDeltaTime / FadeInSeconds));
        return shownStrength;
    }

    private void UpdateFireControlStatus()
    {
        bool disabled = CommanderRadarService.IsUnitRadarOffline(unit);
        if (disabled && ammoStatusImage == null)
        {
            EnsureStatusSprites();
            float markerSize = Mathf.Min(rectTransform.rect.width, rectTransform.rect.height);
            if (markerSize <= 0f)
            {
                markerSize = Mathf.Min(rectTransform.sizeDelta.x, rectTransform.sizeDelta.y);
            }

            // The game's frame is one unit wide and scaled up; a symbol has its size in pixels.
            float statusSize = symbol ? SymbolPixels : Mathf.Clamp(markerSize * 0.045f, 1.5f, 3f);
            Vector2 statusPosition = Vector2.zero;
            ammoStatusImage = CreateStatusImage(
                "RadarOfflineAmmoStatus",
                ammoStatusSprite,
                ammoStatusMaterial,
                ammoStatusColor,
                statusPosition,
                statusSize);
            reconStatusImage = CreateStatusImage(
                "RadarOfflineReconStatus",
                reconStatusSprite,
                reconStatusMaterial,
                reconStatusColor,
                statusPosition,
                statusSize);
        }

        SetStatusImagesEnabled(disabled);
    }

    private void SetStatusImagesEnabled(bool enabled)
    {
        if (ammoStatusImage != null)
        {
            ammoStatusImage.enabled = enabled && ammoStatusImage.sprite != null;
        }

        if (reconStatusImage != null)
        {
            reconStatusImage.enabled = enabled && reconStatusImage.sprite != null;
        }
    }

    private Image CreateStatusImage(
        string name,
        Sprite? statusSprite,
        Material? statusMaterial,
        Color statusColor,
        Vector2 anchoredPosition,
        float size)
    {
        GameObject statusObject = new(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        RectTransform statusTransform = statusObject.GetComponent<RectTransform>();
        statusTransform.SetParent(rectTransform, false);
        statusTransform.anchorMin = Vector2.one;
        statusTransform.anchorMax = Vector2.one;
        statusTransform.pivot = new Vector2(0.5f, 0.5f);
        statusTransform.anchoredPosition = anchoredPosition;
        statusTransform.sizeDelta = new Vector2(size, size);

        Image statusImage = statusObject.GetComponent<Image>();
        statusImage.sprite = statusSprite;
        statusImage.material = statusMaterial != null ? statusMaterial : image.material;
        statusImage.color = new Color(statusColor.r, statusColor.g, statusColor.b, statusColor.a * 0.55f);
        statusImage.preserveAspect = true;
        statusImage.maskable = image.maskable;
        statusImage.raycastTarget = false;
        return statusImage;
    }
}
