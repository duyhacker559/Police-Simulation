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

    public List<Entry> population = new List<Entry>();
    public List<BoxCollider2D> zones = new List<BoxCollider2D>();
    public int targetCount = 10;
    public float interval = 3f;

    [Header("Vật chứng gán cho NPC tội phạm (tuỳ chọn)")]
    public List<string> evidencePool = new List<string>();
    [Range(0, 3)] public int evidencePerCriminal = 1;

    private float _timer;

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
