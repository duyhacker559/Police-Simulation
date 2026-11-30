using Fusion;
using System.Collections.Generic;
using UnityEngine;

public enum InteractAction { Primary = 0, Carry = 1 }

/// <summary>Thứ người chơi có thể tương tác (NPC, enemy đầu hàng, building, điểm quyên góp...).</summary>
public interface IInteractable
{
    NetworkId InteractId { get; }
    Transform InteractPoint { get; }
    float InteractRange { get; }
    bool CanInteract(Player player, InteractAction action);
    string GetPrompt(Player player);                       // chạy ở máy local để hiện gợi ý
    void Interact(Player player, InteractAction action);   // chỉ chạy trên host
}

public static class InteractionSystem
{
    public static KeyCode KeyPrimary = KeyCode.G;   // thẩm vấn / bắt giữ / nâng cấp / quyên góp
    public static KeyCode KeyCarry = KeyCode.H;     // nhấc / thả NPC

    private static readonly List<IInteractable> _registry = new List<IInteractable>();

    public static IInteractable Current { get; private set; }
    public static string CurrentPrompt { get; private set; }

    public static void Register(IInteractable i) { if (i != null && !_registry.Contains(i)) _registry.Add(i); }
    public static void Unregister(IInteractable i) { _registry.Remove(i); }

    private static bool IsDead(IInteractable i) => (i as Object) == null;

    /// <summary>Gọi mỗi frame từ Player (máy có input authority).</summary>
    public static void Tick(Player player)
    {
        IInteractable best = null;
        float bestDist = float.MaxValue;

        for (int n = _registry.Count - 1; n >= 0; n--)
        {
            IInteractable it = _registry[n];
            if (IsDead(it)) { _registry.RemoveAt(n); continue; }

            float d = Vector2.Distance(player.transform.position, it.InteractPoint.position);
            if (d > it.InteractRange || d >= bestDist) continue;
            if (!it.CanInteract(player, InteractAction.Primary) && !it.CanInteract(player, InteractAction.Carry)) continue;

            best = it;
            bestDist = d;
        }

        Current = best;
        CurrentPrompt = best != null ? best.GetPrompt(player) : null;

        if (best == null || InteractionHUD.InterrogationOpen || PoliceSimulation.Interrogation.Presentation.InterrogationView.IsOpen || PlayerUI.isChatting) return;

        if (Input.GetKeyDown(KeyPrimary) && best.CanInteract(player, InteractAction.Primary))
            player.RequestInteract(best.InteractId, InteractAction.Primary);
        else if (Input.GetKeyDown(KeyCarry) && best.CanInteract(player, InteractAction.Carry))
            player.RequestInteract(best.InteractId, InteractAction.Carry);
    }
}
