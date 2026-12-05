using UnityEngine;

/// <summary>
/// Vòng phát sáng dưới chân đối tượng tương tác khi người chơi ở gần.
/// Gắn sẵn vào prefab nếu muốn tự chỉnh; KHÔNG gắn thì <see cref="Ensure"/> tự thêm với vòng mặc định (vẽ bằng code, không cần art).
/// Muốn dùng sprite riêng: gán SpriteRenderer vào ô Ring.
/// </summary>
public class PromptGlow : MonoBehaviour
{
    [Tooltip("SpriteRenderer của vòng sáng. Trống = tự tạo vòng mặc định")]
    [SerializeField] private SpriteRenderer ring;
    public Color color = new Color(1f, 0.9f, 0.4f, 0.9f);
    [Tooltip("Đường kính vòng (đơn vị thế giới)")]
    public float diameter = 1.2f;
    [Tooltip("Vị trí vòng so với object (thường hơi thấp xuống để nằm dưới chân)")]
    public Vector2 localOffset = new Vector2(0f, -0.3f);
    public float pulseSpeed = 3f;
    [Range(0f, 0.5f)] public float pulseAmount = 0.12f;
    [Tooltip("Trống = Sorting Layer mặc định")]
    public string sortingLayer = "";
    [Tooltip("Số nhỏ = vẽ dưới (nên âm để nằm dưới nhân vật / vật phẩm)")]
    public int sortingOrder = -5;

    private static Sprite _defaultRing;
    private bool _on;

    /// <summary>Lấy PromptGlow trên object; chưa có thì thêm mới (vòng mặc định).</summary>
    public static PromptGlow Ensure(GameObject go)
    {
        PromptGlow g = go.GetComponent<PromptGlow>();
        return g != null ? g : go.AddComponent<PromptGlow>();
    }

    private void Awake() { BuildRing(); if (ring != null) ring.enabled = false; }

    private void BuildRing()
    {
        if (ring != null) return;

        GameObject go = new GameObject("PromptGlowRing");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = localOffset;
        ring = go.AddComponent<SpriteRenderer>();
        ring.sprite = DefaultRing();
        ring.color = color;
        if (!string.IsNullOrEmpty(sortingLayer)) ring.sortingLayerName = sortingLayer;
        ring.sortingOrder = sortingOrder;
        go.transform.localScale = Vector3.one * diameter;
    }

    public void SetVisible(bool on)
    {
        if (ring == null) BuildRing();
        _on = on;
        if (ring != null) ring.enabled = on;
    }

    private void Update()
    {
        if (!_on || ring == null) return;

        float k = 0.5f + 0.5f * Mathf.Sin(Time.time * pulseSpeed);
        ring.transform.localScale = Vector3.one * (diameter * (1f + (k - 0.5f) * 2f * pulseAmount));
        Color c = color;
        c.a = color.a * (0.65f + 0.35f * k);
        ring.color = c;
    }

    // Vòng mặc định: viền sáng mềm + chút ánh sáng ở giữa (texture 128px, tạo 1 lần dùng chung)
    private static Sprite DefaultRing()
    {
        if (_defaultRing != null) return _defaultRing;

        const int size = 128;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
            name = "PromptGlowRing"
        };

        Vector2 center = new Vector2((size - 1) * 0.5f, (size - 1) * 0.5f);
        float maxR = size * 0.5f;
        Color32[] px = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), center) / maxR;   // 0 tâm → 1 mép
                float edge = Mathf.Clamp01(1f - Mathf.Abs(d - 0.82f) / 0.14f);   // viền quanh bán kính 0.82
                float inner = d < 0.82f ? 0.14f * (1f - d / 0.82f) : 0f;          // ánh sáng nhạt bên trong
                float a = d > 1f ? 0f : Mathf.Clamp01(edge * edge * (3f - 2f * edge) + inner);
                px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        }
        tex.SetPixels32(px);
        tex.Apply();

        // pixelsPerUnit = size → sprite rộng 1 đơn vị; PromptGlow.diameter scale lên
        _defaultRing = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        return _defaultRing;
    }
}
