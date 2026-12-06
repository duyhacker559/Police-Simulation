using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>
/// Gắn lên Tilemap "Roof Tile" của một ngôi nhà. Khi NGƯỜI CHƠI CỤC BỘ chạm vào mái (đứng lên một ô tile của mái),
/// toàn bộ mái — tilemap này cùng các tilemap kiểu roof khác trong <see cref="roofTilemaps"/> — mờ dần đi để thấy bên trong.
/// Mái giữ trạng thái ẩn trong lúc còn chạm, và hiện lại sau <see cref="hiddenTime"/> giây kể từ lần chạm cuối.
///
/// - Chỉ ảnh hưởng hiển thị trên máy của mình (người chơi khác bước vào nhà thì mái của bạn không ẩn); không cần đồng bộ mạng.
/// - Không cần collider / trigger: script kiểm tra ô tile dưới chân người chơi, nên không phụ thuộc cấu hình vật lý của tilemap.
/// - Chạm vào BẤT KỲ tilemap nào trong nhóm (tilemap này hoặc trong list) đều làm cả nhóm ẩn.
/// - Mỗi ngôi nhà nên có một RoofTile riêng (tilemap mái riêng) để nhà này ẩn không kéo theo nhà khác.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Tilemap))]
public class RoofTile : MonoBehaviour
{
    [Header("Roof tilemaps (bị ẩn theo)")]
    [Tooltip("Các tilemap kiểu roof khác của cùng ngôi nhà (viền mái, ống khói, lớp trang trí...). Tilemap gắn script này luôn được tính, không cần thêm vào đây")]
    public List<Tilemap> roofTilemaps = new List<Tilemap>();

    [Header("Thời gian")]
    [Tooltip("Thời gian mái mờ đi (giây). 0 = ẩn ngay")]
    [Min(0f)] public float fadeOutTime = 0.25f;

    [Tooltip("Mái vẫn ẩn thêm bao nhiêu giây sau lần chạm cuối (đứng yên trong nhà thì luôn được làm mới). 0 = hiện lại ngay khi rời mái")]
    [Min(0f)] public float hiddenTime = 1.5f;

    [Tooltip("Thời gian mái hiện lại (giây). 0 = hiện ngay")]
    [Min(0f)] public float fadeInTime = 0.4f;

    [Header("Hiển thị")]
    [Tooltip("Độ trong suốt khi ẩn. 0 = biến mất hẳn, 0.15 = còn mờ mờ")]
    [Range(0f, 1f)] public float hiddenAlpha = 0f;

    [Header("Chạm")]
    [Tooltip("Bán kính quanh chân người chơi dùng để kiểm tra chạm (đơn vị world). Kiểm tra tâm + 4 điểm trên / dưới / trái / phải. 0 = chỉ tâm")]
    [Min(0f)] public float touchRadius = 0.25f;

    private class Roof
    {
        public Tilemap tilemap;
        public TilemapRenderer renderer;
        public Color baseColor;
    }

    private readonly List<Roof> roofs = new List<Roof>();
    private float _alpha = 1f;        // 1 = hiện đủ, hiddenAlpha = đã ẩn
    private float _appliedAlpha = -1f;
    private float _hideTimer;         // giây còn lại phải giữ ẩn sau lần chạm cuối
    private Player _localPlayer;

    // ── Vòng đời ─────────────────────────────────────────────────────────

    private void Awake() { Rebuild(); }

    /// <summary>Gom tilemap của script + list (bỏ null, bỏ trùng) và nhớ màu gốc của từng cái.</summary>
    private void Rebuild()
    {
        roofs.Clear();
        AddRoof(GetComponent<Tilemap>());
        foreach (Tilemap tm in roofTilemaps) AddRoof(tm);
    }

    private void AddRoof(Tilemap tm)
    {
        if (tm == null) return;
        foreach (Roof r in roofs) if (r.tilemap == tm) return;

        roofs.Add(new Roof
        {
            tilemap = tm,
            renderer = tm.GetComponent<TilemapRenderer>(),
            baseColor = tm.color
        });
    }

    private void OnDisable()
    {
        // Tắt script (hoặc đổi scene) thì trả mái về nguyên trạng
        _alpha = 1f;
        _hideTimer = 0f;
        Apply(true);
    }

    // ── Cập nhật ─────────────────────────────────────────────────────────

    private void Update()
    {
        float dt = Time.deltaTime;

        if (IsLocalPlayerTouching()) _hideTimer = hiddenTime;
        else if (_hideTimer > 0f) _hideTimer -= dt;

        // `_hideTimer > 0` giữ mái ẩn thêm một lúc; chạm lúc hiddenTime = 0 thì phải ẩn đúng frame đó
        bool shouldHide = _hideTimer > 0f || _touchingNow;

        float target = shouldHide ? hiddenAlpha : 1f;
        float time = shouldHide ? fadeOutTime : fadeInTime;
        float step = time > 0.0001f ? Mathf.Abs(1f - hiddenAlpha) / time * dt : 1f;

        _alpha = Mathf.MoveTowards(_alpha, target, Mathf.Max(step, 0.0001f));
        Apply(false);
    }

    // ── Kiểm tra chạm ────────────────────────────────────────────────────

    private bool _touchingNow;   // kết quả kiểm tra chạm của frame hiện tại

    private bool IsLocalPlayerTouching()
    {
        _touchingNow = false;

        if (Game.localPlayer == null) return false;
        if (_localPlayer == null || _localPlayer.gameObject != Game.localPlayer)
            _localPlayer = Game.localPlayer.GetComponent<Player>();
        if (_localPlayer == null) return false;

        Vector2 pos = _localPlayer.VisualPosition;
        _touchingNow = TouchesAnyRoof(pos);
        return _touchingNow;
    }

    private bool TouchesAnyRoof(Vector2 pos)
    {
        if (TouchesAnyRoofAt(pos)) return true;
        if (touchRadius <= 0f) return false;

        return TouchesAnyRoofAt(pos + Vector2.up * touchRadius)
            || TouchesAnyRoofAt(pos + Vector2.down * touchRadius)
            || TouchesAnyRoofAt(pos + Vector2.left * touchRadius)
            || TouchesAnyRoofAt(pos + Vector2.right * touchRadius);
    }

    private bool TouchesAnyRoofAt(Vector2 world)
    {
        foreach (Roof r in roofs)
        {
            if (r.tilemap == null) continue;
            var p = new Vector3(world.x, world.y, r.tilemap.transform.position.z);   // ô tile nằm ở z của tilemap
            if (r.tilemap.HasTile(r.tilemap.WorldToCell(p))) return true;
        }
        return false;
    }

    // ── Áp dụng độ trong suốt ────────────────────────────────────────────

    private void Apply(bool force)
    {
        if (!force && Mathf.Approximately(_alpha, _appliedAlpha)) return;
        _appliedAlpha = _alpha;

        foreach (Roof r in roofs)
        {
            if (r.tilemap == null) continue;

            Color c = r.baseColor;
            c.a = r.baseColor.a * _alpha;
            r.tilemap.color = c;

            // Ẩn hẳn thì tắt renderer cho đỡ tốn
            if (r.renderer != null) r.renderer.enabled = _alpha > 0.001f;
        }
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        // Không để tilemap của chính script nằm trong list (đã luôn được tính)
        Tilemap own = GetComponent<Tilemap>();
        for (int i = roofTilemaps.Count - 1; i >= 0; i--)
            if (roofTilemaps[i] == own) roofTilemaps.RemoveAt(i);
    }
#endif
}
