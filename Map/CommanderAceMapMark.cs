using UnityEngine;
using UnityEngine.UI;

namespace GroundControlRts;

/// <summary>
/// A gold ring round the map icon of an aircraft that belongs to an ace squadron. The game only gives an enemy an icon
/// while the player's side knows where it is, so the ring shows no more than that.
/// </summary>
internal static class CommanderAceMapMark
{
    private const string RingName = "Ace Ring";
    private const int RingPixels = 64;

    /// <summary>How far the ring reaches past the icon on each side, as a share of the icon.</summary>
    private const float Reach = 0.3f;

    private static readonly Color Gold = new(0.949f, 0.757f, 0.306f);

    private static Sprite? ring;

    /// <summary>Adds, shows or hides the ring of one icon.</summary>
    internal static void Update(UnitMapIcon icon, bool wanted)
    {
        Transform holder = icon.iconImage.transform;
        Transform? existing = holder.Find(RingName);
        if (existing != null)
        {
            if (existing.gameObject.activeSelf != wanted)
            {
                existing.gameObject.SetActive(wanted);
            }

            return;
        }

        if (!wanted)
        {
            return;
        }

        GameObject mark = new(RingName, typeof(RectTransform), typeof(Image));
        RectTransform rect = (RectTransform)mark.transform;
        rect.SetParent(holder, false);
        rect.anchorMin = new Vector2(-Reach, -Reach);
        rect.anchorMax = new Vector2(1f + Reach, 1f + Reach);
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        Image image = mark.GetComponent<Image>();
        image.sprite = ring ??= MakeRing();
        image.color = Gold;
        image.raycastTarget = false;
    }

    private static Sprite MakeRing()
    {
        Texture2D texture = new(RingPixels, RingPixels, TextureFormat.RGBA32, false) { name = RingName, wrapMode = TextureWrapMode.Clamp };
        Color32[] pixels = new Color32[RingPixels * RingPixels];
        const float Middle = (RingPixels - 1) * 0.5f;
        const float Radius = Middle - 4f;
        const float HalfWidth = 2f;
        for (int y = 0; y < RingPixels; y++)
        {
            for (int x = 0; x < RingPixels; x++)
            {
                float off = Mathf.Abs(new Vector2(x - Middle, y - Middle).magnitude - Radius);
                pixels[(y * RingPixels) + x] = new Color32(255, 255, 255, (byte)(255f * Mathf.Clamp01(HalfWidth + 0.5f - off)));
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return Sprite.Create(texture, new Rect(0f, 0f, RingPixels, RingPixels), new Vector2(0.5f, 0.5f));
    }
}
