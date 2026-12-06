using Fusion;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Cấu hình + thực thi việc gán tội phạm (server làm chủ). Lịch gán KHÔNG nằm ở đây: nó nằm trong
/// DayNightCycle2D.daySpawn → Gen.criminalPackages, cùng mốc giờ với spawn enemy / item.
/// DayNightCycle2D gọi Assign(package, amount) khi tới giờ; Assign chọn NPC vô tội, biến thành tội phạm
/// và rải đầu mối (ClueObject) ở clue node gần zone của NPC. Đặt một object trong scene Game.
/// </summary>
public class CriminalSystem : MonoBehaviour
{
    public static CriminalSystem Instance { get; private set; }

    [Tooltip("Gói dùng khi admin tạo tội phạm thủ công (SpawnCriminalNpc, NpcSetCriminal)")]
    public CriminalPackage defaultPackage;

    [Tooltip("Prefab đầu mối: NetworkObject + ClueObject")]
    public GameObject cluePrefab;

    [Tooltip("Số tội phạm tối đa cùng lúc (0 = không giới hạn)")]
    public int maxCriminals = 5;

    private bool _warnedNoNode;

    private void Awake() { Instance = this; }
    private void OnDestroy() { if (Instance == this) Instance = null; }

    private bool IsHost
    {
        get
        {
            var gm = GameManager.Instance;
            return gm != null && gm.Runner != null && gm.Runner.IsServer && !HostMigrationManager.IsResuming;
        }
    }

    /// <summary>Host: biến `count` NPC vô tội thành tội phạm theo `pkg`. Trả về số NPC thực sự được gán.</summary>
    public int Assign(CriminalPackage pkg, int count)
    {
        if (!IsHost || pkg == null) return 0;

        int assigned = 0;
        for (int i = 0; i < Mathf.Max(1, count); i++)
        {
            if (maxCriminals > 0 && CountCriminals() >= maxCriminals) break;

            Npc npc = PickInnocent();
            if (npc == null) break;

            npc.BecomeCriminal(pkg);
            assigned++;
        }
        return assigned;
    }

    private int CountCriminals()
    {
        int n = 0;
        foreach (Npc npc in Npc.All) if (npc != null && npc.IsCriminal) n++;
        return n;
    }

    private Npc PickInnocent()
    {
        var pool = new List<Npc>();
        foreach (Npc npc in Npc.All)
        {
            if (npc == null || npc.Object == null || !npc.Object.IsValid) continue;
            if (npc.IsCriminal || npc.State != NpcState.Idle || npc.CarrierId.IsValid) continue;
            pool.Add(npc);
        }
        return pool.Count == 0 ? null : pool[Random.Range(0, pool.Count)];
    }

    /// <summary>Host: tạo các đầu mối của `pkg` cho `npc` ở clue node gần zone của NPC.</summary>
    public void SpawnClues(Npc npc, CriminalPackage pkg)
    {
        if (!IsHost || npc == null || pkg == null) return;

        var runner = GameManager.Instance.Runner;
        var usedNodes = new List<Transform>();

        foreach (CriminalPackage.ClueEntry entry in pkg.clues)
        {
            if (entry == null || entry.clue == null) continue;

            for (int i = 0; i < Mathf.Max(1, entry.amount); i++)
            {
                Transform node = NpcSpawner.Instance != null
                    ? NpcSpawner.Instance.PickClueNode(npc.ZoneIndex, usedNodes)
                    : null;

                // Đầu mối dạng ITEM (ClueData.item): spawn ItemObject mang dữ liệu vụ án, nhặt như mọi item
                if (entry.clue.item != null && node != null)
                {
                    usedNodes.Add(node);
                    string info = pkg.CaseName;
                    if (info.Length > 60) info = info.Substring(0, 60);

                    var inst = new ItemInstance(entry.clue.item, 0, 1) { clueId = entry.clue.ID, caseInfo = info };
                    NetworkObject itemObj = GameManager.SpawnClueItem(inst, new Vector3(node.position.x, node.position.y, 0f));
                    npc.AddClue(entry.clue, itemObj != null ? itemObj.Id : default);
                    continue;
                }

                // Không có node / prefab: đầu mối vẫn lấy được qua chat
                if (node == null || cluePrefab == null)
                {
                    if (!_warnedNoNode)
                    {
                        _warnedNoNode = true;
                        Debug.LogWarning("[CriminalSystem] Thiếu clue node (NpcSpawner.clueNodes) hoặc cluePrefab — đầu mối chỉ lấy được qua chat.");
                    }
                    npc.AddClue(entry.clue, default);
                    continue;
                }

                usedNodes.Add(node);
                ClueData clue = entry.clue;
                NetworkId owner = npc.Object.Id;

                NetworkObject spawned = runner.Spawn(
                    cluePrefab,
                    new Vector3(node.position.x, node.position.y, 0f),
                    Quaternion.identity,
                    inputAuthority: null,
                    (r, no) =>
                    {
                        ClueObject co = no.GetComponent<ClueObject>();
                        if (co != null) co.InitOnSpawn(clue.ID, owner, new Vector3(node.position.x, node.position.y, 0f));
                    });

                npc.AddClue(clue, spawned != null ? spawned.Id : default);
            }
        }
    }
}
