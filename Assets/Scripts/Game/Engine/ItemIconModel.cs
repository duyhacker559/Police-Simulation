using UnityEngine;

/// <summary>
/// Gắn vào prefab model chỉ có SpriteRenderer: sprite lấy từ <see cref="Item.icon"/> của item sở hữu model
/// (khi rơi ngoài thế giới, cầm trên tay, NPC cầm). Một prefab dùng chung được cho mọi item "thuần icon".
/// Mọi nơi Instantiate Item.model / model_R / model_L / HeldItem gọi <see cref="Apply"/> ngay sau khi tạo.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(SpriteRenderer))]
public class ItemIconModel : MonoBehaviour
{
    [Tooltip("Kích thước tối đa (đơn vị thế giới) của icon sau khi scale: cạnh dài nhất = giá trị này. 0 = giữ nguyên theo Pixels Per Unit của sprite")]
    [Min(0f)] public float fitSize = 0.8f;

    [Tooltip("Lật icon theo trục X (một số icon vẽ hướng ngược)")]
    public bool flipX = false;

    /// <summary>Đặt sprite = item.icon cho mọi ItemIconModel trong `instance` (kể cả con, kể cả đang ẩn). An toàn khi item / icon null.</summary>
    public static void Apply(GameObject instance, Item item)
    {
        if (instance == null) return;
        foreach (ItemIconModel m in instance.GetComponentsInChildren<ItemIconModel>(true))
            m.Apply(item);
    }

    public void Apply(Item item)
    {
        SpriteRenderer sr = GetComponent<SpriteRenderer>();
        if (sr == null) return;

        Sprite icon = item != null ? item.icon : null;
        sr.sprite = icon;
        sr.flipX = flipX;
        sr.enabled = icon != null;
        if (icon == null)
        {
            if (item != null) Debug.LogWarning($"[ItemIconModel] Item '{item.itemName}' chưa có Icon nên model không hiển thị gì.", item);
            return;
        }

        if (fitSize > 0f)
        {
            Vector3 size = icon.bounds.size;
            float longest = Mathf.Max(size.x, size.y);
            if (longest > 0f)
            {
                float s = fitSize / longest;
                Vector3 cur = transform.localScale;
                transform.localScale = new Vector3(s, s, cur.z);
            }
        }
    }
}
