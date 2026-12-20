using Fusion;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// Đặt trong scene Game. Khi game bắt đầu, host spawn các Building. Prefab phải là NetworkObject đã đăng ký với Fusion.
///
/// CÁCH DÙNG (dễ nhất):
///  1) Đặt sẵn các empty object làm điểm đặt (vd. "Pos_Camera_Bank", "Pos_ATM_Street") rồi kéo vào ô "Point" của từng dòng
///     trong "Đặt cố định" — mỗi dòng = một building cụ thể ở một chỗ cụ thể (chắc chắn có, đúng loại, đúng nơi).
///     Cần nhiều điểm cùng lúc: chuột phải component ▸ "Add Placements From Children" (mỗi con của object này thành một dòng).
///  2) (Tuỳ chọn) "Ngẫu nhiên": thêm prefab vào Random Prefabs + điểm vào Random Points, Random Count = bao nhiêu cái.
///     Điểm đã có trong "Đặt cố định" tự bị loại khỏi nhóm ngẫu nhiên.
/// Trong Scene view: mỗi điểm vẽ vòng tròn + nhãn "tên prefab (loại)"; xanh = cố định, vàng = ngẫu nhiên, đỏ = thiếu/hỏng.
/// Chuột phải ▸ "Validate" để kiểm tra mọi prefab (có NetworkObject + Building + HealthSystem chưa).
/// Admin (Spawn Building) vẫn dùng được: mọi prefab ở cả hai nhóm đều có trong danh sách.
/// </summary>
public class BuildingSpawner : MonoBehaviour
{
    [System.Serializable]
    public class Placement
    {
        [Tooltip("Tên ghi chú, tuỳ ý (hiện trong Scene view / log)")]
        public string label;
        public GameObject prefab;
        [Tooltip("Vị trí đặt (empty object trong scene). Có thể xoay object để building xoay theo")]
        public Transform point;
        [Tooltip("Tắt = bỏ qua dòng này mà không phải xoá")]
        public bool enabled = true;
        [Tooltip("Xác suất xuất hiện (1 = luôn có)")]
        [Range(0f, 1f)] public float chance = 1f;
    }

    [Header("Đặt cố định (khuyên dùng)")]
    public List<Placement> placements = new List<Placement>();

    [Header("Ngẫu nhiên (tuỳ chọn)")]
    [Tooltip("Prefab được bốc ngẫu nhiên. Admin cũng lấy danh sách này (cộng prefab ở Đặt cố định)")]
    public List<GameObject> buildingPrefabs = new List<GameObject>();
    [Tooltip("Điểm cho nhóm ngẫu nhiên")]
    public List<Transform> spawnPoints = new List<Transform>();
    [Tooltip("Lấy luôn mọi object con của 'Random Points Root' làm điểm ngẫu nhiên")]
    public Transform randomPointsRoot;
    [Tooltip("Số building ngẫu nhiên. 0 = không spawn ngẫu nhiên")]
    [Min(0)] public int count = 0;
    [Tooltip("Cho phép một prefab xuất hiện nhiều lần trong nhóm ngẫu nhiên")]
    public bool allowDuplicatePrefabs = true;

    [Header("Khác")]
    [Tooltip("Chờ sau khi runner sẵn sàng (giây)")]
    [Min(0f)] public float startDelay = 0.5f;
    public bool logResult = true;
    public bool drawGizmos = true;

    private List<GameObject> _randomPool;

    private void Awake()
    {
        // Snapshot nhóm ngẫu nhiên TRƯỚC khi gộp prefab đặt cố định vào buildingPrefabs (cho Admin)
        _randomPool = new List<GameObject>();
        foreach (GameObject g in buildingPrefabs) if (g != null) _randomPool.Add(g);

        foreach (Placement p in placements)
            if (p != null && p.prefab != null && !buildingPrefabs.Contains(p.prefab)) buildingPrefabs.Add(p.prefab);
    }

    private IEnumerator Start()
    {
        while (GameManager.Instance == null || GameManager.Instance.Runner == null) yield return null;
        if (startDelay > 0f) yield return new WaitForSeconds(startDelay);

        NetworkRunner runner = GameManager.Instance.Runner;
        if (!runner.IsServer || HostMigrationManager.IsResuming || Building.All.Count > 0) yield break;

        var used = new HashSet<Transform>();
        int fixedCount = 0, randomCount = 0;

        // 1) Đặt cố định
        foreach (Placement p in placements)
        {
            if (p == null || !p.enabled) continue;
            if (p.prefab == null || p.point == null)
            {
                Debug.LogWarning($"[BuildingSpawner] Dòng '{p?.label}' thiếu Prefab hoặc Point — bỏ qua.", this);
                continue;
            }
            used.Add(p.point);                                   // điểm này đã thuộc dòng cố định (kể cả khi trượt xác suất)
            if (p.chance < 1f && Random.value > p.chance) continue;
            if (Spawn(runner, p.prefab, p.point)) fixedCount++;
        }

        // 2) Ngẫu nhiên
        if (count > 0 && _randomPool.Count > 0)
        {
            var points = new List<Transform>();
            foreach (Transform t in spawnPoints) if (t != null && !used.Contains(t) && !points.Contains(t)) points.Add(t);
            if (randomPointsRoot != null)
                foreach (Transform t in randomPointsRoot) if (!used.Contains(t) && !points.Contains(t)) points.Add(t);

            var prefabs = new List<GameObject>(_randomPool);
            for (int i = 0; i < count && points.Count > 0 && prefabs.Count > 0; i++)
            {
                int pi = Random.Range(0, points.Count);
                Transform pt = points[pi];
                points.RemoveAt(pi);

                int fi = Random.Range(0, prefabs.Count);
                GameObject prefab = prefabs[fi];
                if (!allowDuplicatePrefabs) prefabs.RemoveAt(fi);

                if (Spawn(runner, prefab, pt)) randomCount++;
            }
            if (randomCount < count)
                Debug.LogWarning($"[BuildingSpawner] Chỉ spawn được {randomCount}/{count} building ngẫu nhiên (thiếu điểm hoặc prefab).", this);
        }
        else if (count > 0)
            Debug.LogWarning("[BuildingSpawner] Random Count > 0 nhưng Random Prefabs đang trống.", this);

        if (logResult) Debug.Log($"[BuildingSpawner] Spawn {fixedCount} cố định + {randomCount} ngẫu nhiên.", this);
        if (fixedCount + randomCount == 0)
            Debug.LogWarning("[BuildingSpawner] Không spawn building nào — kiểm tra 'Đặt cố định' (Prefab + Point) hoặc nhóm ngẫu nhiên.", this);
    }

