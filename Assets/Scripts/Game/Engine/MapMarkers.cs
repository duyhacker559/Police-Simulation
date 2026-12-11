using Fusion;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Kiểu hiển thị của marker (màu / sprite cấu hình ở MapMarkers.styles).</summary>
public enum MapMarkerStyle : byte
{
    Objective,     // mục tiêu chung
    Suspect,       // nghi phạm / NPC bị truy nã
    Item,          // vật phẩm / hàng cấm
    Danger,        // nguy hiểm (ẩu đả...)
    Destination,   // nơi cần đến (đồn cảnh sát...)
    Base,          // căn cứ của đội: marker cố định, luôn hiện (xanh dương, nhỏ) — tự dựng, không dùng ô marker
    Waypoint       // điểm đến người chơi tự đặt trên bản đồ (CityMapUI): cục bộ từng máy, tối đa 1, không tốn ô marker
}

/// <summary>Một ô marker được replicate. id = 0 là ô trống.</summary>
public struct MapMarkerState : INetworkStruct
{
    public int id;
    public byte style;
    public NetworkBool isEntity;   // true: bám theo `entity`; false: đứng yên ở `position`
    public NetworkId entity;
    public Vector2 position;
}

/// <summary>
/// Đánh dấu "nơi cần đến" trên MINIMAP. Một marker là một ĐỊA ĐIỂM (cố định, có thể Move) hoặc một ENTITY
/// (NetworkObject: NPC, item, xe, người chơi... — marker bám theo nó). Host thêm / xoá; trạng thái nằm trong
/// [Networked] nên mọi máy (kể cả người vào sau) đều thấy cùng một bộ marker.
///
/// Cách hiển thị (mỗi máy tự dựng, chỉ MinimapCam của máy đó nhìn thấy): mỗi marker là một sprite nhỏ trên layer
/// `markerLayerName`, kích thước tỉ lệ theo orthographicSize của MinimapCam nên luôn rõ trên minimap.
/// Marker nằm NGOÀI vùng minimap được ghim vào mép, biến thành mũi tên chỉ hướng.
///
/// SETUP (một lần):
///  1) Gắn component này vào một GameObject đã có NetworkObject trong scene Game (ví dụ cùng object với DayNightCycle2D).
///  2) Layer: tạo layer "Minimap" (hoặc đặt tên khác ở markerLayerName), bật layer này trong Culling Mask của MinimapCam
///     và TẮT trong camera chính để marker không hiện giữa màn hình. Nếu để trống / không có layer đó, script dùng layer
///     của Player.minimapPart (marker người chơi khác).
///  3) (Tuỳ chọn) gán sprite riêng cho từng style trong `styles`; không gán thì dùng hình tròn sinh tự động + màu mặc định.
///
/// Dùng (host): int id = MapMarkers.AddLocation(pos, style); int id = MapMarkers.AddEntity(networkObject, style);
///              MapMarkers.Move(id, pos); MapMarkers.Remove(id); MapMarkers.ClearAll().
/// Marker entity tự bị xoá khi entity biến mất (despawn).
/// </summary>
[DefaultExecutionOrder(200)]   // LateUpdate chạy SAU FollowObject của MinimapCam → marker không trễ 1 frame so với camera
public class MapMarkers : NetworkBehaviour
{
    public static MapMarkers Instance { get; private set; }

    public const int Capacity = 24;

    [System.Serializable]
    public class StyleEntry
    {
        public MapMarkerStyle style;
        [Tooltip("Trống = hình tròn tự sinh")]
        public Sprite sprite;
        public Color color = Color.white;
    }

    [Header("Minimap")]
    [Tooltip("Layer của marker. MinimapCam phải render layer này, camera chính phải bỏ layer này. Trống / không tồn tại = dùng layer của Player.minimapPart")]
    public string markerLayerName = "Minimap";
    [Tooltip("Camera minimap. Trống = tự tìm UICam/MinimapCam")]
    public Camera minimapCamera;
    [Tooltip("Kích thước marker = tỉ lệ này × chiều cao vùng nhìn của minimap")]
    [Range(0.02f, 0.3f)] public float markerSize = 0.09f;
    [Tooltip("Marker ngoài vùng minimap: bật = ghim vào mép (mũi tên chỉ hướng), tắt = ẩn")]
    public bool pinOffscreen = true;
    [Tooltip("Nhấp nháy nhẹ cho marker trong vùng nhìn")]
    public bool pulse = true;

