using UnityEngine;

/// <summary>
/// Put this on the BLACKBOARD writing surface (Quad/Plane with a MeshCollider).
/// It owns the drawing surface. The chalk and the sponge ask it to draw or erase.
/// </summary>
[RequireComponent(typeof(MeshCollider))]
public class BlackboardManager : MonoBehaviour
{
    [Header("Board")]
    [Tooltip("Used when no base texture is set (and as the erase color).")]
    public Color boardColor = new Color(0.08f, 0.18f, 0.12f);
    [Tooltip("Optional board texture (Read/Write must be enabled). Erasing restores it.")]
    public Texture2D baseTexture;
    [Tooltip("Width of the drawing texture in pixels.")]
    public int textureSize = 1024;
    [Tooltip("Height follows the board's aspect ratio so chalk strokes stay round.")]
    public bool matchAspect = true;

    Texture2D tex;
    Color32[] basePixels;
    bool dirty; // true when something changed this frame

    void Awake()
    {
        int w = textureSize, h = textureSize;
        if (matchAspect)
        {
            Vector3 s = transform.lossyScale;
            if (Mathf.Abs(s.x) > 0.0001f)
                h = Mathf.Clamp(Mathf.RoundToInt(textureSize * Mathf.Abs(s.y / s.x)), 16, 4096);
        }

        tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        BuildBasePixels();
        ClearBoard();

        Renderer r = GetComponent<Renderer>();
        r.material.color = Color.white;   // so the material doesn't tint the chalk
        r.material.mainTexture = tex;
    }

    void BuildBasePixels()
    {
        int w = tex.width, h = tex.height;
        basePixels = new Color32[w * h];

        if (baseTexture != null && !baseTexture.isReadable)
            Debug.LogWarning($"BlackboardManager: '{baseTexture.name}' is not Read/Write enabled, using boardColor instead.", this);

        if (baseTexture != null && baseTexture.isReadable)
        {
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    basePixels[y * w + x] = baseTexture.GetPixelBilinear((x + 0.5f) / w, (y + 0.5f) / h);
        }
        else
        {
            Color32 c = boardColor;
            for (int i = 0; i < basePixels.Length; i++) basePixels[i] = c;
        }
    }

    // Upload changes to the GPU once per frame (cheaper than every call)
    void LateUpdate()
    {
        if (dirty) { tex.Apply(); dirty = false; }
    }

    // ================== PUBLIC PROCEDURES ==================

    /// Called by the chalk.
    public void Draw(Vector2 fromUV, Vector2 toUV, int radius, Color color)
    {
        PaintLine(fromUV, toUV, radius, color, false);
    }

    /// Called by the sponge. Erasing = painting the original board back.
    public void Erase(Vector2 fromUV, Vector2 toUV, int radius)
    {
        PaintLine(fromUV, toUV, radius, boardColor, true);
    }

    /// Wipes the whole board (e.g. from a UI button).
    public void ClearBoard()
    {
        tex.SetPixels32(basePixels);
        tex.Apply();
    }

    // ================== INTERNAL ==================

    // Fills the gap between two frames with dots so the line has no holes
    void PaintLine(Vector2 from, Vector2 to, int radius, Color color, bool erase)
    {
        float pixelDist = new Vector2((to.x - from.x) * tex.width, (to.y - from.y) * tex.height).magnitude;
        int steps = Mathf.Max(1, Mathf.CeilToInt(pixelDist / Mathf.Max(1f, radius * 0.5f)));
        for (int i = 0; i <= steps; i++)
            Stamp(Vector2.Lerp(from, to, i / (float)steps), radius, color, erase);
        dirty = true;
    }

    // Paints one round dot
    void Stamp(Vector2 uv, int radius, Color color, bool erase)
    {
        int w = tex.width, h = tex.height;
        int cx = (int)(uv.x * w);
        int cy = (int)(uv.y * h);
        for (int y = -radius; y <= radius; y++)
            for (int x = -radius; x <= radius; x++)
            {
                if (x * x + y * y > radius * radius) continue;
                int px = cx + x, py = cy + y;
                if (px >= 0 && px < w && py >= 0 && py < h)
                    tex.SetPixel(px, py, erase ? (Color)basePixels[py * w + px] : color);
            }
    }
}
