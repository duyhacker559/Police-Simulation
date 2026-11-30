using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Đặt trong scene Game: host giữ số lượng NPC trên map ở mức targetCount.
/// zones: các BoxCollider2D vùng spawn. Mỗi NPC thuộc về một zone (đi lại quanh zone đó) và có tên
/// 2 chữ duy nhất (nameList). NPC spawn ra luôn vô tội; CriminalSystem mới là nơi gán tội phạm.
/// clueNodes: các điểm có thể đặt đầu mối (ClueObject) gần zone của NPC phạm tội.
/// </summary>
public class NpcSpawner : MonoBehaviour
{
    [System.Serializable]
    public class Entry
    {
        public NpcData data;
        public int weight = 1;
    }

    /// <summary>Spawner đang hoạt động trong scene — NPC dùng để truy cập danh sách node.</summary>
    public static NpcSpawner Instance { get; private set; }

    /// <summary>Tag của các object node trong scene (NpcSpawnerEditor tìm theo tag này).</summary>
    public const string NodeTag = "Node";

    /// <summary>Tag của các node spawn đầu mối.</summary>
    public const string ClueNodeTag = "ClueNode";

    public List<Entry> population = new List<Entry>();
    public List<BoxCollider2D> zones = new List<BoxCollider2D>();
    [Header("Nodes (điểm đi dạo / chạy trốn của NPC)")]
    [Tooltip("Đặt các Transform rải trên map. Dùng menu ⋮ → Collect Nodes From Children để gom các object con.")]
    public List<Transform> nodes = new List<Transform>();
    public int targetCount = 10;
    public float interval = 3f;

    [Header("Danh tính NPC")]
    [Tooltip("Danh sách Họ/Tên dùng để đặt tên 2 chữ duy nhất cho mỗi NPC")]
    public NpcNameList nameList;

    [Header("Zone")]
    [Tooltip("NPC chỉ đi dạo ở các node cách zone của nó không quá khoảng này")]
    public float zoneWanderMargin = 8f;

    [Header("Clue nodes (điểm spawn đầu mối)")]
    [Tooltip("Các Transform đặt đầu mối. Dùng Editor: Find Nodes (Tag = ClueNode)")]
    public List<Transform> clueNodes = new List<Transform>();
    [Tooltip("Đầu mối ưu tiên đặt ở node cách zone của NPC không quá khoảng này")]
    public float clueRadius = 15f;

    private float _timer;
    private int _pendingZone = -1;

    private void Awake() { Instance = this; }
    private void OnDestroy() { if (Instance == this) Instance = null; }

    public bool HasNodes
    {
        get
        {
            for (int i = 0; i < nodes.Count; i++) if (nodes[i] != null) return true;
            return false;
        }
    }

    [ContextMenu("Collect Nodes From Children")]
    private void CollectNodesFromChildren()
    {
        nodes.Clear();
        foreach (Transform c in transform) nodes.Add(c);
    }

    private static readonly List<Transform> _tmpNodes = new List<Transform>();
    private static readonly List<KeyValuePair<Transform, float>> _tmpScored = new List<KeyValuePair<Transform, float>>();
    private const float MinNodeDistance = 1f;   // node quá gần (đã đứng tại đó) thì bỏ qua