    private bool Spawn(NetworkRunner runner, GameObject prefab, Transform point)
    {
        if (prefab.GetComponent<NetworkObject>() == null)
        {
            Debug.LogError($"[BuildingSpawner] Prefab '{prefab.name}' không có NetworkObject.", this);
            return false;
        }
        Building.SpawnAt(runner, prefab, point.position, point.rotation);   // đồng bộ vị trí cho client (Spawn thường chỉ đặt vị trí trên host)
        return true;
    }

    // ── Công cụ trong Editor ────────────────────────────────────────────

#if UNITY_EDITOR
    [ContextMenu("Add Placements From Children")]
    private void AddPlacementsFromChildren()
    {
        Undo.RecordObject(this, "Add placements");
        int added = 0;
        foreach (Transform child in transform)
        {
            bool exists = false;
            foreach (Placement p in placements) if (p != null && p.point == child) { exists = true; break; }
            if (exists) continue;
            placements.Add(new Placement { label = child.name, point = child });
            added++;
        }
        EditorUtility.SetDirty(this);
        Debug.Log($"[BuildingSpawner] Thêm {added} dòng từ object con. Giờ kéo Prefab vào từng dòng.", this);
    }

    [ContextMenu("Validate")]
    private void ValidateAll()
    {
        int problems = 0;
        foreach (Placement p in placements)
        {
            if (p == null) continue;
            string tag = string.IsNullOrEmpty(p.label) ? (p.prefab != null ? p.prefab.name : "(trống)") : p.label;
            if (p.prefab == null) { Debug.LogWarning($"[BuildingSpawner] '{tag}': chưa có Prefab.", this); problems++; }
            else problems += CheckPrefab(p.prefab);
            if (p.point == null) { Debug.LogWarning($"[BuildingSpawner] '{tag}': chưa có Point.", this); problems++; }
        }
        foreach (GameObject g in buildingPrefabs) if (g != null) problems += CheckPrefab(g);
        if (count > 0 && buildingPrefabs.Count == 0) { Debug.LogWarning("[BuildingSpawner] Random Count > 0 nhưng chưa có Random Prefabs.", this); problems++; }
        if (count > 0 && spawnPoints.Count == 0 && randomPointsRoot == null) { Debug.LogWarning("[BuildingSpawner] Random Count > 0 nhưng chưa có điểm ngẫu nhiên.", this); problems++; }
        Debug.Log(problems == 0 ? "[BuildingSpawner] Hợp lệ." : $"[BuildingSpawner] {problems} vấn đề.", this);
    }

    private int CheckPrefab(GameObject g)
    {
        int n = 0;
        if (g.GetComponent<NetworkObject>() == null) { Debug.LogError($"[BuildingSpawner] '{g.name}' thiếu NetworkObject.", g); n++; }
        if (g.GetComponent<Building>() == null) { Debug.LogError($"[BuildingSpawner] '{g.name}' thiếu Building.", g); n++; }
        if (g.GetComponent<HealthSystem>() == null) { Debug.LogError($"[BuildingSpawner] '{g.name}' thiếu HealthSystem.", g); n++; }
        return n;
    }

    private static string Describe(GameObject prefab)
    {
        if (prefab == null) return "⚠ thiếu prefab";
        var b = prefab.GetComponent<Building>();
        return b != null ? $"{prefab.name} ({b.subType})" : prefab.name + " ⚠ không có Building";
    }

    private void OnDrawGizmos()
    {
        if (!drawGizmos) return;
        var fixedPts = new HashSet<Transform>();

        foreach (Placement p in placements)
        {
            if (p == null || p.point == null) continue;
            fixedPts.Add(p.point);
            bool ok = p.prefab != null && p.enabled;
            DrawPoint(p.point, p.prefab == null ? Color.red : (p.enabled ? new Color(0.3f, 1f, 0.4f) : Color.gray),
                (string.IsNullOrEmpty(p.label) ? "" : p.label + "\n") + Describe(p.prefab) + (p.chance < 1f ? $"  {Mathf.RoundToInt(p.chance * 100)}%" : ""));
        }

        if (count > 0)
        {
            foreach (Transform t in spawnPoints) if (t != null && !fixedPts.Contains(t)) DrawPoint(t, new Color(1f, 0.85f, 0.2f), "random");
            if (randomPointsRoot != null)
                foreach (Transform t in randomPointsRoot) if (!fixedPts.Contains(t)) DrawPoint(t, new Color(1f, 0.85f, 0.2f), "random");
        }
    }

    private static void DrawPoint(Transform t, Color c, string label)
    {
        Gizmos.color = c;
        Gizmos.DrawWireSphere(t.position, 0.8f);
        Gizmos.DrawLine(t.position, t.position + t.up * 1.2f);
        Handles.color = c;
        Handles.Label(t.position + Vector3.up * 1.1f, label);
    }
#endif
}
