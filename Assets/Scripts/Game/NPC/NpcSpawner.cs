using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Đặt trong scene Game: host giữ số lượng NPC trên map ở mức targetCount.
/// zones: các BoxCollider2D vùng spawn. evidencePool: id vật chứng gán cho NPC tội phạm.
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

    public List<Entry> population = new List<Entry>();
    public List<BoxCollider2D> zones = new List<BoxCollider2D>();
    [Header("Nodes (điểm đi dạo / chạy trốn của NPC)")]
    [Tooltip("Đặt các Transform rải trên map. Dùng menu ⋮ → Collect Nodes From Children để gom các object con.")]
    public List<Transform> nodes = new List<Transform>();
    public int targetCount = 10;
    public float interval = 3f;

    [Header("Vật chứng gán cho NPC tội phạm (tuỳ chọn)")]
    public List<string> evidencePool = new List<string>();
    [Range(0, 3)] public int evidencePerCriminal = 1;

    private float _timer;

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
    public Transform PickWanderNode(Vector2 from, float radius, Transform exclude = null)
    {
        _tmpNodes.Clear();
        Transform nearest = null;
        float nearestDist = float.MaxValue;

        for (int i = 0; i < nodes.Count; i++)
        {
            Transform n = nodes[i];
            if (n == null || n == exclude) continue;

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

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.cyan;
        foreach (Transform n in nodes)
            if (n != null) Gizmos.DrawWireSphere(n.position, 0.4f);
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

        BoxCollider2D zone = zones[Random.Range(0, zones.Count)];
        Vector2 p = DayNightCycle2D.GetRandomPositionInBarrier(zone, new Vector2(0.2f, 0.2f));
        if (NavMesh.SamplePosition(new Vector3(p.x, p.y, 0f), out NavMeshHit hit, 3f, NavMesh.AllAreas))
            p = hit.position;

        List<string> evidence = null;
        if (evidencePool.Count > 0 && evidencePerCriminal > 0)
        {
            evidence = new List<string>();
            for (int i = 0; i < evidencePerCriminal; i++)
                evidence.Add(evidencePool[Random.Range(0, evidencePool.Count)]);
        }

        GameManager.SpawnNpc(e.data.ID, p, null, evidence);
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