    /// <summary>
    /// Đi dạo: chọn ngẫu nhiên một node nằm trong `radius`; nếu không có node nào trong bán kính
    /// thì chọn node gần nhất. `exclude` = node vừa đi để không lặp lại. Trả null nếu không có node phù hợp.
    /// </summary>
    public Transform PickWanderNode(Vector2 from, float radius, Transform exclude = null, int zone = -1)
    {
        _tmpNodes.Clear();
        Transform nearest = null;
        float nearestDist = float.MaxValue;

        // NPC thuộc một zone chỉ đi dạo ở các node gần zone đó (nếu có node như vậy)
        bool useZone = false;
        if (zone >= 0)
            for (int i = 0; i < nodes.Count; i++)
                if (nodes[i] != null && IsNearZone(nodes[i].position, zone, zoneWanderMargin)) { useZone = true; break; }

        for (int i = 0; i < nodes.Count; i++)
        {
            Transform n = nodes[i];
            if (n == null || n == exclude) continue;
            if (useZone && !IsNearZone(n.position, zone, zoneWanderMargin)) continue;

            float d = Vector2.Distance(from, n.position);
            if (d < MinNodeDistance) continue;

            if (d <= radius) _tmpNodes.Add(n);
            if (d < nearestDist) { nearestDist = d; nearest = n; }
        }

        if (_tmpNodes.Count > 0) return _tmpNodes[Random.Range(0, _tmpNodes.Count)];
        return nearest;
    }

    /// <summary>
    /// Chạy trốn: chọn node xa `threat` hơn chỗ đang đứng, ưu tiên node trong `maxRange` quanh NPC
    /// (xa mối đe doạ và không quá xa NPC). Không có node trong tầm thì lấy node tốt nhất ở bất kỳ đâu.
    /// Trả null nếu không có node nào giúp NPC rời xa mối đe doạ.
    /// </summary>
    public Transform PickFleeNode(Vector2 from, Vector2 threat, float maxRange, Transform exclude = null)
    {
        float current = Vector2.Distance(from, threat);
        _tmpScored.Clear();
        bool anyInRange = false;

        for (int i = 0; i < nodes.Count; i++)
        {
            Transform n = nodes[i];
            if (n == null || n == exclude) continue;

            float dThreat = Vector2.Distance(n.position, threat);
            float dSelf = Vector2.Distance(n.position, from);
            if (dSelf < MinNodeDistance || dThreat <= current + 1f) continue;   // phải đưa NPC ra xa mối đe doạ

            bool inRange = dSelf <= maxRange;
            if (inRange) anyInRange = true;

            // Xa mối đe doạ càng tốt, gần NPC càng tốt; node trong tầm luôn được ưu tiên
            float score = dThreat - dSelf * 0.5f + (inRange ? 1000f : 0f);
            _tmpScored.Add(new KeyValuePair<Transform, float>(n, score));
        }

        if (_tmpScored.Count == 0) return null;

        _tmpScored.Sort((a, b) => b.Value.CompareTo(a.Value));
        int top = Mathf.Min(3, _tmpScored.Count);   // chọn ngẫu nhiên trong top 3 để NPC không dồn về cùng một chỗ
        return _tmpScored[Random.Range(0, top)].Key;
    }

    // ───────────────────────────── Zone / danh tính ─────────────────────────────

    /// <summary>Zone chứa điểm `p`, không có thì zone gần nhất; -1 nếu chưa có zone.</summary>
    public int ZoneIndexAt(Vector2 p)
    {
        int best = -1;
        float bestSqr = float.MaxValue;
        for (int i = 0; i < zones.Count; i++)
        {
            if (zones[i] == null) continue;
            if (zones[i].OverlapPoint(p)) return i;

            float d = SqrDistanceToZone(i, p);
            if (d < bestSqr) { bestSqr = d; best = i; }
        }
        return best;
    }

    private float SqrDistanceToZone(int zone, Vector2 p)
    {
        Bounds b = zones[zone].bounds;
        return b.SqrDistance(new Vector3(p.x, p.y, b.center.z));
    }

    /// <summary>Điểm `p` có nằm trong zone hoặc cách zone không quá `margin` không.</summary>
    public bool IsNearZone(Vector2 p, int zone, float margin)
    {
        if (zone < 0 || zone >= zones.Count || zones[zone] == null) return true;
        return SqrDistanceToZone(zone, p) <= margin * margin;
    }

    /// <summary>Một điểm ngẫu nhiên bên trong zone (dùng khi đi dạo mà chưa có node).</summary>
    public bool TryGetZonePoint(int zone, out Vector2 point)
    {
        point = default;
        if (zone < 0 || zone >= zones.Count || zones[zone] == null) return false;
        point = DayNightCycle2D.GetRandomPositionInBarrier(zones[zone], new Vector2(0.2f, 0.2f));
        return true;
    }

