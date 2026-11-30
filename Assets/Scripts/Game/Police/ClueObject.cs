using Fusion;
using TMPro;
using UnityEngine;

/// <summary>
/// Vật thể đầu mối ngoài thế giới, nhặt giống item: PlayerInventory quét Game.g_clues, hiện con "Canvas" của
/// prefab và nhặt bằng phím `inputKey`. Nhặt KHÔNG vào inventory mà cộng điểm đầu mối cho NPC sở hữu (OwnerNpc).
/// Prefab cần: NetworkObject + ClueObject; con "Model" (tự tạo nếu thiếu); con "Canvas" tuỳ chọn:
/// "Name" (TMP) và "Image/Input" (TMP, hiện tên phím) — cùng cấu trúc với item.
/// </summary>
public class ClueObject : NetworkBehaviour
{
    public float interactRange = 2f;
    public KeyCode inputKey = KeyCode.G;

    [Header("Optional Scene / Demo Evidence Setup")]
    [SerializeField] private string sceneClueId;
    [SerializeField] private string demoEvidenceId;

    [Networked] private NetworkString<_32> ClueId { get; set; }
    [Networked] private NetworkId OwnerNpc { get; set; }
    [Networked] private Vector3 SpawnPosition { get; set; }
    [Networked] private NetworkBool HasSpawnPosition { get; set; }

    private ClueData data;
    private bool modelBuilt;

    /// <summary>Host gọi trong onBeforeSpawned.</summary>
    public void InitOnSpawn(string clueId, NetworkId owner, Vector3 position)
    {
        ClueId = clueId;
        OwnerNpc = owner;
        SpawnPosition = position;
        HasSpawnPosition = true;
    }

    public void SetDemoEvidence(string evidenceId)
    {
        demoEvidenceId = evidenceId;
    }

    public override void Spawned()
    {
        // Vị trí truyền vào Runner.Spawn chỉ áp dụng trên host → mọi máy tự đặt lại từ dữ liệu networked (như ItemObject)
        if (HasSpawnPosition) transform.position = SpawnPosition;
        if (Game.g_clues != null) transform.SetParent(Game.g_clues.transform);

        if (Object.HasStateAuthority && string.IsNullOrEmpty(ClueId.ToString()) && !string.IsNullOrEmpty(sceneClueId))
            ClueId = sceneClueId;

        string id = !string.IsNullOrEmpty(ClueId.ToString()) ? ClueId.ToString() : sceneClueId;
        data = ClueData.Find(id);
        if (data == null) Debug.LogError("[ClueObject] Unknown clue: " + id + " (asset phải nằm trong Resources/Add/Clue hoặc Add/ClueData)");

        BuildModel();

        Transform canvas = transform.Find("Canvas");
        if (canvas != null)
        {
            Transform nameT = canvas.Find("Name");
            if (nameT != null && nameT.GetComponent<TMP_Text>() != null) nameT.GetComponent<TMP_Text>().SetText(Label);
            canvas.gameObject.SetActive(false);
        }
    }

    private void BuildModel()
    {
        if (modelBuilt || data == null || data.model == null) return;
        modelBuilt = true;

        Transform parent = transform.Find("Model");
        if (parent == null)
        {
            parent = new GameObject("Model").transform;
            parent.SetParent(transform, false);
        }
        foreach (Transform c in parent) Destroy(c.gameObject);

        GameObject m = Instantiate(data.model, parent);
        m.transform.localPosition = Vector3.zero;
    }

    public string Label => data != null ? data.clueName : "Clue";

    /// <summary>Local: bật/tắt canvas gợi ý và hiện tên phím (PlayerInventory gọi).</summary>
    public void ShowPrompt(bool on)
    {
        Transform canvas = transform.Find("Canvas");
        if (canvas == null) return;
        canvas.gameObject.SetActive(on);
        if (!on) return;

        Transform input = canvas.Find("Image") != null ? canvas.Find("Image").Find("Input") : null;
        if (input != null && input.GetComponent<TMP_Text>() != null) input.GetComponent<TMP_Text>().SetText(inputKey.ToString());
        canvas.localPosition = new Vector3(0, 0.6f + 0.05f * Mathf.Cos(Time.time * 2), 0);
    }

    /// <summary>Host: người chơi nhặt đầu mối. Cộng điểm cho NPC chủ, rồi despawn.</summary>
    public void Collect(Player player)
    {
        if (!Object.HasStateAuthority || player == null) return;
        if (Vector2.Distance(player.transform.position, transform.position) > interactRange + 1.5f) return;

        if (!string.IsNullOrEmpty(demoEvidenceId))
        {
            if (GameInterrogation.InterrogationController.Instance == null ||
                !GameInterrogation.InterrogationController.Instance.CollectDemoEvidence(demoEvidenceId))
            {
                player.Rpc_Toast("Không thể ghi nhận bằng chứng lúc này.");
                return;
            }
            player.Rpc_Toast($"Đã thu thập bằng chứng [{demoEvidenceId}]: {Label}");
            Runner.Despawn(Object);
            return;
        }

        Npc owner = null;
        if (OwnerNpc.IsValid && Runner.TryFindObject(OwnerNpc, out NetworkObject no)) owner = no.GetComponent<Npc>();

        if (owner != null) owner.CollectClue(Object.Id, player);
        player.Rpc_Toast(owner != null ? $"{Label} collected — it points to a suspect." : $"{Label} collected.");

        Runner.Despawn(Object);
    }
}
