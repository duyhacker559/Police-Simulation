using System.Collections.Generic;
using UnityEngine;

/// <summary>Một dòng trong bảng: particle ID → prefab hiệu ứng hạt gắn lên thực thể khi dính effect.</summary>
[System.Serializable]
public class EffectTableItem
{
    [Tooltip("Particle ID. DamageEffect.particleId trỏ tới ID này")]
    public string particleId = "";
    [Tooltip("Prefab particle/animation, sẽ được gắn làm con của thực thể bị effect")]
    public GameObject prefab;
    [Tooltip("Lệch vị trí so với gốc thực thể (local)")]
    public Vector3 offset = Vector3.zero;
    [Tooltip("Hệ số scale của prefab")]
    public float scale = 1f;
    [Tooltip("Ghi chú cho designer (không dùng trong game)")]
    public string note = "";
}

/// <summary>
/// Bảng tra cứu prefab particle cho effect. Tạo asset: Create ▸ Items ▸ Effect Table,
/// đặt tại Resources/Add/EffectTable (mỗi máy tự nạp nên host/client đều thấy giống nhau).
/// </summary>
[CreateAssetMenu(fileName = "EffectTable", menuName = "Items/Effect Table")]
public class EffectTable : ScriptableObject
{
    public List<EffectTableItem> items = new List<EffectTableItem>();

    private static EffectTable instance;
    private static Dictionary<string, EffectTableItem> lookup;

    public static EffectTable Instance
    {
        get
        {
            if (instance == null) instance = Resources.Load<EffectTable>("Add/EffectTable");
            return instance;
        }
    }

    /// <summary>Lấy dòng theo particle ID; null nếu chưa có bảng hoặc không có ID đó.</summary>
    public static EffectTableItem Get(string particleId)
    {
        if (string.IsNullOrEmpty(particleId)) return null;
        EffectTable table = Instance;
        if (table == null) return null;

        if (lookup == null)
        {
            lookup = new Dictionary<string, EffectTableItem>();
            foreach (EffectTableItem it in table.items)
                if (it != null && !string.IsNullOrEmpty(it.particleId)) lookup[it.particleId] = it;
        }
        lookup.TryGetValue(particleId, out EffectTableItem item);
        return item;
    }

    private void OnValidate()
    {
        lookup = null;   // dựng lại khi sửa trong Inspector
        HashSet<string> seen = new HashSet<string>();
        foreach (EffectTableItem it in items)
            if (it != null && !string.IsNullOrEmpty(it.particleId) && !seen.Add(it.particleId))
                Debug.LogWarning($"[EffectTable] Particle ID bị trùng: '{it.particleId}'", this);
    }
}
