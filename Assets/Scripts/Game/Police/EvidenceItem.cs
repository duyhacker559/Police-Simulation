using Fusion;
using UnityEngine;

/// <summary>
/// Vật chứng trên map. Nhặt lên KHÔNG vào inventory mà cộng điểm tội phạm (Guilt)
/// cho NPC có chứa evidenceId này. Cần NetworkObject trên cùng GameObject.
/// </summary>
public class EvidenceItem : NetworkBehaviour, IInteractable
{
    [Tooltip("Khớp với evidenceIds của NPC")]
    public string evidenceId = "";
    public int guiltValue = 50;
    public string displayName = "Evidence";
    public float interactRange = 2f;

    [Networked] private NetworkString<_32> NetId { get; set; }

    public string Id => NetId.ToString();

    public override void Spawned()
    {
        if (Object.HasStateAuthority && string.IsNullOrEmpty(Id)) NetId = evidenceId;
        InteractionSystem.Register(this);
    }

    public override void Despawned(NetworkRunner runner, bool hasState) { InteractionSystem.Unregister(this); }
    private void OnDestroy() { InteractionSystem.Unregister(this); }

    public NetworkId InteractId => Object.Id;
    public Transform InteractPoint => transform;
    public float InteractRange => interactRange;

    public bool CanInteract(Player player, InteractAction action) => action == InteractAction.Primary;
    public string GetPrompt(Player player) => $"[{InteractionSystem.KeyPrimary}] Collect {displayName}";

    public void Interact(Player player, InteractAction action)
    {
        if (!Object.HasStateAuthority) return;

        if (!PoliceSimulation.Interrogation.Integration.EvidenceCollectionAdapter.TryRecordCollectedEvidence(Id, player, out string err))
        {
            player.Rpc_Toast($"Could not record {displayName}: {err}");
            return;
        }

        int linked = 0;
        foreach (Npc npc in Npc.All.ToArray())
        {
            if (npc != null && npc.HasEvidence(Id))
            {
                npc.AddGuilt(guiltValue);
                linked++;
            }
        }

        player.Rpc_Toast(linked > 0 ? $"{displayName} collected — it points to a suspect." : $"{displayName} collected.");
        Runner.Despawn(Object);
    }
}
