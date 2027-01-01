using UnityEngine;
using UnityEngine.UI;

namespace GroundControlRts;

/// <summary>
/// The mark of one unit over the world. Every mark is the game's own frame. Units with a map symbol, which are all
/// vehicles, ships and aircraft, share one with a number when they stand beside each other, and it keeps its size at any
/// distance. Missiles, depots and other buildings always have their own. A unit close to the camera has none.
/// </summary>
internal sealed class CommanderMarkerView
{
    /// <summary>How wide a shared mark is in its own units, in which its number and spade are laid out.</summary>
    private const float SharedWidth = 40f;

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
    private readonly float sharedScale;
    private Text? badge;
    private Vector2 sum;
    private int together;
    private float strongest;
    private float shownStrength;
    private bool lost;
    private Image? ammoStatusImage;
    private Image? reconStatusImage;
    private bool visible;
    private bool pictureShown;
    private bool spadeShown;
    private int countShown = 1;
    private Vector2 drawnAt = new(float.NaN, float.NaN);

    internal CommanderMarkerView(Unit unit, Image image, FactionHQ localHq)
    {
        this.unit = unit;
        this.image = image;
        rectTransform = (RectTransform)image.transform;
        friendly = CommanderGameAccess.IsFriendlyUnit(unit, localHq);
        trackingInfo = friendly ? null : localHq.GetTrackingData(unit.persistentID);
        depotMarker = CommanderGameAccess.HasFriendlyDepot(unit, unit.NetworkHQ);
        baseScale = CommanderGameAccess.GetBaseScale(unit) * (depotMarker ? 1.25f : 1f);
        sprite = friendly ? CommanderGameAccess.GetFriendlySprite(unit) : CommanderGameAccess.GetHostileSprite(unit);
        color = friendly ? CommanderGameAccess.GetFriendlyColor() : CommanderGameAccess.GetHostileColor(unit);
        selectedColor = friendly ? CommanderGameAccess.GetSelectedFriendlyColor() : CommanderGameAccess.GetSelectedHostileColor(unit);
        if (!depotMarker && unit is not Missile && sprite != null && unit.definition != null && unit.definition.mapIcon != null)
        {
            // As wide as the game makes it, in units large enough for a number to be laid out in.
            sharedScale = baseScale * rectTransform.sizeDelta.x / SharedWidth;
            rectTransform.sizeDelta = new Vector2(SharedWidth, SharedWidth);
            rectTransform.localScale = Vector3.one * sharedScale;
            Mark = new CommanderMarkLayout.Mark { Side = unit.NetworkHQ, Kind = sprite };
        }

        this.image.sprite = sprite;
        this.image.color = depotMarker ? Color.Lerp(color, Color.white, 0.25f) : color;
        this.image.raycastTarget = false;
        this.image.enabled = false;
    }

    /// <summary>Its part in the groups; null for a mark that is never shared.</summary>
    internal CommanderMarkLayout.Mark? Mark { get; }

    /// <summary>The mark that stands for this one since the groups were last worked out; null while it stands for itself.</summary>
    internal CommanderMarkerView? Standing { get; set; }

    /// <summary>The unit's own place is on the screen, whether it is drawn there or in its group's mark.</summary>
    internal bool OnScreen { get; private set; }

    /// <summary>Where the unit is on the screen.</summary>
    internal Vector2 Place { get; private set; }

    /// <summary>How wide a shared mark is, in the units of the marks' parent.</summary>
    internal float Width => SharedWidth * sharedScale;

    /// <summary>The unit is large on the screen, so its mark is going or gone.</summary>
    internal bool Near => Nearness < 1f;

    private bool Selected { get; set; }

    /// <summary>1 for a mark at full strength, 0 for a unit so close that it needs none.</summary>
    private float Nearness { get; set; } = 1f;

    private float Alpha { get; set; }

    private bool FoundAgain { get; set; }

    /// <summary>Finds a shared mark's place on the screen. Drawn by <see cref="Draw"/>, once every unit has its place.</summary>
    /// <param name="camera">The camera that shows the world.</param>
    /// <param name="selected">Whether the unit is selected.</param>
    internal void Locate(in CommanderMarkCamera camera, bool selected)
    {
        Selected = selected;
        Alpha = FollowStrength();
        OnScreen = false;
        Nearness = 1f;
        if (Alpha > 0f && camera.TryPlace(WorldPlace(), out Vector2 place, out float distance))
        {
            OnScreen = true;
            Place = place;
            Nearness = NearnessAt(camera, distance);
        }

        sum = default;
        together = 0;
        strongest = 0f;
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
        strongest = Mathf.Max(strongest, member.Alpha * member.Nearness);
    }

