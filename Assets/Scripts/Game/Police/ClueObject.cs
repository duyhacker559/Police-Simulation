using Fusion;
using TMPro;
using UnityEngine;

/// <summary>
/// Vật thể đầu mối ngoài thế giới, nhặt giống item: PlayerInventory quét Game.g_clues, hiện con "Canvas" của
/// prefab và nhặt bằng phím `inputKey`. Nhặt KHÔNG vào inventory mà cộng điểm đầu mối cho NPC sở hữu (OwnerNpc).
/// Prefab cần: NetworkObject + ClueObject; con "Model" (tự tạo nếu thiếu); con "Canvas" tuỳ chọn:
/// "Name" (TMP) và "Image/Input" (TMP, hiện tên phím) — cùng cấu trúc với item.
/// </summary>
public class ClueObject : NetworkBehaviour, IPromptSource
{
    public float interactRange = 2f;
    public KeyCode inputKey = KeyCode.G;

    [Header("Optional Scene Clue Setup")]
    [SerializeField] private string sceneClueId;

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

        PromptSystem.Register(this);
        BuildModel();

        Transform canvas = transform.Find("Canvas");
        if (canvas != null)
        {
            Transform nameT = canvas.Find("Name");
            if (nameT != null && nameT.GetComponent<TMP_Text>() != null) nameT.GetComponent<TMP_Text>().SetText(Label);
            canvas.gameObject.SetActive(false);
        }
    }

    public override void Despawned(NetworkRunner runner, bool hasState) { PromptSystem.Unregister(this); }
    private void OnDestroy() { PromptSystem.Unregister(this); }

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

    // ── IPromptSource (PromptSystem) ────────────────────────────────────────
    private PromptGlow _glow;

    public Transform PromptPoint => transform;
    public float PromptRange => interactRange;
    public string PromptGroup => "clue";

    public bool TryGetPrompt(Player player, out PromptInfo info)
    {
        info = new PromptInfo { key = inputKey, text = "Collect " + Label, holdTime = 0f };
        return true;
    }

    public void OnPromptTriggered(Player player)
    {
        PlayerInventory inv = player != null ? player.GetComponent<PlayerInventory>() : null;
        if (inv != null) inv.CollectClue(this);
    }

    // Ở gần: hiện TÊN đầu mối (con "Name" của Canvas). Ô "Image/Input" (hint phím cũ) luôn ẩn: phím nay nằm ở PromptHUD.
    public void OnPromptNear(bool near)
    {
        Transform canvas = transform.Find("Canvas");
        if (canvas == null) return;
        canvas.gameObject.SetActive(near);
        Transform hint = canvas.Find("Image");
        if (hint != null && hint.gameObject.activeSelf) hint.gameObject.SetActive(false);
    }

    public void OnPromptHighlight(bool on)
    {
        if (_glow == null) _glow = PromptGlow.Ensure(gameObject);
        _glow.SetVisible(on);
    }

    /// <summary>Host: người chơi nhặt đầu mối. Cộng điểm cho NPC chủ, rồi despawn.</summary>
    public void Collect(Player player)
    {
        if (!Object.HasStateAuthority || player == null) return;
        if (Vector2.Distance(player.transform.position, transform.position) > interactRange + 1.5f) return;

        Npc owner = null;
        if (OwnerNpc.IsValid && Runner.TryFindObject(OwnerNpc, out NetworkObject no)) owner = no.GetComponent<Npc>();

        if (owner != null) owner.CollectClue(Object.Id, player);
        player.Rpc_Toast(owner != null ? $"{Label} collected — it points to a suspect." : $"{Label} collected.");

        Runner.Despawn(Object);
    }
}
