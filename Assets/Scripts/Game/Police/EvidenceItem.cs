using System.Collections.Generic;
using Fusion;
using TMPro;
using UnityEngine;

/// <summary>
/// Vật chứng trên map. Nhặt lên KHÔNG vào inventory mà cộng điểm tội phạm (Guilt)
/// cho NPC có chứa evidenceId này. Cần NetworkObject trên cùng GameObject.
/// </summary>
public class EvidenceItem : NetworkBehaviour, IInteractable
{
    public static readonly List<EvidenceItem> All = new List<EvidenceItem>();
    public static event System.Action<string> Collected;

    [Tooltip("Khớp với evidenceIds của NPC / EvidenceSO.Id")]
    public string evidenceId = "";
    public int guiltValue = 50;
    public string displayName = "Evidence";
    public float interactRange = 2f;

    [Networked] private NetworkString<_32> NetId { get; set; }
    [Networked] private NetworkString<_64> NetDisplayName { get; set; }

    public string Id => !string.IsNullOrEmpty(NetId.ToString()) ? NetId.ToString() : evidenceId;
    public string Title => !string.IsNullOrEmpty(NetDisplayName.ToString()) ? NetDisplayName.ToString() : displayName;

    public void InitOnSpawn(string id, string title)
    {
        evidenceId = id ?? string.Empty;
        displayName = string.IsNullOrWhiteSpace(title) ? "Evidence" : title;
        NetId = evidenceId;
        NetDisplayName = displayName.Length > 60 ? displayName.Substring(0, 60) : displayName;
    }

    public override void Spawned()
    {
        if (!All.Contains(this)) All.Add(this);
        if (Object.HasStateAuthority)
        {
            if (string.IsNullOrEmpty(NetId.ToString())) NetId = evidenceId ?? string.Empty;
            if (string.IsNullOrEmpty(NetDisplayName.ToString()))
            {
                string t = string.IsNullOrWhiteSpace(displayName) ? "Evidence" : displayName;
                NetDisplayName = t.Length > 60 ? t.Substring(0, 60) : t;
            }
        }

        Transform labelTf = transform.Find("Label");
        if (labelTf != null)
        {
            TMP_Text tmp = labelTf.GetComponent<TMP_Text>();
            if (tmp != null) tmp.text = $"{Id}: {Title}";
        }

        InteractionSystem.Register(this);
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        All.Remove(this);
        InteractionSystem.Unregister(this);
    }

    private void OnDestroy()
    {
        All.Remove(this);
        InteractionSystem.Unregister(this);
    }

    public NetworkId InteractId => Object.Id;
    public Transform InteractPoint => transform;
    public float InteractRange => interactRange;

    public bool CanInteract(Player player, InteractAction action) => action == InteractAction.Primary;
    public string GetPrompt(Player player) => $"[{InteractionSystem.KeyPrimary}] Collect {Id}: {Title}";

    public void Interact(Player player, InteractAction action)
    {
        if (!Object.HasStateAuthority) return;

        int linked = 0;
        foreach (Npc npc in Npc.All.ToArray())
        {
            if (npc != null && npc.HasEvidence(Id))
            {
                npc.AddGuilt(guiltValue);
                linked++;
            }
        }

        Collected?.Invoke(Id);
        player.Rpc_Toast(linked > 0 ? $"{Id}: {Title} collected — it points to a suspect." : $"{Id}: {Title} collected.");
        Runner.Despawn(Object);
    }
}
