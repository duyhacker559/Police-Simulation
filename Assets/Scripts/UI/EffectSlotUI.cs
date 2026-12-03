using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Một ô effect trên HUD: icon + name/tier + vòng đếm thời gian còn lại. Gắn vào prefab slot.</summary>
public class EffectSlotUI : MonoBehaviour
{
    [SerializeField] private Image iconImage;
    [SerializeField] private TMP_Text nameText;
    [Tooltip("Tuỳ chọn: Image kiểu Filled để hiện thời gian còn lại")]
    [SerializeField] private Image fillImage;

    private float duration;
    private float remaining;

    public float Remaining => remaining;

    public void Setup(Sprite icon, string label, float duration)
    {
        if (iconImage != null)
        {
            iconImage.sprite = icon;
            fillImage.sprite = icon;
            iconImage.enabled = icon != null;
        }
        if (nameText != null)
        {
            nameText.text = label;
            nameText.gameObject.SetActive(!string.IsNullOrEmpty(label));
        }
        Refresh(duration);
    }

    /// <summary>Effect cùng ID được áp lại: reset thời gian.</summary>
    public void Refresh(float newDuration)
    {
        duration = Mathf.Max(0.01f, newDuration);
        remaining = newDuration;
        UpdateFill();
    }

    /// <summary>Trả về false khi hết hạn.</summary>
    public bool Tick(float dt)
    {
        remaining -= dt;
        UpdateFill();
        return remaining > 0f;
    }

    private void UpdateFill()
    {
        if (fillImage != null) fillImage.fillAmount = 1f - Mathf.Clamp01(remaining / duration);
    }
}