    /// <summary>Draws a shared mark at the middle of its group, or hides it when it is off the screen or another one stands for it.</summary>
    /// <param name="lead">The mark that stands for this unit, itself when it is that one.</param>
    internal void Draw(CommanderMarkerView lead)
    {
        visible = OnScreen;
        bool drawn = OnScreen && ReferenceEquals(lead, this) && strongest > 0f;
        ShowPicture(drawn);
        if (!drawn)
        {
            SetStatusImagesEnabled(false);
            ShowCount(1);
            ShowSpade(wanted: false);
            Place = OnScreen ? lead.GroupPlace() : Place;
            return;
        }

        Place = GroupPlace();
        MoveTo(Place);
        Color drawnColor = Selected ? selectedColor : color;
        drawnColor.a *= strongest;
        image.color = drawnColor;
        ShowCount(together);
        ShowSpade(unit is Aircraft aircraft && CommanderAces.IsAce(aircraft));
        if (friendly && together == 1)
        {
            UpdateFireControlStatus();
        }
        else
        {
            SetStatusImagesEnabled(false);
        }
    }

    /// <summary>Places and draws a mark that is never shared.</summary>
    /// <param name="camera">The camera that shows the world.</param>
    /// <param name="selected">Whether the unit is selected.</param>
    internal void Update(in CommanderMarkCamera camera, bool selected)
    {
        float alpha = FollowStrength();
        if (sprite == null || alpha <= 0f || !camera.TryPlace(WorldPlace(), out Vector2 screenPosition, out float distance))
        {
            ShowPicture(false);
            SetStatusImagesEnabled(false);
            visible = false;
            return;
        }

        // Without a mark a unit close by is still on the screen, for a box drawn around it.
        visible = true;
        Place = screenPosition;
        alpha *= NearnessAt(camera, distance);
        if (alpha <= 0f)
        {
            ShowPicture(false);
            SetStatusImagesEnabled(false);
            return;
        }

        MoveTo(screenPosition);
        rectTransform.localScale = Vector3.one * (baseScale * CommanderMarkCamera.ScaleAt(distance));
        Color markerColor = selected ? selectedColor : (depotMarker ? Color.Lerp(color, Color.white, 0.25f) : color);
        markerColor.a *= alpha;
        image.color = markerColor;
        ShowPicture(true);
        if (friendly)
        {
            UpdateFireControlStatus();
        }
        else
        {
            SetStatusImagesEnabled(false);
        }
    }

    internal bool TryHit(Vector2 screenPosition, out float hitDistance)
    {
        hitDistance = float.MaxValue;
        if (!visible || !pictureShown)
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
        // For a shared mark the group's place, so that a box around the mark takes every unit in it.
        screenPosition = Place;
        return visible;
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

    /// <summary>A unit out of sight isn't where its mark is, so there is nothing to see instead of the mark.</summary>
    private float NearnessAt(in CommanderMarkCamera camera, float distance)
    {
        return lost ? 1f : camera.StrengthAt(unit.maxRadius, distance);
    }

    /// <summary>Where the unit is, or was last seen, in the engine's own coordinates.</summary>
    private Vector3 WorldPlace()
    {
        return friendly || trackingInfo == null ? unit.transform.position : trackingInfo.GetPosition().ToLocalPosition();
    }

    private Vector2 GroupPlace()
    {
        return together > 0 ? sum * (1f / together) : Place;
    }

    /// <summary>Moves the mark. One that stays where it is must not make its canvas be drawn up anew.</summary>
    private void MoveTo(Vector2 place)
    {
        if (place != drawnAt)
        {
            drawnAt = place;
            rectTransform.position = place;
        }
    }

    private void ShowPicture(bool wanted)
    {
        if (pictureShown != wanted)
        {
            pictureShown = wanted;
            image.enabled = wanted;
        }
    }

    private void ShowSpade(bool wanted)
    {
        if (spadeShown != wanted)
        {
            spadeShown = wanted;
            CommanderAceMark.Show(rectTransform, SharedWidth, wanted);
        }
    }

    private void ShowCount(int count)
    {
        if (countShown == count)
        {
            return;
        }

        countShown = count;
        if (count > 1)
        {
            badge ??= CommanderMarkBadge.For(rectTransform, SharedWidth);
            CommanderMarkBadge.Show(badge, rectTransform, SharedWidth, count);
        }
        else if (badge != null)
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

            // The game's frame is one unit wide and scaled up; a shared mark is laid out larger.
            float statusSize = Mark != null ? SharedWidth : Mathf.Clamp(markerSize * 0.045f, 1.5f, 3f);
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