    /// <summary>
    /// Npc.InitOnSpawn gọi: gán zone (zone vừa được chọn lúc spawn, hoặc zone chứa vị trí NPC)
    /// và tên 2 chữ duy nhất.
    /// </summary>
    public void AssignIdentity(Npc npc)
    {
        int zone = _pendingZone;
        _pendingZone = -1;
        if (zone < 0) zone = ZoneIndexAt(npc.transform.position);
        npc.ZoneIndex = zone;

        if (nameList != null)
        {
            var used = new HashSet<string>();
            foreach (Npc other in Npc.All)
                if (other != null && other != npc) used.Add(other.NpcName.ToString());
            npc.NpcName = nameList.GenerateUnique(used);
        }
    }

    /// <summary>
    /// Chọn node đặt đầu mối cho NPC thuộc `zone`: ưu tiên node chưa dùng trong `clueRadius` quanh zone,
    /// không có thì node chưa dùng gần zone nhất, hết node chưa dùng thì node gần nhất bất kỳ.
    /// </summary>
    public Transform PickClueNode(int zone, List<Transform> used)
    {
        var near = new List<Transform>();
        Transform nearestFree = null, nearestAny = null;
        float freeDist = float.MaxValue, anyDist = float.MaxValue;

        foreach (Transform n in clueNodes)
        {
            if (n == null) continue;

            float d = (zone >= 0 && zone < zones.Count && zones[zone] != null)
                ? SqrDistanceToZone(zone, n.position) : 0f;
            bool isUsed = used != null && used.Contains(n);

            if (d < anyDist) { anyDist = d; nearestAny = n; }
            if (isUsed) continue;
            if (d < freeDist) { freeDist = d; nearestFree = n; }
            if (d <= clueRadius * clueRadius) near.Add(n);
        }

        if (near.Count > 0) return near[Random.Range(0, near.Count)];
        return nearestFree != null ? nearestFree : nearestAny;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.cyan;
        foreach (Transform n in nodes)
            if (n != null) Gizmos.DrawWireSphere(n.position, 0.4f);

        Gizmos.color = Color.yellow;
        foreach (Transform n in clueNodes)
            if (n != null) Gizmos.DrawWireCube(n.position, Vector3.one * 0.6f);
    }

    private void Update()
    {
        var gm = GameManager.Instance;
        if (gm == null || gm.Runner == null || !gm.Runner.IsServer || HostMigrationManager.IsResuming) return;
        if (population.Count == 0 || zones.Count == 0) return;

        _timer -= Time.deltaTime;
        if (_timer > 0f) return;
        _timer = interval;

        if (Npc.All.Count >= targetCount) return;

        Entry e = PickEntry();
        if (e == null || e.data == null) return;

        int zoneIndex = Random.Range(0, zones.Count);
        BoxCollider2D zone = zones[zoneIndex];
        if (zone == null) return;
        Vector2 p = DayNightCycle2D.GetRandomPositionInBarrier(zone, new Vector2(0.2f, 0.2f));
        if (NavMesh.SamplePosition(new Vector3(p.x, p.y, 0f), out NavMeshHit hit, 3f, NavMesh.AllAreas))
            p = hit.position;

        // NPC spawn ra luôn vô tội; zone được truyền qua _pendingZone (SpawnNpc chạy đồng bộ)
        _pendingZone = zoneIndex;
        GameManager.SpawnNpc(e.data.ID, p, null, null);
        _pendingZone = -1;
    }

    private Entry PickEntry()
    {
        int total = 0;
        foreach (var e in population) total += Mathf.Max(0, e.weight);
        if (total <= 0) return null;
        int r = Random.Range(0, total), cur = 0;
        foreach (var e in population) { cur += Mathf.Max(0, e.weight); if (r < cur) return e; }
        return null;
    }
}
