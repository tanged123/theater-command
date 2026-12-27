using UnityEngine;
using UnityEngine.UI;

namespace GroundControlRts;

/// <summary>
/// The sign of an ace: the spade of a playing card, white with a dark edge, at the upper right of the aircraft's mark.
/// The same on the map, over the world and in the lists. Not a ring, because the map draws one round a jammed aircraft.
/// </summary>
internal static class CommanderAceMark
{
    private const string ObjectName = "Ace Mark";
    private const int Pixels = 64;

    /// <summary>The spade's height, and how far its middle is from the middle of the mark both ways, as shares of the mark.</summary>
    private const float Size = 0.52f;
    private const float Corner = 0.66f;

    /// <summary>The spade reaches from -1 to 1 in the picture; this much more is left for its edge.</summary>
    private const float Room = 1.12f;
    private const float EdgeWidth = 0.2f;

    private static readonly Color White = new(0.96f, 0.96f, 0.96f);

    private static Texture2D? texture;
    private static Sprite? sprite;

    /// <summary>The picture for lists, drawn as it is.</summary>
    internal static Texture2D Picture => texture != null ? texture : texture = Draw();

    /// <summary>Adds, shows or hides the spade of one mark.</summary>
    /// <param name="mark">The mark, which may be turned and scaled.</param>
    /// <param name="width">The mark's width in its own units.</param>
    /// <param name="wanted">Whether the unit is an ace.</param>
    internal static void Show(Transform mark, float width, bool wanted)
    {
        Transform? spade = mark.Find(ObjectName);
        if (spade == null)
        {
            if (!wanted)
            {
                return;
            }

            spade = Make(mark, width);
        }

        if (spade.gameObject.activeSelf != wanted)
        {
            spade.gameObject.SetActive(wanted);
        }

        if (wanted)
        {
            // Upright at the same corner, however the aircraft's mark is turned.
            spade.rotation = Quaternion.identity;
            spade.localPosition = Quaternion.Inverse(mark.rotation) * new Vector3(Corner * width, Corner * width, 0f);
        }
    }

    private static Transform Make(Transform mark, float width)
    {
        GameObject spade = new(ObjectName, typeof(RectTransform), typeof(Image));
        RectTransform rect = (RectTransform)spade.transform;
        rect.SetParent(mark, false);
        rect.sizeDelta = new Vector2(Size * width, Size * width);
        Image image = spade.GetComponent<Image>();
        if (sprite == null)
        {
            sprite = Sprite.Create(Picture, new Rect(0f, 0f, Pixels, Pixels), new Vector2(0.5f, 0.5f));
        }

        image.sprite = sprite;
        image.color = Color.white;
        image.raycastTarget = false;
        return rect;
    }

    private static Texture2D Draw()
    {
        Texture2D picture = new(Pixels, Pixels, TextureFormat.RGBA32, mipChain: true) { name = ObjectName, wrapMode = TextureWrapMode.Clamp };
        Color32[] pixels = new Color32[Pixels * Pixels];
        const float Step = 2f * Room / Pixels;
        for (int y = 0; y < Pixels; y++)
        {
            for (int x = 0; x < Pixels; x++)
            {
                float outside = Distance(new Vector2(((x + 0.5f) * Step) - Room, ((y + 0.5f) * Step) - Room));
                float inner = Mathf.Clamp01(0.5f - (outside / Step));
                float whole = Mathf.Clamp01(0.5f - ((outside - EdgeWidth) / Step));
                Color color = Color.Lerp(new Color(0.03f, 0.03f, 0.03f), White, inner);
                color.a = whole;
                pixels[(y * Pixels) + x] = color;
            }
        }

        picture.SetPixels32(pixels);
        picture.Apply(updateMipmaps: true, makeNoLongerReadable: true);
        return picture;
    }

    /// <summary>How far a place is outside the spade, negative inside: a tip that runs into two round lobes, on a stem.</summary>
    private static float Distance(Vector2 place)
    {
        Vector2 at = new(Mathf.Abs(place.x), place.y);
        float lobe = (at - new Vector2(0.3f, -0.12f)).magnitude - 0.34f;
        float tip = Triangle(at, 0.85f, 0.573f, 0.083f);
        float stem = Triangle(at, 0.4f, 0.26f, -0.85f);
        return Mathf.Min(lobe, Mathf.Min(tip, stem));
    }

    /// <summary>Distance to a triangle with its top on the middle line and a level base, for places right of that line.</summary>
    private static float Triangle(Vector2 at, float top, float halfBase, float baseHeight)
    {
        Vector2 side = new Vector2(halfBase, baseHeight - top);
        Vector2 toSide = at - new Vector2(0f, top);
        toSide -= side * Mathf.Clamp01(Vector2.Dot(toSide, side) / side.sqrMagnitude);
        Vector2 toBase = at - new Vector2(Mathf.Min(at.x, halfBase), baseHeight);
        bool inside = at.y > baseHeight && at.y < top && at.x < halfBase * (top - at.y) / (top - baseHeight);
        float distance = Mathf.Min(toSide.magnitude, toBase.magnitude);
        return inside ? -distance : distance;
    }
}
