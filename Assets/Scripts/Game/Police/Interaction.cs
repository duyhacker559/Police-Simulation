using Fusion;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

public enum InteractAction { Primary = 0, Carry = 1, Detain = 2, Refuel = 3, Inspect = 4, Dispense = 5 }   // thêm giá trị mới ở CUỐI (có thể đã serialize)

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

    /// <summary>true = gợi ý + phím bấm do PromptSystem / PromptHUD lo (mỗi IInteractable tự có prompt). Tick bên dưới chỉ còn dọn trạng thái cũ.
    /// false = quay lại cách cũ (một gợi ý ở giữa màn hình, phím G/H).</summary>
    public static bool UsePromptHUD = true;

    private static readonly List<IInteractable> _registry = new List<IInteractable>();
    private static readonly Dictionary<IInteractable, List<IPromptSource>> _prompts = new Dictionary<IInteractable, List<IPromptSource>>();

    public static IInteractable Current { get; private set; }
    public static string CurrentPrompt { get; private set; }

    public static void Register(IInteractable i)
    {
        if (i == null || _registry.Contains(i)) return;
        _registry.Add(i);

        // Mỗi hành động (Primary / Carry) là một prompt riêng trên PromptSystem
        var list = new List<IPromptSource>
        {
            new InteractablePrompt(i, InteractAction.Primary),
            new InteractablePrompt(i, InteractAction.Carry)
        };
        _prompts[i] = list;
        foreach (IPromptSource p in list) PromptSystem.Register(p);
    }

    public static void Unregister(IInteractable i)
    {
        _registry.Remove(i);
        if (i != null && _prompts.TryGetValue(i, out List<IPromptSource> list))
        {
            foreach (IPromptSource p in list) PromptSystem.Unregister(p);
            _prompts.Remove(i);
        }
    }

    private static bool IsDead(IInteractable i) => (i as Object) == null;

    /// <summary>Gọi mỗi frame từ Player (máy có input authority).</summary>
    public static void Tick(Player player)
    {
        if (UsePromptHUD) { Current = null; CurrentPrompt = null; return; }   // PromptSystem lo hết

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

        if (best == null || InteractionHUD.InterrogationOpen || PlayerUI.isChatting) return;

        if (Input.GetKeyDown(KeyPrimary) && best.CanInteract(player, InteractAction.Primary))
            player.RequestInteract(best.InteractId, InteractAction.Primary);
        else if (Input.GetKeyDown(KeyCarry) && best.CanInteract(player, InteractAction.Carry))
            player.RequestInteract(best.InteractId, InteractAction.Carry);
    }
}

/// <summary>
/// Cầu nối: biến một IInteractable (Enemy, EvidenceItem, Building, DonationPoint...) thành IPromptSource cho PromptSystem,
/// không cần sửa từng lớp. Chữ lấy từ GetPrompt (bỏ phần "[G]" vì phím đã hiện bằng icon); không có "[phím]" trong chữ
/// (ví dụ "Building — destroyed") thì hiện như dòng thông tin, không phím.
/// </summary>
public class InteractablePrompt : IPromptSource
{
    private static readonly Regex KeyToken = new Regex(@"\s*\[[^\]]*\]\s*", RegexOptions.Compiled);

    private readonly IInteractable _it;
    private readonly InteractAction _action;
    private PromptGlow _glow;

    public InteractablePrompt(IInteractable it, InteractAction action) { _it = it; _action = action; }

    private bool Dead => (_it as Object) == null;

    public Transform PromptPoint => Dead ? null : _it.InteractPoint;
    public float PromptRange => Dead ? 0f : _it.InteractRange;
    public string PromptGroup => _it.GetType().Name.ToLowerInvariant();   // vòng sáng: gần nhất theo từng LOẠI

    public bool TryGetPrompt(Player player, out PromptInfo info)
    {
        info = default;
        if (Dead || player == null || !_it.CanInteract(player, _action)) return false;

        if (_action == InteractAction.Carry)
        {
            info = new PromptInfo { key = InteractionSystem.KeyCarry, text = "Carry", holdTime = 0f };
            return true;
        }

        string raw = _it.GetPrompt(player);
        if (string.IsNullOrEmpty(raw)) return false;

        bool hasKey = raw.Contains("[");
        string text = KeyToken.Replace(raw, " ").Trim();
        info = new PromptInfo { key = hasKey ? InteractionSystem.KeyPrimary : KeyCode.None, text = text, holdTime = 0f };
        return true;
    }

    public void OnPromptTriggered(Player player)
    {
        if (Dead || player == null) return;
        player.RequestInteract(_it.InteractId, _action);
    }

    public void OnPromptNear(bool near) { }

    public void OnPromptHighlight(bool on)
    {
        if (Dead) return;
        Component c = _it as Component;
        if (c == null) return;
        if (_glow == null) _glow = PromptGlow.Ensure(c.gameObject);
        _glow.SetVisible(on);
    }
}
