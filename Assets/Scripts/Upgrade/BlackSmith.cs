using UnityEngine;

public class BlackSmith : MonoBehaviour, IPromptSource
{
    public BlackSmithData data;
    [Tooltip("Bán kính 'ở gần' để hiện gợi ý")]
    [SerializeField] private float promptRange = 1.5f;
    [Tooltip("Giữ phím bao lâu (giây) để thực hiện")]
    [SerializeField] private float holdTime = 1f;
    [SerializeField] private KeyCode interactKey = KeyCode.E;

    private PromptGlow _glow;

    private void OnEnable() { PromptSystem.Register(this); }
    private void OnDisable() { PromptSystem.Unregister(this); }

    // ── IPromptSource (PromptSystem) ──
    public Transform PromptPoint => transform;
    public float PromptRange => promptRange;
    public string PromptGroup => "blacksmith";

    public bool TryGetPrompt(Player player, out PromptInfo info)
    {
        info = default;
        if (data == null) return false;

        string text = data.canExchangeCashForRep ? $"Exchange ${data.cost} for reputation"
                    : data.addHP ? $"Upgrade health (${data.cost})"
                    : $"Upgrade weapon (${data.cost})";
        info = new PromptInfo { key = interactKey, text = text, holdTime = holdTime };
        return true;
    }

    public void OnPromptTriggered(Player player)
    {
        PlayerInventory inv = player != null ? player.GetComponent<PlayerInventory>() : null;
        if (inv != null) inv.UseBlackSmith(this);
    }

    public void OnPromptNear(bool near) { }

    public void OnPromptHighlight(bool on)
    {
        if (_glow == null) _glow = PromptGlow.Ensure(gameObject);
        _glow.SetVisible(on);
    }
}