    [Header("Base (marker căn cứ — luôn hiện trên minimap, mọi máy tự dựng, không tốn ô marker)")]
    [Tooltip("Bật: luôn có một marker chỉ về căn cứ")]
    public bool showBase = true;
    [Tooltip("Vị trí căn cứ. Trống = tự tìm DropOffZone loại PoliceStation")]
    public Transform baseTarget;
    [Tooltip("Kích thước marker căn cứ so với marker thường (nhỏ hơn = icon nhỏ)")]
    [Range(0.2f, 1f)] public float baseScale = 0.6f;

    [Header("Style (trống = màu mặc định, hình tròn). Style Base: gán sprite icon căn cứ / đổi màu tại đây")]
    public List<StyleEntry> styles = new List<StyleEntry>();

    // ── Dữ liệu replicate ────────────────────────────────────────────────
    [Networked, Capacity(Capacity)]
    private NetworkArray<MapMarkerState> Slots => default;

    [Networked] private int NextId { get; set; }

    // ── Hiển thị cục bộ ──────────────────────────────────────────────────
    private class Visual
    {
        public GameObject go;
        public SpriteRenderer sr, outline;
        public MapMarkerStyle style;
        public float phase;
        public bool isBase;   // marker căn cứ: nhỏ, không nhấp nháy, luôn ghim mép
    }

    private const int BaseId = -1;   // khoá trong `visuals` (id marker thật luôn > 0)
    private DropOffZone _baseZone;
    private float _baseRetry;

    private readonly Dictionary<int, Visual> visuals = new Dictionary<int, Visual>();
    private readonly HashSet<int> seen = new HashSet<int>();
    private readonly List<int> removeBuffer = new List<int>();

    private static Sprite _circle, _arrow;
    private int _layer = -1;
    private bool _warnedLayer, _warnedCam;
    private float _camRetry, _housekeepTimer;

    // ── Vòng đời ─────────────────────────────────────────────────────────

