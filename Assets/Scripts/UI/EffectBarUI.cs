using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Thanh effect trên HUD của người chơi local. Đặt trong Canvas, gắn lên một object có
/// HorizontalLayoutGroup (hoặc Vertical), gán prefab slot có EffectSlotUI.
/// Mỗi ID chỉ có một ô; áp lại cùng ID thì reset thời gian.
/// </summary>
public class EffectBarUI : MonoBehaviour
{
    public static EffectBarUI Instance;

    [SerializeField] private EffectSlotUI slotPrefab;
    [Tooltip("Nơi chứa các slot. Để trống = chính object này")]
    [SerializeField] private Transform container;

    private readonly Dictionary<string, EffectSlotUI> slots = new Dictionary<string, EffectSlotUI>();
    private readonly List<string> expired = new List<string>();

    private void Awake()
    {
        Instance = this;
        if (container == null) container = transform;
    }

    private void OnDestroy() { if (Instance == this) Instance = null; }

    public void Show(string id, Sprite icon, string label, float duration)
    {
        if (slotPrefab == null || duration <= 0f) return;
        if (string.IsNullOrEmpty(id)) id = label;   // effect chưa đặt ID thì gộp theo name

        if (slots.TryGetValue(id, out EffectSlotUI slot) && slot != null)
        {
            slot.Setup(icon, label, duration);
            return;
        }

        slot = Instantiate(slotPrefab, container);
        slot.Setup(icon, label, duration);
        slots[id] = slot;
    }

    public void Clear()
    {
        foreach (var kv in slots) if (kv.Value != null) Destroy(kv.Value.gameObject);
        slots.Clear();
    }

    private void Update()
    {
        if (slots.Count == 0) return;

        expired.Clear();
        foreach (var kv in slots)
        {
            if (kv.Value == null || !kv.Value.Tick(Time.deltaTime)) expired.Add(kv.Key);
        }
        foreach (string id in expired)
        {
            if (slots[id] != null) Destroy(slots[id].gameObject);
            slots.Remove(id);
        }
    }
}
