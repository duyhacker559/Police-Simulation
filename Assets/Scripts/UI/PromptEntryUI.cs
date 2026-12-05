using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Một dòng gợi ý trên màn hình (prefab được PromptHUD clone). Cấu trúc gợi ý:
///   Entry (CanvasGroup + PromptEntryUI)
///     ├─ KeyIcon  (Image)         icon phím
///     │    └─ KeyLabel (TMP)      chữ phím — dùng khi chưa có icon
///     ├─ Text     (TMP)           "Pick up Glock"
///     └─ Fill     (Image, Type = Filled)   vòng / thanh tiến độ giữ phím
/// Ô nào không gán thì bỏ qua.
/// </summary>
public class PromptEntryUI : MonoBehaviour
{
    [SerializeField] private Image keyIcon;
    [SerializeField] private TMP_Text keyLabel;
    [SerializeField] private TMP_Text text;
    [Tooltip("Image kiểu Filled: fillAmount = tiến độ giữ phím. Ẩn khi không phải giữ phím")]
    [SerializeField] private Image fill;
    [SerializeField] private CanvasGroup group;
    [Tooltip("Tuỳ chọn: TMP hiện '+N' khi còn N đối tượng khác cùng phím bị ẩn (gợi ý rằng đi gần hơn / xa ra sẽ đổi đối tượng)")]
    [SerializeField] private TMP_Text moreLabel;

    public void Set(PromptEntry e, KeyIconSet icons, float inactiveAlpha, int maxPerKey = 0)
    {
        // Có asset KeyIconSet thì tra qua nó (list thủ công → Resources/KeyIcons); không có thì tra thẳng Resources/KeyIcons
        bool hasKey = e.info.key != KeyCode.None;   // None = dòng thông tin, không hiện phím
        Sprite sprite = !hasKey ? null : (icons != null ? icons.Get(e.info.key) : KeyIconSet.FromResources(e.info.key));

        if (keyIcon != null)
        {
            keyIcon.sprite = sprite;
            fill.sprite = sprite;
            keyIcon.enabled = sprite != null;
        }
        if (keyLabel != null)
        {
            keyLabel.gameObject.SetActive(hasKey && sprite == null);   // có icon thì không cần chữ; dòng thông tin không có phím
            if (hasKey && sprite == null) keyLabel.SetText(KeyIconSet.Label(e.info.key));
        }
        if (text != null) text.SetText(e.info.text);

        if (fill != null)
        {
            bool show = e.isActive && e.info.holdTime > 0f && e.fill > 0f;
            if (fill.gameObject.activeSelf != show) fill.gameObject.SetActive(show);
            if (show) fill.fillAmount = e.fill;
        }

        if (moreLabel != null)
        {
            // Số đối tượng cùng phím đang bị ẩn = queued - (số dòng cùng phím được phép hiện thêm)
            int hidden = e.isActive ? (maxPerKey > 0 ? Mathf.Max(0, e.queued - (maxPerKey - 1)) : 0) : 0;
            if (moreLabel.gameObject.activeSelf != (hidden > 0)) moreLabel.gameObject.SetActive(hidden > 0);
            if (hidden > 0) moreLabel.SetText("+" + hidden);
        }

        if (group == null) group = GetComponent<CanvasGroup>();
        if (group != null) group.alpha = e.isActive ? 1f : inactiveAlpha;   // xếp hàng chờ thì mờ
    }
}
