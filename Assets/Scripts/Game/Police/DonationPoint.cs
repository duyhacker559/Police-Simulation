using Fusion;
using UnityEngine;

/// <summary>
/// Điểm quyên góp (gắn lên blacksmith hoặc bất kỳ object nào): đổi tiền lấy uy tín.
/// Cần có NetworkObject trên cùng GameObject (scene object).
/// </summary>
public class DonationPoint : NetworkBehaviour, IInteractable
{
    public string displayName = "Donation box";
    public float interactRange = 2.5f;

    public override void Spawned() { InteractionSystem.Register(this); }
    public override void Despawned(NetworkRunner runner, bool hasState) { InteractionSystem.Unregister(this); }
    private void OnDestroy() { InteractionSystem.Unregister(this); }

    public NetworkId InteractId => Object.Id;
    public Transform InteractPoint => transform;
    public float InteractRange => interactRange;

    public bool CanInteract(Player player, InteractAction action) => action == InteractAction.Primary;

    public string GetPrompt(Player player)
    {
        var c = ReputationSystem.Config;
        return $"[{InteractionSystem.KeyPrimary}] Donate ${c.donationCashPerStep} at {displayName} (+{c.donationReputationPerStep} reputation)";
    }

    public void Interact(Player player, InteractAction action)
    {
        if (!Object.HasStateAuthority) return;

        var c = ReputationSystem.Config;
        if (player.cash < c.donationCashPerStep)
        {
            player.Rpc_Toast("Not enough cash to donate.");
            return;
        }

        player.UpdateCash(player.cash - c.donationCashPerStep);
        ReputationSystem.Add(c.donationReputationPerStep, "Donation", player);
        player.Rpc_Toast($"Thank you! +{c.donationReputationPerStep} reputation.");
    }
}
