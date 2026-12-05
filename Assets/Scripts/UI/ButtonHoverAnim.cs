using UnityEngine;
using UnityEngine.EventSystems;

public class ButtonHoverAnim : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    [SerializeField] private Animator animator;
    [SerializeField] private string hoverBoolName = "IsHovered";

    // Hoặc dùng scale mượt nếu không cần clip animation phức tạp
    [SerializeField] private Transform targetScaleTransform;
    [SerializeField] private float hoverScale = 1.08f;
    [SerializeField] private float lerpSpeed = 14f;

    private bool _isHovered;
    private Vector3 _baseScale;

    private void Awake()
    {
        if (targetScaleTransform == null) targetScaleTransform = transform;
        _baseScale = targetScaleTransform.localScale;
    }

    private void Update()
    {
        Vector3 desired = _isHovered ? _baseScale * hoverScale : _baseScale;
        targetScaleTransform.localScale = Vector3.Lerp(
            targetScaleTransform.localScale,
            desired,
            Time.unscaledDeltaTime * lerpSpeed
        );
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        _isHovered = true;
        if (animator != null && !string.IsNullOrEmpty(hoverBoolName))
        {
            animator.SetBool(hoverBoolName, true);
        }
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        _isHovered = false;
        if (animator != null && !string.IsNullOrEmpty(hoverBoolName))
        {
            animator.SetBool(hoverBoolName, false);
        }
    }

    private void OnDisable()
    {
        _isHovered = false;
        if (targetScaleTransform != null)
        {
            targetScaleTransform.localScale = _baseScale;
        }
    }
}