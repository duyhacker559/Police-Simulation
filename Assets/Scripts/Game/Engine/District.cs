using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>Khu của thành phố. Thêm khu mới: thêm giá trị vào enum này (thêm CUỐI), rồi đặt một District với type đó trong scene.</summary>
public enum DistrictType
{
    Any,        // không chọn khu: dùng chỉ số zoneGroup / npcZone nhập tay như trước
    Hometown,
    Mall,
    Storage
}

/// <summary>
/// Một khu của thành phố. Gắn lên GameObject có Collider2D bao trùm khu (giống một zone) — collider này là "Area" của khu.
/// Giữ danh sách các zone thuộc khu:
///   enemyZones / itemZones : Transform có BoxCollider2D (giống DayNightCycle2D.zoneGroups[i].EnemyZone / ItemZone)
///   npcZones               : BoxCollider2D (NpcSpawner tự thêm vào NpcSpawner.zones khi vào game nếu bật Collect Zones From Districts)
/// Thêm zone vào khu bằng các nút ở inspector (chọn zone trong Hierarchy rồi bấm nút, "Collect from scene" hoặc "Collect by Tag").
/// Tag mặc định: Zone = NPC zone, EnemyZone = enemy zone, ItemZone = item zone (đổi được ở các field tag; tag phải được tạo trong Tag Manager).
/// Minor Case chọn khu qua MinorCaseData.district; trống (Any) thì chạy như cũ.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Collider2D))]
public class District : MonoBehaviour
{
    public DistrictType type = DistrictType.Hometown;

    [Tooltip("Tên hiển thị (thông báo vụ án...). Trống = tên của type")]
    public string displayName = "";

    [Header("Tag cho nút 'Collect by Tag' (trống = bỏ qua loại đó)")]
    [Tooltip("Tag của NPC zone (BoxCollider2D, phải nằm trong NpcSpawner.zones để NPC spawn được)")]
    public string npcZoneTag = "Zone";
    [Tooltip("Tag của enemy zone")]
    public string enemyZoneTag = "EnemyZone";
    [Tooltip("Tag của item zone")]
    public string itemZoneTag = "ItemZone";

    [Header("NPC thường (NpcSpawner)")]
    [Tooltip("Số NPC thường cần có TRONG khu này. 0 = khu không tự quản lý: NPC vẫn spawn chung ở các zone như cũ. " +
             ">0: NpcSpawner giữ đúng số này trong các NPC zone của khu; NPC chung chỉ spawn ở các zone ngoài khu có quản lý")]
    [Min(0)] public int npcTarget = 0;
    [Tooltip("Cộng thêm vào npcTarget cho mỗi loop sau loop 1")]
    [Min(0)] public int npcExtraPerLoop = 0;

    [Header("Zones thuộc khu")]
    public List<Transform> enemyZones = new List<Transform>();
    public List<Transform> itemZones = new List<Transform>();
    public List<BoxCollider2D> npcZones = new List<BoxCollider2D>();

    // ── Registry ─────────────────────────────────────────────────────────
    public static readonly List<District> All = new List<District>();

    private void OnEnable() { if (!All.Contains(this)) All.Add(this); }
    private void OnDisable() { All.Remove(this); }

    /// <summary>Khu đang bật trong scene có type này (null nếu không có / type = Any).</summary>
    public static District Find(DistrictType t)
    {
        if (t == DistrictType.Any) return null;
        foreach (District d in All)
            if (d != null && d.type == t) return d;
        return null;
    }

    // ── Truy vấn ─────────────────────────────────────────────────────────
    private Collider2D _area;
    public Collider2D Area { get { if (_area == null) _area = GetComponent<Collider2D>(); return _area; } }

    /// <summary>Khu tự quản lý số NPC thường của nó (npcTarget &gt; 0).</summary>
    public bool ManagesNpcs => npcTarget > 0;

    /// <summary>Số NPC thường cần có trong khu ở loop `loop`.</summary>
    public int DesiredNpcCount(int loop) { return Mathf.Max(0, npcTarget + npcExtraPerLoop * Mathf.Max(0, loop - 1)); }

    /// <summary>Zone `z` (phần tử của NpcSpawner.zones) có thuộc khu này không.</summary>
    public bool HasNpcZone(BoxCollider2D z) { return z != null && npcZones.Contains(z); }

    public string DisplayName => string.IsNullOrWhiteSpace(displayName) ? type.ToString() : displayName;

    /// <summary>Điểm `p` có nằm trong vùng của khu không.</summary>
    public bool Contains(Vector2 p) { return Area != null && Area.OverlapPoint(p); }

    public Transform RandomEnemyZone() { return RandomOf(enemyZones); }
    public Transform RandomItemZone()  { return RandomOf(itemZones); }

    public BoxCollider2D RandomNpcZone()
    {
        BoxCollider2D pick = null;
        int n = 0;
        foreach (BoxCollider2D z in npcZones)
        {
            if (z == null) continue;
            n++;
            if (Random.Range(0, n) == 0) pick = z;   // chọn đều không cần list phụ
        }
        return pick;
    }

    private static Transform RandomOf(List<Transform> list)
    {
        Transform pick = null;
        int n = 0;
        foreach (Transform z in list)
        {
            if (z == null) continue;
            n++;
            if (Random.Range(0, n) == 0) pick = z;
        }
        return pick;
    }

    // ── Gizmo: thấy khu và các zone đã thêm ──────────────────────────────
    private static Color ColorOf(DistrictType t)
    {
        switch (t)
        {
            case DistrictType.Mall:     return new Color(0.95f, 0.45f, 0.85f);
            case DistrictType.Storage:  return new Color(1f, 0.65f, 0.2f);
            case DistrictType.Hometown: return new Color(0.4f, 0.8f, 1f);
            default:                    return Color.gray;
        }
    }

    private void OnDrawGizmos()
    {
        Collider2D a = GetComponent<Collider2D>();
        if (a == null) return;

        Gizmos.color = ColorOf(type);
        Gizmos.DrawWireCube(a.bounds.center, a.bounds.size);
#if UNITY_EDITOR
        Handles.color = ColorOf(type);
        Handles.Label(a.bounds.center + Vector3.up * (a.bounds.extents.y * 0.9f), DisplayName);
#endif
    }

    private void OnDrawGizmosSelected()
    {
        DrawMembers(enemyZones, new Color(1f, 0.3f, 0.3f, 0.9f));
        DrawMembers(itemZones, new Color(0.4f, 1f, 0.4f, 0.9f));
        foreach (BoxCollider2D z in npcZones) DrawBounds(z, new Color(1f, 0.9f, 0.2f, 0.9f));
    }

    private static void DrawMembers(List<Transform> list, Color c)
    {
        foreach (Transform t in list)
            if (t != null) DrawBounds(t.GetComponent<Collider2D>(), c);
    }

    private static void DrawBounds(Collider2D col, Color c)
    {
        if (col == null) return;
        Gizmos.color = c;
        Gizmos.DrawWireCube(col.bounds.center, col.bounds.size);
    }
}