    public override void Spawned() { Instance = this; _wpSet = false; }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        if (Instance == this) Instance = null;
        DestroyAllVisuals();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        DestroyAllVisuals();
    }

    // ── Waypoint cá nhân (cục bộ, không replicate; mỗi người chơi tối đa 1) ──
    private const int WaypointId = -2;
    private static bool _wpSet;
    private static Vector2 _wpPos;

    public static bool HasWaypoint => _wpSet;
    public static Vector2 WaypointPosition => _wpPos;

    /// <summary>Đặt điểm đến của riêng máy này (thay điểm cũ nếu có). Hiện trên minimap như marker, ngoài vùng nhìn thì thành mũi tên chỉ hướng.</summary>
    public static void SetWaypoint(Vector2 position) { _wpSet = true; _wpPos = position; }
    public static void ClearWaypoint() { _wpSet = false; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() { _wpSet = false; }

    // ── API (host) ───────────────────────────────────────────────────────

    /// <summary>Host: đánh dấu một địa điểm. Trả về id marker (0 = thất bại: không phải host / hết ô).</summary>
    public static int AddLocation(Vector2 position, MapMarkerStyle style = MapMarkerStyle.Objective)
    {
        return Instance != null ? Instance.AddInternal(false, default, position, style) : 0;
    }

    /// <summary>Host: đánh dấu một entity (marker bám theo NetworkObject). Trả về id marker (0 = thất bại).</summary>
    public static int AddEntity(NetworkObject target, MapMarkerStyle style = MapMarkerStyle.Objective)
    {
        if (Instance == null || target == null || !target.IsValid) return 0;
        return Instance.AddInternal(true, target.Id, default, style);
    }

    /// <summary>Host: dời marker địa điểm tới vị trí mới (marker entity bỏ qua).</summary>
    public static void Move(int id, Vector2 position)
    {
        if (Instance != null) Instance.MoveInternal(id, position);
    }

    public static void Remove(int id)
    {
        if (Instance != null && id != 0) Instance.RemoveInternal(id);
    }

    public static void ClearAll()
    {
        if (Instance != null) Instance.ClearInternal();
    }

    private bool CanWrite => Object != null && Object.IsValid && Object.HasStateAuthority;

    private int AddInternal(bool isEntity, NetworkId entity, Vector2 position, MapMarkerStyle style)
    {
        if (!CanWrite) return 0;

        for (int i = 0; i < Capacity; i++)
        {
            if (Slots.Get(i).id != 0) continue;

            int id = ++NextId;
            if (id <= 0) { NextId = 1; id = 1; }   // tràn int: quay lại 1, không bao giờ dùng 0

            Slots.Set(i, new MapMarkerState
            {
                id = id,
                style = (byte)style,
                isEntity = isEntity,
                entity = entity,
                position = position
            });
            return id;
        }

        Debug.LogWarning($"[MapMarkers] Hết ô marker (tối đa {Capacity}).");
        return 0;
    }

    private void MoveInternal(int id, Vector2 position)
    {
        if (!CanWrite) return;
        for (int i = 0; i < Capacity; i++)
        {
            MapMarkerState s = Slots.Get(i);
            if (s.id != id || s.isEntity) continue;
            s.position = position;
            Slots.Set(i, s);
            return;
        }
    }

    private void RemoveInternal(int id)
    {
        if (!CanWrite) return;
        for (int i = 0; i < Capacity; i++)
        {
            if (Slots.Get(i).id != id) continue;
            Slots.Set(i, default);
            return;
        }
    }

    private void ClearInternal()
    {
        if (!CanWrite) return;
        for (int i = 0; i < Capacity; i++)
            if (Slots.Get(i).id != 0) Slots.Set(i, default);
    }

    /// <summary>Host: dọn marker entity có entity đã biến mất.</summary>
    private void HostHousekeeping()
    {
        _housekeepTimer -= Time.deltaTime;
        if (_housekeepTimer > 0f) return;
        _housekeepTimer = 1f;

        for (int i = 0; i < Capacity; i++)
        {
            MapMarkerState s = Slots.Get(i);
            if (s.id == 0 || !s.isEntity) continue;
            if (!Runner.TryFindObject(s.entity, out NetworkObject _)) Slots.Set(i, default);
        }
    }

    // ── Hiển thị (mọi máy) ───────────────────────────────────────────────

    private void LateUpdate()
    {
        if (Object == null || !Object.IsValid) return;

        if (CanWrite) HostHousekeeping();

        Camera cam = ResolveCamera();
        if (cam == null) return;

        seen.Clear();
        for (int i = 0; i < Capacity; i++)
        {
            MapMarkerState s = Slots.Get(i);
            if (s.id == 0) continue;
            seen.Add(s.id);

            if (!TryGetPosition(s, out Vector2 pos))
            {
                if (visuals.TryGetValue(s.id, out Visual hidden)) hidden.go.SetActive(false);
                continue;
            }

            Visual v = GetVisual(s.id, (MapMarkerStyle)s.style);
            Place(v, cam, pos);
        }

        UpdateBaseMarker(cam);
        if (_wpSet)
        {
            seen.Add(WaypointId);   // giữ visual khỏi bị dọn; hết waypoint thì visual tự bị dọn bên dưới
            Place(GetVisual(WaypointId, MapMarkerStyle.Waypoint), cam, _wpPos);
        }

        // Dọn visual của marker đã bị xoá
        removeBuffer.Clear();
        foreach (KeyValuePair<int, Visual> kv in visuals)
            if (!seen.Contains(kv.Key)) removeBuffer.Add(kv.Key);
        foreach (int id in removeBuffer)
        {
            if (visuals[id].go != null) Destroy(visuals[id].go);
            visuals.Remove(id);
        }
    }

    /// <summary>Marker căn cứ: cục bộ trên mỗi máy, không nằm trong Slots nên MapMarkers.ClearAll không xoá được.</summary>
    private void UpdateBaseMarker(Camera cam)
    {
        if (!showBase) return;

        Vector2 pos;
        if (baseTarget != null) pos = baseTarget.position;
        else
        {
            if (_baseZone == null)
            {
                _baseRetry -= Time.unscaledDeltaTime;
                if (_baseRetry > 0f) return;
                _baseRetry = 1f;
                _baseZone = DropOffZone.FindByType(DropOffZone.ZoneType.PoliceStation);
                if (_baseZone == null) return;
            }
            Collider2D col = _baseZone.GetComponent<Collider2D>();
            pos = col != null ? (Vector2)col.bounds.center : (Vector2)_baseZone.transform.position;
        }

        seen.Add(BaseId);   // giữ visual khỏi bị dọn
        Visual v = GetVisual(BaseId, MapMarkerStyle.Base);
        v.isBase = true;
        Place(v, cam, pos);
    }

    private bool TryGetPosition(MapMarkerState s, out Vector2 pos)
    {
        pos = s.position;
        if (!s.isEntity) return true;

        if (Runner != null && Runner.TryFindObject(s.entity, out NetworkObject no) && no != null)
        {
            pos = no.transform.position;
            return true;
        }
        return false;   // entity chưa có / đã biến mất trên máy này
    }

    private Camera ResolveCamera()
    {
        if (minimapCamera != null) return minimapCamera;

        _camRetry -= Time.unscaledDeltaTime;
        if (_camRetry > 0f) return null;
        _camRetry = 1f;

        GameObject ui = GameObject.Find("UICam");
        Transform t = ui != null ? ui.transform.Find("MinimapCam") : null;
        if (t != null) minimapCamera = t.GetComponent<Camera>();

        if (minimapCamera == null && !_warnedCam)
        {
            _warnedCam = true;
            Debug.LogWarning("[MapMarkers] Không tìm thấy UICam/MinimapCam — gán Minimap Camera cho MapMarkers.");
        }
        else if (minimapCamera != null && !minimapCamera.orthographic)
        {
            Debug.LogWarning("[MapMarkers] MinimapCam không phải orthographic — marker có thể lệch vị trí.");
        }
        return minimapCamera;
    }

    private int ResolveLayer()
    {
        if (_layer >= 0) return _layer;

        int l = string.IsNullOrEmpty(markerLayerName) ? -1 : LayerMask.NameToLayer(markerLayerName);

        // Dự phòng: layer của marker người chơi khác (Player.minimapPart)
        if (l < 0 && Game.g_players != null)
        {
            foreach (Transform t in Game.g_players.transform)
            {
                Player p = t.GetComponent<Player>();
                if (p != null && p.minimapPart != null) { l = p.minimapPart.gameObject.layer; break; }
            }
        }

        if (l >= 0) { _layer = l; return l; }

        if (!_warnedLayer)
        {
            _warnedLayer = true;
            Debug.LogWarning($"[MapMarkers] Không có layer '{markerLayerName}'. Tạo layer này, bật trong Culling Mask của MinimapCam và tắt ở camera chính; " +
                             "tạm thời marker dùng layer Default nên có thể hiện cả trong màn hình chính.");
        }
        return 0;   // không cache: thử lại khi có người chơi khác
    }

    private Visual GetVisual(int id, MapMarkerStyle style)
    {
        if (visuals.TryGetValue(id, out Visual v))
        {
            if (v.style != style) { v.style = style; ApplyStyle(v); }
            return v;
        }

        v = new Visual { style = style, phase = Random.value * 6.28f };
        v.go = new GameObject("MapMarker_" + id);
        v.go.transform.SetParent(transform, false);

        // Viền tối phía sau cho dễ nhìn trên mọi nền bản đồ
        var outlineGo = new GameObject("Outline");
        outlineGo.transform.SetParent(v.go.transform, false);
        outlineGo.transform.localScale = Vector3.one * 1.4f;
        v.outline = outlineGo.AddComponent<SpriteRenderer>();
        v.outline.sortingOrder = 998;
        v.outline.color = new Color(0f, 0f, 0f, 0.65f);

        v.sr = v.go.AddComponent<SpriteRenderer>();
        v.sr.sortingOrder = 999;

        ApplyStyle(v);
        visuals[id] = v;
        return v;
    }

    private void ApplyStyle(Visual v)
    {
        StyleEntry e = FindStyle(v.style);
        v.sr.color = e != null ? e.color : DefaultColor(v.style);
    }

    private StyleEntry FindStyle(MapMarkerStyle style)
    {
        foreach (StyleEntry e in styles) if (e != null && e.style == style) return e;
        return null;
    }

    private static Color DefaultColor(MapMarkerStyle style)
    {
        switch (style)
        {
            case MapMarkerStyle.Suspect:     return new Color(1f, 0.30f, 0.30f);
            case MapMarkerStyle.Item:        return new Color(0.45f, 0.95f, 0.45f);
            case MapMarkerStyle.Danger:      return new Color(1f, 0.60f, 0.15f);
            case MapMarkerStyle.Destination: return new Color(0.30f, 0.85f, 1f);
            case MapMarkerStyle.Base:        return new Color(0.20f, 0.45f, 1f);
            case MapMarkerStyle.Waypoint:    return new Color(1f, 0.35f, 0.90f);
            default:                         return new Color(1f, 0.90f, 0.25f);
        }
    }

    private void Place(Visual v, Camera cam, Vector2 pos)
    {
        // Layer có thể đổi sau khi có người chơi khác (dự phòng minimapPart)
        int layer = ResolveLayer();
        if (v.go.layer != layer) SetLayerRecursive(v.go, layer);

        Vector2 center = cam.transform.position;
        float halfH = cam.orthographicSize;
        float halfW = halfH * cam.aspect;
        float size = halfH * 2f * markerSize * (v.isBase ? baseScale : 1f);

        float limX = Mathf.Max(0.01f, halfW - size * 0.75f);
        float limY = Mathf.Max(0.01f, halfH - size * 0.75f);

        Vector2 d = pos - center;
        bool outside = Mathf.Abs(d.x) > limX || Mathf.Abs(d.y) > limY;

        if (outside && !pinOffscreen && !v.isBase) { v.go.SetActive(false); return; }
        v.go.SetActive(true);

        Transform tr = v.go.transform;
        StyleEntry e = FindStyle(v.style);
        Color baseColor = e != null ? e.color : DefaultColor(v.style);

        if (!outside)
        {
            Sprite s = (e != null && e.sprite != null) ? e.sprite : Circle();
            v.sr.sprite = s;
            v.outline.sprite = s;

            float k = pulse && !v.isBase ? 1f + 0.12f * Mathf.Sin(Time.unscaledTime * 4f + v.phase) : 1f;
            tr.position = new Vector3(pos.x, pos.y, 0f);
            tr.rotation = Quaternion.identity;
            tr.localScale = Vector3.one * size * k;
            v.sr.color = baseColor;
        }
        else
        {
            // Ghim vào mép theo hướng tới mục tiêu, mũi tên quay về phía mục tiêu
            float kx = limX / Mathf.Max(Mathf.Abs(d.x), 1e-4f);
            float ky = limY / Mathf.Max(Mathf.Abs(d.y), 1e-4f);
            Vector2 p = center + d * Mathf.Min(kx, ky);

            v.sr.sprite = Arrow();
            v.outline.sprite = Arrow();

            tr.position = new Vector3(p.x, p.y, 0f);
            tr.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg - 90f);
            tr.localScale = Vector3.one * size;
            v.sr.color = new Color(baseColor.r, baseColor.g, baseColor.b, 0.85f);
        }
    }

    private static void SetLayerRecursive(GameObject go, int layer)
    {
        go.layer = layer;
        foreach (Transform c in go.transform) SetLayerRecursive(c.gameObject, layer);
    }

    private void DestroyAllVisuals()
    {
        foreach (Visual v in visuals.Values)
            if (v.go != null) Destroy(v.go);
        visuals.Clear();
    }

    // ── Sprite tự sinh (không cần art) ───────────────────────────────────

    private static Sprite Circle()
    {
        if (_circle != null) return _circle;

        const int n = 64;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[n * n];
        float r = n * 0.5f - 1f;
        var c = new Vector2(n * 0.5f, n * 0.5f);

        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), c);
                byte a = (byte)(Mathf.Clamp01(r - d + 0.5f) * 255f);
                px[y * n + x] = new Color32(255, 255, 255, a);
            }

        tex.SetPixels32(px);
        tex.Apply();
        _circle = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), n);   // pixelsPerUnit = n → 1 đơn vị ở scale 1
        return _circle;
    }

    private static Sprite Arrow()
    {
        if (_arrow != null) return _arrow;

        const int n = 64;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[n * n];

        // Tam giác hướng lên: đỉnh (0.5, 0.95), đáy ở v = 0.1 trải từ u = 0.1 đến 0.9
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = (x + 0.5f) / n, v = (y + 0.5f) / n;
                float half = 0.4f * (0.95f - v) / 0.85f;
                bool inside = v >= 0.1f && v <= 0.95f && Mathf.Abs(u - 0.5f) <= half;
                px[y * n + x] = new Color32(255, 255, 255, (byte)(inside ? 255 : 0));
            }

        tex.SetPixels32(px);
        tex.Apply();
        _arrow = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), n);
        return _arrow;
    }
}
